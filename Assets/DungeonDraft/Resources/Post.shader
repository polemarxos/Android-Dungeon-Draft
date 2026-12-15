// Post-processing: bloom (bright pass + blur), ACES-style tone mapping, saturation/contrast, vignette.
Shader "Hidden/DungeonDraft/Post"
{
    Properties { _MainTex ("", 2D) = "white" {} _Bloom ("", 2D) = "black" {} }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex; float4 _MainTex_TexelSize;
    sampler2D _Bloom;
    half _Threshold, _BloomAmt, _Exposure, _Sat, _Contrast, _Vig;
    half4 _Tint;

    half3 Tap4 (float2 uv, float k)
    {
        float2 o = _MainTex_TexelSize.xy * k;
        half3 c = tex2D(_MainTex, uv + float2(-o.x, -o.y)).rgb;
        c += tex2D(_MainTex, uv + float2(o.x, -o.y)).rgb;
        c += tex2D(_MainTex, uv + float2(-o.x, o.y)).rgb;
        c += tex2D(_MainTex, uv + float2(o.x, o.y)).rgb;
        return c * 0.25;
    }
    half4 fragPre (v2f_img i) : SV_Target
    {
        half3 c = Tap4(i.uv, 1.0);
        half br = max(c.r, max(c.g, c.b));
        half k = saturate((br - _Threshold) / max(br, 0.0001));
        return half4(c * k, 1);
    }
    half4 fragBlur (v2f_img i) : SV_Target { return half4(Tap4(i.uv, 1.5), 1); }
    // filmic shoulder that keeps colour: linear up to ~0.7, then rolls off toward 1
    half3 ACES (half3 x)
    {
        half3 s = saturate((x - 0.7) / 1.3);
        return lerp(x, 0.7 + 0.3 * (1.0 - (1.0 - s) * (1.0 - s)), step(0.7, x));
    }
    half4 fragComp (v2f_img i) : SV_Target
    {
        half3 c = tex2D(_MainTex, i.uv).rgb;
        c += tex2D(_Bloom, i.uv).rgb * _BloomAmt;
        c = ACES(c * _Exposure);
        c *= _Tint.rgb;
        half l = dot(c, half3(0.2126, 0.7152, 0.0722));
        c = lerp(l.xxx, c, _Sat);
        c = saturate((c - 0.5) * _Contrast + 0.5);
        float2 d = i.uv - 0.5;
        c *= 1.0 - dot(d, d) * _Vig;
        return half4(c, 1);
    }
    ENDCG
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragPre
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragBlur
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragComp
            ENDCG }
    }
}

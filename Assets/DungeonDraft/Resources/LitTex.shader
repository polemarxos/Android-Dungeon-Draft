// Textured models (KayKit, Quaternius): palette atlas * tint, hit flash, optional rim light and emission.
Shader "DungeonDraft/LitTex"
{
    Properties
    {
        _MainTex ("Atlas", 2D) = "white" {}
        _Tint ("Tint", Color) = (1,1,1,1)
        _Flash ("Flash", Color) = (0,0,0,0)
        _Emit ("Emission", Color) = (0,0,0,0)
        _Rim ("Rim (rgb, a = strength)", Color) = (1,0.85,0.7,0)
        _Smooth ("Smoothness", Range(0,1)) = 0.2
        _Wet ("Wet stone (floors: grime, puddles, bumps)", Range(0,1)) = 0
        _Desat ("Bleach (towards white before the tint)", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0

        sampler2D _MainTex, _DDNoise;
        fixed4 _Tint, _Flash, _Emit, _Rim;
        half _Smooth, _Wet, _Desat;

        struct Input
        {
            float2 uv_MainTex;
            float3 viewDir;
            float3 worldPos;
            float3 worldNormal;
            INTERNAL_DATA
        };

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed3 c = tex2D(_MainTex, IN.uv_MainTex).rgb;
            if (_Desat > 0.001)
            {
                half l = dot(c, half3(0.3, 0.59, 0.11));
                c = lerp(c, saturate(0.55 + l * 0.9).xxx, _Desat);
            }
            c *= _Tint.rgb;
            half smooth = _Smooth;
            if (_Wet > 0.001)
            {
                float3 wn = WorldNormalVector(IN, float3(0, 0, 1));
                half up = saturate((wn.y - 0.6) * 2.5);
                float2 wuv = IN.worldPos.xz * 1.7;
                half n1 = tex2D(_DDNoise, wuv).r;
                half n2 = tex2D(_DDNoise, IN.worldPos.xz * 0.4 + 0.37).g;
                half wet = saturate((n2 - (1.0 - _Wet * 0.55)) * 6.0) * up;
                // grime everywhere (walls too), dark glossy puddles on the floor
                c *= (0.8 + n1 * 0.3) * lerp(1.0, 0.55, wet);
                smooth = lerp(_Smooth + n1 * 0.1, 0.95, wet);
                half hx = tex2D(_DDNoise, wuv + float2(0.012, 0)).r - n1;
                half hy = tex2D(_DDNoise, wuv + float2(0, 0.012)).r - n1;
                half bump = 4.0 * (1.0 - wet) * _Wet;
                o.Normal = normalize(float3(-hx * bump, -hy * bump, 1));
            }
            o.Albedo = c;
            o.Smoothness = smooth;
            o.Metallic = 0;
            half rim = 1.0 - saturate(dot(normalize(IN.viewDir), o.Normal));
            o.Emission = _Emit.rgb * _Emit.a + _Rim.rgb * (rim * rim * rim) * _Rim.a + _Flash.rgb * _Flash.a;
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}

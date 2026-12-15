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
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0

        sampler2D _MainTex;
        fixed4 _Tint, _Flash, _Emit, _Rim;
        half _Smooth;

        struct Input
        {
            float2 uv_MainTex;
            float3 viewDir;
        };

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed3 c = tex2D(_MainTex, IN.uv_MainTex).rgb * _Tint.rgb;
            o.Albedo = c;
            o.Smoothness = _Smooth;
            o.Metallic = 0;
            half rim = 1.0 - saturate(dot(normalize(IN.viewDir), o.Normal));
            o.Emission = _Emit.rgb * _Emit.a + _Rim.rgb * (rim * rim * rim) * _Rim.a + _Flash.rgb * _Flash.a;
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}

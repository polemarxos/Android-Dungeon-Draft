// Everything solid in the dungeon. Vertex colour = albedo (alpha < 1 glows: flames, runes, crystals).
// UV1 = (smoothness, metallic, stone detail amount, unused). Stone detail is a procedural noise in object space.
// _Tint multiplies, _Flash adds (hit flashes on actors).
Shader "DungeonDraft/Lit"
{
    Properties
    {
        _Tint ("Tint", Color) = (1,1,1,1)
        _Flash ("Flash", Color) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.0

        fixed4 _Tint;
        fixed4 _Flash;

        struct Input
        {
            float4 color : COLOR;
            float4 mat;
            float3 opos;
        };

        void vert (inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.mat = v.texcoord1;
            o.opos = v.vertex.xyz;
        }

        float hash3(float3 p)
        {
            p = frac(p * 0.3183099 + 0.1);
            p *= 17.0;
            return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
        }

        float vnoise(float3 x)
        {
            float3 i = floor(x);
            float3 f = frac(x);
            f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(lerp(hash3(i + float3(0,0,0)), hash3(i + float3(1,0,0)), f.x),
                             lerp(hash3(i + float3(0,1,0)), hash3(i + float3(1,1,0)), f.x), f.y),
                        lerp(lerp(hash3(i + float3(0,0,1)), hash3(i + float3(1,0,1)), f.x),
                             lerp(hash3(i + float3(0,1,1)), hash3(i + float3(1,1,1)), f.x), f.y), f.z);
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed3 c = IN.color.rgb * _Tint.rgb;
            half stone = IN.mat.z;
            float n = vnoise(IN.opos * 9.0) * 0.6 + vnoise(IN.opos * 23.0) * 0.4;
            c *= lerp(1.0, 0.72 + n * 0.5, stone);
            o.Albedo = c;
            o.Smoothness = saturate(IN.mat.x - stone * n * 0.15);
            o.Metallic = IN.mat.y;
            half glow = 1.0 - IN.color.a;
            o.Emission = c * glow * 2.6 + _Flash.rgb * _Flash.a;
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}

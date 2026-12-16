// Route ghost: unlit, additive, brighter at the edges (fresnel) so the hero's outline reads as a spirit.
// Ignores vertex colours (the character models have none).
Shader "DungeonDraft/Ghost"
{
    Properties
    {
        _Color ("Color", Color) = (0.35,0.6,1,0.55)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Back

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f { float4 pos : SV_POSITION; float rim : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 n = normalize(UnityObjectToWorldNormal(v.normal));
                float3 view = normalize(WorldSpaceViewDir(v.vertex));
                o.rim = 1.0 - saturate(dot(n, view));
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float k = 0.25 + 0.9 * i.rim * i.rim;
                return fixed4(_Color.rgb * k, _Color.a);
            }
            ENDCG
        }
    }
}

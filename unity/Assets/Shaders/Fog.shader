// Brouillard des pièces que les voleurs ne voient pas : voile sombre posé au-dessus des murs,
// plus dense au centre des cases (la couleur des sommets porte l'opacité de chaque pièce).
Shader "FricFrac/Fog"
{
    Properties { _Color ("Couleur", Color) = (0.02,0.03,0.06,0.8) }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest LEqual
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Color;
            struct a2v { float4 pos : POSITION; float4 col : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float4 col : COLOR; float3 wp : TEXCOORD0; };
            v2f vert (a2v v) { v2f o; o.pos = UnityObjectToClipPos(v.pos); o.col = v.col; o.wp = mul(unity_ObjectToWorld, v.pos).xyz; return o; }
            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float noise(float2 p) { float2 i = floor(p), f = frac(p); f = f*f*(3-2*f);
                return lerp(lerp(hash(i), hash(i+float2(1,0)), f.x), lerp(hash(i+float2(0,1)), hash(i+float2(1,1)), f.x), f.y); }
            float4 frag (v2f i) : SV_Target
            {
                float n = noise(i.wp.xz * 0.6 + _Time.y * 0.05) * 0.6 + noise(i.wp.xz * 1.7 - _Time.y * 0.08) * 0.4;
                float a = i.col.a * _Color.a * (0.82 + 0.18 * n);
                return float4(_Color.rgb * (0.8 + 0.4 * n), a);
            }
            ENDHLSL
        }
    }
}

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
            // Nappes de brume nocturne : trois octaves de bruit qui dérivent lentement, du bleu nuit profond
            // au gris-bleu des volutes. Plus sombre et plus vivant que l'aplat d'origine ; rien n'est révélé.
            float fbm(float2 p) { float v = 0, w = 0.55; for (int k = 0; k < 3; k++) { v += w * noise(p); p = p * 2.03 + 17.1; w *= 0.5; } return v / 0.9625; }
            float4 frag (v2f i) : SV_Target
            {
                float2 p = i.wp.xz;
                float2 drift = float2(_Time.y * 0.035, _Time.y * 0.02);
                float n = fbm(p * 0.22 + drift + fbm(p * 0.35 - drift) * 1.4);
                float wisp = smoothstep(0.4, 0.8, n);
                float3 deep = _Color.rgb * 0.75;
                float3 mist = _Color.rgb * 3.2 + float3(0.02, 0.025, 0.04);
                float3 col = lerp(deep, mist, wisp * 0.9);
                float a = i.col.a * saturate(_Color.a * (0.98 + 0.14 * wisp));
                return float4(col, a);
            }
            ENDHLSL
        }
    }
}

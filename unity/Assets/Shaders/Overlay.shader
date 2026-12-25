// Calques de cases : couleur unie transparente multipliée par la couleur des sommets, sans éclairage.
Shader "FricFrac/Overlay"
{
    Properties { _Color ("Couleur", Color) = (1,1,1,1) _BaseColor ("Couleur", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Offset -1, -1
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Color;
            struct a2v { float4 pos : POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; };
            v2f vert (a2v v) { v2f o; o.pos = UnityObjectToClipPos(v.pos); o.col = v.col * _Color; o.uv = v.uv; return o; }
            float4 frag (v2f i) : SV_Target { return i.col; }
            ENDHLSL
        }
    }
}

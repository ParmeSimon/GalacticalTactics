// Fantôme de placement et cadres de sélection : couleur unie translucide, sans éclairage.
Shader "GalacticTactics/Ghost3D"
{
    Properties { _Color ("Couleur", Color) = (0.4,1,0.5,0.45) }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" }
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            struct v2f { float4 pos : SV_POSITION; float3 n : TEXCOORD0; };
            v2f vert(appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.n = UnityObjectToWorldNormal(v.normal); return o; }
            fixed4 frag(v2f i) : SV_Target
            {
                float l = 0.75 + 0.25 * saturate(dot(normalize(i.n), normalize(float3(-0.5, 1, 0.4))));
                return fixed4(_Color.rgb * l, _Color.a);
            }
            ENDCG
        }
    }
}

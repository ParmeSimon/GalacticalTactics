// Limite de la carte galactique : trait fin en pointillés, même épaisseur à l'écran à tous les zooms.
// Chaque côté est un rectangle aplati que le vertex shader épaissit (voir GalaxyView.CreateMapBorder).
Shader "GalacticTactics/MapBorder"
{
    Properties
    {
        _Color ("Couleur", Color) = (0.62, 0.74, 1, 0.6)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 edge : TEXCOORD0;   // x : distance le long du côté, y : longueur du côté
                float2 offset : TEXCOORD1; // sens de l'épaississement
                float2 dir : TEXCOORD2;    // x : -1 au début du côté, +1 à la fin
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 edge : TEXCOORD0;
            };

            // Un millième de la hauteur de l'écran, en unités de carte (caméra orthographique).
            float Unit() { return unity_OrthoParams.y * 0.002; }

            v2f vert(appdata v)
            {
                v2f o;
                float w = Unit(); // demi-épaisseur : environ 2 pixels en tout sur un écran de 1080
                float3 world = mul(unity_ObjectToWorld, v.vertex).xyz;
                world.xy += v.offset * w;
                o.pos = mul(UNITY_MATRIX_VP, float4(world, 1));
                o.edge = float2(v.edge.x + v.dir.x * w, v.edge.y);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Nombre entier de tirets par côté : chaque coin tombe au milieu d'un tiret.
                float n = max(1, round(i.edge.y / (Unit() * 24)));
                float t = frac(i.edge.x * n / i.edge.y + 0.5);
                clip(0.28 - abs(t - 0.5)); // tiret : 56 % du motif
                return _Color;
            }
            ENDCG
        }
    }
}

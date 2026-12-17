// Flèche de trajet d'une flotte : filet lumineux et pointe en métal biseauté.
// Tout est calculé à la volée (distances signées) : net à tous les zooms. Le rectangle est placé par RouteArrow.cs.
// Unités du dessin : demi-largeur de la pointe = 1 ; t = distance à la pointe, y = distance à l'axe.
Shader "GalacticTactics/RouteArrow"
{
    Properties
    {
        _Color ("Couleur", Color) = (1, 0.78, 0.35, 1)
        _Length ("Longueur", Float) = 20
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        Blend One OneMinusSrcAlpha // couleurs prémultipliées : le métal couvre, les lueurs s'ajoutent

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            #define MARGIN 0.8      // place pour la lueur autour de la pointe (même valeur dans RouteArrow.cs)
            #define HEAD 2.7        // longueur de la pointe

            float4 _Color;
            float _Length;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 p : TEXCOORD0;
                float lit : TEXCOORD1; // côté de la pointe tourné vers la lumière (haut de l'écran)
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.p = float2(lerp(-MARGIN, _Length + MARGIN, v.texcoord.x), (v.texcoord.y * 2 - 1) * (1 + MARGIN));
                float3 side = normalize(mul((float3x3)unity_ObjectToWorld, float3(0, 1, 0)));
                o.lit = side.y >= 0 ? 1 : -1;
                return o;
            }

            void over(inout float4 c, float3 rgb, float a) { c = float4(rgb * a, a) + c * (1 - a); }

            float4 frag(v2f i) : SV_Target
            {
                float t = _Length - i.p.x, y = i.p.y, ay = abs(y);
                float px = max(fwidth(y), 1e-4); // taille d'un pixel
                float3 tint = _Color.rgb;
                float3 light = lerp(tint, 1, 0.65), deep = tint * 0.30;
                float4 c = 0;

                // ---- Corps : du vaisseau (fondu) à la base de la pointe
                float body = smoothstep(0, 3, i.p.x) * step(HEAD * 0.62, t);
                float along = saturate(i.p.x / _Length);
                over(c, tint, exp(-ay * ay * 14) * 0.16 * body);
                over(c, lerp(tint, light, 0.35), saturate((max(0.07, px * 0.6) - ay) / px + 0.5) * lerp(0.4, 0.95, along) * body);

                // ---- Pointe : fer de flèche à base échancrée
                float edge = (ay - t * 0.40) * 0.928;             // flancs
                float back = (t - (1.95 + 0.62 * ay)) * 0.85;     // base rentrante
                float h = max(edge, back);
                float glow = exp(-max(h, 0) * 4.5) * smoothstep(MARGIN, 0.2, h) * 0.45;
                glow *= 1 - smoothstep(1.15, 1.75, length(float2((t - 1.4) * 0.8, y))); // sans traînée dans le prolongement des angles
                c.rgb += tint * glow * (1 - c.a * 0.5);
                c.a = max(c.a, glow * 0.35);
                over(c, float3(0.02, 0.025, 0.04), saturate(-(h - 0.07) / px + 0.5) * 0.9); // contour sombre
                float facet = y * i.lit > 0 ? 1 : 0;              // arête centrale : un pan éclairé, un pan dans l'ombre
                float3 metal = lerp(lerp(deep, tint, 0.42), lerp(tint, light, 0.30), facet);
                metal *= lerp(1.08, 0.78, saturate(t / HEAD));
                float bevel = smoothstep(-0.17, -0.11, h);         // bord poli
                metal = lerp(metal, lerp(tint, light, facet * 0.75 + 0.15), bevel);
                metal = lerp(metal, light, saturate((0.03 - ay) / px + 0.5) * 0.7);
                over(c, metal, saturate(-h / px + 0.5));

                return c * _Color.a;
            }
            ENDCG
        }
    }
}

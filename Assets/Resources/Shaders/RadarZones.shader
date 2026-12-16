// Zones radar calculées par pixel : bords nets à tout niveau de zoom, cercles jamais coupés.
// Chaque cercle : (x, y, rayon, index de couleur). Les cercles d'un même empire fusionnent en une zone unie (union lissée) ;
// entre deux empires, la frontière passe à égale distance des deux zones.
Shader "GalacticTactics/RadarZones"
{
    Properties { }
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
            #pragma target 3.0
            #include "UnityCG.cginc"

            #define MAX_CIRCLES 192

            float4 _Circles[MAX_CIRCLES];
            float4 _Colors[8];
            int _Count;
            // Masque : zones (x, y, rayon) où ce calque ne s'affiche pas (il passe « sous » elles).
            float4 _Mask[MAX_CIRCLES];
            int _MaskCount;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 world : TEXCOORD0;
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xy;
                return o;
            }

            // Maximum lissé : se confond avec max() quand les valeurs sont éloignées, arrondit le raccord sinon.
            #define BLEND 6.0
            float smax(float a, float b)
            {
                float h = max(BLEND - abs(a - b), 0) / BLEND;
                return max(a, b) + h * h * BLEND * 0.25;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // u = marge à l'intérieur de la zone (rayon - distance), maximum par empire.
                // On garde les deux meilleurs empires (distincts) pour tracer les frontières.
                // Les cercles d'un même empire sont fusionnés en douceur (union lissée) : une seule zone unie,
                // sans arête ni pointe là où deux radars se croisent. b = meilleur cercle brut (pour les points du bord).
                float u1 = -1e5, u2 = -1e5, b1 = -1e5, b2 = -1e5;
                int o1 = -1, o2 = -1;
                float2 c1 = 0, c2 = 0;
                float r1 = 1, r2 = 1;

                [loop]
                for (int k = 0; k < _Count; k++)
                {
                    float4 c = _Circles[k];
                    float v = c.z - distance(i.world, c.xy);
                    int o = (int)c.w;
                    if (o == o1)
                    {
                        u1 = smax(u1, v);
                        if (v > b1) { b1 = v; c1 = c.xy; r1 = c.z; }
                    }
                    else if (o == o2)
                    {
                        u2 = smax(u2, v);
                        if (v > b2) { b2 = v; c2 = c.xy; r2 = c.z; }
                    }
                    else if (v > u1)
                    {
                        u2 = u1; o2 = o1; b2 = b1; c2 = c1; r2 = r1;
                        u1 = v; o1 = o; b1 = v; c1 = c.xy; r1 = c.z;
                    }
                    else if (v > u2)
                    {
                        u2 = v; o2 = o; b2 = v; c2 = c.xy; r2 = c.z;
                    }
                    if (u2 > u1)
                    {
                        float tu = u1, tb = b1, tr = r1; int to = o1; float2 tc = c1;
                        u1 = u2; o1 = o2; b1 = b2; c1 = c2; r1 = r2;
                        u2 = tu; o2 = to; b2 = tb; c2 = tc; r2 = tr;
                    }
                }

                if (o1 < 0 || u1 <= -0.5) return 0;

                // Distance au bord de la zone : vers le vide, ou vers la zone d'un autre empire.
                float e = o2 >= 0 ? min(u1, (u1 - max(u2, -1e4)) * 0.5) : u1;

                float px = max(fwidth(i.world.x), 1e-4);   // taille d'un pixel écran en unités monde (stable)

                float3 col = _Colors[o1].rgb;

                // Remplissage léger, plus dense vers le bord.
                float t = saturate(1 - u1 / r1);
                float fill = (0.04 + 0.14 * t * t) * smoothstep(-px, px, e);

                // Bordure en points ronds le long du cercle dominant (taille constante à l'écran).
                float2 d = i.world - c1;
                float dotR = px * 1.25;                              // rayon d'un point : ~1,25 pixel (points fins)
                float spacing = max(1.2, px * 28);                   // écart entre deux points (bien espacés)
                float n = max(12, round(6.2831853 * r1 / spacing));  // nombre entier de points : pas de raccord
                float arcLen = 6.2831853 * r1 / n;
                float ph = frac((atan2(d.y, d.x) / 6.2831853 + 0.5) * n);
                float2 toDot = float2((ph - 0.5) * arcLen, e - (dotR + px * 0.6));
                float lineA = 0.95 * (1 - smoothstep(dotR - px * 0.6, dotR + px * 0.6, length(toDot)));

                // Halo doux juste à l'intérieur de la bordure.
                float glow = 0.18 * exp(-max(e, 0) / max(px * 10, 0.08)) * step(0, e);

                float3 lineCol = lerp(col, 1, 0.25);
                float a = saturate(fill + glow + lineA);

                if (_MaskCount > 0)
                {
                    float m = -1e5;
                    [loop]
                    for (int j = 0; j < _MaskCount; j++)
                        m = max(m, _Mask[j].z - distance(i.world, _Mask[j].xy));
                    float pm = max(fwidth(m), 1e-4);
                    a *= saturate(0.5 - m / pm);
                }
                float3 rgb = lerp(col, lineCol, saturate(lineA / max(a, 1e-4)));
                return float4(rgb, a);
            }
            ENDCG
        }
    }
}

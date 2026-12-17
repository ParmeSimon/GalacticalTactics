// Terrain de la vue 3D des colonies : 4 textures mélangées selon la couleur des sommets
// (R : sol, V : roche, B : neige / sol secondaire, A : sable des rives). Éclairage standard avec ombres.
// Relief fin tiré de la luminosité des textures (le maillage doit avoir des UV = x, z du monde et des tangentes),
// mélange selon la hauteur des matières (transitions nettes, comme de vrais sols) et variation à grande échelle.
Shader "GalacticTactics/Terrain3D"
{
    Properties
    {
        _Tex0 ("Sol", 2D) = "white" {}
        _Tex1 ("Roche", 2D) = "white" {}
        _Tex2 ("Neige", 2D) = "white" {}
        _Tex3 ("Sable", 2D) = "white" {}
        _Scale0 ("Échelle sol", Float) = 0.5
        _Scale1 ("Échelle roche", Float) = 0.35
        _Tint ("Teinte", Color) = (1,1,1,1)
        _Bump ("Relief fin", Float) = 2.2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0
        sampler2D _Tex0, _Tex1, _Tex2, _Tex3;
        float _Scale0, _Scale1, _Bump;
        fixed4 _Tint;
        struct Input { float3 worldPos; float3 wn; float4 splat; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.splat = v.color;
            o.wn = UnityObjectToWorldNormal(v.normal);
        }
        half Lum(fixed3 c) { return dot(c, half3(0.3, 0.59, 0.11)); }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv = IN.worldPos.xz * _Scale0;
            fixed3 c0 = tex2D(_Tex0, uv).rgb;
            // Variation à grande échelle pour casser la répétition (deux échelles).
            fixed3 c0b = tex2D(_Tex0, uv * 0.23 + 0.37).rgb;
            fixed3 c0c = tex2D(_Tex0, uv * 0.041 + 0.71).rgb;
            c0 = c0 * lerp(0.85, 1.15, c0b.g * 1.3) * lerp(0.8, 1.2, Lum(c0c) * 1.6);
            // Roche en projection triplanaire (pas d'étirement sur les pentes).
            float3 n = abs(normalize(IN.wn));
            n = pow(n, 4); n /= (n.x + n.y + n.z);
            float3 p = IN.worldPos * _Scale1;
            fixed3 c1 = tex2D(_Tex1, p.zy).rgb * n.x + tex2D(_Tex1, p.xz).rgb * n.y + tex2D(_Tex1, p.xy).rgb * n.z;
            fixed3 c2 = tex2D(_Tex2, uv * 0.8).rgb;
            fixed3 c3 = tex2D(_Tex3, uv * 1.3).rgb;
            // Mélange selon la hauteur : la matière la plus « haute » (claire) l'emporte aux transitions.
            float4 h = float4(Lum(c0), Lum(c1) + 0.15, Lum(c2), Lum(c3) * 0.7);
            float4 w = IN.splat * (0.25 + h * 1.5);
            w = pow(max(w, 1e-4), 3);
            w /= max(1e-5, w.r + w.g + w.b + w.a);
            o.Albedo = (c0 * w.r + c1 * w.g + c2 * w.b + c3 * w.a) * _Tint.rgb;
            o.Smoothness = 0.06 + w.b * 0.3;
            o.Metallic = 0;

            // Relief fin : pente de la luminosité de la matière dominante (sol et roche vus de dessus).
            float e = 0.004;
            float2 uvr = p.xz;
            half g0 = Lum(tex2D(_Tex0, uv).rgb), gx0 = Lum(tex2D(_Tex0, uv + float2(e, 0)).rgb), gy0 = Lum(tex2D(_Tex0, uv + float2(0, e)).rgb);
            half g1 = Lum(tex2D(_Tex1, uvr).rgb), gx1 = Lum(tex2D(_Tex1, uvr + float2(e, 0)).rgb), gy1 = Lum(tex2D(_Tex1, uvr + float2(0, e)).rgb);
            float k0 = w.r + w.a, k1 = w.g * 1.6;
            float dx = (gx0 - g0) * k0 + (gx1 - g1) * k1;
            float dy = (gy0 - g0) * k0 + (gy1 - g1) * k1;
            o.Normal = normalize(float3(-dx * _Bump / (e * 60), -dy * _Bump / (e * 60), 1));
        }
        ENDCG
    }
    FallBack "Diffuse"
}

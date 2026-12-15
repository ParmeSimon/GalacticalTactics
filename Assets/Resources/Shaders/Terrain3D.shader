// Terrain de la vue 3D des colonies : 4 textures mélangées selon la couleur des sommets
// (R : sol, V : roche, B : neige / sol secondaire, A : sable des rives). Éclairage standard avec ombres.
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
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0
        sampler2D _Tex0, _Tex1, _Tex2, _Tex3;
        float _Scale0, _Scale1;
        fixed4 _Tint;
        struct Input { float3 worldPos; float3 wn; float4 splat; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.splat = v.color;
            o.wn = UnityObjectToWorldNormal(v.normal);
        }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv = IN.worldPos.xz * _Scale0;
            fixed3 c0 = tex2D(_Tex0, uv).rgb;
            // Variation à grande échelle pour casser la répétition.
            fixed3 c0b = tex2D(_Tex0, uv * 0.23 + 0.37).rgb;
            c0 = c0 * lerp(0.85, 1.15, c0b.g * 1.3);
            // Roche en projection triplanaire (pas d'étirement sur les pentes).
            float3 n = abs(normalize(IN.wn));
            n = pow(n, 4); n /= (n.x + n.y + n.z);
            float3 p = IN.worldPos * _Scale1;
            fixed3 c1 = tex2D(_Tex1, p.zy).rgb * n.x + tex2D(_Tex1, p.xz).rgb * n.y + tex2D(_Tex1, p.xy).rgb * n.z;
            fixed3 c2 = tex2D(_Tex2, uv * 0.8).rgb;
            fixed3 c3 = tex2D(_Tex3, uv * 1.3).rgb;
            float4 w = IN.splat;
            w /= max(0.001, w.r + w.g + w.b + w.a);
            o.Albedo = (c0 * w.r + c1 * w.g + c2 * w.b + c3 * w.a) * _Tint.rgb;
            o.Smoothness = 0.08 + w.b * 0.25;
            o.Metallic = 0;
        }
        ENDCG
    }
    FallBack "Diffuse"
}

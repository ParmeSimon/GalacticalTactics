// Bâtiments 3D aux textures cuites dans Blender : A = couleur + brillance (alpha),
// B = occlusion ambiante (R) + masque des lumières de nuit (V). _Night allume les fenêtres et les lampes.
// _Tint : skin de bâtiment du joueur (recolore la façade selon sa clarté ; alpha 0 = couleurs d'origine).
Shader "GalacticTactics/BuildingBaked3D"
{
    Properties
    {
        _MainTex ("Couleur + brillance", 2D) = "white" {}
        _DataTex ("Occlusion + lumières", 2D) = "white" {}
        _Night ("Nuit", Range(0,1)) = 0
        _Warm ("Couleur des lumières", Color) = (1, 0.74, 0.45, 1)
        _Tint ("Skin : couleur (alpha = force)", Color) = (1, 1, 1, 0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex, _DataTex;
        half _Night;
        fixed4 _Warm, _Tint;
        struct Input { float2 uv_MainTex; };
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 a = tex2D(_MainTex, IN.uv_MainTex);
            fixed4 b = tex2D(_DataTex, IN.uv_MainTex);
            half lum = dot(a.rgb, half3(0.3, 0.59, 0.11));
            o.Albedo = lerp(a.rgb, lum * _Tint.rgb * 1.6, _Tint.a);
            o.Smoothness = a.a * 0.9;
            o.Metallic = 0;
            o.Occlusion = lerp(1, b.r, 0.85);
            o.Emission = _Warm.rgb * b.g * _Night * 2.2;
        }
        ENDCG
    }
    FallBack "Diffuse"
}

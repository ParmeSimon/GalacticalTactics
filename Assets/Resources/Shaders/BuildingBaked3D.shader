// Bâtiments 3D aux textures cuites dans Blender : A = couleur + brillance (alpha),
// B = occlusion ambiante (R) + masque des lumières de nuit (V). _Night allume les fenêtres et les lampes.
Shader "GalacticTactics/BuildingBaked3D"
{
    Properties
    {
        _MainTex ("Couleur + brillance", 2D) = "white" {}
        _DataTex ("Occlusion + lumières", 2D) = "white" {}
        _Night ("Nuit", Range(0,1)) = 0
        _Warm ("Couleur des lumières", Color) = (1, 0.74, 0.45, 1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex, _DataTex;
        half _Night;
        fixed4 _Warm;
        struct Input { float2 uv_MainTex; };
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 a = tex2D(_MainTex, IN.uv_MainTex);
            fixed4 b = tex2D(_DataTex, IN.uv_MainTex);
            o.Albedo = a.rgb;
            o.Smoothness = a.a * 0.9;
            o.Metallic = 0;
            o.Occlusion = lerp(1, b.r, 0.85);
            o.Emission = _Warm.rgb * b.g * _Night * 2.2;
        }
        ENDCG
    }
    FallBack "Diffuse"
}

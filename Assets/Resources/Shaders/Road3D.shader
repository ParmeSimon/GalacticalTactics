// Routes et dalles de la vue 3D : texture projetée selon la position (raccord parfait), éclairage standard.
Shader "GalacticTactics/Road3D"
{
    Properties
    {
        _Tex ("Texture", 2D) = "white" {}
        _Scale ("Échelle", Float) = 1
        _Color ("Teinte", Color) = (1,1,1,1)
        _EmissionColor ("Émission", Color) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Offset -1, -1
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0
        sampler2D _Tex;
        float _Scale;
        fixed4 _Color, _EmissionColor;
        struct Input { float3 worldPos; float4 vc; };
        void vert(inout appdata_full v, out Input o) { UNITY_INITIALIZE_OUTPUT(Input, o); o.vc = v.color; }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            o.Albedo = tex2D(_Tex, IN.worldPos.xz * _Scale).rgb * _Color.rgb * IN.vc.rgb;
            o.Smoothness = 0.2;
            o.Emission = _EmissionColor.rgb * IN.vc.a;
        }
        ENDCG
    }
}

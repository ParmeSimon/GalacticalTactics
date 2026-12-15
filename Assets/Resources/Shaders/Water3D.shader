// Eau (ou lave) de la vue 3D des colonies : surface transparente animée, reflets du ciel.
Shader "GalacticTactics/Water3D"
{
    Properties
    {
        _Color ("Couleur", Color) = (0.1,0.3,0.4,0.8)
        _Deep ("Profondeur", Color) = (0.02,0.08,0.15,0.95)
        _Tex ("Texture", 2D) = "white" {}
        _Emission ("Émission (lave)", Float) = 0
        _Smooth ("Brillance", Float) = 0.92
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        CGPROGRAM
        #pragma surface surf Standard alpha:fade vertex:vert
        #pragma target 3.0
        sampler2D _Tex;
        fixed4 _Color, _Deep;
        float _Emission, _Smooth;
        struct Input { float3 worldPos; };
        void vert(inout appdata_full v) { }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float t = _Time.y;
            float2 uv = IN.worldPos.xz * 0.35;
            fixed3 a = tex2D(_Tex, uv + float2(t * 0.012, t * 0.008)).rgb;
            fixed3 b = tex2D(_Tex, uv * 1.7 - float2(t * 0.01, -t * 0.014)).rgb;
            float h = (a.g + b.g) * 0.5;
            // Petites vagues : normale perturbée par la texture qui défile.
            float dx = (a.r - b.r), dz = (a.b - b.b);
            o.Normal = normalize(float3(dx * 0.6, dz * 0.6, 1));
            fixed4 c = lerp(_Deep, _Color, saturate(h * 1.2));
            o.Albedo = c.rgb * lerp(1, (a + b) * 0.5 / max(0.01, h), _Emission > 0 ? 1 : 0);
            o.Emission = c.rgb * _Emission * (0.6 + 0.8 * h);
            o.Smoothness = _Smooth;
            o.Alpha = c.a;
        }
        ENDCG
    }
}

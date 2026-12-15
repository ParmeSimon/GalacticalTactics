// Bâtiments et décors 3D des colonies : matériau standard avec émission toujours disponible
// (fenêtres et lampes allumées la nuit, réglées par _EmissionColor).
Shader "GalacticTactics/Building3D"
{
    Properties
    {
        _Color ("Couleur", Color) = (1,1,1,1)
        _Glossiness ("Brillance", Range(0,1)) = 0.3
        _Metallic ("Métal", Range(0,1)) = 0
        _EmissionColor ("Émission", Color) = (0,0,0,1)
        _Grime ("Usure", Float) = 0.12
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        fixed4 _Color, _EmissionColor;
        half _Glossiness, _Metallic, _Grime;
        struct Input { float3 worldPos; };
        float hash(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
        float vnoise(float3 x)
        {
            float3 i = floor(x); float3 f = frac(x); f = f * f * (3 - 2 * f);
            return lerp(lerp(lerp(hash(i), hash(i + float3(1,0,0)), f.x), lerp(hash(i + float3(0,1,0)), hash(i + float3(1,1,0)), f.x), f.y),
                        lerp(lerp(hash(i + float3(0,0,1)), hash(i + float3(1,0,1)), f.x), lerp(hash(i + float3(0,1,1)), hash(i + float3(1,1,1)), f.x), f.y), f.z);
        }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            // Usure discrète : taches à grande échelle et grain fin (évite l'aspect plastique).
            float g = vnoise(IN.worldPos * 6.0) * 0.7 + vnoise(IN.worldPos * 40.0) * 0.3;
            o.Albedo = _Color.rgb * (1 - _Grime + _Grime * 2 * g);
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness * (0.85 + 0.3 * g);
            o.Emission = _EmissionColor.rgb;
        }
        ENDCG
    }
    FallBack "Diffuse"
}

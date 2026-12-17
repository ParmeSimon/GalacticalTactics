// Planète du hub : surface (RGB, A = masque océan pour le reflet du soleil), nuages qui dérivent (R)
// et lumières des villes côté nuit (G). Éclairage fixe dans le repère de la caméra : le soleil vient
// de la gauche (côté menu), le terminateur reste en place pendant que la planète tourne.
Shader "GalacticTactics/Planet3D"
{
    Properties
    {
        _MainTex ("Surface", 2D) = "black" {}
        _Clouds ("Nuages (R) / villes (G)", 2D) = "black" {}
        _CloudOffset ("Décalage des nuages", Float) = 0
        _AtmoColor ("Atmosphère", Color) = (0.35, 0.62, 1, 1)
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "IgnoreProjector"="True" }
        Cull Back
        ZWrite On
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Clouds;
            float _CloudOffset;
            fixed4 _AtmoColor;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 n : TEXCOORD1; };
            v2f vert(appdata_base i)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(i.vertex);
                o.uv = i.texcoord.xy;
                o.n = mul((float3x3)UNITY_MATRIX_V, UnityObjectToWorldNormal(i.normal));
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.n);
                float3 l = normalize(float3(-0.72, 0.32, 0.6));   // vers le soleil
                float ndl = dot(n, l);
                float day = smoothstep(-0.12, 0.55, ndl);

                fixed4 surf = tex2D(_MainTex, i.uv);
                fixed4 cl = tex2D(_Clouds, i.uv + float2(_CloudOffset, 0));
                // Ombre portée des nuages, un peu décalée vers le soleil inverse.
                float shadow = tex2D(_Clouds, i.uv + float2(_CloudOffset + 0.004, -0.003)).r;

                float3 ground = surf.rgb * (1 - shadow * 0.45);
                float3 h = normalize(l + float3(0, 0, 1));
                float spec = pow(saturate(dot(n, h)), 70) * surf.a * (1 - cl.r) * 0.9;
                float3 c = lerp(ground, float3(0.95, 0.96, 1.0), cl.r) * day;
                c += spec * float3(1, 0.93, 0.8) * day;

                // Nuit : villes orangées sous les nuages clairsemés.
                float night = 1 - smoothstep(-0.3, 0.05, ndl);
                c += cl.g * night * (1 - cl.r * 0.8) * float3(1.0, 0.68, 0.32) * 1.1;

                // Atmosphère : liseré bleu côté jour, qui s'éteint vers la nuit.
                float fres = pow(1 - saturate(n.z), 2.6);
                c += _AtmoColor.rgb * fres * saturate(ndl * 0.9 + 0.35) * 1.5;
                c = lerp(c, c * float3(0.85, 0.92, 1.05), fres * 0.5);
                return fixed4(c + 0.012, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}

// Vaisseaux 3D (carte galactique et fenêtre de flotte) : éclairage simple calculé dans le repère de la caméra
// (lumière fixe en haut à gauche, contre-jour doux, liseré bleuté), sans dépendre des lumières de la scène.
// File d'attente « Transparent » : sur la carte, l'ordre d'affichage suit sortingOrder comme les sprites,
// tout en écrivant la profondeur pour que le vaisseau se cache lui-même correctement.
Shader "GalacticTactics/Ship3D"
{
    Properties
    {
        _Color ("Couleur", Color) = (1,1,1,1)
        _Emission ("Émission", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Opaque" "IgnoreProjector"="True" }
        ZWrite On
        ZTest LEqual
        Cull Back
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            half _Emission;
            struct v2f { float4 pos : SV_POSITION; float3 n : TEXCOORD0; };
            v2f vert(appdata_base i)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(i.vertex);
                o.n = mul((float3x3)UNITY_MATRIX_V, UnityObjectToWorldNormal(i.normal)); // normale dans le repère caméra
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.n);
                float3 l = normalize(float3(-0.45, 0.6, 0.65));   // vers la lumière (z > 0 : du côté de la caméra)
                float key = saturate(dot(n, l));
                float fill = saturate(dot(n, float3(0.5, -0.3, 0.4))) * 0.22;
                float rim = pow(1 - saturate(n.z), 3) * 0.3;
                float3 c = _Color.rgb * (0.3 + 0.85 * key + fill) + rim * float3(0.55, 0.72, 1.0);
                c = lerp(c, _Color.rgb * 1.5, _Emission);
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}

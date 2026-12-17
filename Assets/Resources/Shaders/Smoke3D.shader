// Fumée et vapeur des colonies (particules) : volutes douces, éclairées par la lumière ambiante (_Tint, réglée jour / nuit),
// estompées par le brouillard.
Shader "GalacticTactics/Smoke3D"
{
    Properties
    {
        _MainTex ("Volute", 2D) = "white" {}
        _Tint ("Éclairage", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            fixed4 _Tint;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; UNITY_FOG_COORDS(1) };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 t = tex2D(_MainTex, i.uv);
                // Le haut de la volute est plus clair (éclairé), le bas dans l'ombre.
                fixed shade = lerp(0.72, 1.0, i.uv.y);
                fixed4 c = fixed4(i.color.rgb * _Tint.rgb * shade, t.a * i.color.a);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
}

Shader "Test/PassSkyBackdrop"
{
    Properties
    {
        _MainTex ("Sky Panorama", 2D) = "white" {}
        _Tint ("Tint", Color) = (0.86, 0.92, 1.0, 1.0)
    }
    SubShader
    {
        Tags { "Queue"="Background+10" "RenderType"="Opaque" }
        Cull Off
        ZWrite Off
        Fog { Mode Off }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Tint;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 col = tex2D(_MainTex, i.uv) * _Tint;
                return fixed4(col.rgb, 1.0);
            }
            ENDCG
        }
    }
}

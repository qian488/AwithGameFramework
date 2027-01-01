Shader "Test/PassSurface"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Surface", 2D) = "white" {}
        _Metallic ("Metallic", Range(0,1)) = 0
        _Smoothness ("Smoothness", Range(0,1)) = .32
        _Glow ("Emission", Color) = (0,0,0,0)
        _RimColor ("Moon Rim", Color) = (0.48, 0.72, 0.96, 0.36)
        _RimPower ("Rim Power", Range(1.2, 6.0)) = 3.2
        _Wetness ("Rain Wetness", Range(0, 1)) = 0.65
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0
        #pragma multi_compile_instancing
        sampler2D _MainTex;
        fixed4 _Color;
        half _Metallic;
        half _Smoothness;
        fixed4 _Glow;
        fixed4 _RimColor;
        half _RimPower;
        half _Wetness;

        struct Input
        {
            float2 uv_MainTex;
            float3 viewDir;
            float3 worldPos;
            float3 worldNormal;
        };

        void surf(Input input, inout SurfaceOutputStandard surface)
        {
            fixed3 texCol = tex2D(_MainTex, input.uv_MainTex).rgb;
            // Subtle world-space stone/cloth macro variation so large surfaces never look flat
            float macro = 0.92 + 0.08 * sin(input.worldPos.x * 1.35 + input.worldPos.z * 0.95);
            // Grounded contact darkening near floor seams
            float groundAO = lerp(0.76, 1.0, saturate(input.worldPos.y * 1.1 + 0.25));

            // Rain-slick puddle sheen on upward-facing surfaces
            float upward = saturate(input.worldNormal.y * 1.45 - 0.35);
            float ripple = sin(input.worldPos.x * 6.5 + _Time.y * 5.2) * cos(input.worldPos.z * 6.5 - _Time.y * 4.4);
            float wetPatch = saturate(0.55 + 0.45 * sin(input.worldPos.x * 0.75 + input.worldPos.z * 0.62));
            float rainGloss = upward * _Wetness * (0.28 + 0.24 * wetPatch + 0.04 * ripple);

            // Wet surfaces darken slightly in albedo while increasing crisp specular reflection
            fixed3 albedo = texCol * _Color.rgb * macro * groundAO * (1.0 - rainGloss * 0.28);
            surface.Albedo = albedo;
            surface.Metallic = saturate(_Metallic + upward * _Wetness * 0.08);
            surface.Smoothness = saturate(_Smoothness + rainGloss);

            // Cinematic Sekiro/Ghost of Tsushima moonlit Fresnel rim separation
            half ndv = saturate(dot(normalize(input.viewDir), surface.Normal));
            half rim = pow(1.0 - ndv, _RimPower);
            // Slight skyward bias so upper edges catch moonlight cleanly
            half skyBias = saturate(input.worldNormal.y * 0.45 + 0.65);
            fixed3 rimGlow = _RimColor.rgb * (_RimColor.a * rim * skyBias);

            surface.Emission = _Glow.rgb + rimGlow;
            surface.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}

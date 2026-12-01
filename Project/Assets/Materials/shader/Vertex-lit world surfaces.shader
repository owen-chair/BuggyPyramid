Shader "Buggy Pyramid/Vertex-lit world surfaces"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [NoScaleOffset] _MetallicGlossMap ("Metallic", 2D) = "white" {}
        [Gamma] _Metallic ("Metallic strength", Range(0,1)) = 1
        [NoScaleOffset] _OcclusionMap ("Occlusion", 2D) = "white" {}
        _OcclusionStrength ("Occlusion strength", Range(0,1)) = 1
        [NoScaleOffset] _EmissionMap ("Emission", 2D) = "white" {}
        _EmissionColor ("Emission colour", Color) = (0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local_fragment _ _EMISSION
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "UnityStandardUtils.cginc"

            sampler2D _MainTex, _MetallicGlossMap, _OcclusionMap, _EmissionMap;
            float4 _MainTex_ST;
            half4 _Color, _EmissionColor;
            half _Metallic, _OcclusionStrength;

            struct Attributes
            {
                float4 position : POSITION;
                float2 uv : TEXCOORD0;
                float4 irradiance : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Interpolators
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 irradiance : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Interpolators vert(Attributes input)
            {
                Interpolators output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.position = UnityObjectToClipPos(input.position);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.irradiance = input.irradiance.rgb;
                return output;
            }
            half4 frag(Interpolators input) : SV_Target
            {
                half3 albedo = tex2D(_MainTex, input.uv).rgb * _Color.rgb;
                half metallic = tex2D(_MetallicGlossMap, input.uv).r * _Metallic;
                half occlusion = lerp(1, tex2D(_OcclusionMap, input.uv).g, _OcclusionStrength);
                half3 lit = albedo * OneMinusReflectivityFromMetallic(metallic) * occlusion * input.irradiance;
                #if defined(_EMISSION)
                    lit += tex2D(_EmissionMap, input.uv).rgb * _EmissionColor.rgb;
                #endif
                return half4(lit, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}

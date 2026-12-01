Shader "Buggy Pyramid/Court guardians"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Painted stone", 2D) = "white" {}
        [NoScaleOffset] _Grain ("Quarried sandstone", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex, _Grain;
            struct Attributes
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 baked : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Interpolators
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 illumination : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Interpolators vert(Attributes input)
            {
                Interpolators output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.position = UnityObjectToClipPos(input.vertex);
                output.uv = input.uv;
                output.illumination = input.baked.rgb;
                return output;
            }
            half4 frag(Interpolators input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 light = input.illumination * (1.88h / (1.0h + .33h * max(0, input.illumination.r - .52h)));
                float2 grainUV = input.uv * 52.0;
                float2 island = float2(.50390625, .00390625) + frac(grainUV) * .4921875;
                half speckle = tex2Dgrad(_Grain, island, ddx(grainUV) * .4921875, ddy(grainUV) * .4921875).g;
                half3 pigment = tex2D(_MainTex, input.uv).rgb;
                pigment = lerp(pigment, dot(pigment, half3(.23h, .68h, .09h)), .23h);
                light *= .86h + .28h * speckle;
                // The original diffuse map is imported as sRGB. Match the baked
                // sandstone exposure while retaining its painted eyes and collar.
                #ifndef UNITY_COLORSPACE_GAMMA
                    light = GammaToLinearSpace(light);
                #endif
                return half4(pigment * light, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
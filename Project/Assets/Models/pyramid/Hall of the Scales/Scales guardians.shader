Shader "Buggy Pyramid/Guardians of the scales"
{
    Properties
    {
        [NoScaleOffset] _Grain ("Honed limestone", 2D) = "gray" {}
        [NoScaleOffset] _MainTex ("Original painted surface", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "DisableBatching"="True" }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _ GUARDIAN_SCALE_PAN
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex, _Grain;
            struct Attributes
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                half4 rest : COLOR;
                half4 halfway : TEXCOORD1;
                half4 turned : TEXCOORD2;
                float4 restAxis : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Interpolators
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 light : TEXCOORD1;
                #if defined(GUARDIAN_SCALE_PAN)
                    float2 grainUV : TEXCOORD2;
                    half isPan : TEXCOORD3;
                #endif
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Interpolators vert(Attributes v)
            {
                Interpolators o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                // Both guardians turn ninety degrees. Their fixed braziers illuminate
                // different cheeks and shoulders at rest, halfway, and at full travel.
                float2 direction = UnityObjectToWorldDir(v.restAxis.xyz).xz;
                half side = abs(direction.y);
                half phase = 2.0h * side / max(.0001h, side + max(0.0h, direction.x));
                o.light = lerp(lerp(v.rest.rgb, v.halfway.rgb, saturate(phase)), v.turned.rgb, saturate(phase - 1.0h));
                o.light *= 1.0h - smoothstep(82.0h, 300.0h, o.position.w);
                #if defined(GUARDIAN_SCALE_PAN)
                    o.grainUV = float2(v.halfway.w, v.turned.w);
                    o.isPan = v.restAxis.w;
                #endif
                return o;
            }
            half4 frag(Interpolators i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 paint = tex2D(_MainTex, i.uv).rgb;
                half3 light = i.light * 1.28h;
                #ifndef UNITY_COLORSPACE_GAMMA
                    light = GammaToLinearSpace(light);
                    paint = .034h + paint * .966h;
                #else
                    paint = .181h + paint * .819h;
                #endif
                half3 finish = paint * light;
                #if defined(GUARDIAN_SCALE_PAN)
                    float2 island = float2(.50390625, .00390625) + frac(i.grainUV) * .4921875;
                    half grain = tex2Dgrad(_Grain, island, ddx(i.grainUV) * .4921875, ddy(i.grainUV) * .4921875).g;
                    half3 limestone = saturate(i.light * half3(.93h, .923h, .899h) * (.50h + .913h * grain));
                    #ifndef UNITY_COLORSPACE_GAMMA
                        limestone = GammaToLinearSpace(limestone);
                    #endif
                    finish = lerp(finish, limestone, i.isPan);
                #endif
                return half4(finish, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}

Shader "Buggy Pyramid/Switchback rolling stone"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Quarried stone", 2D) = "gray" {}
        [NoScaleOffset] _TorchField ("Baked switchback light", 2D) = "black" {}
        _FieldBounds ("Field origin and inverse size in XZ", Vector) = (0,0,1,1)
        _FloorHeight ("Elevation origin and range", Vector) = (0,92,0,0)
        _CourseOrigin ("Course origin and boulder radius", Vector) = (0,0,0,7.5)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+45" "DisableBatching"="True" }
        Pass
        {
            Cull Back
            ZWrite On
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex, _TorchField;
            float4 _FieldBounds, _FloorHeight;
            struct Attributes
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                fixed4 stone : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Interpolators
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Interpolators vert(Attributes v)
            {
                Interpolators o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world = mul(unity_ObjectToWorld, v.vertex).xyz;
                half3 normal = UnityObjectToWorldNormal(v.normal);
                float2 uv = saturate((world.xz - _FieldBounds.xy) * _FieldBounds.zw);
                half4 field = tex2Dlod(_TorchField, float4(uv, 0, 0));
                float road = _FloorHeight.x + field.a * _FloorHeight.y;
                float height = world.y - road;
                half visible = (1.0h - smoothstep(17.0, 44.0, height)) * smoothstep(-28.0, -5.0, height);
                half edge = saturate(dot(normal.xz, field.rg * 2.0h - 1.0h));
                half bounce = (.23h + .13h * normal.y) * lerp(.72h, 1.0h, field.b);
                half3 lit = bounce * half3(.97h,.90h,.81h)
                          + field.b * (half3(.27h,.214h,.149h) + edge * half3(.87h,.67h,.42h));
                half foot = lerp(.55h, 1.0h, smoothstep(-.05, 4.1, height));
                o.position = UnityObjectToClipPos(v.vertex);
                half distanceFade = 1.0h - smoothstep(90.0, 295.0, o.position.w);
                o.color = v.stone.rgb * lit * foot * visible * distanceFade;
                o.uv = v.uv;
                return o;
            }
            half4 frag(Interpolators i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 color = saturate(i.color * tex2D(_MainTex,i.uv).rgb * 1.36h);
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = GammaToLinearSpace(color);
                #endif
                return half4(color,1);
            }
            ENDCG
        }
        // The second pass draws soft contact on the carriageway using the same rolling mesh.
        // It follows the surveyed longitudinal profile and fades while the boulder is in a shaft.
        Pass
        {
            Name "RoadContact"
            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend DstColor Zero
            ColorMask RGB

            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vertContact
            #pragma fragment fragContact
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            float4 _CourseOrigin;
            struct ContactVertex
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct ContactInterpolators
            {
                float4 position : SV_POSITION;
                float3 footprint : TEXCOORD0;
                half strength : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float RoadHeight(float distance)
            {
                float jumpRamp = saturate((distance - 43.99) / 7.25) * (1.0 - step(51.24, distance));
                float firstRise = saturate((distance - 119.63) / 51.47);
                float secondRise = saturate((distance - 222.56) / 51.46);
                float thirdRise = saturate((distance - 274.02) / 51.38);
                return _CourseOrigin.y + 0.03 + 2.536 * jumpRamp
                     + 28.50 * firstRise + 28.49 * secondRise + 28.49 * thirdRise;
            }

            ContactInterpolators vertContact(ContactVertex v)
            {
                ContactInterpolators o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 centre = mul(unity_ObjectToWorld, float4(0,0,0,1)).xyz;
                float2 disk = normalize(mul((float3x3)unity_ObjectToWorld, v.vertex.xyz)).xz;
                float centreRun = _CourseOrigin.z - centre.z;
                float grade = clamp((RoadHeight(centreRun + .35) - RoadHeight(centreRun - .35)) / .7, -.6, .6);
                float normalY = rsqrt(1.0 + grade * grade);
                float clearance = (centre.y - RoadHeight(centreRun)) * normalY;
                float radius = _CourseOrigin.w;
                // On a slope, contact is uphill of the vertical projection of the sphere centre.
                float2 contactXZ = centre.xz - float2(0, radius * grade * normalY);
                float2 worldXZ = contactXZ + disk * radius * .92;
                float run = _CourseOrigin.z - worldXZ.y;
                float3 onRoad = float3(worldXZ.x, RoadHeight(run) + .038, worldXZ.y);
                o.position = mul(UNITY_MATRIX_VP, float4(onRoad,1));
                o.footprint = float3(disk,run);
                o.strength = .48h * smoothstep(.0, radius * .65, clearance)
                           * (1.0 - smoothstep(radius + 1.8, radius + 10.0, clearance));
                return o;
            }

            half4 fragContact(ContactInterpolators i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float run = i.footprint.z;
                half onDeck = 1.0h - step(51.237, run) * (1.0h - step(68.178, run));
                half falloff = saturate(1.0h - dot(i.footprint.xy,i.footprint.xy));
                half shade = 1.0h - i.strength * onDeck * falloff * falloff;
                #ifndef UNITY_COLORSPACE_GAMMA
                    shade = GammaToLinearSpace(half3(shade,shade,shade)).r;
                #endif
                return half4(shade,shade,shade,1);
            }
            ENDCG
        }
    }
    Fallback Off
}

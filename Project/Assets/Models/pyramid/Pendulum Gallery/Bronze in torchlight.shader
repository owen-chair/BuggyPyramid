Shader "Pyramid/Bronze in torchlight"
{
    Properties
    {
        _MainTex ("Bronze face, polished edge and chasing", 2D) = "gray" {}
        _RoadBelowPivot ("Road below pivot (m)", Float) = 85.473
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "DisableBatching"="True" }
        Pass
        {
            Lighting Off
            Cull Back
            ZWrite On
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _RoadBelowPivot;
            struct Input {
                float4 position : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Interpolators {
                float4 position : SV_POSITION;
                float3 fromPivot : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float2 grain : TEXCOORD2;
                half distanceFade : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Interpolators vert(Input v)
            {
                Interpolators o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = UnityObjectToClipPos(v.position);
                o.fromPivot = mul((float3x3)unity_ObjectToWorld, v.position.xyz);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.distanceFade = 1.0h - smoothstep(82.0, 300.0, o.position.w);
                // Project from the blade rest pose. The whole two-sided head fits in this atlas.
                o.grain = (v.position.xy * 7687.569 + float2(19.0,-48.0)) / 38.0;
                return o;
            }
            half4 frag(Interpolators i) : SV_Target
            {
                float height = i.fromPivot.y + _RoadBelowPivot;
                half pool = (1.0h - smoothstep(2.0, 18.0, height))
                          * (1.0h - smoothstep(6.4, 18.5, length(i.fromPivot.xz)));
                half3 n = normalize(i.normal);
                half3 key = normalize(half3(-0.69h, 0.27h, -0.67h));
                half broad = saturate(dot(n, key) * .76h + .24h);
                half arris = pow(saturate(abs(dot(n, normalize(half3(.76h,.52h,.39h))))), 5.0h);
                half3 finish = tex2D(_MainTex, i.grain).rgb;
                half3 bronze = half3(.285h,.164h,.087h) + broad * half3(.35h,.246h,.137h) + arris * half3(.32h,.25h,.155h);
                bronze *= (.78h + .42h * finish.r) * (1.0h - .34h * finish.b);
                bronze += finish.g * half3(.26h,.202h,.112h) * (.45h + .55h * broad);
                half3 c = bronze * (pool * i.distanceFade);
                #ifndef UNITY_COLORSPACE_GAMMA
                    c = GammaToLinearSpace(c);
                #endif
                return half4(c,1);
            }
            ENDCG
        }
    }
    Fallback Off
}

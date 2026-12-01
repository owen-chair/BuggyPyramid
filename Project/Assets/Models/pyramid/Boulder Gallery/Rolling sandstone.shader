Shader "Buggy Pyramid/Rolling sandstone"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Weathered quarry stone", 2D) = "gray" {}
        [NoScaleOffset] _TorchField ("Baked gallery torchlight", 2D) = "black" {}
        _FieldOriginScale ("Gallery XY origin and inverse span", Vector) = (0,0,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "DisableBatching"="True" }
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
            float4 _FieldOriginScale;
            struct Attributes {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                fixed4 stone : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world = mul(unity_ObjectToWorld,v.vertex).xyz;
                half3 normal = UnityObjectToWorldNormal(v.normal);
                float2 uv = (world.xy - _FieldOriginScale.xy) * _FieldOriginScale.zw;
                half4 field = tex2Dlod(_TorchField,float4(saturate(uv),0,0));
                half broad = max(field.r, field.g);
                half spill = field.r * (.17h + .83h * saturate(-normal.z)) +
                             field.g * (.17h + .83h * saturate(normal.z));
                spill += .48h * max(0.0h, normal.x * (field.b * 2.0h - 1.0h));
                half ambient = (.25h + .115h * normal.y) * lerp(.28h,1.0h,smoothstep(.025h,.30h,broad));
                half3 irradiance = ambient * half3(.94h,.90h,.87h) +
                    broad * half3(.23h,.19h,.15h) + spill * half3(.94h,.76h,.54h);
                // The drop shafts lose the warm fill above the sconce fields.
                o.position = UnityObjectToClipPos(v.vertex);
                half depth = 1.0h - smoothstep(115.0,310.0,o.position.w);
                half foot = smoothstep(.09h,.48h,field.a);
                half hemisphere = lerp(.65h,1.0h,smoothstep(-.65h,.42h,normal.y));
                half3 lit = v.stone.rgb * irradiance;
                lit *= hemisphere * lerp(.32h,1.0h,foot);
                o.color = lit * depth;
                o.uv = v.uv;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 mineral = tex2D(_MainTex,i.uv).rgb;
                half3 color = saturate(i.color * mineral * 1.36h);
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = GammaToLinearSpace(color);
                #endif
                return half4(color,1);
            }
            ENDCG
        }
    }
    Fallback Off
}

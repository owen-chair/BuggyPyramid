Shader "Buggy Pyramid/Drum drive"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Surface grain", 2D) = "gray" {}
        _LampOffset ("Bearing lamp relative to shaft", Vector) = (0,0,0,0)
        [Toggle(ROPE_FIBRES)] _Rope ("Moving rope fibres", Float) = 0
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
            #pragma multi_compile_instancing
            #pragma shader_feature_local _ ROPE_FIBRES
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _LampOffset;
            struct Vertex { float4 pos : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; half2 dressing : TEXCOORD1; fixed4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half3 color : COLOR0; half wood : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Vertex v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.pos);
                o.uv = v.uv;
                o.wood = step(5.5h,v.dressing.y);
                #ifdef ROPE_FIBRES
                    // UV.x is arc length in rope lays. Positive travel feeds the counter-rotating capstan.
                    o.uv.x -= frac(_Time.y * .849);
                    o.color = v.color.rgb;
                #else
                    float3 relative = mul((float3x3)unity_ObjectToWorld, v.pos.xyz);
                    float3 toLamp = _LampOffset.xyz - relative;
                    float squareDistance = dot(toLamp,toLamp);
                    half3 normal = UnityObjectToWorldNormal(v.normal);
                    half3 incoming = toLamp*rsqrt(max(.001,squareDistance));
                    half facing = saturate(dot(normal,incoming));
                    half spill = 1.0h / (1.0h + squareDistance * .015h);
                    // Diffuse return from the stone sill gives the unlit flank a bronze midtone.
                    float3 toSill = toLamp + float3(2.2,-1.1,-5.8);
                    half returnLight = saturate(dot(normal,normalize(toSill))) / (1.0h + .008h*dot(toSill,toSill));
                    float3 worldSpace = mul(unity_ObjectToWorld,v.pos).xyz;
                    half3 eye = normalize(_WorldSpaceCameraPos-worldSpace);
                    half polish = saturate(dot(normal,normalize(eye+incoming)));
                    polish *= polish; polish *= polish; polish *= polish;
                    o.color = v.color.rgb*(half3(.092h,.077h,.067h) + spill*(.59h+.81h*facing)*half3(1.02h,.90h,.78h)
                                           + returnLight*half3(.43h,.37h,.29h)) + spill*polish*half3(.25h,.192h,.12h);
                #endif
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                #ifdef ROPE_FIBRES
                    half fibre = tex2D(_MainTex,i.uv).r;
                    half3 c = i.color * (.73h + fibre*.49h);
                #else
                    half3 grain = tex2D(_MainTex, i.uv).rgb;
                    half3 bronze = half3(.71h,.72h,.74h) + grain.r*half3(.44h,.47h,.45h) + grain.b*half3(.085h,.12h,.14h);
                    half3 oak = half3(.62h,.61h,.54h) + grain.g*half3(.72h,.66h,.59h);
                    half3 c = i.color * lerp(bronze,oak,i.wood);
                #endif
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
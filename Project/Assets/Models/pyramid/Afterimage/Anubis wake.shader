Shader "Pyramid/Anubis slipstream wake"
{
    Properties
    {
        [NoScaleOffset] _ReleaseMap("Dancing bone positions at spark release", 2D) = "black" {}
        _TrailClock("First release, slot period", Vector) = (0,1,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent-5" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            ZWrite Off ZTest LEqual Cull Off
            Blend One One
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex WakeVertex
            #pragma shader_feature_local_vertex _ _TRAIL_RELEASES
            #pragma fragment Spark
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            float4 _UdonAnubisForward, _UdonAnubisOrigin; // w: seconds into the recorded flutter
            float4 _UdonDuetFlight; // takeoff, landing, departure, local units per route metre
            #if defined(_TRAIL_RELEASES)
                sampler2D _ReleaseMap;
                float4 _ReleaseMap_TexelSize, _TrailClock, _UdonAfterimageRide, _UdonDuetBench;
                float _UdonFirstScullTime;
            #endif
            struct SparkMesh
            {
                float4 vertex : POSITION;   // release point in the fixed road frame
                float4 corner : TEXCOORD0;  // quad corner, birth time, lifetime
                float4 shape : TEXCOORD1;   // half length, half width, lateral and vertical drift
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Streak
            {
                float4 pos : SV_POSITION;
                half2 uv : TEXCOORD0;
                half3 light : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Streak WakeVertex(SparkMesh v)
            {
                Streak o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Streak,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                #if defined(_TRAIL_RELEASES)
                    // Each slot releases a fresh original-style streak each period.
                    // The table stores the bone pose and road speed at its birth.
                    float elapsed = _UdonAfterimageRide.x-_TrailClock.x-v.corner.z;
                    float cycle = floor(elapsed/_TrailClock.y);
                    float age = (elapsed-cycle*_TrailClock.y)/v.corner.w;
                    if(elapsed<0 || age>=1) { o.pos=float4(0,0,0,1); return o; }
                    float2 texel = (float2(cycle,v.vertex.x)+.5)*_ReleaseMap_TexelSize.xy;
                    float4 release = tex2Dlod(_ReleaseMap,float4(texel,0,0));
                    float3 p = release.xyz;
                    float birth=_TrailClock.x+v.corner.z+cycle*_TrailClock.y;
                    if(v.vertex.x>=20 && _UdonFirstScullTime>0 && birth>=_UdonFirstScullTime)
                    { o.pos=float4(0,0,0,1);return o; }
                    if(v.vertex.x<20 && birth>_UdonDuetFlight.x)
                    {
                        if(birth>=_UdonDuetFlight.z){o.pos=float4(0,0,0,1);return o;}
                        float u=saturate((birth-_UdonDuetFlight.x)/(_UdonDuetFlight.y-_UdonDuetFlight.x));
                        float angle=_UdonDuetBench.w*smoothstep(.46,1,u);
                        float sn,cs;sincos(angle,sn,cs);p.xz=float2(cs*p.x+sn*p.z,-sn*p.x+cs*p.z);
                        p+=_UdonDuetBench.xyz*(u*(.70+.30*u*(3-2*u)));
                    }
                    float speed = release.w;
                    float intensity = smoothstep(0,.28,elapsed)*(.86+.28*frac(cycle*.618+v.vertex.x*.37));
                #else
                    float age = (_UdonAnubisOrigin.w-v.corner.z)/v.corner.w;
                    if(age < 0 || age >= 1) { o.pos=float4(0,0,0,1); return o; }
                    float3 p = v.vertex.xyz;
                    float speed = _UdonAnubisForward.w;
                    float intensity = 1;
                #endif
                p.xy += age * v.shape.zw;
                // Cancel the ride advance since this bone released the spark.
                p.z -= age * (v.corner.w*speed*_UdonDuetFlight.w + .18);
                float3 world = mul(unity_ObjectToWorld,float4(p,1)).xyz;
                float3 tangent = UnityObjectToWorldDir(float3(-v.shape.z*.7,-v.shape.w*.7,1));
                float3 view = normalize(_WorldSpaceCameraPos-world);
                float3 side = cross(tangent,view);
                side *= rsqrt(max(dot(side,side),.001));
                float tail = 1-age;
                float3 edge = v.corner.x*tangent*v.shape.x*(.38+.62*tail)
                            + v.corner.y*side*v.shape.y*(.56+.44*tail);
                o.pos=UnityWorldToClipPos(world+edge);
                o.uv=v.corner.xy;
                o.light=v.color.rgb*(.34+1.75*v.color.a)*tail*(.5+.5*tail)*intensity;
                return o;
            }
            half4 Spark(Streak i) : SV_Target
            {
                // A sharp hot core inside each tapered dash, with gaps between dashes.
                half profile=saturate(1-abs(i.uv.y)-.78h*i.uv.x*i.uv.x);
                return half4(i.light*profile*(.7h+.9h*profile),0);
            }
            ENDCG
        }
    }
    Fallback Off
}

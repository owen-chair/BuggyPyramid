Shader "Buggy Pyramid/Sand rail finish"
{
    Properties { _MainTex ("Workshop atlas (RGB) and polish (A)", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            sampler2D _MainTex;
            struct Input { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; half4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings {
                float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half3 normal:TEXCOORD1; half3 view:TEXCOORD2;
                half3 probe:TEXCOORD3; half sky:TEXCOORD4; SHADOW_COORDS(5)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings vert(Input v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_OUTPUT(Varyings,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv;
                o.normal=UnityObjectToWorldNormal(v.normal);
                o.view=normalize(WorldSpaceViewDir(v.vertex));
                // Most of the temple is lit by bounced torchlight in baked probes.
                // Split its diffuse colour from the broader bounce reflected by polished metal.
                half3 average=max(half3(unity_SHAr.w,unity_SHAg.w,unity_SHAb.w),0);
                half3 directional=max(ShadeSH9(half4(o.normal,1)),0);
                half strength=max(max(average.r,average.g),average.b);
                half hemi=.56h+.44h*o.normal.y;
                half adaptation=rsqrt(max(.055h,strength));
                o.probe=(.73h*directional+.27h*average+strength*(.26h+.60h*hemi))*max(1,adaptation)*v.color.r;
                o.sky=strength*max(1,adaptation)*v.color.r;
                TRANSFER_SHADOW(o);
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                half4 finish=tex2D(_MainTex,i.uv);
                half3 n=normalize(i.normal), eye=normalize(i.view);
                half3 light=_WorldSpaceLightPos0.xyz;
                half sun=saturate(dot(n,light))*SHADOW_ATTENUATION(i);
                half3 illumination=i.probe+_LightColor0.rgb*sun;
                half3 reflected=reflect(-eye,n);
                half3 environment=DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0,reflected,3),unity_SpecCube0_HDR);
                // A broad horizon and overhead lobe approximate reflected fill even in rooms
                // without a local cubemap. Both take their energy from the local probe.
                half dome=saturate(.50h+.50h*reflected.y);
                half band=pow(saturate(1-abs(reflected.y-.24h)),9);
                half3 bounce=i.sky*(.14h+.72h*band+.40h*dome*dome);
                half polish=finish.a*finish.a;
                half grazing=1-saturate(dot(n,eye));
                half3 glint=(environment+bounce)*(.19h+.80h*grazing*grazing);
                half3 h=normalize(light+eye);
                half spec=pow(saturate(dot(n,h)),34);
                return half4(finish.rgb*illumination+polish*(glint+_LightColor0.rgb*sun*spec*.38h),1);
            }
            ENDCG
        }
    }
    Fallback "VRChat/Mobile/Diffuse"
}

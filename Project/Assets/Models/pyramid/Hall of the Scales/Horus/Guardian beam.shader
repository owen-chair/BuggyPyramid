Shader "Pyramid/Guardian Beam"
{
    Properties { _Tint ("Spectral colour", Color) = (.21,.83,.79,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "DisableBatching"="True" }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            half4 _Tint;
            struct Vertex
            {
                float4 position : POSITION;
                float2 strand : TEXCOORD0;
                half4 facets : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Pixel
            {
                float4 position : SV_POSITION;
                float2 strand : TEXCOORD0;
                half facet : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Pixel vert(Vertex v)
            {
                Pixel o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float span = length(mul((float3x3)unity_ObjectToWorld,float3(0,0,1)));
                float metres = v.position.z*span;
                // Keep the pitch of the filaments in metres as the light draws into the jewel.
                float twist=metres*.19-v.strand.y*20.42035+.34*sin(_Time.y*1.65-metres*.046);
                float s,c; sincos(twist*v.strand.x,s,c);
                float2 p=v.position.xy;
                v.position.xy=float2(p.x*c-p.y*s,p.x*s+p.y*c)*lerp(.22,1,smoothstep(.5,14,span));
                o.position=UnityObjectToClipPos(v.position);
                o.strand=float2(v.strand.x,metres);
                o.facet=v.facets.g;
                return o;
            }
            half4 frag(Pixel i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half carrier=.5h+.5h*cos(i.strand.y*.79-_Time.y*3.3);
                half crest=carrier*carrier*carrier*carrier;
                half outer=i.strand.x;
                half3 dye=_Tint.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    dye=LinearToGammaSpace(dye);
                #endif
                half3 core=lerp(dye,half3(1,.98,.87),.29h+.65h*crest);
                half3 wire=lerp(dye*.71h,dye+.22h,.24h+.76h*crest);
                half3 colour=saturate(lerp(core,wire,outer)*(.57h+.43h*i.facet));
                #ifndef UNITY_COLORSPACE_GAMMA
                    colour=GammaToLinearSpace(colour);
                #endif
                return half4(colour,1);
            }
            ENDCG
        }
    }
    Fallback Off
}
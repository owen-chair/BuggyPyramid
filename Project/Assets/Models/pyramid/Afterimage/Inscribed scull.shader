Shader "Pyramid/Inscribed scull"
{
    Properties { [NoScaleOffset] _SlipMask("Slipstream grain",2D)="gray"{} }
    SubShader {
        Tags {"RenderType"="Opaque" "Queue"="Geometry"}
        Pass {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_local __ _REED_FORMING
            #include "UnityCG.cginc"
            #include "Flight coverage.cginc"
            #include "Assets/Materials/shader/StanardLiteCustom/Mobile/Slipstream fire.cginc"
            sampler2D _SlipMask;
            float4 _UdonScull,_UdonAfterimageRide;
            struct V { float4 pos:POSITION; float3 n:NORMAL; float2 uv:TEXCOORD0; half4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct F { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half3 gold:COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            F vert(V v){
                F o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(F,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.pos);o.uv=v.uv;
                half3 n=UnityObjectToWorldNormal(v.n);
                half facet=abs(dot(n,half3(-.41,.80,.43)));
                half polish=pow(abs(dot(n,normalize(normalize(WorldSpaceViewDir(v.pos))+half3(-.41,.80,.43)))),14);
                o.gold=v.color.rgb*(.47h+.53h*facet)+half3(.52,.36,.15)*polish;
                return o;
            }
            half4 frag(F i):SV_Target{
                if(_UdonFerryDissolve>0) FerryCoverage(i.pos.xy,_UdonFerryDissolve);
                half3 gold=i.gold;
                #ifdef _REED_FORMING
                    half3 grain=tex2D(_SlipMask,i.uv*float2(3.35,.84)).rgb;
                    half front=1.28h*smoothstep(.14,.93,_UdonScull.z)-.13h;
                    half inside=front-i.uv.x-(grain.r-.5h)*.24h;
                    clip(inside);
                    gold=lerp(gold,SlipFire(grain,_UdonAfterimageRide.x-78.266,.37h),1-smoothstep(0,.085h,inside));
                #endif
                #ifndef UNITY_COLORSPACE_GAMMA
                    gold=GammaToLinearSpace(gold);
                #endif
                return half4(gold,1);
            }
            ENDCG
        }
    }
}

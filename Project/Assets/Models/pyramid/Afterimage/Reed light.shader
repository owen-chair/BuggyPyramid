Shader "Pyramid/Reed light"
{
    Properties { _Kind("Prow, gathering flecks, water fan",Float)=0 }
    SubShader {
        Tags {"Queue"="Transparent+5" "RenderType"="Transparent" "DisableBatching"="True"}
        Pass {
            ZWrite Off Cull Off Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            float4 _UdonScull,_UdonAfterimageRide; half _Kind;
            struct V {float4 pos:POSITION;float2 uv:TEXCOORD0;half4 colour:COLOR;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct F {float4 pos:SV_POSITION;half3 light:COLOR;half2 uv:TEXCOORD0;UNITY_VERTEX_OUTPUT_STEREO};
            F vert(V v){
                F o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(F,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float force=_UdonScull.y, first=_UdonScull.w;
                half gain;
                if(_Kind<.5){
                    v.pos.x*=.77+.24*force+.12*first;
                    v.pos.y*=.67+.35*force+.16*first;
                    v.pos.z-=(force+.45*first)*v.uv.x*1.35;
                    gain=.40+.50*force+.23*first;
                }else if(_Kind<1.5){
                    float front=1.28*smoothstep(.14,.93,_UdonScull.z)-.13;
                    float age=frac((_UdonAfterimageRide.x-78.266)*3.7+v.uv.y);
                    float gather=(1-smoothstep(.035,.19,abs(v.uv.x-max(0,front))))*smoothstep(0,.09,_UdonScull.z)*(1-smoothstep(.93,1,_UdonScull.z));
                    v.pos.xy*=.64+age*1.75;v.pos.z+=.063*age;
                    gain=gather*(.25+.9*sin(UNITY_PI*age));
                }else{
                    float spread=smoothstep(0,.53,_UdonScull.x);
                    v.pos.xz*=.69+.62*spread;v.pos.y*=.63+.72*force;
                    gain=(.52+.50*force)*(1-smoothstep(.40,.61,_UdonScull.x));
                }
                o.light=v.colour.rgb*gain;o.uv=v.uv;o.pos=UnityObjectToClipPos(v.pos);return o;
            }
            half4 frag(F i):SV_Target{
                half hair=frac(i.uv.x*2.3h+i.uv.y-_UdonScull.x*1.52h);
                half3 light=i.light*(.62h+.44h*smoothstep(.36h,.82h,hair));
                if (_Kind<.5h){
                    half split=frac(i.uv.x*(1.55h+i.uv.y)+i.uv.y*3.1h-.30h*_UdonScull.x);
                    half gap=smoothstep(.03h,.16h,split)*(1-smoothstep(.82h,1,split));
                    light*=lerp(.11h,1,gap)*(.79h+.21h*(1-i.uv.x));
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                    light=GammaToLinearSpace(light);
                #endif
                return half4(light,0);
            }
            ENDCG
        }
    }
}

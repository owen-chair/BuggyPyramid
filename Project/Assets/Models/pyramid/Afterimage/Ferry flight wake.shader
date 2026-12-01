Shader "Pyramid/Ferry flight wake"
{
    Properties { [NoScaleOffset] _Grain ("Slipstream grain",2D)="gray"{} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend One One
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Stern
            #pragma fragment Stream
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _Grain;
            float4 _UdonAfterimageRide, _Passage; // lift, fade start, last birth, maximum lifetime
            float4 _Stern[64];
            struct V {float4 p:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct F {float4 p:SV_POSITION;float4 flow:TEXCOORD0;UNITY_VERTEX_OUTPUT_STEREO};
            F Stern(V v)
            {
                F o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(F,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float now=_UdonAfterimageRide.x, flown=max(0,now-_Passage.x);
                float life=lerp(.41,_Passage.w,smoothstep(0,2.5,flown));
                // Pin both ends to real emission times. The head stays at its last
                // world position once the ferry is gone; old air dissipates in place.
                float birth=lerp(min(now,_Passage.z),max(_Passage.x,now-life),v.uv.x);
                float age=now-birth, f=saturate((birth-_Passage.x)/(_Passage.z-_Passage.x))*63;
                int k=min((int)f,62);
                float3 a=_Stern[k].xyz,b=_Stern[k+1].xyz;
                float3 centre=lerp(a,b,f-k);
                float3 tangent=normalize(b-a), side=normalize(cross(float3(0,1,0),tangent)), up=cross(tangent,side);
                float u=saturate(age/life),angle=6.2831853*v.uv.y;
                float twist=.24*sin(age*4.7-birth*1.9)+.38*u;
                float sn,cs;sincos(angle+twist,sn,cs);
                float breadth=(1.20+.24*sin(4.1*u+2.6*angle)+.28*u)*(1-.74*u*u);
                float lift=smoothstep(_Passage.x,_Passage.x+.70,birth);
                float3 p=centre+side*(cs*breadth)+up*((.17+.36*lift)*sn+.19*lift*sin(u*5+2*angle));
                o.p=UnityObjectToClipPos(float4(p,1));
                float eyeDistance=length(ObjSpaceViewDir(float4(p,1)));
                float head=smoothstep(.005,.16,age), nearby=smoothstep(6.0,25.0,eyeDistance);
                o.flow=float4(birth-_Passage.x,angle,u,
                    head*nearby*smoothstep(0,.30,birth-_Passage.x)*(1-smoothstep(_Passage.y,_Passage.z,birth))*(1-smoothstep(.32,1,u)));
                return o;
            }
            half4 Stream(F i):SV_Target
            {
                float birth=i.flow.x,theta=i.flow.y,u=i.flow.z,t=_UdonAfterimageRide.x-_Passage.x;
                half2 grain=tex2D(_Grain,float2(birth*.76-t*.40,.5+.39*sin(theta+.38*birth))).rg;
                float band=theta+.48*sin(birth*3.4-t*2.7+.75*sin(theta))+.22*sin(7.6*birth-t*4.4+2*theta)
                    +.34*(grain.r-.5)+.32*u;
                // Two swept folds carry a finer gold vein and split into strands as they age.
                // Leave open air between them even when viewed down the length of the wake.
                float fold=abs(sin(band+.31*sin(2.3*birth+theta)));
                float width=max(.045,.65*fwidth(fold));
                float veil=1-smoothstep(.08,.52,fold);
                float wire=1-smoothstep(width,width+.092,fold);
                float fork=abs(sin(band+.49+.28*sin(birth*5.3-1.7*t+theta)));
                float sister=1-smoothstep(.024,max(.095,fwidth(fork)),fork);
                float split=.5+.5*cos(band+.72*sin(birth*3.1-t*1.04));
                float gold=smoothstep(.35,.83,split);
                float broken=lerp(.78+.22*grain.r,smoothstep(.10,.76,grain.g+.18*sin(5*band+birth*13)),u);
                half3 cyan=half3(.014,.54,.77),amber=half3(.95,.48,.053);
                half3 light=cyan*(.004+.11*veil*veil)+lerp(cyan,amber,gold)*(.13*veil+1.04*wire)
                    +lerp(amber,cyan,gold)*(.27*sister*veil);
                light+=half3(.34,.30,.16)*wire*wire*gold*.53;
                light*=i.flow.w*broken*(.67+.33*grain.r);
                #ifdef UNITY_COLORSPACE_GAMMA
                    light=LinearToGammaSpace(max(0,light));
                #endif
                return half4(light,0);
            }
            ENDCG
        }
    }
}

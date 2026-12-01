Shader "Pyramid/Sculling surge"
{
    Properties { [NoScaleOffset] _Grain ("Flow grain",2D)="gray" {} }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            // Both sides emit through the open shell. Additive energy is independent of triangle order.
            ZWrite Off ZTest LEqual Cull Off Blend One One ColorMask RGB
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Shape
            #pragma fragment Radiance
            #pragma multi_compile_instancing
            #pragma shader_feature_local _BLADE_SPRAY
            #include "UnityCG.cginc"

            sampler2D _Grain;
            float4 _UdonAfterimageRide, _UdonScull, _UdonReedWake, _UdonPriorReedWake;
            float4 _UdonScullHead, _UdonScullGrip;
            float _UdonFirstScullTime;
            static const float Tau=6.2831853;
            // The recoil finishes before the following stroke starts loading.
            static const float FieldSweep=.105, FieldSettle=.410;
            struct App
            {
                float4 p:POSITION;
                float3 normal:NORMAL;
                float2 uv:TEXCOORD0;
                fixed4 data:COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Field
            {
                float4 p:SV_POSITION;
                float4 chart:TEXCOORD0;
                half3 energy:TEXCOORD1;
                #if !defined(_BLADE_SPRAY)
                    half4 ignition:TEXCOORD2; // established area, advancing edge, stored pressure, bow impact
                #endif
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Both the water and the air take their launch times from the actual scored drives.
            // The previous crest can still be travelling through the tail on the next catch.
            float Packet(float age,float arrival,float u)
            {
                float d=age-arrival;
                float width=d<0 ? .026+.035*u : .086+.078*u;
                d/=width;
                return exp2(-2.4*d*d)*smoothstep(-.025,0,age);
            }

            float Sightline(float3 p,float3 view,float3 a,float3 b,float radius)
            {
                float3 ab=b-a, delta=p-a;
                float3 plane=ab-view*dot(ab,view);
                float h=saturate(dot(delta,plane)/max(.001,dot(plane,plane)));
                delta-=h*ab;
                float ahead=dot(delta,view);
                return lerp(1,smoothstep(radius*.65,radius+.28,length(delta-view*ahead)),smoothstep(-.24,.18,ahead));
            }

            Field Shape(App v)
            {
                Field o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Field,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float t=_UdonAfterimageRide.x, u=v.uv.x;
                float entranceAge=t-_UdonFirstScullTime;
                float3 p=v.p.xyz;
                #if defined(_BLADE_SPRAY)
                    float burst=_UdonScull.y;
                    float impact=step(0,entranceAge)*(1-smoothstep(.018,.11,entranceAge));
                    p.xz*=.75+.31*burst+.17*smoothstep(.12,.29,_UdonScull.x)+.16*impact;
                    p.y*=.82+.26*burst+.20*impact;
                    o.chart=float4(v.uv,v.data.r,0);
                    o.energy=half3(burst,impact,0);
                #else
                    float angle=Tau*(v.uv.y-.25), clock=t-85;
                    float tail=smoothstep(.41,.97,u);
                    float downstream=saturate((u-.18)/.82);
                    float arrival=.035*smoothstep(.09,.38,u)+downstream*(.25+.22*downstream)
                        +.021*downstream*sin(2*angle-3.7*u);
                    float wave=max(Packet(t-_UdonReedWake.y,arrival,u),Packet(t-_UdonPriorReedWake.y,arrival,u));
                    float drive=_UdonScull.y, load=_UdonScull.w;
                    float roll=sin(8*u-2.67*clock+angle+.65*sin(2*angle-3*u));
                    float body=smoothstep(.012,.22,u);
                    float water=-.67-.08*sin(t*1.42);
                    float cap=1-smoothstep(.18,.44,u);
                    float swell=body*(.120*wave*(1-.54*cap)+drive*(.042+.092*cap)-.014*load+.019*roll);
                    float shear=0;
                    if(entranceAge<FieldSettle)
                    {
                        // The cap fires on the contact. Its edge accelerates over the crown,
                        // wraps around the sides and runs clear of the open tail in 105 ms.
                        float travel=saturate(entranceAge/FieldSweep);
                        float station=u+sin(UNITY_PI*u)*(.023*cos(2*angle-4*u)-.047*sin(angle));
                        float behind=.18+travel*(.38+.62*travel)-station;
                        float filled=step(0,entranceAge)*smoothstep(-.035,.047,behind);
                        float edge=1-smoothstep(.017,.092,abs(behind-.038));
                        float charge=(.44+.56*smoothstep(0,.065,entranceAge))*(1-smoothstep(.10,FieldSettle,entranceAge));
                        float flash=1-smoothstep(.018,.14,entranceAge);
                        float recoil=smoothstep(.17,.277,entranceAge)*(1-smoothstep(.29,FieldSettle,entranceAge));
                        swell+=body*filled*(.081*charge*(1-smoothstep(.14,.27,entranceAge))+.043*edge-.021*recoil);
                        p.z+=.16*flash*cap-filled*u*(.24*charge+.18*edge);
                        shear=filled*(.025*edge+.019*charge)*sin(angle+11*u-31*entranceAge);
                        o.ignition=half4(filled,edge,charge,flash);
                    }
                    p.x*=1+swell;
                    p.x+=.20*tail*roll;
                    p.y+=max(0,p.y-water)*(1.18*swell+.031*roll*tail);
                    p.z+=.39*drive*(1-smoothstep(.06,.32,u))-u*wave*(.36+.82*tail);

                    float3 view=normalize(ObjSpaceViewDir(float4(p,1)));
                    float3 normal=normalize(v.normal/float3(1+swell,1+1.18*swell,1));
                    float3 pelvis=float3(0,.04,-.85), head=_UdonScullHead.xyz, hand=_UdonScullGrip.xyz;
                    float3 shoulder=lerp(pelvis,head,.77);
                    float window=Sightline(p,view,pelvis,head+float3(0,.67,.04),.66);
                    window=min(window,Sightline(p,view,shoulder+float3(.39,0,0),hand,.29));
                    window=min(window,Sightline(p,view,shoulder-float3(.39,0,0),hand*float3(-1,1,1),.29));
                    // Angular coordinates wrap continuously on the keel. The bow combs each fold out into the tail.
                    float flow=v.uv.y+(.013+.045*u)*roll+.016*sin(8.5*u-1.78*clock-2*angle)
                        +.021*wave*sin(angle+4*u)+shear;
                    float facing=dot(normal,view);
                    float bowFacing=(normal.z-facing*view.z)*rsqrt(max(.045,1-view.z*view.z));
                    o.chart=float4(u,flow,facing,p.y-water);
                    o.energy=half3(wave,window,saturate(bowFacing));
                #endif
                o.p=UnityObjectToClipPos(float4(p,1));
                return o;
            }

            // Preserve a thin strand's energy as it approaches one pixel in either eye.
            float Stripe(float distance,float width,float footprint)
            {
                float filtered=max(width,.68*footprint);
                float d=distance/filtered;
                return (width/filtered)*exp2(-2*d*d);
            }

            half4 Radiance(Field i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float u=i.chart.x, clock=_UdonAfterimageRide.x-85;
                half3 light;
                #if defined(_BLADE_SPRAY)
                    float v=i.chart.y, seed=i.chart.z;
                    float drop=smoothstep(0,.14,u)*(1-smoothstep(.66,1,u))*(1-smoothstep(.24,1,abs(v)));
                    float fleck=tex2D(_Grain,float2(1.25*u-clock*.83,seed+.17*v)).g;
                    float wet=(.18+.82*i.energy.x)*(1-smoothstep(.19,.33,_UdonScull.x));
                    light=lerp(half3(.91,.57,.14),half3(.04,.54,.68),seed)*drop*wet*(.31+.51*fleck);
                    if(i.energy.y>0)
                    {
                        float impactLine=(1-smoothstep(.62,.98,u))*(1-smoothstep(.15,1,abs(v)));
                        light+=i.energy.y*impactLine*(.67+1.05*fleck)*lerp(half3(1.13,.65,.12),half3(.05,.83,.95),seed);
                    }
                #else
                    float heading=i.chart.y, grazing=abs(i.chart.z), wave=i.energy.x, drive=_UdonScull.y;
                    float2 grain=tex2D(_Grain,float2(1.63*u-.39*clock,2*heading)).rg;
                    float angle=Tau*(heading-.25)+.043*(grain.r-.5);
                    float height,side;
                    sincos(angle,height,side);
                    float pixel=fwidth(height);
                    float drift=5.2*u-1.56*clock+.63*side;
                    float high=height-(.65-.14*u+.092*sin(drift));
                    float low=height-(-.39+.14*u+.070*sin(drift*1.37+.8));
                    // Each sheet has a broad translucent face, an electric lip and a few combed threads.
                    float upper=Stripe(high+.13,.23,pixel), lower=Stripe(low+.115,.22,pixel);
                    float lips=Stripe(high,.049,pixel)+.82*Stripe(low,.046,pixel);
                    float threads=.5+.5*cos(61*(height+.046*sin(drift))+.83*grain.g);
                    threads*=threads;threads*=threads;
                    threads*=1-smoothstep(.043,.16,pixel);
                    float glint=.5+.5*cos(12.6*u-5.6*clock+2.7*side);
                    float goldPath=height-(.06+.16*u+.15*sin(4.3*u-1.21*clock+side));
                    float goldStream=Stripe(goldPath,.036,pixel)*(.32+.68*glint);
                    float lowerGold=Stripe(height+.69-.073*sin(drift),.029,pixel);
                    float crown=height-(.906+.048*sin(4.7*u-1.82*clock+side));
                    float crownLine=Stripe(crown,.024,pixel), crownSheet=Stripe(crown+.055,.10,pixel);

                    // The leading normal lies along the projection of the bow in this eye.
                    // The two close compression ridges turn around the point, then peel away onto the flanks.
                    float bow=(1-smoothstep(.26,.49,u))*smoothstep(.19,.85,i.energy.z);
                    float load=lerp(drive,wave,smoothstep(.21,.46,u));
                    float rim=Stripe(grazing,.096+.116*load,fwidth(grazing));
                    float inner=Stripe(grazing-(.26+.12*load),.045+.046*load,fwidth(grazing));
                    float skin=exp2(-12*grazing*grazing);
                    float lip=exp2(-5.3*max(0,i.chart.w));
                    float broad=.81*upper+.64*lower+.45*crownSheet;
                    float lengthBias=saturate(.54*broad+.65*lips+.93*goldStream+.48*lowerGold+.40*crownLine);
                    float tail=1-smoothstep(.61+.19*lengthBias,.87+.125*lengthBias,u);

                    half3 teal=half3(.002,.079,.12), cyan=half3(.006,.59,.78), gold=half3(1.12,.53,.052);
                    float base=.11+.45*broad+.16*skin;
                    float streams=.13*broad+(.24+.11*glint)*lips+.15*threads*broad+(.26+.32*glint)*crownLine;
                    float amber=.56*goldStream+.23*lowerGold+.12*bow*skin;
                    float crest=bow*(.72*rim+.58*inner);
                    float filmEdge=rim*(.08+.10*broad)+lip*(.068+.11*lips);
                    light=teal*base+cyan*(streams+filmEdge)+gold*(amber+.72*crest);
                    light+=wave*(cyan*(.18*broad+.44*lips+.19*rim+.46*crownLine)+gold*(.43*goldStream+.18*lowerGold));
                    light+=load*bow*(gold*(.93*rim+.62*inner)+half3(.48,.38,.14)*rim);

                    float nearSide=lerp(.30,1,smoothstep(-.24,.24,i.chart.z));
                    float window=lerp(.15,1,i.energy.y);
                    // The streamlines meet at a small hot stagnation point visible through the far shell.
                    // Its shoulder draws out along the upper and lower flanks even between drives.
                    float focus=exp2(-318*u*u), core=exp2(-1930*u*u);
                    float feeder=exp2(-33*u*u)*(.31*lips+.66*goldStream+.22*crownLine);
                    light=nearSide*light+(gold*(.88*focus+feeder)+half3(.99,.84,.47)*core)*(.63+.93*drive);
                    if(_UdonAfterimageRide.x-_UdonFirstScullTime<FieldSettle)
                    {
                        half3 edgeLight=cyan*(.14+.56*broad+.69*lips+.34*skin)
                            +gold*(.085+.55*goldStream+.29*lip);
                        half3 chargedFlow=cyan*(.17*broad+.43*lips+.39*crownLine)
                            +gold*(.28*goldStream+.45*crest);
                        light+=nearSide*(i.ignition.y*edgeLight+i.ignition.z*chargedFlow);
                        light+=nearSide*smoothstep(.73,.98,i.ignition.y)*(.19+.52*lips+.39*skin)
                            *lerp(cyan,gold,saturate(.22+goldStream+.46*lip));
                        light+=i.ignition.w*(gold*(.82*focus+.70*crest)+cyan*(.63*inner*bow+.28*feeder));
                        light*=i.ignition.x;
                    }
                    light*=window*tail*smoothstep(-.014,.11,i.chart.w)*_UdonScull.z;
                #endif
                #ifdef UNITY_COLORSPACE_GAMMA
                    light=LinearToGammaSpace(max(0,light));
                #endif
                return half4(light,0);
            }
            ENDCG
        }
    }
}

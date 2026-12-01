Shader "Pyramid/Stride ink"
{
    Properties {
        [NoScaleOffset] _Grain("Granulated electrum",2D)="gray"{}
        [HideInInspector] _Cull("Faces",Float)=2
        [HideInInspector] _Print("Deposit time, acceleration, gait, index",Vector)=(0,0,0,0)
        [HideInInspector] _RunForward("Road tangent",Vector)=(0,0,1,0)
    }
    SubShader {
        Tags {"Queue"="Transparent-4" "RenderType"="Transparent" "DisableBatching"="True"}
        Pass {
            ZTest LEqual ZWrite Off Cull [_Cull] Blend One OneMinusSrcAlpha ColorMask RGB
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Trace
            #pragma fragment Ink
            #pragma multi_compile_instancing
            #pragma shader_feature_local _ _STRIDE_CURRENT
            #include "UnityCG.cginc"
            sampler2D _Grain;
            float4 _UdonAfterimageRide,_UdonAfterimageBeat,_UdonSprintClock,_UdonStrideFigure;
            half3 Gold(){return half3(1.0,.50,.085);}
            half3 Turquoise(){return half3(.024,.67,.78);}
            #if defined(_STRIDE_CURRENT)
            float4 _StrideJoints[45]; // head and four scored impressions, in world space
            float4 _PushSite,_PushAhead;
            struct V{float4 p:POSITION;float4 path:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct F{float4 p:SV_POSITION;float4 flow:TEXCOORD0;half4 paint:TEXCOORD1;UNITY_VERTEX_OUTPUT_STEREO};
            float4 Knot(int step,int joint){return _StrideJoints[clamp(step,0,4)*9+joint];}
            F Trace(V v){
                F o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(F,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float t=_UdonAfterimageRide.x,t0=_UdonSprintClock.x,elapsed=t-t0;
                if(v.path.w<0){
                    float age=t-_PushSite.w,lifetime=.25+.09*v.path.x;
                    if(age<0 || age>=lifetime){o.p=float4(2,2,2,1);return o;}
                    float f=age/lifetime,arc=1.26*sin(7.41*v.path.w+v.path.x);
                    float3 dir=normalize(-_PushAhead.xyz*cos(arc)+cross(float3(0,1,0),_PushAhead.xyz)*sin(arc)
                        +float3(0,.10+.60*frac(v.path.w*.62),0));
                    float3 pos=_PushSite.xyz+dir*(.12+(1.4+v.path.x)*(1-(1-f)*(1-f)));
                    float3 brim=normalize(cross(dir,normalize(_WorldSpaceCameraPos-pos))+float3(.0001,0,0));
                    pos+=dir*v.p.x*(.11+.28*v.path.x)*(1-.62*f)+brim*v.p.y*.042*(1-.65*f);
                    o.p=UnityWorldToClipPos(pos);o.flow=float4(v.path.x,v.p.y,f,1);
                    o.paint=half4(v.path.x,(1-f)*(1-f)*2.4,v.p.x,1);return o;
                }
                int j=(int)v.path.z;
                float chip=step(.5,v.path.w),seed=v.path.x;
                float u=lerp(v.path.x,3.995*frac(seed+elapsed*(.58+.14*frac(17*seed))),chip);
                int i=min(3,(int)u);float k=u-i;
                float4 a=Knot(i,j),b=Knot(i+1,j);
                float3 before=Knot(i-1,j).xyz,after=Knot(i+2,j).xyz;
                float3 da=.5*(b.xyz-before),db=.5*(after-a.xyz);
                float3 p=lerp(a.xyz,b.xyz,k*k*(3-2*k))+k*(1-k)*((1-k)*da-k*db);
                float3 aft=b.xyz-a.xyz;float len=length(aft);aft/=max(.001,len);
                float3 toEye=_WorldSpaceCameraPos-p;float3 side=cross(aft,toEye);side*=rsqrt(max(.00001,dot(side,side)));
                float date=lerp(a.w,b.w,k),age=saturate((t-date)/_UdonSprintClock.z);
                float strand=frac(j*.618),wave=sin(u*2.5-12*(date-t0)+j);
                float pressure=smoothstep(0,.14,elapsed)*(1-smoothstep(.66,1,age));
                float width=lerp(.058,.16,strand)+.047*wave;
                width=max(width,.00135*length(toEye))*(.48+.59*sin(3.14159*saturate(1-age))+.28*(1-age));
                p+=side*(.064*wave*saturate(u)+v.path.y*width);
                if(chip>.5){
                    float spread=sin(seed*371+v.path.w);
                    p+=side*spread*(.12+.58*age)+float3(0,sin(seed*111)*(.08+.44*age),0);
                    p+=aft*v.p.x*(.066+.42*seed)+side*v.p.y*max(.014,.00075*length(toEye));
                }
                o.p=UnityWorldToClipPos(p);o.flow=float4(u,lerp(v.path.y,v.p.y,chip),age,chip);
                float ground=1-smoothstep(.045,.40,p.y-Knot(0,4).y+1.52);
                float stepMark=(j>=7)?ground:0;
                o.paint=half4(strand,pressure*smoothstep(.007,.09,len)*smoothstep(.65,2.5,length(toEye)),lerp(0,v.p.x,chip),stepMark);
                return o;
            }
            half4 Ink(F i):SV_Target{
                float u=i.flow.x,v=i.flow.y,age=i.flow.z,s=i.paint.x;
                float beat=sqrt(saturate(_UdonAfterimageBeat.z));
                float drift=u*1.24+7.7*s-(_UdonAfterimageRide.x-_UdonSprintClock.x)*4.9;
                half grain=tex2D(_Grain,float2(.21*u-.12*_UdonAfterimageRide.x,s+.11*v)).g;
                half centre=.30*sin(drift+.40*sin(2.13*u+s))+.17*(grain-.5);
                half band=saturate(1-abs(v-centre)*1.29);
                half nib=saturate(1-4.9*abs(v-centre));
                half gold=smoothstep(.25,.87,.46+.48*sin(drift+.9)+.42*i.paint.w);
                half3 pigment=lerp(half3(.008,.62,.92),Gold(),gold);
                half ageCut=1-smoothstep(.65,1,age);
                half ink=(.13*band*band+.84*nib*nib)*(.66+.34*grain)*(.72+.28*cos(drift*.77));
                if(i.flow.w>.5){
                    half diamond=saturate((1-.86*abs(i.paint.z)-abs(v))*2.2);
                    ink=diamond*(.65+.64*grain);pigment=lerp(Gold(),Turquoise(),step(.69,s));
                }
                half light=ink*i.paint.y*ageCut*(.80+.32*beat);
                return half4((pigment+half3(.12,.13,.10)*nib*gold)*light,.085*light);
            }
            #else
            float4 _Print,_RunForward;
            struct V{float4 p:POSITION;float3 n:NORMAL;float2 uv:TEXCOORD0;float3 rest:TEXCOORD1;fixed4 paint:COLOR;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct F{float4 p:SV_POSITION;float4 strata:TEXCOORD0;float4 tone:TEXCOORD1;half3 paint:TEXCOORD2;UNITY_VERTEX_OUTPUT_STEREO};
            F Trace(V v){
                F o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(F,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float age=saturate((_UdonAfterimageRide.x-_Print.x)/_UdonSprintClock.z);
                float3 w=mul(unity_ObjectToWorld,v.p).xyz,n=UnityObjectToWorldNormal(v.n);
                float course=dot(v.rest,float3(2.5,4.2,2.1));
                float fold=sin(course*1.8+1.65*sin(course*.69+v.rest.z*5)+_Print.w*.69);
                float unravel=smoothstep(.31,1,age);
                w-=_RunForward.xyz*unravel*(.22+(1+fold)*(.55+1.17*_Print.y));
                w.y+=.08*fold*unravel;
                float3 toEye=_WorldSpaceCameraPos-w,eye=normalize(toEye);
                o.p=UnityWorldToClipPos(w);o.strata=float4(v.uv,course,age);
                o.tone=float4(abs(dot(n,eye)),dot(n,float3(-.41,.83,.38)),fold,v.rest.y);
                // In the foreshortened rider view, an older print can pass directly in
                // front of the living runner. Leave a soft window over his silhouette.
                float3 bodyRay=_UdonStrideFigure.xyz-_WorldSpaceCameraPos;
                float projection=dot(-toEye,bodyRay)/max(.01,dot(bodyRay,bodyRay));
                float3 off=-toEye/max(.09,projection)-bodyRay;
                float e=dot(off.xz,off.xz)/.58+off.y*off.y/2.8;
                float window=1-.83*_UdonStrideFigure.w*(1-smoothstep(.42,1.65,e))*(1-smoothstep(.89,.985,projection));
                o.paint=half3(v.paint.rg,window*smoothstep(1.58,4.1,length(toEye)));return o;
            }
            half4 Ink(F i):SV_Target{
                float a=i.strata.w,ageSeconds=_UdonAfterimageRide.x-_Print.x;
                half grain=tex2D(_Grain,i.strata.xy*1.28+float2(.16*a,0)).g;
                half rim=1-saturate(i.tone.x),edge=rim*rim;
                half key=saturate(.49+.48*i.tone.y),mark=i.paint.x;
                float ripple=.5+.5*cos(i.strata.z*2.5+.97*i.tone.z-11*a+_Print.w*.4+2.6*grain);
                half nib=smoothstep(.74,.97,ripple);
                half strength=.18+.32*edge+.13*grain+.26*ripple+.15*mark;
                half erosion=smoothstep(-.08,.12,strength-smoothstep(.43,1,a)*.98);
                half arrive=smoothstep(0,.020,ageSeconds),vanish=1-smoothstep(.77,1,a);
                half veil=arrive*vanish*erosion*i.paint.z;
                half3 body=lerp(half3(.016,.16,.23),half3(.39,.88,.82),key*(.67+.31*i.paint.y));
                body=lerp(body,half3(.73,.93,.81),key*key*edge*.78);
                half recede=smoothstep(.14,.68,a);
                body=lerp(body,half3(.005,.14,.27)+key*half3(.012,.17,.22),recede*.96);
                half amber=saturate(.69*mark+.61*nib*edge);
                half3 lineColour=lerp(lerp(half3(.13,.75,.80),half3(.006,.47,.77),recede),Gold(),amber);
                half alpha=veil*(.12+.35*key+.19*edge)*(1-.74*recede);
                half kick=sqrt(saturate(_UdonAfterimageBeat.z));
                half filament=(.57*edge*edge+.31*nib*edge+.21*mark*nib)*(.80+.33*kick);
                half3 glow=lineColour*filament*veil+half3(.13,.12,.068)*nib*edge*veil*(1-recede);
                return half4(lerp(body,Gold()*.85,mark*.86)*alpha+glow,alpha);
            }
            #endif
            ENDCG
        }
    }
    Fallback Off
}


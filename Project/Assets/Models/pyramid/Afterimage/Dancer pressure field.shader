Shader "Pyramid/Dancer pressure field"
{
    Properties
    {
        [NoScaleOffset] _DanceMap("Dance anchors and road frames",2D)="black"{}
        [NoScaleOffset] _Grain("Slipstream grain",2D)="gray"{}
        [HideInInspector] _DanceSpan("Song samples",Vector)=(0,1,0,25)
    }
    SubShader
    {
        Tags {"Queue"="Transparent-6" "RenderType"="Transparent" "DisableBatching"="True"}
        Pass
        {
            ZWrite Off ZTest LEqual Cull Off Blend One One ColorMask RGB
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Mantle
            #pragma fragment Enamel
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "Standing dance.cginc"
            sampler2D _Grain;
            float4 _UdonSprintClock;
            struct V {float4 p:POSITION;float3 n:NORMAL;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct F {float4 p:SV_POSITION;float4 stream:TEXCOORD0;half3 energy:TEXCOORD1;UNITY_VERTEX_OUTPUT_STEREO};
            F Mantle(V v)
            {
                F o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(F,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float t=_UdonAfterimageRide.x,u=v.uv.x,angle=6.283185*v.uv.y;
                float age=t-_UdonFirstScullTime,beat=sqrt(saturate(_UdonAfterimageBeat.z));
                float ignition=1-smoothstep(.015,.40,age),charge=.55*beat+.85*ignition;
                float3 p=v.p.xyz;
                float row=12+saturate((p.y-.78)/.72)*2;
                float3 centre=DanceAnchor(t,row).xyz;
                float run=_UdonSprintClock.w*smoothstep(0,.34,t-_UdonSprintClock.x);
                centre=lerp(centre,float3(1.05,centre.y,.08),run);
                p.z+=run*(.20*p.y-.45*u*u);
                p.y-=run*.085*p.y;
                float upper=smoothstep(.11,.87,p.y);
                float roll=sin(5.8*u-2.7*t+angle+.28*sin(2*angle));
                p.x*=1+.035*roll+.045*charge;p.y+=(p.y-.91)*(.012*roll+.021*charge);
                p.z-=u*u*(.048*roll+.091*charge);
                p.x+=lerp(1.05,centre.x,.67*upper);p.z+=.65*upper*centre.z;
                float3 view=normalize(ObjSpaceViewDir(float4(p,1)));
                float facing=dot(v.n,view);
                o.p=UnityObjectToClipPos(float4(p,1));
                o.stream=float4(u,angle,facing,p.y);
                o.energy=half3(beat,ignition,_UdonStandingRoad.w);
                return o;
            }
            half4 Enamel(F i):SV_Target
            {
                float u=i.stream.x,angle=i.stream.y,t=_UdonAfterimageRide.x;
                float rim=1-abs(i.stream.z), skin=rim*rim;
                float chart=angle+.40*sin(5*u-2.1*t+.7*sin(angle))+.20*sin(9*u-3.2*t+2*angle);
                half noise=tex2D(_Grain,float2(1.42*u-.21*t,.5+.36*sin(chart))).g;
                half fold=.5h+.5h*cos(4*chart-6*u+.63*noise);
                half silk=smoothstep(.57h,.95h,fold);
                half ridge=(1-smoothstep(.06,.44,u))*(.19+.81*skin);
                half low=smoothstep(.025,.17,i.stream.w);
                // The crown and foreground face of the mantle are deliberately porous.
                half window=lerp(.24,1,skin)*(1-.62*smoothstep(1.38,1.87,i.stream.w)*(1-skin));
                half taper=(1-smoothstep(.55,.99,u))*low;
                half ribbon=.006h+.035h*silk+.098h*silk*skin;
                half3 light=half3(.030,.67,.84)*ribbon*(.27h+.73h*skin);
                light+=half3(.94,.50,.078)*(ridge*(.014+.094*silk)+silk*skin*.024);
                light*=window*taper*i.energy.z*(.43+.56*noise)*(1+.38*i.energy.x+.82*i.energy.y);
                return half4(light,0);
            }
            ENDCG
        }
    }
}

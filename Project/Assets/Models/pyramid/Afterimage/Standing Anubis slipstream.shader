Shader "Pyramid/Standing Anubis slipstream"
{
    Properties
    {
        [NoScaleOffset] _DanceMap("Dance anchors and road frames",2D)="black"{}
        [HideInInspector] _DanceSpan("Song samples",Vector)=(0,1,0,25)
        [HideInInspector] _RoadSpan("Road samples",Vector)=(0,1,1,0)
    }
    SubShader
    {
        Tags {"Queue"="Transparent-4" "RenderType"="Transparent" "DisableBatching"="True"}
        Pass
        {
            ZWrite Off ZTest LEqual Cull Off Blend One One ColorMask RGB
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Emit
            #pragma fragment Fleck
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "Standing dance.cginc"
            float4 _UdonSprintClock;
            struct V {
                float4 dir:POSITION;
                float4 clock:TEXCOORD0; // two corners, delay, lifetime
                float4 shape:TEXCOORD1; // half-length, half-width, bone row, kind
                float2 random:TEXCOORD2;
                fixed4 color:COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct F {float4 pos:SV_POSITION; half2 uv:TEXCOORD0;half3 colour:COLOR; UNITY_VERTEX_OUTPUT_STEREO};
            F Emit(V v)
            {
                F o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(F,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float t=_UdonAfterimageRide.x, cue=_UdonFirstScullTime;
                float kind=v.shape.w, period=.395, cycle=0, birth=cue+v.clock.z;
                if(kind<.5){cycle=floor((t-birth)/period);birth+=cycle*period;}
                else if(kind<1.5)birth=_UdonStandingRoad.z+v.clock.z;
                float age=t-birth, life=v.clock.w;
                if((_UdonSprintClock.w>0 && birth>=_UdonSprintClock.x) || birth<cue || age<0 || age>=life || (kind>.5 && kind<1.5 && _UdonStandingRoad.z<cue+.14))
                {o.pos=float4(2,2,2,1);return o;}
                float u=age/life,seed=v.random.x;
                float row=v.shape.z;
                if(kind<.5)row=2*floor(row*.5)+fmod(row+cycle,2);
                float4 anchor=DanceAnchor(birth,row);
                // Reconstruct this bone's position in its own road frame at release.
                // Each rider's lane travels a different radius around the last bend.
                float lead=5+_UdonStandingRoad.y;
                float sb=_DanceSpan.z+_DanceSpan.w*(birth-_DanceSpan.x)+anchor.w+lead;
                float sc=_UdonAfterimageRide.y+lead;
                // Smaller chips pick up some of the passing air's speed and then lose it.
                // Long filaments stay at their original station on the curved road.
                sb+=(sc-sb)*v.random.y*(1-.52*u);
                float4 old=RoadFrame(sb),now=RoadFrame(sc);
                float2 fb=normalize(old.zw),fc=normalize(now.zw),rb=RoadRight(fb),rc=RoadRight(fc);
                float2 stationDelta=_RoadSpan.zw*(sb-sc)+old.xy-now.xy+_UdonStandingRoad.x*(rb-rc);
                float invScale=length(mul((float3x3)unity_WorldToObject,float3(0,1,0)));
                float3 radial=v.dir.xyz;
                float jitter=frac(seed+.618034*cycle);
                float3 local=anchor.xyz+radial*(.053+.086*jitter);
                float spread=.23+.37*(1-smoothstep(.025,.15,age));
                float3 direction=normalize(float3(spread*radial.xy,-1));
                float expansion=(kind<.5 ? .30 : .48)*(1-exp2(-10*age));
                if(kind>1.5)
                {
                    // An immediate crown of shards expands clear of the figure, then turns into the slipstream.
                    expansion=.085+(.34+.37*seed)*(1-exp2(-19*age));
                    local.z+=.50*(1-exp2(-24*age));
                    direction=normalize(lerp(radial,direction,smoothstep(.025,.20,age)));
                }
                local+=radial*expansion;local.z-=(.52+1.55*jitter)*age;
                local.y=max(.023,local.y);
                float2 xz=stationDelta*invScale+local.x*rb+local.z*fb;
                float3 p=float3(dot(xz,rc),local.y,dot(xz,fc));
                float2 dxz=direction.x*rb+direction.z*fb;
                float3 tangent=UnityObjectToWorldDir(float3(dot(dxz,rc),direction.y,dot(dxz,fc)));
                float3 world=mul(unity_ObjectToWorld,float4(p,1)).xyz;
                float3 toEye=_WorldSpaceCameraPos-world;
                float3 across=cross(tangent,toEye);
                across*=rsqrt(max(.0003,dot(across,across)));
                float tail=1-u, width=v.shape.y*(.46+.54*tail);
                float halfLength=v.shape.x*(.50+.50*tail)*(1+.40*smoothstep(.02,.19,age));
                o.pos=UnityWorldToClipPos(world+tangent*(halfLength*v.clock.x)+across*(width*v.clock.y));
                float beat=sqrt(saturate(_UdonAfterimageBeat.z));
                float spark=kind>1.5 ? (2.27+.98*(1-smoothstep(.025,.12,age))) :
                    kind>.5 ? (1.38+.90*_UdonAfterimageBeat.w) : (1.01+.47*beat);
                float flicker=.80+.20*cos(35*age+seed*19);
                o.colour=v.color.rgb*(.63+1.35*v.color.a)*spark*(1-smoothstep(.22,1,u))*flicker
                    *smoothstep(.48,1.45,length(toEye));
                o.uv=v.clock.xy;return o;
            }
            half4 Fleck(F i):SV_Target
            {
                half breadth=saturate(1-abs(i.uv.x-.21h)*lerp(.83h,1.26h,step(.21h,i.uv.x)));
                half cut=saturate((breadth-abs(i.uv.y))*2.2h);
                half core=saturate(1-3.4h*abs(i.uv.y)-1.35h*abs(i.uv.x-.23h));
                half pin=.15h*max(i.colour.r,i.colour.g)*core*core;
                return half4((i.colour*(.57h+.66h*core)+half3(1,.95,.79)*pin)*cut,0);
            }
            ENDCG
        }
    }
}

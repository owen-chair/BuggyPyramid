Shader "Pyramid/One thread of blue"
{
    SubShader
    {
        Tags { "Queue"="Transparent+1" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend One OneMinusSrcAlpha ColorMask RGB
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Wind
            #pragma fragment Silk
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "Last thread.cginc"
            float4 _UdonAfterimageRide;
            struct V {
                float4 rest:POSITION;
                float4 ribbon:TEXCOORD0; // path fraction, cross-section, colour seed, half-width
                float4 loose:TEXCOORD1;  // open curve in the same pose space, lifetime
                float4 nearRoot:TEXCOORD2;
                float3 nearLoose:TEXCOORD3;
                float4 spool:TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct F {
                float4 position:SV_POSITION;
                float4 ink:TEXCOORD0;
                half4 light:TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            float3 Curl(float3 root,float3 loose,float2 spool,float u,float seed,float age)
            {
                float local=max(0,age-LastThreadPeel(float3(spool,root.z*.12)));
                float release=1-exp2(-2.77*local);
                float drift=smoothstep(.12,3.95,local);
                // Released silk draws taut: the little engraved ridges in the original
                // wrap relax before the long arc takes its weight.
                root=lerp(root,float3(spool,root.z*.55),.67*smoothstep(.02,.40,local));
                float phase=u*6.7+seed*5.3+.72*age;
                float3 breath=float3(.075*sin(phase),.105+.054*cos(phase),.125*cos(phase+.8));
                // The quick spring carries the surface away first; the larger curl then
                // turns in depth and rises more slowly, retaining a soft recoil at the tip.
                float impulse=local*exp2(-7*local)*1.46;
                float loosen=smoothstep(.83,4.28,local);
                float3 open=loose+breath*drift;
                open.x+=.076*loosen*(u-.35)*loose.x;
                open.z+=.21*loosen*sin(3.7*u-.65*age+seed*4);
                open.x+=.14*drift*sin(3.8*u+seed*7-.47*age);
                open.y+=drift*.10+(age*.018)*drift;
                open.z+=.13*drift*sin(5.4*u+.5*age+seed);
                // The upper strands spread beneath the measured stone lintel.
                float crown=max(0,open.y-2.33);
                open.y-=crown*crown/(.40+crown);
                return lerp(root,open,release)+impulse*float3(root.x*.73,.27,root.z+.36);
            }
            F Wind(V v)
            {
                UNITY_SETUP_INSTANCE_ID(v);F o;UNITY_INITIALIZE_OUTPUT(F,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float u=v.ribbon.x,seed=v.ribbon.z,age=_UdonAfterimageRide.x-_UdonLastMark.w;
                float life=v.loose.w;
                if(age<0 || age>=life){o.position=float4(2,2,2,1);return o;}
                float local=age-LastThreadPeel(v.rest.xyz);
                float3 p=Curl(v.rest.xyz,v.loose.xyz,v.spool.xy,u,seed,age);
                float3 q=Curl(v.nearRoot.xyz,v.nearLoose,v.spool.zw,u+1.0/84,seed,age);
                float3 world=mul(unity_ObjectToWorld,float4(p,1)).xyz,toEye=_WorldSpaceCameraPos-world;
                float3 tangent=UnityObjectToWorldDir(q-p);
                float3 right=cross(tangent,toEye);right*=rsqrt(max(.000001,dot(right,right)));
                float ending=1-smoothstep(life-1.72,life,age);
                float tip=saturate(min(u/.125,(1-u)/.15));tip=tip*(2-tip);
                float width=v.ribbon.w*(.062+.938*sqrt(tip))*(.20+.80*ending);
                float detached=smoothstep(-.13,.32,local);
                world+=right*v.ribbon.y*width*(1.0+.64*detached)*(1+.23*saturate(length(toEye)/45.0));
                o.position=UnityWorldToClipPos(world);
                o.ink=float4(u,v.ribbon.y,seed,age);
                o.light=half4(tip,ending,smoothstep(-.17,.08,local)*smoothstep(-.018,.058,age),step(5,life));
                return o;
            }
            half4 Silk(F i):SV_Target
            {
                float u=i.ink.x,v=i.ink.y,seed=i.ink.z,t=i.ink.w;
                float twist=10.4*u+seed*5.6-.87*t;
                float spine=.19*sin(twist+.73*sin(5.9*u+.39*t));
                float a=v-spine;float aa=clamp(fwidth(a)*.48,.022,.33);
                float core=1-smoothstep(.028,.109+aa,abs(a));
                float twin=(1-smoothstep(.020,.067+aa,abs(v-(.49*sin(twist+.8)+.17))))*(1-.70*i.light.w);
                float braid=1-smoothstep(.016,.046+aa,abs(v+.53-.115*cos(twist*1.8+t*.34)));
                float halo=saturate(1-abs(v));halo*=halo;
                float shuttle=.5+.5*cos(9.1*u-1.65*t+seed*7+.52*sin(twist));
                float gleam=shuttle*shuttle*shuttle;
                float dye=.45+.55*shuttle;
                float fade=i.light.x*i.light.y*i.light.z;
                float patina=.60+.34*i.light.w;
                half3 ink=half3(.003,.049,.342)*halo*(.55+.50*dye)
                    +half3(.025,.32,1.14)*core*(.45+.86*dye)
                    +half3(.009,.093,.72)*twin*(.27+.52*dye)
                    +half3(.055,.33,.79)*braid*(.39+.32*shuttle)*(1-.62*i.light.w)
                    +half3(.39,.66,.76)*core*gleam*patina;
                #ifdef UNITY_COLORSPACE_GAMMA
                    ink=LinearToGammaSpace(ink);
                #endif
                return half4(ink*fade,saturate(fade*(.54*halo+.34*core+.17*twin)));
            }
            ENDCG
        }
    }
    Fallback Off
}


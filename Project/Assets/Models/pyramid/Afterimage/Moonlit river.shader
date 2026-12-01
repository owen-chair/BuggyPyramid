Shader "Pyramid/Moonlit river"
{
    Properties
    {
        [NoScaleOffset] _Stonework ("Painted frieze, papyrus, water and stone", 2D) = "gray" {}
        [NoScaleOffset] _Eddy ("Settled cobalt spiral", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "DisableBatching"="True" }
        CGINCLUDE
            #include "UnityCG.cginc"
            #include "Cloud current.cginc"
            #include "Scull current.cginc"
            sampler2D _Stonework, _Eddy;
            float4 _UdonAfterimageRide, _UdonFerryFlow, _UdonReedWake, _UdonPriorReedWake;

            struct Vertex
            {
                float4 position:POSITION;
                fixed4 tint:COLOR;
                float2 uv:TEXCOORD0;
                float2 tag:TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Painting
            {
                float4 position:SV_POSITION;
                float4 uv:TEXCOORD0;
                half4 light:TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Painting Bank(Vertex v)
            {
                Painting o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Painting,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position=UnityObjectToClipPos(v.position);
                float t=_UdonAfterimageRide.x;
                if(t<=72.8)o.position=float4(0,0,-2,1);
                o.uv=float4(v.uv,v.tag);
                float distanceToEye=length(WorldSpaceViewDir(v.position));
                o.light=half4(v.tint.r,1-smoothstep(60,205,distanceToEye),v.position.y,distanceToEye);
                return o;
            }
            // The atlas holds separate material studies taken from the river painting.
            half3 Register(float2 uv,float base,float height)
            {
                float2 chart=float2(.008+.984*frac(uv.x),base+height*(.016+.968*saturate(uv.y)));
                float2 scale=float2(.984,height*.968);
                half3 pigment=tex2Dgrad(_Stonework,chart,ddx(uv)*scale,ddy(uv)*scale).rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    pigment=LinearToGammaSpace(pigment);
                #endif
                return pigment;
            }
            half Ripple(float across,float along,float t)
            {
                float2 uv=float2(along*.068+across*.017-t*.014,across*.158+t*.028+.14*sin(along*.21+across*.19-t*.43));
                float2 tile=float2(.008,.191)+frac(uv)*float2(.984,.180);
                half value=tex2Dgrad(_Stonework,tile,ddx(uv)*float2(.984,.180),ddy(uv)*float2(.984,.180)).g;
                #ifndef UNITY_COLORSPACE_GAMMA
                    value=LinearToGammaSpace(half3(value,value,value)).g;
                #endif
                return value;
            }
            half3 Water(float x,float s,float t)
            {
                half grain=Ripple(x,s,t), fine=Ripple(x*.79+1.8,s*1.78,-t*.55);
                float angle=s*.043+t*.17;
                float pool=exp2(-.128*abs(x+12.4+1.35*sin(angle)));
                float second=exp2(-.105*abs(x+24-2.5*sin(s*.018)));
                float boatStation=_UdonFerryFlow.y;
                float behind=(boatStation-s)*_UdonFerryFlow.w;
                float across=(x-_UdonFerryFlow.x)*_UdonFerryFlow.w;
                float trail=smoothstep(2.9,6.1,behind)*(1-smoothstep(22,39,behind))*_UdonFerryFlow.z*(1-smoothstep(108.34,111.8,t));
                float fork=saturate(behind*.028);
                float track=across-(.18+.34*fork)*sin(.84*behind+.62)-.17*sin(1.47*behind);
                float spacing=(.46+fork*.74)*(1+.12*sin(.72*behind));
                float dist=min(abs(track),min(abs(track-spacing+.09*sin(behind)),abs(track+spacing-.07*cos(.80*behind))));
                float width=(.14+fork*.14)*(.94+.18*sin(behind*1.26));
                float wave=1-smoothstep(width,max(width+.027,width+min(.35,fwidth(track))),dist);
                float ripples=.58*grain+.42*fine;
                float local=exp2(-.039*abs(behind-5)) * _UdonFerryFlow.z * (1-smoothstep(109,112.05,t));
                float light=.032+.29*ripples+.72*smoothstep(.42,.87,ripples)*ripples;
                float silver=pool*(.33+.93*local)*light+second*.13*ripples;
                float bank=exp2(-.22*abs(abs(x)-48));
                half3 reflected=half3(.009,.043,.076)+half3(.015,.094,.115)*(grain*.63+bank);
                reflected+=half3(.035,.73,.76)*silver;
                if(t>slowlyWord && t<91.5)
                {
                    float2 delta=float2(x,s)-EddyCentre(t,_UdonAfterimageRide.y);
                    float2 q=TurnCurrent(delta/EddyRadii(t),-EddyAngle(t));
                    float deposit=smoothstep(76.15,staysWord,t)*(1-smoothstep(84.5,91.5,t));
                    // The same scroll lies flat here. The water then shears its reflected
                    // light, leaving the hull, painted wake and arch reflections visible.
                    if(dot(q,q)<1.05)
                    {
                        q=EddyFlow(q,t);
                        q.y+=(fine-.34)*.069*smoothstep(76.9,79,t);
                        half4 swirl=tex2D(_Eddy,.5+.5*q);
                        float glint=.68+.61*grain+.27*fine;
                        float pulse=ScrollLight(swirl.b/max(.01,swirl.a),t);
                        float filament=.5+.5*cos(17*swirl.a+4.1*pulse+2.6*fine);
                        float comb=lerp(1,.32+1.05*filament*filament,smoothstep(colourWord,cloudEnd,t));
                        reflected+=deposit*glint*(swirl.a*half3(.016,.082,.31)
                            +comb*(swirl.r*half3(.060,.32,.69)+swirl.g*half3(.075,.44,.80)*(.44+1.24*pulse)));
                    }
                    float curl=sin(.082*s-1.26*t+1.6*sin(.038*s+.39*t));
                    float stream=exp2(-.30*abs(abs(x)-18.5-5.2*curl));
                    reflected+=deposit*stream*(.27+.98*ripples)*lerp(half3(.019,.12,.38),half3(.025,.23,.34),step(x,0));
                }
                float hull=exp2(-.88*across*across-.038*behind*behind);
                reflected*=1-.56*hull*local;
                half3 crest=half3(.30,.83,.80)*(.69+.50*grain+.27*fine);
                // Quiet the original skiff wash as the god loads the first stroke.
                trail*=1-.94*smoothstep(84.70,86.0,t);
                reflected=lerp(reflected,max(reflected,crest),trail*wave*(.65+.29*grain));
                if (_UdonAfterimageRide.w>.5 && t>85.5 && t<_UdonReedWake.y+.85 && behind> -7 && behind<81 && abs(x-_UdonReedWake.z)<8.5)
                {
                    reflected+=ScullWake(x,s,t,_UdonReedWake,grain,fine);
                    reflected+=ScullWake(x,s,t,_UdonPriorReedWake,grain,fine);
                }
                return reflected;
            }
            half4 Moonlight(Painting i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float t=_UdonAfterimageRide.x,kind=i.uv.z;
                half3 paint=0;
                if(kind<.5)
                    paint=Water(i.uv.x,i.uv.y,t);
                else if(kind<1.5)
                {
                    float2 strip=float2(min(.9999,i.uv.x),i.uv.y);
                    paint=Register(strip,.625,.375)*i.light.x*1.16;
                    paint+=half3(.007,.025,.036)*exp2(-.19*max(0,i.light.z));
                }
                else if(kind<2.5)
                {
                    half3 stone=Register(float2(i.uv.x,frac(.12+i.uv.y*.78)),0,.1875);
                    paint=stone*i.light.x*.89+half3(.005,.015,.023);
                }
                else if(kind<3.5)
                    paint=Register(i.uv.xy,.375,.25)*i.light.x*.94;
                else if(kind<4.5)
                {
                    half3 face=Register(float2(i.uv.x,.12+.65*i.uv.y),0,.1875);
                    paint=half3(.008,.019,.039)+face.b*half3(.13,.23,.39)*i.light.x*(.65+.35*i.uv.y);
                }
                if(kind>4.5) paint=lerp(half3(.039,.075,.112),half3(.004,.011,.021),smoothstep(.03,.92,i.uv.y));
                float distanceFade=1-smoothstep(152,221,abs(i.uv.w-_UdonAfterimageRide.y));
                float opening=smoothstep(72.8,77.4,t);
                paint*=lerp(.40,1,i.light.y)*distanceFade*opening;
                #ifndef UNITY_COLORSPACE_GAMMA
                    paint=GammaToLinearSpace(max(paint,0));
                #endif
                return half4(paint,1);
            }
            // The camera depth pass follows the same animated vertices and
            // coverage as the colour pass while a cloud can cross the surface.
            Painting CloudOccluder(Vertex v)
            {
                if (_UdonAfterimageRide.x>=foldWord && _UdonAfterimageRide.x<cloudEnd) return Bank(v);
                Painting o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Painting,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position=float4(2,2,2,1);
                return o;
            }
            half4 CloudDepth(Painting i):SV_Target { return 0; }
        ENDCG
        Pass
        {
            Cull Off ZWrite On
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Bank
            #pragma fragment Moonlight
            #pragma multi_compile_instancing
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            Cull Off ZWrite On ColorMask 0
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex CloudOccluder
            #pragma fragment CloudDepth
            #pragma multi_compile_instancing
            ENDCG
        }
    }
    Fallback Off
}

Shader "Pyramid/Afterimage Pigment"
{
    Properties
    {
        _Stone ("Honed stone, veins and flecks", 2D) = "gray" {}
        [NoScaleOffset] _VaultStone ("Lapis, jasper, malachite and amethyst", 2D) = "black" {}
        _Glyphs ("Carved ring relief", 2D) = "black" {}
        [NoScaleOffset] _VocalContour ("Vocal contour and ribbon clearance", 2D) = "black" {}
        [HideInInspector] _Ride ("Score time, travel, beat, playing", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "DisableBatching"="True" }
        CGINCLUDE
            #include "UnityCG.cginc"
            #include "Opening procession.cginc"
            #include "Cloud current.cginc"
            #include "Mineral vault.cginc"
            #include "Processional stone.cginc"
            sampler2D _Stone, _Glyphs, _VaultStone;
            #include "Flight coverage.cginc"
            float4 _Ride;
            float _FlyingHull, _FerryLift;
            float4x4 _LastWaterFrame;
            struct Input
            {
                float4 vertex:POSITION;
                fixed4 color:COLOR;
                float2 uv:TEXCOORD0;
                float2 tag:TEXCOORD1;
                float4 instrument:TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Paint
            {
                float4 pos:SV_POSITION;
                half4 tint:COLOR;
                float4 uv:TEXCOORD0;
                float4 distanceAndStone:TEXCOORD1; // Eye distance, cut shading, passing accent, and shadow from the portals.
                float3 vaultEye:TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Paint vert(Input v)
            {
                Paint o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Paint,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float role=v.tag.x;
                float4 p=v.vertex;
                float brightness=1;
                if(role>8.5 && role<9.5) // A shard has the same phase at all its corners.
                {
                    float cycle=frac(v.tag.y+_Ride.x*(.108+frac(v.tag.y*13.71)*.075));
                    p.y+=cycle*31.0-12.0;
                    brightness=(.17+.83*sin(UNITY_PI*cycle))*smoothstep(87.5,92.0,_Ride.x);
                }
                if(role>13.5 && role<14.5)
                {
                    if(_FlyingHull>.5 && _Ride.x>=_FerryLift)
                    {
                        if(_Ride.x>=_FerryLift+.42){o.pos=float4(2,2,2,1);return o;}
                        p.y-=.08*sin(_FerryLift*1.42);
                        p=mul(unity_WorldToObject,mul(_LastWaterFrame,p));
                    }
                    else p.y-=.08*sin(_Ride.x*1.42);
                }
                if(role>14.5 && role<15.5)
                {
                    float hinge=sin(v.uv.x*UNITY_PI);
                    float open=smoothstep(60.4,65.0,_Ride.x)*(1-smoothstep(69.0,74.5,_Ride.x));
                    p.y+=hinge*(1.0+3.25*open)*sin(v.tag.y*.043+_Ride.x*.75);
                }
                half3 pigment=v.color.rgb*brightness;
                half gilding = 0;
                float paintPhase = v.tag.y;
                if (role >= 28.5 && role < 29.5)
                {
                    // Quarry joints share position, displacement and distance along the causeway.
                    // The small musical swell crosses an inlay without pulling its halves apart.
                    float wave = .5 + .5 * cos((v.instrument.w - 960.0) * .045 - _Ride.x * .83);
                    half kick = saturate(_UdonAfterimageBeat.z) * _Ride.w;
                    p.xyz += v.instrument.xyz * (wave * (.64 + .34 * kick));
                    pigment *= lerp(half3(.96h,.97h,1.03h),half3(1.06h,1.015h,.98h),wave);
                    pigment *= 1.0h + kick * (.035h + .10h * wave);
                    paintPhase = 8.0 + v.tag.y;
                    o.distanceAndStone.y = v.color.a;
                    gilding = step(.92h,v.color.a);
                    o.vaultEye = ObjSpaceViewDir(p);
                }
                else if (role >= 25.5 && role < 28.5)
                {
                    if (role < 26.5)
                    {
                        AlignPortal(v.instrument, _Ride.x, p.xyz);
                        paintPhase = fmod(v.tag.y, 4.0);
                        o.distanceAndStone.y = v.color.a;
                        gilding = step(.92h,v.color.a);
                    }
                    else if (role < 27.5 && v.tag.y >= 64.0)
                    {
                        // Straight flights at the entrance. Each tread advances by
                        // exactly one pitch before the neighbouring slot takes over.
                        // Both ends travel inside closed stone receivers.
                        float flight = floor((v.tag.y - 64.0) * .25);
                        paintPhase = 4.0 + fmod(v.tag.y, 4.0);
                        o.distanceAndStone.y = min(v.color.a, .64h);
                        if (v.instrument.w >= 0.0)
                        {
                            float clock = (_Ride.x - 41.0) * 1.05 + frac(flight * .381966);
                            p.xyz += frac(clock) * v.instrument.xyz;
                            float identity = v.instrument.w - floor(clock);
                            float stone = 12.0 * frac(identity / 12.0);
                            v.uv += stone * float2(.289, .217);
                            gilding = step(.91h,v.color.a) * (1.0h - step(.125,frac(identity * .25)));
                        }
                        else gilding = step(.91h,v.color.a);
                    }
                    else if (role < 27.5)
                    {
                        AdvancePortalTread(v.instrument, v.tag.y, v.color, _Ride.x, p.xyz, v.uv, pigment, gilding);
                        paintPhase = 0.0;
                        o.distanceAndStone.y = .57;
                    }
                    else
                    {
                        float cue = floor(v.tag.y * .25);
                        p.xyz += v.instrument.xyz * ChamberPose(cue,_Ride.x);
                        // The far corbel emerges behind the stepped crown
                        // when the percussion returns from its long rest.
                        if (cue >= 3.0)
                            pigment *= lerp(.065h,1.0h,smoothstep(67.492,70.280,_Ride.x));
                        // The entrance cuts carry their quarry finish in the upper four mineral slots.
                        paintPhase = fmod(v.tag.y,4.0) + (v.instrument.w < -.5 ? 4.0 : 0.0);
                        o.distanceAndStone.y = v.color.a;
                        o.distanceAndStone.z = saturate(v.instrument.w);
                        gilding = step(.92h,v.color.a);
                    }
                    // Only the polish catches the returning kick. The stairs
                    // continue at the same speed throughout the vocal break.
                    half accent = saturate(_UdonAfterimageBeat.z) * _Ride.w;
                    pigment *= 1.0h + accent * half3(.13h,.072h,.035h);
                    o.vaultEye = ObjSpaceViewDir(p);
                }
                else if (role >= 24.5 && role < 25.5)
                {
                    float2 nextTangent = v.uv;
                    MoveVaultSpine(v.instrument, nextTangent, v.tag.y, v.color, _Ride, _UdonAfterimageBeat, p, v.uv,
                                   pigment, gilding, o.distanceAndStone.yz, paintPhase);
                    o.vaultEye = ObjSpaceViewDir(p);
                }
                else if (role >= 19.5 && role < 24.5)
                {
                    float4 surface = v.color;
                    float stairExposure = -1.0;
                    if (role > 23.5)
                    {
                        stairExposure = .014;
                        if (v.instrument.w > 0.0)
                            stairExposure = AdvanceStoneStair(v.instrument, v.tag.y, _Ride.x, p.xyz, v.uv);
                        surface.b = saturate((p.y + 3.0) / 29.0);
                    }
                    UnfoldStone(v.instrument, v.tag.y, surface, _Ride, _UdonAfterimageBeat, stairExposure, p, pigment, gilding, paintPhase, o.distanceAndStone.yz);
                    o.vaultEye = VaultViewInRoute(v.instrument.x, ObjSpaceViewDir(p));
                }
                else if (v.instrument.x == 52) // Unity skins the heron's shoulder and wrist bones before this pass.
                    pigment *= smoothstep(33.72, 34.02, _Ride.x) * (1 - smoothstep(92.70, 93.0, _Ride.x));
                else if (role == 1.0) // Road vertex alpha fades the mortar into the river finish at the last rings.
                    gilding = v.color.a;
                // The enamels in the late eye are fixed to their electrum rims. Bay31
                // predates the optional instrument UV stream used by the vocal ribbons.
                else if (role != 16.0) MoveProcession(v.instrument,v.uv,role,v.tag.y,_Ride,p.xyz,pigment,gilding);
                o.pos=UnityObjectToClipPos(p);
                o.tint=half4(pigment,gilding);
                o.uv=float4(v.uv,role,paintPhase);
                o.distanceAndStone.x=length(WorldSpaceViewDir(p));
                if (role >= 19.5 && role < 25.5)
                {
                    o.distanceAndStone.w = PortalShadow(p.xyz,_Ride.x,o.distanceAndStone.x);
                    if (role > 24.5)
                        o.distanceAndStone.w = max(o.distanceAndStone.w,ChamberRibShadow(_Ride.x,o.distanceAndStone.x));
                }
                else if ((abs(v.instrument.x) >= 128.0 && abs(v.instrument.x) < 152.0) ||
                         (abs(v.instrument.x) >= 12.0 && abs(v.instrument.x) < 20.0))
                    o.distanceAndStone.w = LintelShade(p.xyz,v.tag.y,_Ride.y);
                return o;
            }
            half4 frag(Paint i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if(_FlyingHull*_UdonFerryDissolve>0) FerryCoverage(i.pos.xy,_UdonFerryDissolve);
                float2 uv=i.uv.xy;
                float distanceToEye=i.distanceAndStone.x;
                float role=i.uv.z, s=i.uv.w, t=_Ride.x;
                if(_FlyingHull>.5 && role>13.5 && role<14.5 && t>=_FerryLift)
                    FerryCoverage(i.pos.xy,smoothstep(_FerryLift,_FerryLift+.42,t));
                half3 c=i.tint.rgb;
                if(role<.5) return half4(0,0,0,1);
                if(role<1.5 || (role>10.5 && role<11.5)) // Road and suspended ribbon.
                {
                    half stoneWeight = i.tint.a;
                    half4 grain = tex2D(_Stone, float2(uv.x * 2.7, s * .086));
                    c *= .79 + .25 * grain.r + .09 * grain.g;
                    if (stoneWeight > 0.0h)
                    {
                        float row = floor(s * .36);
                        float2 joint = frac(float2(uv.x * 1.78 + frac(row * .5), s * .36)) - .5;
                        float2 width = max(fwidth(joint), float2(.0005,.0005));
                        float2 cut = smoothstep(float2(.491,.494) - width, float2(.491,.494) + width, abs(joint));
                        c *= 1 - stoneWeight * .23 * max(cut.x,cut.y) * (1 - smoothstep(25,70,distanceToEye));
                        c += stoneWeight * grain.g * half3(.11,.082,.033);
                    }
                    float margin=smoothstep(.53,.88,abs(uv.x));
                    float off=smoothstep(35,42,t)*(1-smoothstep(75,80,t))+
                              smoothstep(89,94,t)*(1-smoothstep(106,116,t));
                    // The integral holds still at the river and at the landing; no backward jump on either transition.
                    float fast=clamp(t-38,0,41)+clamp(t-91,0,22);
                    float travel=s+fast*20.5*(_Ride.w);
                    float lanes=(abs(uv.x)-.62)*14.0;
                    float lane=floor(lanes);
                    float dash=frac(travel*(.086+.015*frac(lane*.39))+.381*lane);
                    float stroke=smoothstep(.02,.14,dash)*(1-smoothstep(.28,.85,dash));
                    stroke*=1-smoothstep(.035,.20,abs(frac(lanes)-.5));
                    float fade=1-smoothstep(48,115,distanceToEye);
                    c+=lerp(half3(.16,.57,.59),half3(.86,.48,.14),step(.2,uv.x))*stroke*margin*fade*(.11+off*.82)*(_Ride.w);
                    c += (1.0h - stoneWeight) * (half3(.015,.045,.07) * grain.g + half3(.035,.07,.09) * pow(abs(uv.x),4));
                }
                else if(role<2.5)
                {
                    half4 cut=tex2D(_Glyphs,uv);
                    c*=.94-.39*cut.g;
                    half3 metal=lerp(half3(.86,.61,.32),half3(.30,.79,.75),smoothstep(.62,.95,sin(s*.068+uv.x*18.85)));
                    metal=lerp(metal,lerp(half3(1,.87,.54),half3(.69,1,.91),metal.g>metal.r),i.tint.a);
                    c=lerp(c,metal*(.80+.18*cut.b+.05*_Ride.z),cut.r);
                    c+=.075*cut.b;
                }
                else if(role<5.5 || (role>7.5 && role<8.5))
                {
                    half4 stone=tex2D(_Stone,uv);
                    c*=.50+.58*stone.r+.33*stone.b;
                    c+=stone.g*half3(.31,.185,.065);
                    if(role>3.5 && role<4.5) c*=.85+.15*stone.r+.065*sin(uv.y*24+2*stone.r);
                    float crest=.5+.5*sin(s*.077-t*1.65+uv.y*.86);
                    c*=1+.074*crest+.035*_Ride.z;
                }
                else if(role<6.5) // Painted water. All reflection and ripple colours write depth.
                {
                    float2 xy=uv;
                    half grain=tex2D(_Stone,xy*float2(.067,.024)+float2(t*.015,0)).r;
                    float w=sin(xy.x*1.0+xy.y*.12+t*1.2+grain*3);
                    float wake=pow(saturate(w*.5+.5),9);
                    float band=exp2(-.32*abs(xy.x+10.2+1.35*sin(xy.y*.12+grain)));
                    c+=half3(.055,.48,.54)*band*(.23+.77*wake)+half3(.01,.074,.086)*wake;
                }
                else if(role<7.5)
                {
                    half g=tex2D(_Stone,uv).r;
                    c*=.83+.22*g;
                }
                else if(role<10.5)
                {
                    float glint=.5+.5*sin(s*38.8+t*2.5+uv.y*.45);
                    c*=.69+.36*glint+.09*_Ride.z;
                }
                else if(role<16.5)
                {
                    half4 grain=tex2D(_Stone,uv);
                    c*=.83+.26*grain.r;
                    if(role>13.5 && role<14.5) c*=.58+.42*sin(uv.y*9+t*1.4)*sin(uv.x*4.5+t*.8);
                    if(role>14.5)
                    {
                        half4 ore=tex2D(_Stone,uv*float2(2.5,1.65));
                        c*=.57+.60*ore.r+.40*ore.b;
                        c+=half3(.30,.18,.08)*ore.g;
                        if(role>15.5)
                        {
                            float border=1-smoothstep(.018,.060,abs(uv.y-.80));
                            float lozenge=abs(frac(uv.x*1.45)-.5)*2.5+abs(uv.y-.50)*6;
                            c=lerp(c,half3(.77,.62,.34),.73*border+.35*(1-smoothstep(.28,.40,lozenge)));
                        }
                    }
                }
                else if (role >= 19.5 && role < 24.5)
                {
                    c = CutStoneFinish(_VaultStone, uv, s, role, c, i.tint.a, i.distanceAndStone.yz, i.vaultEye);
                }
                else if (role >= 24.5 && role < 25.5)
                {
                    c = VaultSpineFinish(_VaultStone, uv, c, i.tint.a, i.distanceAndStone.y, i.distanceAndStone.z, s, i.vaultEye);
                }
                else if (role >= 25.5 && role < 29.5)
                {
                    c = PolishedPortal(_VaultStone,uv,s,c,i.distanceAndStone.y,i.tint.a,i.vaultEye);
                    if (role > 27.5 && role < 28.5)
                    {
                        // Cool bounce along the lowest terraces, down to the water line.
                        half3 wet = c * half3(.38h,.69h,.86h) + half3(.012h,.056h,.075h) * i.tint.g;
                        c = lerp(c,wet,i.distanceAndStone.z);
                    }
                }
                c *= 1.0h - i.distanceAndStone.w;
                c*=1-.91*smoothstep(158,229,distanceToEye);
                #ifndef UNITY_COLORSPACE_GAMMA
                    c=GammaToLinearSpace(max(c,0));
                #endif
                return half4(c,1);
            }
            // The camera depth pass follows the same animated vertices and
            // coverage as the colour pass while a cloud can cross the surface.
            Paint CloudOccluder(Input v)
            {
                if (_Ride.x>=foldWord && _Ride.x<cloudEnd) return vert(v);
                Paint o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Paint,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=float4(2,2,2,1);
                return o;
            }
            half4 CloudDepth(Paint i):SV_Target { return 0; }
        ENDCG
        Pass
        {
            Cull Off ZWrite On Blend Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            Cull Off ZWrite On ColorMask 0
            CGPROGRAM
            #pragma vertex CloudOccluder
            #pragma fragment CloudDepth
            #pragma target 3.0
            #pragma multi_compile_instancing
            ENDCG
        }
    }
    Fallback Off
}

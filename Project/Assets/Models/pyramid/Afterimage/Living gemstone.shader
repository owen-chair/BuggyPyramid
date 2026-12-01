Shader "Pyramid/Living gemstone"
{
    Properties
    {
        [NoScaleOffset] _VaultStone ("Woven mineral pigments", 2D) = "white" {}
        [NoScaleOffset] _FlutterScore ("Recorded flutter", 2D) = "black" {}
        [NoScaleOffset] _Eddy ("Cobalt spiral in the weave", 2D) = "black" {}
        [NoScaleOffset] _Vapour ("Forming billow crowns", 3D) = "" {}
    }
    SubShader
    {
        Tags { "Queue"="Geometry+5" "RenderType"="Opaque" "DisableBatching"="True" }
        CGINCLUDE
            #include "UnityCG.cginc"

            sampler2D _VaultStone, _FlutterScore, _Eddy;
            sampler3D _Vapour;
            float4 _UdonAfterimageRide, _UdonAfterimageBeat;
            #include "Cloud current.cginc"
            #include "Weave paths.cginc"
            struct Carrier
            {
                float4 vertex : POSITION;
                float4 corners : COLOR;
                float2 headings : TEXCOORD0;
                float2 stations : TEXCOORD1;
                float4 centres : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            // Bound the largest birth delay anywhere in this span by the two wave slopes.
            // The minimum erosion below includes only terms shared by every point on the face.
            bool DissolvedSpan(float2 stations,float lane,float t)
            {
                if(t<=twoWord)return false;
                float pad=.5*(stations.y-stations.x)*.83*(.48*.047+.23*.108);
                float birth=CloudBirth(.5*(stations.x+stations.y),lane,t-.55*pad);
                return 1.17-1.43*birth-.12*smoothstep(.12,.60,birth)<-.0001;
            }

            #include "Weave coverage.cginc"
            #if defined(SHADER_API_MOBILE)
            #include "Woven surface.cginc"
            #else
            struct Section
            {
                float4 position : SV_POSITION;
                float4 back : TEXCOORD0;        // Position in the entry frame, strand number.
                nointerpolation float4 eye : TEXCOORD1;         // Eye in the entry frame; flutter sheen.
                nointerpolation float4 first : TEXCOORD2;       // Centre and half-width vector in the transverse plane.
                nointerpolation float4 linearTerm : TEXCOORD3;     // Linear loft coefficient.
                nointerpolation float4 quadratic : TEXCOORD4;        // Quadratic loft coefficient.
                nointerpolation float4 exitPlane : TEXCOORD5;   // Exit centre, sine and cosine of the bend.
                float4 entry : TEXCOORD6;       // Reciprocal prism entry fractions, first station.
                float4 projection : TEXCOORD7;  // Back-face clip Z/W, entrance wetness, section length.
                nointerpolation float4 profile : TEXCOORD8;     // Wet front (1), braid (2), or flutter (<0).
                nointerpolation float4 hemWave : TEXCOORD9;    // Flutter controls or the cubic crown coefficient.
                nointerpolation float4 cubic : TEXCOORD10;      // Cubic loft coefficient.
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Bound a Bezier loft after subtracting the linear motion of its centre.
            // At fixed station the flat face lies between C-E and C+E. Their projected
            // control hulls contain both hems, including between the sampled stations.
            float Min4(float4 v) { return min(min(v.x,v.y),min(v.z,v.w)); }
            float Max4(float4 v) { return max(max(v.x,v.y),max(v.z,v.w)); }
            float2 FaceExtent(float4 centres,float4 widths,float4 normalWidths,float2 crown,float skin)
            {
                float2 flat=float2(Min4(centres-abs(widths)),Max4(centres+abs(widths)));
                float2 normal=float2(Min4(normalWidths),Max4(normalWidths));
                float4 tips=normal.xxyy*crown.xyxy;
                return flat+float2(Min4(tips)-skin,Max4(tips)+skin);
            }

            struct LoftHull
            {
                float4 firstControl,lastControl,end;
                float2 crown;
            };

            // Store one cubic for the surface search and its Bezier hull for raster bounds.
            bool FitLoft(float2 stations,float lane,Entrance cue,bool entering,float4 flutter,
                         inout Section section,out LoftHull hull)
            {
                hull=(LoftHull)0;
                float s0=stations.x,s1=stations.y,t=_UdonAfterimageRide.x;
                bool braiding=t>flutterEnd && t<braidReturn;
                Braid braid=(Braid)0;
                UNITY_BRANCH if(braiding)braid=ReadBraid(t);
                float2 fit=braid.shell*(1-braid.handoff*smoothstep(120,180,float2(s0,s1)-_UdonAfterimageRide.y));
                bool useMiddle=min(fit.x,fit.y)<1;
                bool useTangents=max(fit.x,fit.y)>0;

                // First two stations fix the ends. The midpoint supplies the quadratic
                // shape; the moving braid blends in shared tangents at the joins.
                const float tangentStep=.30;
                float station[5]={s0,s1,.5*(s0+s1),s0+tangentStep,s1+tangentStep};
                const float4 zero=float4(0,0,0,0);
                float4 frame[5]={zero,zero,zero,zero,zero};
                float fold[5]={0,0,0,0,0};
                int count=useTangents?5:3;
                [loop] for(int index=0;index<count;index++)
                {
                    if(index==2 && !useMiddle)continue;
                    float amount;
                    frame[index]=Strand(station[index],lane,cue,entering,flutter,braid,braiding,amount);
                    fold[index]=amount;
                }
                section.first=frame[0];
                hull.end=frame[1];
                float4 chord=hull.end-section.first;
                float4 curvature=useMiddle?4*(frame[2]-.5*(section.first+hull.end)):0;
                float4 d0=chord+curvature,d1=chord-curvature;
                float foldRise=fold[1]-fold[0];
                float foldBend=useMiddle?4*(fold[2]-.5*(fold[0]+fold[1])):0;
                float g0=foldRise+foldBend,g1=foldRise-foldBend;
                if(useTangents)
                {
                    float scale=(s1-s0)/tangentStep;
                    d0=lerp(d0,scale*(frame[3]-section.first),fit.x);
                    d1=lerp(d1,scale*(frame[4]-hull.end),fit.y);
                    g0=lerp(g0,scale*(fold[3]-fold[0]),fit.x);
                    g1=lerp(g1,scale*(fold[4]-fold[1]),fit.y);
                }
                hull.crown=(.061+.077*cue.wet).xx;
                if(braiding || t>foldWord)
                {
                    section.profile=float4(fold[0],g0,3*foldRise-2*g0-g1,2);
                    section.hemWave.x=g0+g1-2*foldRise;
                    float4 heights=float4(fold[0],fold[0]+g0/3,fold[1]-g1/3,fold[1]);
                    hull.crown+=float2(Min4(heights),Max4(heights));
                }
                if(entering)
                {
                    float3 fill=float3(fold[0],fold[0]+.5*g0,fold[1]);
                    if(max(fill.x,max(fill.y,fill.z))<0)return false;
                    if(min(fill.x,min(fill.y,fill.z))<1)section.profile=float4(foldBend,-g0,1-fold[0],1);
                }
                hull.firstControl=section.first+d0/3;
                hull.lastControl=hull.end-d1/3;
                section.linearTerm=d0;
                section.quadratic=3*chord-2*d0-d1;
                section.cubic=d0+d1-2*chord;
                return true;
            }

            Section WeaveSection(Carrier v,bool depthOnly)
            {
                Section o=(Section)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float s0=v.stations.x,s1=v.stations.y;
                float t=_UdonAfterimageRide.x;
                if(t<(depthOnly?foldWord:firstPickup) || t>=blueWord || s0>=riverEnd ||
                    s0>_UdonAfterimageRide.y+225 || s1<_UdonAfterimageRide.y-173)
                {
                    o.position=float4(0,0,-2,1);
                    return o;
                }
                float lane=floor(v.corners.r*255+.5);
                if(DissolvedSpan(v.stations,lane,t)){o.position=float4(0,0,-2,1);return o;}
                float4 flutter=0;
                UNITY_BRANCH if(!depthOnly && t>flutterStart && t<flutterEnd)
                {
                    // RG follows the recorded flutter and its quadrature. B controls
                    // the displacement and A catches the brighter overtones in the rim.
                    float u=(t-flutterStart)/flutterDuration;
                    flutter=tex2Dlod(_FlutterScore,float4((.5+255*u)/256,.5,0,0));
                    float2 rotor=255*flutter.rg-128;
                    flutter.rg=rotor*(flutter.b/127);
                    flutter.a*=saturate(255*flutter.b);

                    float family=step(2.5,lane);
                    float pitch=3.64+.105*(lane-3*family); // teeth per metre of each hem
                    float phase=atan2(rotor.y,rotor.x+.00001)*.15915494;
                    float attack=smoothstep(flutterStart,flutterStart+.075,t);
                    float release=1-smoothstep(flutterEnd-.14,flutterEnd,t);
                    float strength=attack*release*saturate(255*flutter.b)*(.38+.76*flutter.b+.16*flutter.a);
                    float2 range=abs(float2(s0,s1)-_UdonAfterimageRide.y);
                    float2 amplitudes=strength*(1-smoothstep(24,70,range));
                    o.hemWave=float4(pitch,(1-2*family)*phase,amplitudes.x,amplitudes.y-amplitudes.x);

                    // Fit the longitudinal mode once per span. Adjacent spans share
                    // their endpoint and both eyes trace the same vibrating surface.
                    float3 stations=float3(s0,.5*(s0+s1),s1)-flutterStation;
                    float3 c=cos(plateFrequency*stations+.79*lane);
                    float curve=2*(c.x+c.z-2*c.y);
                    o.profile=float4(c.x,c.z-c.x-curve,curve,flutter.x-2);
                }
                bool entering=!depthOnly && t<settled;
                Entrance cue=(Entrance)0;
                UNITY_BRANCH if(entering)
                {
                    cue=ReadEntrance(t,step(2.5,lane));
                    if(cue.volume<=0){o.position=float4(0,0,-2,1);return o;}
                }
                LoftHull hull;
                if(!FitLoft(v.stations,lane,cue,entering,flutter,o,hull))
                {
                    o.position=float4(0,0,-2,1);
                    return o;
                }
                float2 crownRange=hull.crown;
                // Width times the face normal is exactly perpendicular to E. Bound the
                // crown in that direction, instead of padding both hems by a full width.
                // max |v*(1-v*v)| < .385 for the skew and vibrating plate profile.
                float skin=.020+.092+.14*cue.wet;
                float extraCrown=.0101; // .026 * max |v*(1-v*v)|
                if(o.profile.w<0)
                {
                    float c=max(abs(o.profile.x),max(abs(o.profile.x+.5*o.profile.y),
                                                     abs(o.profile.x+o.profile.y+o.profile.z)));
                    float flex=.094*abs(flutter.x)*(c+.482*max(1,abs(2*c*c-1)));
                    extraCrown+=flex;
                    float amplitude=o.hemWave.z+max(0,o.hemWave.w);
                    skin+=amplitude*(.105+.085+.09*abs(flutter.x));
                }
                crownRange=float2(min(0,crownRange.x)-extraCrown,max(0,crownRange.y)+extraCrown);
                float2 direction=o.first.zw+hull.end.zw;
                float magnitude=dot(direction,direction);
                float2 across=magnitude>1e-10?direction*rsqrt(magnitude):float2(1,0);
                float2 normal=float2(-across.y,across.x);
                float2 deltaC=hull.end.xy-o.first.xy;
                float2 h0=hull.firstControl.xy-o.first.xy-deltaC/3;
                float2 h1=hull.lastControl.xy-o.first.xy-2*deltaC/3;
                float4 along=float4(dot(across,o.first.zw),dot(across,hull.firstControl.zw),
                                    dot(across,hull.lastControl.zw),dot(across,hull.end.zw));
                float4 rise=float4(dot(normal,o.first.zw),dot(normal,hull.firstControl.zw),
                                   dot(normal,hull.lastControl.zw),dot(normal,hull.end.zw));
                float2 lateral=FaceExtent(float4(0,dot(across,h0),dot(across,h1),0),along,-rise,crownRange,skin);
                float2 vertical=FaceExtent(float4(0,dot(normal,h0),dot(normal,h1),0),rise,along,crownRange,skin);
                float sn,cs,turn,cosTurn;
                sincos(v.headings.x,sn,cs);
                sincos(v.headings.y-v.headings.x,turn,cosTurn);
                float2 right=float2(cs,-sn),forward=float2(sn,cs);
                float2 delta=v.centres.zw-v.centres.xy;
                float2 end=float2(dot(delta,right),dot(delta,forward));
                o.exitPlane=float4(end,turn,cosTurn);
                float2 slope=(deltaC+float2(end.x,0))/end.y;
                // On a bend the material frame is the inverse of lerp(I,R,u).
                // Its squared scale is at least (1+cos(turn))/2. These bounds
                // cover the difference from linear transport of every cross-section.
                float2 pad=.002;
                if(abs(turn)>.000001 || cosTurn<.999999)
                {
                    float maxX=max(abs(o.first.x),abs(hull.end.x))+
                               max(abs(lateral.x),abs(lateral.y))*abs(across.x)+
                               max(abs(vertical.x),abs(vertical.y))*abs(normal.x);
                    float d=max(.0001,.5*(1+cosTurn));
                    float bend=.25*abs(turn)*length(end)/d;
                    pad+=bend+maxX*float2(1-cosTurn,abs(turn))/d;
                    float2 shear=float2(abs(dot(across,slope)),abs(dot(normal,slope)));
                    float2 extra=abs(float2(across.x,normal.x))*pad.x+shear*pad.y;
                    lateral+=float2(-extra.x,extra.x);
                    vertical+=float2(-extra.y,extra.y);
                }
                float3 lo=float3(lateral.x,vertical.x,-pad.y);
                float3 hi=float3(lateral.y,vertical.y,end.y+pad.y);
                float3 unit=v.corners.gba;
                float3 prism=lerp(lo,hi,unit);
                float3 back=float3(o.first.xy+slope*prism.z+across*prism.x+normal*prism.y,prism.z);
                float2 xz=v.centres.xy+right*back.x+forward*back.z;
                float4 pos=float4(xz.x,back.y,xz.y,1);
                o.back=float4(back,lane);
                float3 eye=mul(unity_WorldToObject,float4(_WorldSpaceCameraPos,1)).xyz;
                o.eye=float4(dot(eye.xz-v.centres.xy,right),eye.y,dot(eye.xz-v.centres.xy,forward),flutter.a);
                float2 rel=o.eye.xy-o.first.xy-slope*o.eye.z;
                float3 prismEye=float3(dot(rel,across),dot(rel,normal),o.eye.z);
                // For an eye outside a plane the entry fraction is d/(d+b), where
                // d is its distance to that plane and b the back-face distance.
                // The reciprocal is affine in b and interpolates across the triangle.
                float3 outside=max(lo-prismEye,prismEye-hi);
                float3 backDistance=(prismEye<lo?unit:1-unit)*(hi-lo);
                o.entry=float4(outside>0?1+backDistance/max(outside,1.e-12):1.e20,s0);
                o.position=UnityObjectToClipPos(pos);
                o.projection=float4(o.position.zw,cue.wet,s1-s0);
                return o;
            }

            // Trace a rounded liquid front across the face, including between carrier
            // vertices. The ellipse leans downstream and also guides the wet gold rim.
            float ShoreEdge(Section i,float u,float side,float width,float v)
            {
                float edge=abs(side)-width;
                if(i.profile.w>.5 && i.profile.w<1.5)
                {
                    float nose=clamp((i.profile.x*u+i.profile.y)*u+i.profile.z,0,1.75);
                    nose*=1+.28*v*(1-saturate(nose));
                    edge+=width*nose*nose/(1+abs(v));
                }
                return edge;
            }

            // Ease through both the tip and root of the asymmetric profile.
            float RoundedTooth(float cycles)
            {
                float x=frac(cycles);
                float ramp=min(x/.66,(1-x)/.34);
                return ramp*ramp*(3-2*ramp);
            }

            float ToothPosition(Section i,float station,float hand,float longitudinal)
            {
                // Carry the ripple with the rider's progress so the tight spacing
                // resolves at the frequency of the note in the moving view.
                float origin=lerp(flutterStation,_UdonAfterimageRide.y,.973);
                float along=(station-origin)*i.hemWave.x+.217*i.back.w+.105*longitudinal;
                return hand*along+(hand<0?.31:0);
            }

            // The two hems carry the same vibration in opposite directions. The
            // reflection and the roll across the face make each lip kick out and tuck back in.
            float2 HemFold(Section i,float place,float hand,float drive)
            {
                float leading=RoundedTooth(place-i.hemWave.y);
                float echo=RoundedTooth(.5*place+i.hemWave.y+.21);
                float tooth=.88*leading+.12*echo;
                return float2(drive*(.41*tooth-.305),
                              hand*drive*(.125*(leading-.5)-.045*(echo-.5)+.09*(i.profile.w+2)));
            }

            static const int entranceFace=0,flutterFace=1,braidFace=2;

            float4 StrandFrame(Section i,float u)
            {
                return ((i.cubic*u+i.quadratic)*u+i.linearTerm)*u+i.first;
            }
            float FoldCrown(Section i,float u)
            {
                return ((i.hemWave.x*u+i.profile.z)*u+i.profile.y)*u+i.profile.x;
            }

            // Two route-normal planes meet exactly even on the hairpin. The loft
            // between them gives a continuous solid with a crowned face and rolled selvages.
            // Returns the solid distance, signed face height, transverse metres and song station.
            float4 CutAt(Section i,float u,float2 transverse,int phase,out float width)
            {
                float station=i.entry.w+u*i.projection.w;
                float4 frame=StrandFrame(i,u);
                float widthSquared=max(1.e-8,dot(frame.zw,frame.zw));
                float inverseWidth=rsqrt(widthSquared);
                width=widthSquared*inverseWidth;
                float restWidth=width;
                float2 across=frame.zw*inverseWidth;
                float2 rel=transverse-frame.xy;
                float side=dot(rel,across);
                float v=clamp(side*inverseWidth,-1,1);
                float wet=phase==braidFace?0:i.projection.z;
                float crown=.061+.077*wet;
                if(phase==braidFace) crown+=FoldCrown(i,u);
                float lipHeight=0;
                if(phase==flutterFace)
                {
                    float mode=PlateCosine(i.profile.xyz,u);
                    crown+=.094*(i.profile.w+2)*PlateMode(mode,v);
                    float inset=width-abs(side);
                    UNITY_BRANCH if(inset<.82)
                    {
                        float hand=side<0?-1:1;
                        float drive=min(i.hemWave.z+u*i.hemWave.w,.60*max(0,width-.10));
                        // Ease the low hem into the floor of the carrier mesh's bounds.
                        drive*=smoothstep(-12.5,-11.5,frame.y+hand*frame.w);
                        float2 fold=HemFold(i,ToothPosition(i,station,hand,mode),hand,drive);
                        float hinge=1-smoothstep(.36,.82,inset);
                        width+=hinge*fold.x;
                        lipHeight=hinge*fold.y;
                    }
                }
                const float skew=.026;
                float camber=restWidth*(crown*(1-v*v)+skew*v*(1-v*v))+lipHeight;
                float height=dot(rel,float2(-across.y,across.x))-camber;
                float thickness=min(.092+.14*wet,.16*width);
                float bevel=min(.044+.095*wet,.6*thickness);
                float edge=phase==entranceFace?ShoreEdge(i,u,side,width,v):abs(side)-width;
                float2 boundary=float2(edge,abs(height)-thickness)+bevel;
                float distance=length(max(boundary,0))+min(max(boundary.x,boundary.y),0)-bevel;
                return float4(distance,height,side,station);
            }
            float Field(Section i,float3 p)
            {
                float2 q=p.xz-i.exitPlane.xy;
                float u=saturate(p.z/max(.001,p.z-dot(q,i.exitPlane.zw)));
                float x=lerp(p.x,dot(q,float2(i.exitPlane.w,-i.exitPlane.z)),u);
                float width;return CutAt(i,u,float2(x,p.y),i.profile.w<0?flutterFace:entranceFace,width).x;
            }

            // Differentiate the crowned sheet and its round hem at the hit. Both
            // eyes light the same surface, including where two carrier spans meet.
            float3 FaceNormal(Section i,float3 p,float4 hit,float width)
            {
                float2 q=p.xz-i.exitPlane.xy, turn=i.exitPlane.zw;
                float span=max(.001,p.z-dot(q,turn));
                float u=saturate(p.z/span);
                float3 du=float3(u*turn.x,0,1+u*(turn.y-1))/span;
                float3 dx=float3(1+u*(turn.y-1),0,-u*turn.x)
                         +(dot(q,float2(turn.y,-turn.x))-p.x)*du;
                float4 frame=StrandFrame(i,u);
                float4 slope=(3*i.cubic*u+2*i.quadratic)*u+i.linearTerm;
                float2 tangent=frame.zw/width, normal=float2(-tangent.y,tangent.x);
                float dw=dot(tangent,slope.zw), roll=dot(normal,slope.zw)/width;
                float v=clamp(hit.z/width,-1,1), belly=1-v*v;
                const float skew=.026;
                float crown=.061+.077*i.projection.z+skew*v,dc=0,dv=skew;
                if(i.profile.w>1.5)
                {
                    crown+=FoldCrown(i,u);
                    dc=(3*i.hemWave.x*u+2*i.profile.z)*u+i.profile.y;
                }
                else if(i.profile.w<0)
                {
                    float c=PlateCosine(i.profile.xyz,u),drive=.094*(i.profile.w+2);
                    crown+=drive*PlateMode(c,v);
                    dc=drive*(1-3*v*v-5*c*v)*(2*i.profile.z*u+i.profile.y);
                    dv+=drive*(-6*c*v-1.25*(2*c*c-1));
                }
                float3 side=tangent.x*dx+float3(0,tangent.y,0)
                           +((hit.y+width*crown*belly)*roll-dot(tangent,slope.xy))*du;
                float3 height=normal.x*dx+float3(0,normal.y,0)
                             -(hit.z*roll+dot(normal,slope.xy)+belly*(dw*crown+width*dc))*du;
                if(abs(hit.z)<width) height-=(dv*belly-2*v*crown)*(side-v*dw*du);

                float maxThick=.092+.14*i.projection.z,maxBevel=.044+.095*i.projection.z;
                float thick=min(maxThick,.16*width), bevel=min(maxBevel,.6*thick);
                float2 boundary=float2(abs(hit.z)-width,abs(hit.y)-thick)+bevel;
                float2 corner=max(boundary,0);
                float2 blend=any(corner>0)?corner*rsqrt(max(dot(corner,corner),1e-12)):
                                           (boundary.x>boundary.y?float2(1,0):float2(0,1));
                float dth=.16*width<maxThick?.16*dw:0;
                float db=.6*thick<maxBevel?.6*dth:0;
                return blend.x*sign(hit.z)*side+blend.y*sign(hit.y)*height
                     +((blend.x+blend.y-1)*db-blend.x*dw-blend.y*dth)*du;
            }
            void LimitPlane(float side,float speed,inout float start,inout float end)
            {
                if(abs(speed)>.00001)
                {
                    float crossing=-side/speed;
                    if(speed>0) start=max(start,crossing);
                    else end=min(end,crossing);
                }
                else if(side<0) end=-1;
            }

            float3 GrainSeed(float2 cell)
            {
                float3 p=frac(cell.xyx*float3(.1031,.11369,.13787));
                p+=dot(p,p.yxz+19.19);
                return frac((p.xxy+p.yzz)*p.zyx);
            }

            half3 ResonantPigment(Section i, float station, float v, float turn, half3 pigment)
            {
                float age=_UdonAfterimageRide.x-flutterStart, d=station-flutterStation;
                float u=saturate((station-i.entry.w)/i.projection.w);
                float across=2*v-1, c=PlateCosine(i.profile.xyz,u);
                float mode=PlateMode(c,across), phase=i.profile.w+2;
                float dc=-plateFrequency*sin(plateFrequency*d+.79*i.back.w);
                float2 slope=float2(dc*(1-3*across*across-5*c*across),
                                    (-6*c*across-1.25*(2*c*c-1))/5.25);
                float invSlope=rsqrt(max(.016,dot(slope,slope)));
                float2 normal=slope*invSlope;
                float distance=mode*invSlope, gap=abs(distance);
                float gather=smoothstep(.015,.215,age)*(1-smoothstep(1.34,flutterDuration,age));

                // Inverse motion of grains on the strip. The two sides slide into
                // the quiet line. Grains in a moving lobe hop with its signed displacement.
                float2 surface=float2(d,5.25*across);
                surface+=normal*(.49*gather*distance/(.18+gap))*saturate(1-gap/1.4);
                float hop=clamp(mode,-1.3,1.3)*phase;
                surface-=(.18*normal+.08*float2(-normal.y,normal.x))*hop;
                float2 grid=surface*3.65+float2(.73,4.71)*i.back.w;
                float3 seed=GrainSeed(floor(grid));
                float2 cell=frac(grid)-.5;
                float2 grain=cell-.42*(seed.xy-.5);
                float rake=.85*(seed.y-.5);
                float2 chip=grain+rake*float2(grain.y,-grain.x);
                float2 facets=abs(chip);
                float crystal=max(.81*facets.x+.33*facets.y,.37*facets.x+.94*facets.y);
                float radius=.10+.145*seed.x;
                float footprint=max(fwidth(grid.x),fwidth(grid.y));
                float aa=clamp(.45*footprint,.014,.48);
                float bead=1-smoothstep(radius-aa,radius+aa,crystal);
                float2 dust=abs(cell+.51*(seed.xy-.5)+float2(.085,-.075));
                float speck=1-smoothstep(.068-.7*aa,.068+.7*aa,max(dust.x,dust.y)+.22*min(dust.x,dust.y));
                float lineAA=min(.22,.65*fwidth(distance));
                float ridge=1-smoothstep(.075,.40+lineAA,gap);
                float core=1-smoothstep(.025,.15+lineAA,gap);
                float density=lerp(.36,.12+.85*ridge,gather);
                float keep=smoothstep(seed.z-.07,seed.z+.07,density);
                float resolve=1-smoothstep(.42,1.08,footprint);
                float grains=lerp(.125*density,keep*max(bead,speck*(.22+.60*ridge)),resolve);

                float family=step(2.5,i.back.w);
                float swing=saturate(.48+.69*turn+.13*mode+.10*i.eye.w);
                half3 cool=lerp(half3(.015,.99,.66),half3(.085,.21,1.0),swing);
                half3 hot=lerp(half3(1.0,.045,.20),half3(.88,.035,1.0),swing);
                half value=max(pigment.r,max(pigment.g,pigment.b));
                value=saturate(.028h+1.32h*value+.23h*sqrt(value));
                half3 enamel=lerp(cool,hot,family)*value+.075h*pigment;
                half3 salt=lerp(half3(.63,1.0,.57),half3(1.0,.72,.35),family);
                half facet=saturate(.49+(.48*chip.y-.79*chip.x)/radius)*resolve;
                salt=lerp(.76h*salt,half3(1.0,1.0,.89),.68h*facet);
                enamel*=1-.22*gather*ridge;
                enamel=lerp(enamel,salt,saturate(gather*(.17*core+.14*ridge)+grains));
                float charge=smoothstep(0,.105,age)*(1-smoothstep(1.34,flutterDuration,age));
                return lerp(pigment,enamel,charge*(.79+.21*saturate(1.60*i.eye.w)));
            }

            // Along one ray, both route-plane distances and the difference between
            // entry/exit transverse coordinates are affine. Compute their slopes once.
            struct LoomRay
            {
                float3 direction;
                float4 bend; // denominator and lateral correction: intercept, slope
            };
            float4 CutRay(Section i,LoomRay ray,float t,int phase,out float width)
            {
                float3 p=i.eye.xyz+t*ray.direction;
                float u=saturate(p.z/max(.001,ray.bend.x+t*ray.bend.y));
                p.x+=u*(ray.bend.z+t*ray.bend.w);
                return CutAt(i,u,p.xy,phase,width);
            }

            float HitTolerance(float t) { return clamp(.000066*t,.0015,.011); }

            // A steep fold can cross both skins in one step. Seek its signed
            // mid-surface only to obtain an inside bracket, never as the visible hit.
            bool ProbeFold(Section i,LoomRay ray,int phase,float2 interval,float2 heights,
                           int probes,out float inside,out float signedDistance)
            {
                inside=interval.x;signedDistance=0;
                [loop] for(int k=0;k<probes;k++)
                {
                    float f=heights.x/(heights.x-heights.y);
                    if(k>=2)f=clamp(f,.20,.80);
                    inside=lerp(interval.x,interval.y,f);
                    float w;
                    float4 probe=CutRay(i,ray,inside,phase,w);
                    signedDistance=probe.x;
                    if(signedDistance<=0)return true;
                    if(probes==2 && abs(probe.z)>w+.12)break;
                    if(probe.y*heights.x>0){interval.x=inside;heights.x=probe.y;}
                    else {interval.y=inside;heights.y=probe.y;}
                    if(abs(probe.y)<1.e-6)break;
                }
                return false;
            }

            struct SurfaceHit
            {
                float4 section;
                float width,t,rayLength;
                float3 ray;
            };
            SurfaceHit Intersect(Section i,int phase)
            {
                float3 origin=i.eye.xyz;
                float rayLength=length(i.back.xyz-origin);
                float3 ray=(i.back.xyz-origin)/max(rayLength,.0001);
                float near=rayLength/min(i.entry.x,min(i.entry.y,i.entry.z));
                float far=rayLength;
                float2 q=origin.xz-i.exitPlane.xy;
                float g=dot(q,i.exitPlane.zw),dg=dot(ray.xz,i.exitPlane.zw);
                LimitPlane(origin.z+.0005,ray.z,near,far);
                LimitPlane(-g+.0005,-dg,near,far);
                if(near>far)discard;
                float2 right=float2(i.exitPlane.w,-i.exitPlane.z);
                LoomRay trace;
                trace.direction=ray;
                trace.bend=float4(origin.z-g,ray.z-dg,dot(q,right)-origin.x,dot(ray.xz,right)-ray.x);

                float t=near,width;
                float4 sample=CutRay(i,trace,t,phase,width);
                // On a joining plane, or with an eye inside, look for the first exit.
                float orientation=sample.x<0?-1:1;
                float2 bracket=t.xx,distances=0;
                bool found=sample.x>=0 && sample.x<=HitTolerance(t);
                const int marchSteps=29;
                float rescueStart=0;
                int rescueSteps=0;
                [loop] for(int j=0;j<marchSteps+24 && !found && t<far;j++)
                {
                    float previousT=t,previousD=orientation*sample.x,previousH=sample.y;
                    if(j<marchSteps)t=min(far,t+max(abs(sample.x)*.48,HitTolerance(t)));
                    else
                    {
                        if(j==marchSteps)
                        {
                            rescueStart=t;
                            // The vibrating hems have fine longitudinal teeth. At other
                            // poses the only remaining small features are the rounded lips.
                            bool teeth=phase==flutterFace && (i.hemWave.z>0 || i.hemWave.w>0);
                            rescueSteps=clamp((int)ceil((far-rescueStart)*(teeth?8:1.7)),4,teeth?24:12);
                        }
                        int stepNumber=j-marchSteps+1;
                        t=stepNumber>=rescueSteps?far:lerp(rescueStart,far,stepNumber/(float)rescueSteps);
                    }
                    sample=CutRay(i,trace,t,phase,width);
                    float d=orientation*sample.x;
                    float inside=t,insideD=d;
                    if(orientation>0 && d>0 && d<=HitTolerance(t)){found=true;break;}
                    if(d>0)
                    {
                        if(orientation<0 || previousH*sample.y>=0)continue;
                        if(!ProbeFold(i,trace,phase,float2(previousT,t),float2(previousH,sample.y),
                                      j<marchSteps?2:6,inside,insideD))continue;
                    }
                    bracket=float2(previousT,inside);
                    distances=float2(previousD,-insideD);
                    found=true;
                }
                if(!found)discard;
                if(bracket.y>bracket.x)
                {
                    // Both field values come from the search. A safeguarded secant
                    // converges in one or two probes on a locally planar face.
                    [loop] for(int k=0;k<9;k++)
                    {
                        float span=bracket.y-bracket.x,total=distances.x+distances.y;
                        float f=distances.x/max(total,1.e-12);
                        if(k%3==2 && k<8)f=clamp(f,.25,.75);
                        t=lerp(bracket.x,bracket.y,f);
                        sample=CutRay(i,trace,t,phase,width);
                        float d=orientation*sample.x;
                        float tolerance=HitTolerance(t),error=.12*tolerance;
                        if(span<=error || (abs(d)<.075*tolerance && abs(d)*span<=error*total))break;
                        if(d>0){bracket.x=t;distances.x=d;}
                        else {bracket.y=t;distances.y=-d;}
                    }
                }
                if(phase!=braidFace && i.projection.z>0 && width<.012)discard;
                SurfaceHit hit;
                hit.section=sample;hit.width=width;hit.t=t;hit.ray=ray;hit.rayLength=rayLength;
                return hit;
            }
            float HitDepth(Section i,SurfaceHit hit)
            {
                // Clip coordinates along the same eye ray are affine in t. This
                // also retains the terms of an asymmetric or oblique eye projection.
                float2 eyeClip=mul(UNITY_MATRIX_VP,float4(_WorldSpaceCameraPos,1)).zw;
                float2 clip=lerp(eyeClip,i.projection.xy,hit.t/max(hit.rayLength,.0001));
                float depth=clip.x/clip.y;
                #if defined(SHADER_API_GLCORE) || defined(SHADER_API_GLES3) || defined(SHADER_API_GLES)
                    depth=.5*depth+.5;
                #endif
                return saturate(depth);
            }

            struct Surface {half4 colour:SV_Target;float depth:SV_Depth;};
            Surface Trace(Section i)
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // A whole carrier has one profile. Specialize the hot search loop
                // once here, including for the short overlap of entrance and flutter.
                SurfaceHit hit;
                UNITY_BRANCH if(i.profile.w>1.5)hit=Intersect(i,braidFace);
                else if(i.profile.w<0)hit=Intersect(i,flutterFace);
                else hit=Intersect(i,entranceFace);
                float4 sample=hit.section;
                float t=hit.t,width=hit.width;
                float3 ray=hit.ray;
                float lane=i.back.w,family=step(2.5,lane);
                float v=saturate(.5+.5*sample.z/max(.001,width));
                float2 uv=float2(sample.w*.044+lane*.235,v);
                float rimReflection=0, turn=0;
                if(i.projection.z>0)
                {
                    // A faster current in the middle carries small vortices along the
                    // painted face. Their rotation falls to zero before adjoining cells meet.
                    float age=_UdonAfterimageRide.x-firstPickup;
                    float belly=4*v*(1-v);
                    float station=sample.w-bronzeEnd;
                    float bend=sin(station*.059-age*.99+family*2.1);
                    float2 core=float2(frac(station*.032-age*.23+family*.41)-.5,(v-.5)*.86-.095*bend);
                    float falloff=saturate(1-6.25*dot(core,core));
                    float sn,cs; sincos((1-2*family)*(2.05+.52*bend)*falloff*falloff,sn,cs);
                    float2 eddy=(cs-1)*core+sn*float2(-core.y,core.x);
                    float travel=max(0,settled-_UdonAfterimageRide.x);
                    uv+=i.projection.z*float2(travel*(.13+.11*belly)+1.12*belly*eddy.x,
                        belly*(.135*bend+.69*eddy.y));
                }
                UNITY_BRANCH if(i.profile.w<0)
                {
                    // The pigment shears inside its gold hems. As the twist reverses,
                    // the reflection crosses to the newly loaded edge.
                    float d=sample.w-flutterStation, across=2*v-1;
                    turn=FlutterTurn(_UdonAfterimageRide.x-flutterStart,FlutterDelay(d,family));
                    float wave=sin(.107*d+.80*lane-5.4*turn+.65*across);
                    uv+=i.eye.w*(1-across*across)*turn*float2(.17,.055*wave);
                    float ridge=abs(across)-(.79+.094*wave);
                    float pixelWidth=max(.001,fwidth(ridge));
                    float reflection=(1-smoothstep(.010,.037+pixelWidth,abs(ridge)))*saturate(.037/pixelWidth);
                    rimReflection=i.eye.w*reflection*saturate(.54+.64*across*turn);
                }
                float2 atlasUV=float2(.006+.488*frac(uv.x),.008+.984*uv.y);
                float2 dx=ddx(uv)*float2(.488,.49),dy=ddy(uv)*float2(.488,.49);
                atlasUV.y=atlasUV.y*.5+family*.5;
                // Preserve the atlas gradients across holes in the dissolving face.
                float3 coverage=0;
                UNITY_BRANCH if(_UdonAfterimageRide.x>foldWord)coverage=CloudCoverage(sample.w,lane,v);
                float3 p=i.eye.xyz+t*ray;
                float e=.028;
                float3 normal;
                // The wet nose and the vibrating lip keep their original finite-difference
                // normal. The smooth interior has a closed-form crown derivative.
                float sectionU=saturate((sample.w-i.entry.w)/i.projection.w);
                float edge=-ShoreEdge(i,sectionU,sample.z,width,2*v-1);
                bool smoothFace=i.profile.w>1.5 || edge>(i.profile.w<0?.92:.38);
                UNITY_BRANCH if(smoothFace) normal=FaceNormal(i,p,sample,width)*(i.profile.w>1.5?1:2*e);
                else
                {
                    const float3 axes[3]={float3(1,0,0),float3(0,1,0),float3(0,0,1)};
                    normal=0;
                    [loop] for(int axis=0;axis<3;axis++)
                        normal+=axes[axis]*(Field(i,p+e*axes[axis])-Field(i,p-e*axes[axis]));
                }
                normal=normalize(normal+float3(0,.000001,0));
                if(dot(normal,ray)>0)normal=-normal;
                half3 dye=tex2Dgrad(_VaultStone,atlasUV,dx,dy).rgb;
                half3 underside=tex2Dgrad(_VaultStone,atlasUV+float2(.5,0),dx,dy).rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    dye=LinearToGammaSpace(dye);
                    underside=LinearToGammaSpace(underside);
                #endif
                float roll=.5+.5*sin(sample.w*.052+lane*2.77+v*3.8);
                dye=lerp(dye,underside,smoothstep(.08,.89,roll)*.86);
                float variation=.5+.5*sin(sample.w*.057+lane*1.83+v*2.1);
                half3 cold=lerp(dye,half3(dye.b*.16h,dye.g*.42h,dye.g*.96h),.75h*variation);
                half3 warm=lerp(dye,half3(dye.r*.57h,dye.g*.63h,dye.r*1.01h),.66h*variation);
                dye=lerp(cold,warm,family);
                float facing=saturate(dot(normal,-ray));
                float key=.5+.5*dot(normal,normalize(float3(-.48,.69,-.45)));
                float highlight=pow(saturate(dot(reflect(ray,normal),normalize(float3(-.39,.77,-.51)))),8);
                half3 pigment=dye*(.49+.48*key+.21*facing)+(.045h*dye+.012h)*highlight;
                float pixel=clamp(t*.00070,.010,.16);
                float rimDrive=i.profile.w<0?saturate(i.hemWave.z+sectionU*i.hemWave.w):0, tip=0, hemWidth=0;
                if(i.profile.w<0 && edge<.48)
                {
                    float place=ToothPosition(i,sample.w,sample.z<0?-1:1,PlateCosine(i.profile.xyz,sectionU));
                    tip=RoundedTooth(place-i.hemWave.y);
                    hemWidth=rimDrive*(.018+.032*tip);
                }
                float rolled=smoothstep(.42,.93,abs(sample.y)/max(.001,min(.092+.14*i.projection.z,.16*width)));
                float hem=(1-smoothstep(.032+hemWidth-pixel,.049+hemWidth+pixel,edge))*lerp(rolled,1,.62*rimDrive);
                half3 gold=lerp(half3(.58,.29,.085),half3(1,.84,.47),.37+.44*key+.17*highlight);
                float meniscus=i.projection.z*(1-smoothstep(.05,.40,edge))*(1-facing);
                pigment=lerp(pigment,pigment*.79+.20*dye+.065*gold,.58*meniscus);
                UNITY_BRANCH if(i.profile.w<0)
                {
                    pigment=ResonantPigment(i,sample.w,v,turn,pigment);
                    float seam=1-smoothstep(.08+hemWidth,.27+hemWidth,edge);
                    pigment*=1-.38*seam*rimDrive;
                    half3 lipGold=lerp(half3(.68,.29,.072),half3(1,.95,.67),tip);
                    gold=lerp(gold,lipGold,.71*rimDrive);
                }
                pigment=lerp(pigment,.58*gold+.57*dye,.48*rimReflection);
                pigment=lerp(pigment,gold,hem*saturate((.063+hemWidth)/pixel));
                UNITY_BRANCH if(_UdonAfterimageRide.x>foldWord)
                {
                    float birth=coverage.x,remaining=coverage.y;
                    half3 seed=lerp(half3(.11,.20,.77),half3(.10,.70,.93),family);
                    float vein=pow(saturate(1-4*abs(v-.5-.23*sin(sample.w*.08-_UdonAfterimageRide.x*1.3))),2);
                    half facet=.10+.32*coverage.z;
                    // The parts still solid keep the striations of the original mineral.
                    // Deepen the lip of a parting fold and feed its light into the vapour.
                    half edge=smoothstep(0,.27,remaining);
                    half3 parting=pigment*(.27+.66*edge)+seed*(facet*(.24+.62*edge)+.46*vein);
                    pigment=lerp(pigment,parting,smoothstep(.02,.60,birth));
                    if(lane==4)
                    {
                        float song=_UdonAfterimageRide.x;
                        float along=sample.w-EddyCentre(song,_UdonAfterimageRide.y).y;
                        float2 q=float2(sign(i.first.z)*(2*v-1)/1.45,along/7.4);
                        if(dot(q,q)<1)
                        {
                            half4 swirl=tex2D(_Eddy,.5+.5*EddyFlow(q,song));
                            float lamp=ScrollLight(swirl.b/max(.01,swirl.a),song);
                            pigment+=smoothstep(foldWord,foldWord+.64,song)*swirl.g*(.45+lamp)*half3(.07,.54,1);
                        }
                    }
                }
                float ds=sample.w-_UdonAfterimageRide.y;
                float fade=1-smoothstep(ds>=0?170:141,ds>=0?222:170,abs(ds));
                pigment*=fade*lerp(1,.70,smoothstep(64,190,t))*(.98+.034*_UdonAfterimageBeat.z);
                #ifndef UNITY_COLORSPACE_GAMMA
                    pigment=GammaToLinearSpace(max(pigment,0));
                #endif
                Surface o;o.colour=half4(pigment,1);o.depth=HitDepth(i,hit);return o;
            }
            // The camera depth pass follows the same animated vertices and
            // coverage as the colour pass while a cloud can cross the surface.
            Section Weave(Carrier v) { return WeaveSection(v,false); }
            Section CloudOccluder(Carrier v) { return WeaveSection(v,true); }
            float CloudDepth(Section i):SV_Depth
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // Only drawn between foldWord and blueWord. Every live section uses
                // the dry cubic crown here, including after the braid motion settles.
                SurfaceHit hit=Intersect(i,braidFace);
                if(_UdonAfterimageRide.x>foldWord)
                    CloudCoverage(hit.section.w,i.back.w,saturate(.5+.5*hit.section.z/max(.001,hit.width)));
                return HitDepth(i,hit);
            }
            #endif
        ENDCG
        Pass
        {
            Cull Front ZWrite On ZTest LEqual
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex Weave
            #pragma fragment Trace
            #pragma multi_compile_instancing
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            Cull Front ZWrite On ColorMask 0
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex CloudOccluder
            #pragma fragment CloudDepth
            #pragma multi_compile_instancing
            ENDCG
        }
    }
    Fallback Off
}

#ifndef AFTERIMAGE_MOBILE_WEAVE
#define AFTERIMAGE_MOBILE_WEAVE

// Four corners form each crowned, closed cross-section. The export mesh shares
// its interior rings; the original box layout is also used by editor previews.
#if !defined(WOVEN_MESH) || defined(WOVEN_HANDOFF)
    #define WOVEN_CLOUDS
#endif
struct WovenSurface
{
    float4 position : SV_POSITION;
    float4 face : TEXCOORD0;       // Route station, signed side, upper/lower skin, half width.
    float2 paint : TEXCOORD1;
    half4 shade : TEXCOORD2;       // Upper and lower key, colour drift, distance fade.
    half4 flutterColour : TEXCOORD3;
    nointerpolation float lane : TEXCOORD4;
    #ifdef WOVEN_CLOUDS
    float2 scroll : TEXCOORD5;
    #endif
    UNITY_VERTEX_OUTPUT_STEREO
};

WovenSurface MobileSection(Carrier v,bool depthOnly)
{
    WovenSurface o=(WovenSurface)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.position=float4(0,0,-2,1);

    float t=_UdonAfterimageRide.x,rider=_UdonAfterimageRide.y;
    float lane=floor(v.corners.r*255+.5),family=step(2.5,lane);
    #ifdef WOVEN_MESH
    float station=v.shape.w;
    #ifdef WOVEN_WINDOW
    // Keep a guard ring in its true position. The fragment interval then cuts
    // across intact triangles and no edge can project a spike into the view.
    if(station<rider-173-_Reach.z || station>rider+225+_Reach.z)
    {
        o.position=UnityObjectToClipPos(v.vertex);
        o.face.x=station;
        return o;
    }
    #endif
    #else
    if(t<(depthOnly?foldWord:firstPickup) || t>=blueWord || v.stations.x>=riverEnd ||
       v.stations.x>rider+225 || v.stations.y<rider-173 || DissolvedSpan(v.stations,lane,t))
        return o;

    float end=v.corners.a;
    float station=lerp(v.stations.x,v.stations.y,end);
    #endif
    bool entering=!depthOnly && t<settled;
    Entrance cue=(Entrance)0;
    if(entering)
    {
        cue=ReadEntrance(t,family);
        if(cue.volume<=0)return o;
    }
    bool braiding=t>flutterEnd && t<braidReturn;
    Braid braid=(Braid)0;
    UNITY_BRANCH if(braiding)braid=ReadBraid(t);

    float4 flutter=0;
    bool vibrating=!depthOnly && t>flutterStart && t<flutterEnd;
    UNITY_BRANCH if(vibrating)
    {
        flutter=tex2Dlod(_FlutterScore,float4((.5+255*(t-flutterStart)/flutterDuration)/256,.5,0,0));
        flutter.rg=(255*flutter.rg-128)*(flutter.b/127);
        flutter.a*=saturate(255*flutter.b);
    }

    float fold;
    float4 frame=Strand(station,lane,cue,entering,flutter,braid,braiding,
                        #ifdef WOVEN_MESH
                        float4(v.shape.xyz,v.ring.w),v.ring.z,
                        #endif
                        fold);
    float width=max(length(frame.zw),.0001);
    float2 across=frame.zw/width,normal=float2(-across.y,across.x);
    if(entering)
    {
        float nose=saturate(1-fold);
        width*=sqrt(1-nose*nose);
    }

    // Reverse the ring winding for the material's existing front-face cull.
    // Neighbouring spans use identical station inputs on their shared ring.
    float side=v.corners.g-v.corners.b,skin=1-v.corners.g-v.corners.b;
    float crown=.061+.077*cue.wet;
    if(braiding || t>foldWord)crown+=fold;
    float mode=0;
    if(vibrating)
    {
        mode=cos(plateFrequency*(station-flutterStation)+.79*lane);
        crown+=.094*flutter.x*PlateMode(mode,side);
    }
    float thickness=min(.092+.14*cue.wet,.16*width);
    float height=abs(skin)*width*crown+skin*thickness;
    float2 profile=frame.xy+side*width*across+height*normal;
    #ifdef WOVEN_MESH
    float2 xz=v.vertex.xz+float2(v.ring.y,-v.ring.x)*profile.x;
    #else
    float sn,cs;
    sincos(lerp(v.headings.x,v.headings.y,end),sn,cs);
    float2 xz=lerp(v.centres.xy,v.centres.zw,end)+float2(cs,-sn)*profile.x;
    #endif
    o.position=UnityObjectToClipPos(float3(xz.x,profile.y,xz.y));
    o.face=float4(station,side,skin,width);
    o.lane=lane;

    if(!depthOnly)
    {
        float ahead=station-rider;
        float belly=abs(skin);
        float2 uv=float2(station*.044+lane*.235,.5+.5*side);
        uv+=cue.wet*belly*float2(.21*(settled-t),.13*sin(.059*(station-bronzeEnd)-.99*(t-firstPickup)+2.1*family));
        if(vibrating)
        {
            float age=t-flutterStart;
            float turn=FlutterTurn(age,FlutterDelay(station-flutterStation,family));
            uv.x+=flutter.a*belly*.17*turn;
            half swing=saturate(.48+.69*turn+.13*PlateMode(mode,side)+.10*flutter.a);
            o.flutterColour.rgb=family>.5?lerp(half3(1,.045,.20),half3(.88,.035,1),swing):
                                           lerp(half3(.015,.99,.66),half3(.085,.21,1),swing);
            o.flutterColour.a=smoothstep(0,.105,age)*(1-smoothstep(1.34,flutterDuration,age))*(.79+.21*saturate(1.60*flutter.a));
        }
        o.paint=uv;
        float2 faceNormal=normalize(normal+across*(2*crown*side));
        float light=dot(faceNormal,float2(-.48,.69));
        o.shade.xy=.82+.24*float2(light,-light);
        o.shade.z=.5+.5*sin(.057*station+1.83*lane+1.05*(side+1));
        o.shade.w=(1-smoothstep(ahead>=0?170:141,ahead>=0?222:170,abs(ahead)))*
                  lerp(1,.70,smoothstep(64,190,abs(ahead)))*(.98+.034*_UdonAfterimageBeat.z);
        #ifdef WOVEN_CLOUDS
        if(lane==4 && t>foldWord)
            o.scroll=float2(sign(frame.z)*side/1.45,(station-EddyCentre(t,rider).y)/7.4);
        #endif
    }
    return o;
}

WovenSurface Weave(Carrier v) { return MobileSection(v,false); }
WovenSurface CloudOccluder(Carrier v)
{
    #ifdef WOVEN_CLOUDS
    return MobileSection(v,true);
    #else
    WovenSurface o=(WovenSurface)0;o.position=float4(2,2,2,1);return o;
    #endif
}

half4 Trace(WovenSurface i):SV_Target
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float t=_UdonAfterimageRide.x,station=i.face.x,v=.5+.5*i.face.y;
    #ifdef WOVEN_WINDOW
    float ahead=station-_UdonAfterimageRide.y;
    clip(min(ahead+173,225-ahead));
    #endif
    half family=step(2.5,i.lane);
    float2 atlas=float2(.006+.488*frac(i.paint.x)+(i.face.z<0?.5:0),
                        .004+.492*i.paint.y+.5*family);
    float2 dx=ddx(i.paint)*float2(.488,.492),dy=ddy(i.paint)*float2(.488,.492);
    #ifdef WOVEN_CLOUDS
    float3 coverage=0;
    UNITY_BRANCH if(t>foldWord)coverage=CloudCoverage(station,i.lane,v);
    #endif

    half3 dye=tex2Dgrad(_VaultStone,atlas,dx,dy).rgb;
    #ifndef UNITY_COLORSPACE_GAMMA
        dye=sqrt(dye);
    #endif
    half3 mineral=family>.5?half3(.57*dye.r,.63*dye.g,1.01*dye.r):half3(.16*dye.b,.42*dye.g,.96*dye.g);
    half key=i.face.z<0?i.shade.y:i.shade.x;
    half3 pigment=key*lerp(dye,mineral,i.shade.z*lerp(.75,.66,family));
    half value=saturate(.03+1.55*max(pigment.r,max(pigment.g,pigment.b)));
    pigment=lerp(pigment,i.flutterColour.rgb*value+.075*pigment,i.flutterColour.a);

    float edge=(1-abs(i.face.y))*i.face.w;
    float aa=max(.012,fwidth(edge));
    half hem=(1-smoothstep(.055-aa,.055+aa,edge))*saturate(.11/aa);
    pigment=lerp(pigment,half3(.98,.73,.33)*key,hem);
    #ifdef WOVEN_CLOUDS
    UNITY_BRANCH if(t>foldWord)
    {
        half3 seed=lerp(half3(.11,.20,.77),half3(.10,.70,.93),family);
        half lip=smoothstep(0,.27,coverage.y);
        half vein=saturate(1-4*abs(v-.5-.23*sin(station*.08-t*1.3)));
        half3 parting=pigment*(.27+.66*lip)+seed*((.10+.32*coverage.z)*(.24+.62*lip)+.46*vein*vein);
        pigment=lerp(pigment,parting,smoothstep(.02,.60,coverage.x));
        if(i.lane==4 && dot(i.scroll,i.scroll)<1)
        {
            half4 swirl=tex2D(_Eddy,.5+.5*EddyFlow(i.scroll,t));
            pigment+=smoothstep(foldWord,foldWord+.64,t)*swirl.g*(.45+ScrollLight(swirl.b/max(.01,swirl.a),t))*half3(.07,.54,1);
        }
    }
    #endif
    pigment*=i.shade.w;
    #ifndef UNITY_COLORSPACE_GAMMA
        pigment*=pigment;
    #endif
    return half4(pigment,1);
}

// The rasterizer supplies identical hardware depth for both passes.
half4 CloudDepth(WovenSurface i):SV_Target
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    #ifdef WOVEN_CLOUDS
    #ifdef WOVEN_WINDOW
    float ahead=i.face.x-_UdonAfterimageRide.y;
    clip(min(ahead+173,225-ahead));
    #endif
    if(_UdonAfterimageRide.x>foldWord)CloudCoverage(i.face.x,i.lane,.5+.5*i.face.y);
    #endif
    return 0;
}
#endif

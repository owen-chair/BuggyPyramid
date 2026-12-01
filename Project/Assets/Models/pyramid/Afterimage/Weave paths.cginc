#ifndef AFTERIMAGE_WEAVE_PATHS
#define AFTERIMAGE_WEAVE_PATHS
static const float bronzeEnd = 955.625;
static const float riverEnd = 1806.75;
static const float firstPickup = 42.119;
static const float downbeat = 46.081;
static const float settled = 47.520;
// The rider preview starts at song time 41.5. Its flutter is at 6.0–7.5.
static const float flutterStart = 47.500, flutterDuration = 1.500;
static const float flutterEnd = flutterStart + flutterDuration;
static const float flutterStation = 1074.65;
static const float plateFrequency = .248;
static const float braidReturn = 67.492; // First kick after the eight silent beats.

struct Entrance
{
    float volume, swell, rise, impact, wet;
};

// Each pickup feeds the same current as the previous note of its colour.
// The added volume stays in the stream as the pressure crest passes.
Entrance ReadEntrance(float t, float family)
{
    Entrance e;
    float2 pickups=lerp(float2(firstPickup,43.050),float2(42.587,43.518),family);
    float2 pours=smoothstep(pickups,pickups+float2(.47,.68),t);
    e.volume=dot(pours,float2(.61,.39));
    e.swell=dot(pours*(1-smoothstep(pickups+.34,pickups+1.42,t)),float2(.72,.63));
    float4 notes=float4(44.204,44.449,44.674,44.914);
    e.rise=dot(smoothstep(notes,notes+float4(.56,.62,.77,.81),t),float4(.18,.25,.31,.26));
    e.impact=smoothstep(downbeat,downbeat+.28,t);
    e.wet=1-smoothstep(downbeat+.27,settled,t);
    return e;
}

float FlutterDelay(float distance, float family)
{
    return .062*smoothstep(-18,154,distance)+.010*family;
}

// Reach past the stop, rebound to its near side, then take up the slack.
float SpringCatch(float fromImpact, float travel)
{
    return 1.24*smoothstep(-travel,0,fromImpact)
          -.43*smoothstep(0,.085,fromImpact)+.19*smoothstep(.085,.185,fromImpact);
}

float FlutterTurn(float age, float delay)
{
    float local=age-delay;
    float wind=-.14*smoothstep(0,.135,local)-.50*SpringCatch(local-.421,.175);
    float answer=.55*smoothstep(.674,.822,local)+.70*SpringCatch(local-1.103,.245);
    return (wind+answer)*(1-smoothstep(1.288,flutterDuration,age));
}

// Two modes of the same strip. Salt gathers where their sum crosses zero.
float PlateMode(float c, float across)
{
    return c*(1-3*across*across)-1.25*(2*c*c-1)*across;
}

float PlateCosine(float3 curve, float u)
{
    return (curve.z*u+curve.y)*u+curve.x;
}

struct Braid
{
    float2 riderAngles;
    float turn, beat, flow, release, gather, quiet, shell, winding, handoff;
};

// Integral of smoothstep. Subtracting two of these gives a rotation
// that accelerates from rest and arrives exactly two full turns later.
float BeatTravel(float beat,float first,float last)
{
    float u=saturate((beat-first)/(last-first));
    return (last-first)*u*u*u*(1-.5*u)+max(0,beat-last);
}

Braid ReadBraid(float t)
{
    Braid b;
    float p=_UdonAfterimageBeat.y;
    float beat=_UdonAfterimageBeat.x+p;
    // The recorded strength advances the front of the stroke. Its
    // displacement and derivative agree at either end of every beat.
    float beatAtRelease=64.+(flutterEnd-48.879)/(49.344-48.879);
    float pull=.105*_UdonAfterimageBeat.w*(1-cos(6.2831853*p))*smoothstep(beatAtRelease,65,beat);
    float travel=BeatTravel(beat+pull,beatAtRelease,66)-BeatTravel(beat+pull,96,104);
    b.beat=beat+pull-beatAtRelease;
    float progress=travel/(.5*(96+104-beatAtRelease-66));
    b.turn=12.5663706*progress;
    float exchange=smoothstep(75,81,beat)*(1-smoothstep(89,100,beat));
    // Unwrapped angles of the existing helices at the two cue stations,
    // 1112.14 m and 1574.28 m. Subtract two turns from the far pose so
    // forward travel and the turning scenery cannot cancel in the rider view.
    b.riderAngles=float2(10.18528,-8.42915)+progress*float2(13.22745,-12.52448);
    b.riderAngles+=1.0471976*exchange*float2(1,-1);
    b.winding=smoothstep(flutterEnd,50.738,t)*(1-smoothstep(64.703,braidReturn,t));
    b.flow=smoothstep(flutterEnd,49.809,t)*(1-smoothstep(63.774,braidReturn,t));
    b.release=smoothstep(flutterEnd,49.809,t)*(1-smoothstep(49.809,51.671,t));
    b.gather=smoothstep(72,76,beat)*(1-smoothstep(81,85,beat));
    b.quiet=smoothstep(88,96,beat);
    b.shell=smoothstep(flutterEnd,49.60,t)*(1-smoothstep(66.562,braidReturn,t));
    b.handoff=smoothstep(63.774,66.098,t);
    return b;
}

// Three lengths of jade and three of violet take alternate sides of each crossing.
// Both ends of adjacent spans evaluate the same score and the same transverse section.
float4 Strand(float s, float lane, Entrance cue, bool entering, float4 flutter,
              Braid braid, bool braiding,
              #ifdef WOVEN_MESH
              float4 stationary,float endTaper,
              #endif
              out float fill)
{
    float z=s-bronzeEnd;
    float time=_UdonAfterimageRide.x-42.74; // Phase origin of the full-size weave.
    float family=step(2.5,lane);
    float shuttle=lane-3*family;
    float breath=sin(time*.42-z*.011);
    float rest=smoothstep(60.5,63.77,_UdonAfterimageRide.x)*(1-smoothstep(67.49,70.6,_UdonAfterimageRide.x));
    #ifdef WOVEN_MESH
    float warp=stationary.x+.31*breath, weft=stationary.y+.36*sin(time*.32+z*.008);
    #else
    float warp=.055*z+1.06*sin(z*.012+.5)+.31*breath+.6;
    float weft=-.057*z-1.02*sin(z*.010-.4)+.36*sin(time*.32+z*.008)+1.47;
    #endif
    warp+=rest*.43;
    weft-=rest*.32;
    float fold=0,focus=0,handoff=0;
    UNITY_BRANCH if(braiding)
    {
        float ahead=s-_UdonAfterimageRide.y;
        handoff=braid.handoff*smoothstep(120,180,ahead);
        float reach=.032*ahead-.3926991*braid.beat;
        float deepWave=sin(reach);
        focus=braid.gather*(1-smoothstep(0,54,abs(ahead-46-12*deepWave)));
        float pick=braid.flow*(.21*deepWave+.44*focus);
        float2 legacy=float2(warp,weft);
        warp=lerp(warp-braid.turn,braid.riderAngles.x+.067*ahead,braid.winding)+pick;
        weft=lerp(weft+braid.turn,braid.riderAngles.y-.068*ahead,braid.winding)-pick;
        // The far river picks settle first. Match the unwrapped phase
        // of the returning helix as well as its position at the join.
        warp=lerp(warp,legacy.x-12.5663706,handoff);
        weft=lerp(weft,legacy.y+12.5663706,handoff);
        // Neighbouring strips catch the same fold at different times.
        // One longer wave turns the face over; its shoulder unfurls a beat later.
        float roll=.059*ahead-.7853982*braid.beat+1.65*shuttle+2.2*family+.42*deepWave;
        fold=sin(roll)*(.79+.21*cos(roll-.70));
    }
    float angle=lerp(warp,weft,family)+shuttle*2.0943951;
    float crossing=1.5*(warp-weft);
    float over=cos(crossing)*(1-2*family);
    #ifdef WOVEN_MESH
    float radial=2.60*over+stationary.z;
    #else
    float radial=2.60*over+1.02*sin(.018*z+.69*shuttle);
    #endif
    float rx=14.25+radial+1.9*rest;
    float ry=11.65+radial*.83+1.4*rest;
    float widthScale=1;
    float bankFlow=0, sideFlow=0;
    fill=1;
    if(entering)
    {
        float t=_UdonAfterimageRide.x, age=t-firstPickup;
        float hand=1-2*family;
        float wake=sin(.028*z-.67*age+2.12*family);
        float curl=sin(.052*z-1.02*age+.73*wake+1.34*family);
        angle+=hand*cue.wet*(.14*curl+.08*wake+.10*cue.swell);
        // At low pressure the paint runs along the two banks. The rising
        // phrase lifts the surface and lets its broad meanders spread out.
        float lift=-.25+.70*cue.rise+.14*wake;
        float shore=-hand*cos(angle+hand*lift);
        float gather=cue.wet*(.96-.17*cue.volume-.61*cue.rise);
        angle+=hand*gather*sin(angle+hand*lift);
        rx=lerp(rx,13.15+.77*wake,gather)+cue.wet*.52*curl;
        ry=lerp(ry,10.20+.56*curl,gather)+cue.wet*(.34*wake-.34);
        float level=.78-.70*cue.volume-.34*cue.rise-.13*cue.swell;
        float pool=(shore-level+(.19+.10*cue.swell)*curl+.075*wake)/.67;
        float body=cue.volume*(.46+.08*cue.rise+.065*wake+.09*cue.swell);

        // The downbeat reaches the wet bank first. The crest travels around
        // each band and down the route, filling the gaps between pools.
        float lag=.13*saturate((z-83)*.011)+.10*(.5-.5*shore)+.045*(.5+.5*wake);
        float crest=smoothstep(downbeat+lag,downbeat+lag+.39,t);
        float flood=lerp(.32*cue.impact,1,crest);
        fill=lerp(pool,1.30,flood);
        float pressure=lerp(.62*cue.impact,1,crest);
        widthScale=lerp(body,1,pressure);
        sideFlow=hand*(1-flood)*(.32*curl-.14*cue.swell);
        bankFlow=.36*gather+cue.wet*(.16*wake-.10*curl);
    }
    UNITY_BRANCH if(_UdonAfterimageRide.x>flutterStart && _UdonAfterimageRide.x<flutterEnd)
    {
        float d=s-flutterStation;
        float delay=FlutterDelay(d,family), age=_UdonAfterimageRide.x-flutterStart;
        float turn=FlutterTurn(age,delay), trailing=FlutterTurn(age,delay+.053);

        // The recorded vibration travels down all six bands. A weaker
        // returning wave leaves quiet and lively spots along each gold rim.
        float sn,cs; sincos(.097*d+.37*family+.24*shuttle,sn,cs);
        float outgoing=flutter.x*cs-flutter.y*sn;
        float returning=flutter.x*cs+flutter.y*sn;
        float ripple=.76*outgoing+.24*returning;
        float strain=turn-trailing, tension=abs(turn);
        angle+=turn*(.94+.15*cos(.034*d+.36*family))+.033*ripple;
        rx+=1.02*tension+.18*ripple;
        ry+=.068*ripple-.36*tension-.72*abs(strain)-.20*flutter.b;
        bankFlow+=(1-2*family)*(.37*trailing+.74*strain)+.087*(outgoing-.22*returning);
        widthScale*=1-.076*tension+.018*returning;
    }
    float sn,cs; sincos(angle,sn,cs);
    float2 centre=float2(rx*cs,5.05+ry*sn);
    float sway=1.28*sin(.015*z+time*.26);
    centre+=float2(sway,.37*cos(.017*z-time*.24));
    float2 tangent=normalize(float2(-rx*sn,ry*cs));
    float2 inward=float2(-tangent.y,tangent.x);
    float bank=.24*sin(.039*z+.8*shuttle+1.23*family-time*.31)+.095*over+bankFlow;
    #ifdef WOVEN_MESH
    float radius=stationary.w, ends=endTaper;
    #else
    float radius=(lerp(5.10,5.65,family)+1.06*sin(.022*z+shuttle*2+.7*family))*lerp(1.08,.84,step(1.5,shuttle));
    float ends=smoothstep(bronzeEnd,bronzeEnd+17,s)*(1-smoothstep(riverEnd-32,riverEnd,s));
    #endif
    radius+=.13*_UdonAfterimageBeat.z*_UdonAfterimageRide.w;
    float halfWidth=radius*max(.003*(entering?cue.impact:1),widthScale*ends);
    float2 across=normalize(tangent+inward*bank);
    centre+=across*(halfWidth*sideFlow);
    float2 edge=across*halfWidth;
    UNITY_BRANCH if(braiding)
    {
        // Work in an elliptical shell. Spend its radial room on a fold
        // between crossings, and on separating the sheets at a crossing.
        float w=halfWidth*(1+braid.flow*(.09*fold-.085*focus)+.085*braid.release);
        float aperture=w*.051;
        float sa,ca,sp,cp;
        sincos(aperture,sa,ca);
        sincos(3*aperture,sp,cp);
        float2 directionX=cs*ca+float2(1,-1)*sn*sa;
        float2 directionY=sn*ca+float2(-1,1)*cs*sa;
        float2 inner=12.75+3.55*smoothstep(-.52,.23,directionY)+.65*braid.quiet-.42*focus;
        // Both colours follow the same radial field at the same azimuth,
        // on opposite layers. Evaluate it at each hem: a wide sheet banks
        // into the next pick before its centre reaches the crossing.
        float2 layer=over*cp+float2(1,-1)*sin(crossing)*sp;
        layer*=1.52-.52*layer*layer;
        float2 free=1-layer*layer;
        float2 tilt=float2(-1,1)*((1-2*family)*fold+.32*braid.release);
        float2 level=.89*layer+free*(.21*braid.flow*tilt+.065*braid.release);
        float2 radii=lerp(inner,23.25,.5+.5*level);
        float2 x=directionX*radii,y=.79*directionY*radii;
        float2 wovenCentre=float2(.21*sway+.5*(x.x+x.y),6.73+.5*(y.x+y.y));
        float2 wovenEdge=.5*float2(x.y-x.x,y.y-y.x);
        float shell=braid.shell*(1-handoff);
        centre=lerp(centre,wovenCentre,shell);
        edge=lerp(edge,wovenEdge,shell);
        fill=.12*braid.flow*(1-handoff)*fold*(.52+.48*(1-over*over));
    }
    if(_UdonAfterimageRide.x>foldWord)
    {
        if(!braiding)fill=0;
        float birth=CloudBirth(s,lane,_UdonAfterimageRide.x);
        float swell=4*birth*(1-birth);
        edge*=1+.13*swell;
        fill+=swell*(.19+.090*sin(.17*s+lane));
    }
    return float4(centre,edge);
}

#endif

#ifndef AFTERIMAGE_SCULL_CURRENT
#define AFTERIMAGE_SCULL_CURRENT

float _UdonFirstScullTime;

// A single pressure front passes each point once. The tail outlives the load on the oar.
float PressureFront(float clock,float arrival,float width)
{
    float d=(clock-arrival)/width;
    return exp2(-3.3*d*d);
}

// Inputs are river metres and the boat's historical station, kick time, lane and speed.
// The head spreads from the two blades. Water remains at its station as the ferry advances.
half3 ScullWake(float x,float s,float t,float4 birth,half grain,half fine)
{
    float age=t-birth.y;
    // At the recorded quarter-note cadence, each deposit fades before its slot is reused.
    bool firstDrive=abs(birth.y-_UdonFirstScullTime)<.001;
    if(age<(firstDrive ? 0 : -.040) || age>.85) return 0;
    float life=(firstDrive ? 1 : smoothstep(-.040,.003,age))*(1-smoothstep(.295,.85,age));
    float seconds=max(age,0);
    float across=x-birth.z, lateral=abs(across);
    float spread=3.34+1.50*seconds;
    float back=birth.x-s;
    // The launch points lie at the submerged blade centres on the crest. A fraction
    // of hull velocity is shed into the current and dies away in the fixed river frame.
    float carried=birth.w*.68*seconds/(1+.88*seconds);
    float front=.30-carried+1.35*seconds+(.13+.052*seconds)*(across*across-11.16)-.24*fine;
    float dist=back-front;
    float span=1-smoothstep(spread+.40,spread+1.42,lateral);
    float crest=PressureFront(dist,0,.54+seconds*.51);
    float length=2.0+7.8*seconds;
    float interior=smoothstep(-.92,.37,dist)*(1-smoothstep(.55,length,dist));
    float q=lateral/(spread+.55);
    float bent=q+(.028+.029*seconds)*sin(.87*dist-3.4*q-5.1*seconds)+.079*(grain-.46);
    float blade=exp2(-6.1*abs(bent-.77));
    float veins=.5+.5*cos(37*bent-.62*dist+2.2*grain);
    float tear=smoothstep(.17,.65,fine+.21*sin(1.24*dist+12*q));
    float pool=(.16+.84*blade)*interior;
    half3 amber=half3(1,.57,.075), turquoise=half3(.026,.76,.96);
    float split=smoothstep(.14,.635,seconds);
    crest*=lerp(1,.24+.76*tear,split);
    float aftercrest=PressureFront(dist,.83+seconds*1.45,.23+.25*seconds);
    half3 head=lerp(amber,turquoise,smoothstep(.53,.85,q))*
        (crest*(.52+.70*tear)) + half3(.53,.35,.13)*crest*crest*blade;
    half3 stream=lerp(turquoise,amber,smoothstep(.58,.91,veins))*
        pool*(.23+1.65*veins*veins)*(.22+.84*tear);
    stream+=aftercrest*blade*(.20+.76*tear)*turquoise;
    if(firstDrive)
    {
        // Charge this deposit once. Its station and age stay with it when it moves
        // to the previous-stroke slot, so the second drive cannot relaunch it.
        float launch=1-smoothstep(.16,.77,age);
        float contact=PressureFront(lateral,spread,.43+.54*seconds);
        head*=1+launch*(.64+.62*contact);
        head+=half3(.91,.80,.39)*contact*crest*(1-smoothstep(.025,.15,age));
        stream*=1+1.14*launch;
        // A short fork at each blade stretches sternward out of the same moving ridge.
        float aft=saturate(dist/(1.45+5.5*seconds));
        float cut=smoothstep(-.12,.10,dist)*(1-smoothstep(.55,1,aft))*(1-smoothstep(.032,.18,age));
        stream+=cut*(amber*PressureFront(lateral,spread+.54*aft,.13-.055*aft)
            +turquoise*PressureFront(lateral,spread-.37*aft,.11-.047*aft));
    }
    return (head+stream)*(life*span);
}
#endif

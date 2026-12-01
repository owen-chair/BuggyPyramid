#ifndef PYRAMID_LAST_THREAD
#define PYRAMID_LAST_THREAD
// Coordinates are in the original two-metre pose space. Both the skinned enamel
// and the ribbons use the same part of the same winding to time detachment.
float4 _UdonLastMark, _UdonLastRight;
float3 LastThreadSpace(float3 world)
{
    float3 v=world-_UdonLastMark.xyz, right=_UdonLastRight.xyz;
    return float3(dot(v,right),v.y*_UdonLastRight.w,dot(v,cross(right,float3(0,1,0))));
}
float LastThreadCoil(float3 p)
{
    float x=abs(p.x);
    float limb=smoothstep(.16,.40,x)*smoothstep(1.19,1.47,p.y);
    float trunk=p.y*34.0+8.3*p.x+5.4*sin(6.1*p.x+4.4*p.z+1.3*p.y)+6.2*p.z;
    float arm=x*47.0+12.2*p.y+13.1*p.z+1.8*sin(8*p.y+3*p.z);
    return .5+.5*sin(lerp(trunk,arm,limb));
}
float LastThreadPeel(float3 p)
{
    float x=abs(p.x);
    float neck=smoothstep(1.41,1.78,p.y);
    float trunk=lerp(1.30,.60,smoothstep(.12,1.43,p.y));
    float headdress=.94-.35*smoothstep(1.65,2.02,p.y)-.12*smoothstep(.056,.17,x);
    trunk=lerp(trunk,headdress,neck);
    float arm=1-smoothstep(.11,.72,x);
    float armWeight=smoothstep(.12,.39,x)*smoothstep(1.18,1.43,p.y);
    float when=lerp(trunk,.55*arm,armWeight);
    return max(0,when+.025*sin(4.4*p.x+3.9*p.y-2.1*p.z)-.019);
}
void UnwindEnamel(float3 p,float age,half key,inout half3 paint,inout half3 emit)
{
    float coil=LastThreadCoil(p),onset=LastThreadPeel(p);
    float trace=smoothstep(.77,.995,coil);
    float prep=smoothstep(-2.72,-.12,age);
    emit+=half3(.005,.062,.17)*trace*prep;
    if(age<0)return;
    float since=age-onset;
    // The valleys between windings open first, leaving progressively narrower threads.
    float edge=onset+.34*coil+.052*sin(20*p.y+13*p.z)*coil-age;
    clip(edge);
    float blue=smoothstep(-.19,.19,since);
    float rim=1-smoothstep(0,.090,edge);
    half3 glaze=lerp(half3(.012,.048,.245),half3(.065,.35,.81),saturate(.5+.46*key));
    paint=lerp(paint,glaze,blue*.93);
    emit=lerp(emit,half3(.012,.072,.38)+half3(.045,.28,.73)*trace,blue);
    emit+=rim*half3(.14,.58,1.15);
}
#endif


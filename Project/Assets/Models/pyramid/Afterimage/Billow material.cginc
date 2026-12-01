#ifndef AFTERIMAGE_BILLOW_MATERIAL
#define AFTERIMAGE_BILLOW_MATERIAL
#include "Cloud current.cginc"

// This broad key is fixed in the ride frame. Both the cast-light bake and
// the visible material illuminate the same side of a turning billow.
static const float3 billowKey = float3(-.41981,.81963,-.38983);

float3 BillowUVW(float3 q, float variant, float seed, float t, out float2 turn)
{
    turn=float2(1,0);
    if(variant>.25)
    {
        float r2=dot(q.xy,q.xy);
        float bend=.24*sin(.61*(t-blueWord)-3.9*r2)*(1-saturate(r2));
        sincos(bend,turn.y,turn.x);
        q.xy=EddyFlow(q.xy,t);
    }
    else
    {
        float bend=(1-saturate(dot(q,q)))*(.14*sin(.78*t+seed*8+2.6*q.z)+.10*q.z);
        sincos(bend,turn.y,turn.x);
        q.xy=float2(turn.x*q.x-turn.y*q.y,turn.y*q.x+turn.x*q.y);
        q.xz*=float2(seed>.53?-1:1,seed>.29?1:-1);
    }
    // The two shapes occupy the lower half in Y, directional transport the
    // upper half. All four fields have an empty guard around their density.
    float3 uv=clamp(.5+.5*q,.5/80.,1-.5/80.);
    uv.xy=.5*uv.xy+float2(variant>.25?.5:0,0);
    return uv;
}
#endif

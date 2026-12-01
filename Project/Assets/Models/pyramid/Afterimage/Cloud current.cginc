#ifndef AFTERIMAGE_CLOUD_CURRENT
#define AFTERIMAGE_CLOUD_CURRENT

// Positions are metres across the route and metres along it. The same material
// coordinates run through the loft, the airborne scroll and the painted river.
static const float foldWord = 65.460, twoWord = 67.185, blueWord = 69.305;
static const float againstWord = 70.451, secondBlue = 70.947, slowlyWord = 74.760;
static const float colourWord = 77.652, staysWord = 78.266, cloudEnd = staysWord;
static const float waterLevel = -1.62;

float CloudBirth(float s, float lane, float t)
{
    float ripple = .48*sin(.047*s + lane*1.78) + .23*sin(.108*s - lane*.93);
    float delay = .62 + .83*ripple;
    return smoothstep(foldWord + delay*.55, blueWord - .68 + delay*.40, t);
}

float EddyAngle(float t)
{
    return -.38 + .52*(t-blueWord) + .17*sin(.91*(t-blueWord));
}

float2 EddyCentre(float t, float station)
{
    float age=t-blueWord;
    return float2(10.9 + 1.1*sin(.51*age) + .9*smoothstep(slowlyWord,staysWord,t),
                  station + 25.5 + 2.8*smoothstep(slowlyWord,cloudEnd,t) + 1.8*sin(.65*age));
}

float2 EddyRadii(float t)
{
    return lerp(float2(8.0,8.8),float2(7.6,12.6),smoothstep(slowlyWord,cloudEnd,t));
}

float2 TurnCurrent(float2 p, float a)
{
    float sn,cs;
    sincos(a,sn,cs);
    return float2(cs*p.x-sn*p.y,sn*p.x+cs*p.y);
}

// The displacement is identical in the aerial scroll and its water footprint.
float2 EddyFlow(float2 p, float t)
{
    float r2=dot(p,p);
    p=TurnCurrent(p,.24*sin(.61*(t-blueWord)-3.9*r2)*(1-saturate(r2)));
    return p + .019*float2(sin(7*p.y+1.24*t),cos(8*p.x-.97*t))*(1-saturate(r2));
}

float CurrentSignal(float phase, float t)
{
    return .5+.5*cos(phase-1.95*(t-blueWord));
}

float ScrollLight(float along, float t)
{
    float pulse=.5+.5*cos(7.2*along-2.25*(t-blueWord));
    return pulse*pulse;
}
#endif

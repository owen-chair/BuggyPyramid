#ifndef AFTERIMAGE_FLIGHT_COVERAGE
#define AFTERIMAGE_FLIGHT_COVERAGE
float _UdonFerryDissolve;
// Stable ordered coverage keeps the receding objects' existing lighting and depth.
void FerryCoverage(float2 pixel,float amount)
{
    float2 p=floor(pixel);
    float2 bit=fmod(p,2), high=fmod(floor(p*.5),2);
    float cell=4*(2*bit.x+3*bit.y-4*bit.x*bit.y)+(2*high.x+3*high.y-4*high.x*high.y);
    clip((cell+.5)/16.-amount);
}
#endif

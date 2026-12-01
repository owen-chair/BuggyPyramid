#ifndef AFTERIMAGE_SLIP_FIRE
#define AFTERIMAGE_SLIP_FIRE
half3 SlipFire(half3 grain, half age, half seed)
{
    half fizz = frac(grain.g*3.5h + age*7.1h + seed);
    half hot = smoothstep(.10h,.58h,grain.g) * (.43h+.57h*(1-abs(2*fizz-1)));
    half3 brass = lerp(half3(1,.28h,.018h),half3(1.52h,.87h,.19h),hot);
    half3 flash = lerp(brass,half3(.12h,1.03h,1.24h),smoothstep(.67h,.75h,grain.b));
    return flash*(.34h+.93h*hot);
}
#endif

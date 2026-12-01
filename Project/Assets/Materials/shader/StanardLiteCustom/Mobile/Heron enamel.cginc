#ifndef AFTERIMAGE_HERON_ENAMEL
#define AFTERIMAGE_HERON_ENAMEL
// Swatches from the registered heron mesh, decoded to the project's working space by the baker.
half4 _HeronTeal, _HeronTurquoise, _HeronPale, _HeronIvory, _HeronGold;
float4 _UdonAfterimageRide, _UdonAfterimageBeat;
float _UdonFirstScullTime;
#include "Assets/Models/pyramid/Afterimage/Last thread.cginc"

void GildStandingAnubis(half3 original, half3 n, float3 threadPoint, inout half3 albedo, inout half3 emission)
{
    #ifdef UNITY_COLORSPACE_GAMMA
        half3 paint=original;
    #else
        half3 paint=LinearToGammaSpace(max(0,original));
    #endif
    half value=dot(paint,half3(.24,.62,.14));
    half trim=smoothstep(.055h,.205h,paint.r-paint.b)*smoothstep(.23h,.53h,paint.r);
    half carving=smoothstep(.12h,.43h,value);
    // A broad shoulder light, a cooler fill from below and the original relief in the lacquer.
    half key=dot(n,half3(-.46h,.73h,.50h));
    half form=saturate(.25h+.52h*carving+.32h*key);
    half3 stone=lerp(_HeronTeal.rgb*.52h,_HeronTurquoise.rgb,smoothstep(.045h,.61h,form));
    stone=lerp(stone,_HeronPale.rgb,smoothstep(.39h,.80h,form));
    half pearl=smoothstep(.61h,.91h,form);
    stone=lerp(stone,_HeronIvory.rgb,.85h*pearl);
    // Keep eye sockets, nostrils, engraved lines and occluded cloth folds.
    stone*=lerp(.13h,1.07h,smoothstep(.026h,.265h,value));
    half3 metal=lerp(original,_HeronGold.rgb,.42h+.17h*saturate(key));
    half3 surface=lerp(stone,metal,trim);
    float age=max(0,_UdonAfterimageRide.x-_UdonFirstScullTime);
    half transfer=.72h+.28h*smoothstep(0,.084,age);
    half impact=1-smoothstep(.022,.34,age);
    half beat=sqrt(saturate(_UdonAfterimageBeat.z));
    half shine=smoothstep(.14h,.96h,form);
    albedo=lerp(original,surface*(1+beat*(.15h+.19h*shine)),transfer);
    half3 gleam=lerp(lerp(_HeronTurquoise.rgb,_HeronIvory.rgb,pearl*.58h),_HeronGold.rgb,trim);
    emission+=surface*(.12h+.12h*shine)+gleam*(.24h+.76h*shine)*(.42h*beat+.69h*impact)
        *lerp(.19h,1,smoothstep(.047h,.24h,value));
    float lastAge=_UdonAfterimageRide.x-_UdonLastMark.w;
    if(_UdonLastMark.w>0 && lastAge>-2.72)
        UnwindEnamel(threadPoint,lastAge,key,albedo,emission);
}
#endif

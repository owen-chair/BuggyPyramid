#include "Slipstream fire.cginc"
// The amplitude is uniform across the skin. Read the recorded weave note at
// vertices during the entrance and leave the mask lookup to the fragment.
sampler2D _SlipMask, _FlutterScore;
half _SlipSeed;
float4 _UdonAnubisOrigin, _UdonAnubisForward, _UdonDuetFlight;

half4 SlipPosition(float4 vertex, float3 normal)
{
    float3 relative = mul(unity_ObjectToWorld, vertex).xyz - _UdonAnubisOrigin.xyz;
    float age = _UdonAnubisOrigin.w;
    half4 note = tex2Dlod(_FlutterScore,float4((.5 + 255*saturate(age/1.5))/256,.5,0,0));
    half envelope = smoothstep(0,.075,age) * (1-smoothstep(1.34,1.5,age));
    half vibration = envelope * (1-.36h*smoothstep(.78,1.34,age)) * (.29h + .74h*note.b + .15h*note.a);
    half light = saturate(.50h + .50h*dot(UnityObjectToWorldNormal(normal),half3(-.46h,.77h,.44h)));
    return half4(float2(relative.y, dot(relative, _UdonAnubisForward.xyz)) * _UdonDuetFlight.w, vibration, light);
}

half3 FormAnubis(float2 uv, half4 position, half3 albedo)
{
    float age = _UdonAnubisOrigin.w;
    clip(age);
    half3 grain = tex2D(_SlipMask, uv * .93 + float2(.73,.41) * _SlipSeed).rgb;
    // The authored albedo identifies metal even on the stone atlas. Only a few
    // ear tips and bright fittings strike ahead of the major islands of stone.
    half metal = smoothstep(.19h,.48h,(albedo.r-albedo.b) / max(.018h,albedo.r));
    half ears = smoothstep(1.55h,1.82h,position.x);
    half field = .13h + .79h*grain.r - .19h*metal - .12h*ears
                 - .31h*clamp(position.y,-.65h,.65h);
    half front = .14h + .61h*smoothstep(0,.455,age) + .39h*smoothstep(.46,1.08,age);
    half inside = front - field;
    clip(inside);
    half edge = 1 - smoothstep(.005h,.057h,inside);
    // Briefly carry the last warm light onto collar, belt and wrist fittings.
    half glint = smoothstep(.91h,1.103h,age)*(1-smoothstep(1.103h,1.30h,age));
    // Warm the whole sculpt, retaining amber shadow on the turned-away planes.
    half relief = smoothstep(.10h,.93h,position.w);
    half etching = .67h + .33h*saturate(2.4h*sqrt(max(0,albedo.r)));
    half3 gold = lerp(half3(.15h,.032h,.003h),half3(.90h,.345h,.026h),relief);
    gold += half3(.62h,.43h,.12h)*smoothstep(.65h,.95h,position.w);
    gold *= etching;
    return gold*position.z*(1-edge) + edge*SlipFire(grain,age,_SlipSeed) + half3(.50h,.24h,.025h)*glint*metal*smoothstep(.26h,.63h,grain.g);
}

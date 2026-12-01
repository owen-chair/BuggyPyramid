// The same coverage opens real holes in both the opaque and camera depth passes.
float3 CloudCoverage(float hitStation,float lane,float v)
{
    float birth=CloudBirth(hitStation,lane,_UdonAfterimageRide.x);
    float fibre=.5+.25*sin(hitStation*.23+v*7+lane)+.25*sin(v*19-hitStation*.09);
    // Cut rounded openings along the moving fold. Sample a continuous
    // turning section of the same bank that rises through the loom.
    float station=hitStation*.173+lane*1.94-_UdonAfterimageRide.x*.54;
    #ifdef WOVEN_MESH
        // All the possible 3D queries lie on this two-parameter winding.
        // Red holds the optical loss including the sine; green holds transmission.
        float2 sampleUV=float2((.5+127*v)/128,station*.1591549431);
        half2 crown=tex2Dlod(_WovenCrown,float4(sampleUV,0,0)).rg;
        float loss=crown.x;
    #else
    float sn,cs; sincos(station,sn,cs);
    float3 cut=float3((v-.5)*1.58,.21+.46*sn,.35*cs+.12*(2*v-1));
    half4 crown=tex3Dlod(_Vapour,float4(.25+.25*cut.x,.25+.25*cut.y,.5+.5*cut.z,0));
    float loss=.24+.35*crown.r+.12*sn;
    #endif
    float opening=smoothstep(.12,.60,birth);
    float remaining=.94-1.43*birth+.23*fibre-.12*abs(2*v-1)
                    -opening*loss;
    if(remaining<0)discard;
    return float3(birth,remaining,crown.g);
}

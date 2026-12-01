#ifndef AFTERIMAGE_STANDING_DANCE
#define AFTERIMAGE_STANDING_DANCE
sampler2D _DanceMap;
float4 _DanceMap_TexelSize;
float4 _DanceSpan;   // first pose time, inverse duration, first station, cruise speed
float4 _RoadSpan;    // first road station, inverse metre range, initial tangent x/z
float4 _UdonAfterimageRide, _UdonAfterimageBeat;
float4 _UdonStandingRoad; // formation across/along, last scored kick time, field intensity
float _UdonFirstScullTime;
float MapColumn(float u){return .5*_DanceMap_TexelSize.x+saturate(u)*(1-_DanceMap_TexelSize.x);}
float4 DanceAnchor(float t,float row)
{
    float pages=_DanceMap_TexelSize.w/16;
    float pos=saturate((t-_DanceSpan.x)*_DanceSpan.y)*pages;
    float page=min(floor(pos),pages-1);
    return tex2Dlod(_DanceMap,float4(MapColumn(pos-page),(16*page+row+.5)*_DanceMap_TexelSize.y,0,0));
}
float4 RoadFrame(float station)
{
    return tex2Dlod(_DanceMap,float4(MapColumn((station-_RoadSpan.x)*_RoadSpan.y),15.5*_DanceMap_TexelSize.y,0,0));
}
float2 RoadRight(float2 f){return float2(f.y,-f.x);}
#endif

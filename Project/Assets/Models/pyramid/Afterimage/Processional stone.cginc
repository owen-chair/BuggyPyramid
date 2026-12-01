#ifndef AFTERIMAGE_PROCESSIONAL_STONE_INCLUDED
#define AFTERIMAGE_PROCESSIONAL_STONE_INCLUDED

// One lapis flight climbs through a pier. Its tread and inlay pattern emerges
// from the next socket when the buggy draws level with that span, 83 m later.
float PortalStairLevel(float q, bool inverted)
{
    if (inverted)
        return 22.0 - 2.0 * smoothstep(3.0, 13.0, q) + 4.0 * smoothstep(7.0, 13.0, q);
    float remaining = max(21.0 - q, 0.0);
    float landing = min(remaining, 2.0);
    return 12.0 - .99 * (max(remaining - 2.0, 0.0) + .25 * landing * landing);
}

float3 PortalTreadAt(float4 cut, float course, bool inverted, out float exposure)
{
    float p = course + cut.x;
    float longitudinal, sideways;
    if (inverted)
    {
        exposure = smoothstep(1.0, 2.5, p) * (1.0 - smoothstep(13.0, 15.0, p));
        longitudinal = 2.50 * (clamp(p, 1.0, 15.0) - 3.0);
        sideways = cut.z * exposure + 15.0 * smoothstep(3.0, 13.0, p);
    }
    else
    {
        exposure = smoothstep(1.0, 3.8, p) * (1.0 - smoothstep(21.0, 23.7, p));
        longitudinal = 2.45 * (clamp(p, 1.0, 23.7) - 21.0);
        // The first flight follows the outside of the measured 77 m turn.
        // Each edge of a broad tread describes its own concentric circle.
        float span = cut.z * exposure;
        float radius = 94.0 - span;
        float bendSin, bendCos;
        sincos(longitudinal / 77.0, bendSin, bendCos);
        sideways = span + radius * (1.0 - bendCos);
        longitudinal = radius * bendSin;
    }
    float cutHeight = PortalStairLevel(course + cut.y, inverted) + cut.w;
    if (cut.x == 0.0 && cut.y > -0.5 && abs(cut.w) < 0.1)
    {
        float bottom = PortalStairLevel(course - 1.0, inverted) + (inverted ? 1.04 : 0.0);
        float top = PortalStairLevel(course, inverted);
        float nose = top + sign(cut.w) * min(abs(cut.w), 0.5 * abs(top - bottom));
        cutHeight = lerp(nose, bottom, -cut.y);
    }
    float y = lerp(PortalStairLevel(p, inverted), cutHeight, exposure);
    return float3(sideways, y, longitudinal);
}

void AdvancePortalTread(float4 cut, float key, float4 face, float seconds, inout float3 positionOS,
                        inout float2 slab, out half3 pigment, out half gilding)
{
    float slot = floor(key);
    bool inverted = slot >= 32.0;
    slot -= inverted ? 32.0 : 0.0;
    float clock = (seconds - 41.0) * 1.05 - (inverted ? 3.486 : 0.0);
    float exposure;
    float3 rest = PortalTreadAt(cut, slot, inverted, exposure);
    float3 move = PortalTreadAt(cut, slot + frac(clock), inverted, exposure) - rest;
    float sn, cs;
    sincos(6.283185307 * frac(key), sn, cs);
    positionOS += float3(sn * move.z + cs * move.x, move.y, cs * move.z - sn * move.x);

    // Physical identity carries both the mineral veins and the narrow gold
    // strip across mesh/bay handoffs. Eighteen courses link the two mouths.
    float identity = slot - floor(clock) + (inverted ? 18.0 : 0.0);
    slab += float2(.327, .183) * (12.0 * frac(identity / 12.0));
    gilding = face.a * (1.0h - step(.125, frac(identity * .25)));
    pigment = face.rgb * exposure;
}

// The older outer course passes behind the deep stone shoulders around this
// bend. The closest edges keep their pigment as the distant ribs fall into shade.
half PortalShadow(float3 pointOS, float seconds, float distanceToEye)
{
    float passage = smoothstep(51.5,57.8,seconds) * (1.0 - smoothstep(68.1,73.0,seconds));
    float reach = smoothstep(125.0,185.0,pointOS.z) * (1.0 - smoothstep(-890.0,-785.0,pointOS.x));
    return passage * reach * lerp(.39h,.89h,smoothstep(26.0,88.0,distanceToEye));
}

// Inside the lapis span the high, inward fold of the cloth passes under
// the soffit. Leave its low foreground banks and the travelling colour visible.
half LintelShade(float3 p, float station, float travelled)
{
    float underSpan = smoothstep(1452.0,1488.0,station) * (1.0 - smoothstep(1606.0,1639.0,station));
    float across = 1.0 - smoothstep(3.25,6.35,abs(p.z - 266.0));
    float highFold = smoothstep(3.2,5.7,p.y) * (1.0 - smoothstep(11.0,14.5,p.y));
    float forward = smoothstep(8.5,15.5,station - travelled);
    return .94h * underSpan * across * highFold * forward;
}

// The stored pose is the held alignment. Displacements go from the nested
// profile to its open pose, in the same object space as the original bay.
void AlignPortal(float4 displacement, float seconds, inout float3 position)
{
    float open = 1.0 - smoothstep(57.80, 63.774, seconds)
                     + smoothstep(67.492, 70.30, seconds);
    position += open * displacement.xyz;
}

half3 PortalMineral(float index)
{
    if (index < .5) return half3(.135h,.229h,.68h);
    if (index < 1.5) return half3(.84h,.255h,.106h);
    if (index < 2.5) return half3(.070h,.62h,.38h);
    return half3(.54h,.18h,.57h);
}

half3 PolishedPortal(sampler2D atlas, float2 slab, float mineral, half3 light,
                     half veins, half gold, float3 toEye)
{
    // Let the cut faces carry the large-scale form. A single filtered atlas
    // sample adds the mineral bands; the darkest returns keep their value.
    bool gallery = mineral > 7.5;
    bool entrance = mineral > 3.5;
    mineral = floor(mineral + .5) - (gallery ? 8.0 : (entrance ? 4.0 : 0.0));
    float2 repeated = frac(.5 * slab) * 2.0;
    float2 local = 1.0 - abs(repeated - 1.0);
    float2 direction = 1.0 - 2.0 * step(1.0,repeated);
    float2 tile = float2(fmod(mineral,2.0), 1.0 - floor(.5 * mineral)) * .5;
    half3 sampleStone = tex2Dgrad(atlas,tile + .009 + .482 * local,
                                  .482 * direction * ddx(slab), .482 * direction * ddy(slab)).rgb;
    half3 base = PortalMineral(mineral);
    half burnish = step(.68h,veins);
    half grainWeight = lerp(saturate(1.19h * veins),.30h,burnish);
    half3 stone = lerp(base,min(1.0h,sampleStone * 1.18h),grainWeight);
    stone = lerp(stone,lerp(base,half3(1.0h,.78h,.66h),.58h),burnish);
    float3 plane = cross(ddy(toEye),ddx(toEye));
    half3 n = (half3)(plane * rsqrt(max(dot(plane,plane),1.e-24)));
    half3 view = normalize(toEye);
    half facing = abs(dot(n,view));
    half edge = 1.0h - facing;
    half3 reflection = reflect(-view,n);
    half glint = saturate(dot(reflection,half3(-.40h,.76h,-.51h)));
    glint *= glint; glint *= glint; glint *= glint;
    half3 polish = (.055h * edge * edge + .085h * glint) * lerp(base,half3(.88h,.90h,.85h),.46h);
    half3 inlay = lerp(half3(.65h,.39h,.135h),half3(.96h,.79h,.42h),.30h + .70h * glint);
    if (gallery)
    {
        // The broad face, its bevel and the deep reveal use the same mineral chart.
        // Two large reflected light sources describe the polish in the black gallery.
        half3 face = dot(n,view) >= 0.0h ? n : -n;
        half key = saturate(dot(face,half3(.54h,.72h,-.43h)));
        half bounce = saturate(dot(face,half3(-.57h,.36h,.73h)));
        half3 colour = lerp(base * .71h, sampleStone * 1.24h, .83h + .09h * veins);
        half warm = step(.5h,mineral) * (1.0h - step(1.5h,mineral));
        colour += warm * sampleStone.r * half3(.008h,.066h,.023h);
        half3 filter = mineral < .5 ? half3(.85h,.93h,1.13h) : mineral < 1.5 ? half3(1.16h,.85h,.79h)
                    : mineral < 2.5 ? half3(.79h,1.08h,1.03h) : half3(1.12h,.90h,1.09h);
        half3 sky = lerp(colour,half3(.86h,.92h,1.0h),.43h);
        half3 gem = colour * filter * (.70h + .48h * key + .19h * bounce)
                  + sky * (.009h + .087h * edge * edge + .21h * glint * veins);
        half brushed = dot(sampleStone,half3(.24h,.51h,.25h));
        half3 brass = lerp(half3(.64h,.35h,.105h),half3(1.0h,.81h,.43h),
                           saturate(.35h + .28h * key + .21h * brushed + .40h * glint));
        return light * lerp(gem,brass,gold);
    }
    if (entrance)
    {
        // A single atlas sample carries the large green bands, the lapis flecks
        // and the iron fractures through each cut. The bevels catch a broad
        // reflection while the deep returns retain their baked face values.
        half3 quarry = lerp(base, sampleStone * 1.39h, .55h + .37h * saturate(veins));
        half3 visibleNormal = dot(n,view) >= 0.0h ? n : -n;
        half window = saturate(dot(visibleNormal, half3(.55h,.73h,-.40h)));
        half polishWeight = smoothstep(.46h,.86h,veins);
        half3 sky = lerp(base, half3(.82h,.89h,.98h), .46h);
        half3 reflectionTint = sky * (.020h + .105h * glint + .05h * edge * edge);
        half3 solid = quarry * (.87h + .47h * window) + reflectionTint * (.42h + polishWeight);
        return light * lerp(solid, inlay * (.87h + .38h * window), gold);
    }
    return light * lerp(stone + polish,inlay,gold);
}

// The displacement is expressed in the bay's object space. Each cut shares
// a pose curve with its neighbouring stones, sampled on the recording clock.
float ChamberPose(float cue, float seconds)
{
    if (cue < .5) return smoothstep(41.886,45.614,seconds);
    if (cue < 1.5) return smoothstep(45.614,49.344,seconds);
    if (cue < 2.5) return smoothstep(49.344,53.067,seconds);
    if (cue < 3.5) return smoothstep(69.352,73.073,seconds);
    if (cue < 4.5) return smoothstep(73.538,77.258,seconds);
    return smoothstep(75.398,79.119,seconds);
}

// The moving ribs keep their mineral colour at the edge of the driver's
// view. Distant ribs take the shadow of the carved structures along each bank.
half ChamberRibShadow(float seconds, float eyeDistance)
{
    half approach = smoothstep(40.8,43.9,seconds) * (1.0 - smoothstep(53.9,57.8,seconds));
    half river = smoothstep(67.492,70.8,seconds) * (1.0 - smoothstep(76.4,79.1,seconds));
    return max(approach,river) * lerp(.41h,.91h,smoothstep(28.0,106.0,eyeDistance));
}

#endif

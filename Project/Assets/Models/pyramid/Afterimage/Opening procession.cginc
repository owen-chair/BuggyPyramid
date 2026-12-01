#ifndef AFTERIMAGE_OPENING_PROCESSION_INCLUDED
#define AFTERIMAGE_OPENING_PROCESSION_INCLUDED

// Shared with Udon effects. Index, fractional beat, kick envelope, recorded kick strength.
float4 _UdonAfterimageBeat;
#include "Celestial figures.cginc"

UNITY_DECLARE_TEX2D(_VocalContour);

// The leading edge of a syllable starts 16 metres ahead of the rider. Both sides
// read the singer at progressively earlier times as the wave travels away from it.
float2 RibbonVocalOffset(float metres, float4 ride, float lane, float side, bool openingStripe)
{
    float distance = abs(metres - ride.y - 16.0);
    if (distance >= 68.0) return 0;
    // Round the crest at the emission point as it splits into two travelling waves.
    float waveDistance = distance < 6.0 ? distance * distance / 12.0 : distance - 3.0;
    float seconds = max(0.0, ride.x - waveDistance / 52.0 - lane * .034);
    float frame = seconds * 64.0;
    // Rows share one boundary sample so hardware filtering works across each join.
    float row = floor(frame / 1023.0);
    float2 uv = float2((frame - row * 1023.0 + .5) / 1024.0, (row + .5) / 16.0);
    float4 voice = UNITY_SAMPLE_TEX2D_LOD(_VocalContour, uv, 0);
    if (voice.r < .001) return 0;

    // The lower rows store travel in metres for each strip at two-metre intervals.
    // The hem and cloth read the same allowance, including at a section boundary.
    uv = float2((metres * .5 + .5) / 1024.0, (8.5 + lane) / 16.0);
    float4 clearance = UNITY_SAMPLE_TEX2D_LOD(_VocalContour, uv, 0);
    float2 banks = openingStripe ? clearance.rg : clearance.ba;
    float travel = 2.0 * (side < 0 ? banks.x : banks.y);
    float reach = 1.0 - smoothstep(8.0, 68.0, distance);
    float2 contour = (voice.gb * 255.0 - 128.0) / 127.0;
    float across = side * (.31 * contour.y + .12 * voice.r);
    float up = .86 * contour.x + .09 * voice.r + .05 * voice.a;
    return float2(across, up) * (reach * travel);
}


// Ribbons and their hems share a rest spine. The last stretch uses the same
// kick score on closed flecks of pigment. The leading flecks gather into the
// first six hems, and the last ones unwind over the riverbanks.
void MoveRibbon(float4 part, float2 uv, float metres, float4 ride, inout float3 position, inout half3 pigment)
{
    float4 score = _UdonAfterimageBeat;
    if (ride.w < .5) return;

    float id = abs(part.x);
    bool fleck = id >= 152;
    bool leadingFleck = fleck && id < 160;
    bool openingStripe = id < 20 || leadingFleck;
    bool hem = openingStripe ? id >= 16 : (id >= 136 && id < 152);
    float lane = openingStripe ? fmod(id, 4) : fmod(id, 8);
    float side = sign(part.x);
    float heading = fleck ? uv.y : part.w;
    float headingSin, headingCos;
    sincos(heading, headingSin, headingCos);
    float2 vocal = RibbonVocalOffset(metres, ride, lane, side, openingStripe);
    // The small grains under the first wheel move gently with the voice. They
    // take the full contour of their own hem as they reach the cloth.
    if (leadingFleck)
        vocal *= lerp(.33, 1.0, smoothstep(315.0, 339.0, metres));
    position += float3(vocal.x * headingCos, vocal.y, -vocal.x * headingSin);

    if (openingStripe && ride.x < 20.0)
    {
        float stagger = lane * .11 + (side > 0 ? .10 : 0);
        if (leadingFleck)
        {
            float seed = uv.x;
            float along = saturate((metres - 267.0) / 107.0);
            float first = 12.8 + 2.08 * along + stagger + .42 * seed;
            float appear = smoothstep(first, first + 1.35, ride.x);
            float loose = 1 - smoothstep(first + .55, first + 3.1, ride.x);
            float drift = loose * (.30 + .47 * seed);
            position += (appear - 1) * part.yzw;
            position += float3(side * headingCos * drift, loose * (.38 + .68 * seed),
                               -side * headingSin * drift);
            part.yzw *= appear;
            pigment *= appear;
        }
        else
        {
            // The first thread opens nearest the rider. Successive sections and
            // their gilded edges unfurl together down the aisle of wheels.
            float first = 15.75 + 2.20 * saturate((metres - 337.5) / 136.0) + stagger;
            float width = smoothstep(first, first + 1.48, ride.x);
            float2 fold = (width - 1) * part.yz;
            position += float3(fold.x * headingCos, fold.y, -fold.x * headingSin);
            part.yz *= width;
            pigment *= width;
        }
    }
    if (score.x < 0) return;

    float count = score.x + score.y;
    float crest = .5 + .5 * cos(2 * UNITY_PI * ((metres - ride.y) * .022 + count * .49 - lane * .145));
    float wave = score.z * (.49 + .51 * crest);
    float vault = smoothstep(881, 954, metres);
    float loom = smoothstep(1320, 1500, metres);
    float alternating = .5 + .5 * cos(count * UNITY_PI * .5 + lane * .65);
    half3 turquoise = half3(.22, .97, .86);
    half3 amber = half3(1, .73, .27);
    half3 dye = side < 0 ? lerp(half3(.13, .49, .95), turquoise, alternating)
                         : lerp(half3(1, .30, .14), amber, alternating);
    half3 lake = side < 0 ? lerp(half3(.25,.44,1), half3(.17,1,.85), alternating)
                          : lerp(half3(.77,.24,.94), half3(1,.62,.26), alternating);
    dye = lerp(dye, lake, loom);
    half3 foil = side < 0 ? half3(.77,1,.94) : half3(1,.91,.63);
    if (fleck)
    {
        // yz/w encode the complete vertex offset from this one fleck's centre.
        // Its ends and facets therefore breathe together, including at a bay seam.
        float3 local = part.yzw;
        float sn, cs;
        sincos((.13 + .26 * uv.x) * wave * side, sn, cs);
        float3 turned = float3(cs * local.x - sn * local.z, local.y, sn * local.x + cs * local.z);
        position += turned * (.90 + .66 * wave) - local;
        half value = max(pigment.r, max(pigment.g, pigment.b));
        half3 mineral = lerp(dye, foil, .12 + .37 * uv.x) * (.57 + .53 * value);
        pigment = lerp(pigment, mineral, .44 + .40 * score.z) * (.82 + .49 * wave);
        return;
    }

    // Let the early stripes billow broadly. Inside the closer-fitting square vaults
    // the colour carries the accent and the cross section has a bounded expansion.
    float swell = lerp(2.30 + .30 * lane, .46, vault);
    float2 lift = lerp(float2(side * (.18 + .12 * lane), .27 + .16 * lane),
                       float2(side * .08, .12), vault);
    float2 offset = (part.yz * swell + lift) * wave;
    position += float3(offset.x * headingCos, offset.y, -offset.x * headingSin);

    half3 colour = hem ? lerp(foil, lerp(dye, foil, .73), loom) : dye;
    float shade = .8 + .20 * max(pigment.r, max(pigment.b, pigment.g));
    colour *= lerp(1, shade, loom);
    pigment = lerp(pigment, colour, saturate(.23 * vault + score.z * (.64 + .55 * crest)));
    pigment += (hem ? .19 : .115) * wave;
}


// The signed instrument number identifies an authored part and its direction.
// yz is the vertex's cross-section relative to that part's rest pivot; w is the road heading.
void MoveProcession(float4 part, float2 uv, float role, float metres, float4 ride, inout float3 position,
                    inout half3 pigment, out half gilding)
{
    gilding = 0;
    float partId = abs(part.x);
    if ((partId >= 12 && partId < 20) || (partId >= 128 && partId < 176))
    {
        MoveRibbon(part, uv, metres, ride, position, pigment);
        return;
    }
    if (partId >= 32)
    {
        MoveCelestial(part, uv, role, metres, ride, _UdonAfterimageBeat, position, pigment);
        return;
    }
    if (partId >= 20 && partId < 28)
    {
        // Each small casting folds into its own centre. Negative parts belong to the
        // neighbouring chapters and open at their original sites once the sky has passed.
        float cue = part.x < 0
            ? ride.w * smoothstep(16.30, 16.95, ride.x) * (1 - smoothstep(41.15, 42.18, ride.x))
            : CelestialCue(ride);
        if (cue >= 1) position = 0;
        else position -= part.yzw * cue;
        return;
    }
    if (ride.w < .5 || ride.x < 17 || ride.x >= 41 || abs(part.x) < 3.5 || _UdonAfterimageBeat.x < 0)
        return;

    float beat = _UdonAfterimageBeat.x;
    float phase = _UdonAfterimageBeat.y;
    float close = 1 - smoothstep(40.78, 41.0, ride.x);
    float kick = _UdonAfterimageBeat.z * close;
    float kind = floor(partId * .25);
    float lane = partId - 4 * kind;
    float side = sign(part.x);
    float2 offset = 0;
    half3 turquoise = half3(.22, .97, .86);
    half3 amber = half3(1, .73, .27);

    if (kind < 2.5)
    {
        // Coaxial wheels advance in opposite directions. Each completes a whole
        // number of turns before the next passage takes over.
        float stepPhase = lerp(phase, smoothstep(0, .71, phase), .84);
        float turns = (kind < 1.5 ? 2.0 : 3.0) / 46.0;
        float angle = side * (2 * UNITY_PI) * turns * min(46, beat + stepPhase);
        float sn, cs;
        sincos(angle, sn, cs);
        float2 radial = float2(cs * part.y - sn * part.z, sn * part.y + cs * part.z);
        offset = radial * (1 + kick * (kind < 1.5 ? .063 : .090)) - part.yz;

        // A travelling pool of bright enamel picks out the rim and the actual
        // glyph inlay. The dark castings remain readable beside it.
        float2 dir = radial * rsqrt(max(dot(radial, radial), .01));
        float sweep = (beat + phase) * .78 + lane * 1.57;
        sincos(sweep, sn, cs);
        float lobe = saturate(.5 + .5 * dot(dir, float2(cs, sn)));
        lobe *= lobe;
        gilding = kick * (.38 + .62 * lobe);
        half3 enamel = lerp(turquoise, amber, saturate(.5 + .60 * dir.x * side));
        pigment = lerp(pigment, enamel, gilding * .70);
    }
    else
        pigment = lerp(pigment, side < 0 ? turquoise : amber, .46 * kick);

    float headingSin, headingCos;
    sincos(part.w, headingSin, headingCos);
    position += float3(offset.x * headingCos, offset.y, -offset.x * headingSin);
}
#endif

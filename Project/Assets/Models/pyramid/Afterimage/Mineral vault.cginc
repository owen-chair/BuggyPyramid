#ifndef AFTERIMAGE_MINERAL_VAULT_INCLUDED
#define AFTERIMAGE_MINERAL_VAULT_INCLUDED

// An octahedral normal for each smooth cut fits in two vertex colour bytes.
// Bevels and cleavage planes have their own normals at the common edge.
float3 VaultCutNormal(float2 packed)
{
    float2 xy = packed * 2.0 - 1.0;
    float3 n = float3(xy, 1.0 - abs(xy.x) - abs(xy.y));
    n.xy += (step(n.xy, 0.0) * 2.0 - 1.0) * saturate(-n.z);
    return normalize(n);
}

// A moving tread carries its rest travel, level and upper landing in cut.yzw.
// Neighbouring lattice slots exactly exchange places once per course. The
// fixed combs lie beyond the eased portions, where the risers close flush.
float StairLevel(float course, float upperLanding)
{
    float2 relative = course + float2(3.0, -upperLanding);
    float2 t = saturate(relative + .5);
    float2 rise = max(relative - .5, 0.0) + .5 * t * t;
    return -3.0 + rise.x - rise.y;
}

float AdvanceStoneStair(float4 cut, float key, float seconds, inout float3 positionOS, inout float2 slab)
{
    float bank = floor(key * .25);
    float hand = 2.0 * fmod(floor(bank * .25), 2.0) - 1.0;
    float tall = step(7.0, cut.w);
    float run = 3.0 - .5 * tall;
    float rise = 1.13 + .88 * tall;
    float clock = seconds * 1.05 + frac(bank * .381966);
    float phase = frac(clock);
    float travel = clamp(cut.y + phase, -4.0, cut.w + 1.75);
    float dx = (travel - cut.y) * run;
    float dy = (StairLevel(cut.z + phase, cut.w) - cut.z) * rise;
    float sn, cs;
    sincos(cut.x, sn, cs);
    positionOS.xz += dx * (hand * float2(cs, -sn) + .22 * float2(sn, cs));
    positionOS.y += dy;

    // Follow the actual cut, including the level return. Subtracting whole
    // travel keeps the same seam and mineral vein on a tread as its slot wraps.
    float2 drift = float2(dx - clock * run, dy - clock * rise);
    slab += drift.x * float2(.060 * hand + .01034, -.028 * hand + .00836)
          + drift.y * float2(.023, .072);

    // The lowest flight descends into shadow, and the last honed edge
    // disappears into the outer vault instead of ending in a bright comb.
    float exposure = smoothstep(-4.0, -1.35, travel)
                   * (1.0 - smoothstep(cut.w + .15, cut.w + 1.75, travel));
    return lerp(.014, 1.0, exposure);
}

void UnfoldStone(float4 cut, float key, float4 vertexColour, float4 ride, float4 beat,
                 float stairExposure, inout float4 vertex, out half3 surfaceData, out half pulse, out float mineral,
                 out float2 finish)
{
    float piece = floor(key * .25);
    mineral = key - 4.0 * piece;
    float bay = floor(piece * .125);
    float hand = fmod(floor(piece * .25), 2.0);
    float height = vertexColour.b;
    float bank = hand * (1.0 - smoothstep(.52, .70, height));
    float delay = .055 * fmod(bay, 4.0) + .080 * bank + .085 * height;
    float beatOn = saturate(beat.w) * ride.w;
    float edge = max(0.0, beat.y - delay);
    float strike = smoothstep(0.0, .085, edge) * (1.0 - smoothstep(.10, .74, edge)) * beatOn;

    // These eight silent quarters belong to the held vocal. Give the opening
    // one long breath, then let the next recorded kick pick up the stagger.
    float quarters = max(0.0, beat.x + beat.y - 32.0);
    float sounding = quarters - clamp(quarters - 64.0, 0.0, 8.0)
                              - saturate(quarters - 96.0) - saturate(quarters - 105.0);
    float wave = .5 + .5 * sin(sounding * .765 - bay * .41 + bank * 2.7);
    float held = smoothstep(61.35, 63.774, ride.x) * (1.0 - smoothstep(67.492, 69.10, ride.x));
    pulse = strike;
    finish = float2(vertexColour.a, (.20 + .80 * wave) * (1.0 - held));

    // The stair shader has already moved the belt. Its flat, honed faces
    // get their normals in the fragment pass and only need their exposure.
    if (stairExposure >= 0.0)
    {
        surfaceData = stairExposure.xxx;
        return;
    }

    float opening = lerp(.09 + .34 * wave + .54 * strike, .98, held);
    vertex.xyz += cut.yzw * saturate(opening) * ride.w;

    float3 n = VaultCutNormal(vertexColour.rg);
    float lean = opening * height * (.08 - .16 * hand);
    n = normalize(float3(n.x - lean * n.y, n.y + lean * n.x, n.z));
    surfaceData = n * .5 + .5;
}

float3 VaultViewInRoute(float heading, float3 eye)
{
    float sn, cs;
    sincos(heading, sn, cs);
    return float3(cs * eye.x - sn * eye.z, eye.y, sn * eye.x + cs * eye.z);
}

half3 CutStoneFinish(sampler2D atlas, float2 slab, float mineral, float role, half3 surfaceData,
                     half strike, float2 finish, float3 toEye)
{
    // Mirror within one specimen. The footprint comes from the unwrapped slab,
    // so a reflected edge cannot accidentally sample the neighbouring stone.
    mineral = floor(mineral + .5);
    float2 halfTile = frac(slab * .5) * 2.0;
    float2 mirrored = 1.0 - abs(halfTile - 1.0);
    float2 dir = 1.0 - 2.0 * step(1.0, halfTile);
    float2 cell = float2(fmod(mineral, 2.0), 1.0 - floor(mineral * .5));
    float2 sampleAt = .5 * cell + .009 + .482 * mirrored;
    half3 body = tex2Dgrad(atlas, sampleAt, .482 * dir * ddx(slab), .482 * dir * ddy(slab)).rgb;

    half3 n;
    if (role > 23.5)
    {
        // Shared tread, bevel and cheek vertices have sharp cut faces. Their
        // route frame is constant across the bank, also on the turning road.
        float3 face = cross(ddy(toEye), ddx(toEye));
        n = (half3)(face * rsqrt(max(dot(face, face), 1.e-24)));
    }
    else n = normalize(surfaceData * 2.0h - 1.0h);
    half3 view = normalize(toEye);
    n *= dot(n, view) < 0.0h ? -1.0h : 1.0h;
    const half3 key = half3(-.47h,.75h,-.465h);
    const half3 rim = half3(.63h,.36h,-.688h);
    half diffuse = saturate(.49h + .51h * dot(n, key));
    half sideLight = saturate(dot(n, rim));
    half3 reflection = reflect(-view, n);
    half warm = saturate(dot(reflection, key));
    warm *= warm; warm *= warm; warm *= warm;
    half cool = saturate(dot(reflection, rim));
    cool *= cool; cool *= cool;
    half grazing = 1.0h - saturate(dot(n, view));
    grazing *= grazing;
    // Two broad reflected softboxes describe the turning stone. Keep detail in
    // the dark returns, with a narrower, warmer response on the gold cut.
    half strip = saturate(1.0h - 2.8h * abs(reflection.y - .34h + .21h * reflection.x));
    strip *= strip * saturate(.41h - .65h * reflection.z);
    if (role > 20.5 && role < 21.5)
    {
        half grain = dot(body, half3(.27,.52,.21));
        half3 gold = lerp(half3(.33,.143,.045), half3(.99,.700,.271), diffuse);
        return gold * (.72h + .49h * grain + .13h * strike) * finish.x
               + (warm * .45h + strip * .39h + grazing * .22h) * half3(1.0,.84,.49);
    }

    // Opposite sides of the bend answer in their own mineral colours. Light
    // moves through a specimen without bleaching its veining or the road.
    half3 accent = mineral < .5 ? half3(.40,.24,1.0) :
                  (mineral < 1.5 ? half3(1.0,.30,.046) :
                  (mineral < 2.5 ? half3(.04,.97,.84) : half3(.86,.22,.76)));
    half value = max(body.r,max(body.g,body.b));
    half3 stone = body * (.35h + .92h * diffuse + .23h * sideLight) * finish.x;
    stone += accent * value * (.065h + .085h * finish.y + .24h * strike);
    stone += (.32h * warm + .14h * strip) * (body * .58h + half3(.43,.34,.25));
    stone += (.19h * cool + .115h * grazing) * (body * .57h + accent * .34h);
    return role > 23.5 ? stone * surfaceData.r : stone;
}
// Forty main ribs and their echoes share the existing mineral draw bays.
// Each angular rail carries a cubic through the bend. Neighbouring rails
// exchange the same end position and tangent, including their cut surfaces.
half3 VaultEnamel(float index)
{
    const half3 jade = half3(.035h, .71h, .42h);
    const half3 turquoise = half3(.025h, .76h, .85h);
    const half3 lapis = half3(.16h, .22h, .94h);
    const half3 plum = half3(.72h, .12h, .66h);
    const half3 carnelian = half3(.96h, .18h, .075h);
    const half3 amber = half3(1.0h, .64h, .16h);
    float swatch = frac(index / 6.0) * 6.0;
    half mixAmount = smoothstep(.13, .87, frac(swatch));
    if (swatch < 1.0) return lerp(jade, turquoise, mixAmount);
    if (swatch < 2.0) return lerp(turquoise, lapis, mixAmount);
    if (swatch < 3.0) return lerp(lapis, plum, mixAmount);
    if (swatch < 4.0) return lerp(plum, carnelian, mixAmount);
    if (swatch < 5.0) return lerp(carnelian, amber, mixAmount);
    return lerp(amber, jade, mixAmount);
}

void MoveVaultSpine(float4 rail, float2 nextTangent, float slot, float4 profile,
                    float4 ride, float4 beat, inout float4 vertex, out float2 slab,
                    out half3 enamel, out half gleam, out float2 edgeAndLight, out float returnFace)
{
    const float pitch = 22.7;
    const float courseCount = 40.0;
    const float circuitSeconds = 32.0;
    float echoCut = step(courseCount, slot);
    slot -= courseCount * echoCut;

    // Stations increase towards the exit. Each spine travels down its rail
    // from u=1 to u=0, then continues on the preceding rail at the same speed.
    float travel = (ride.x - 41.0) * (courseCount / circuitSeconds);
    float passed = ceil(travel);
    float u = passed - travel;
    float section = slot + u;
    float endDistance = min(section, courseCount - section);
    float place = section + .48 * echoCut * smoothstep(0.0, 1.6, endDistance);
    // The same enamel and veins return at the exit after the spine leaves
    // the entrance. The end taper closes the cut before it changes ends.
    float carried = slot + passed;
    carried -= courseCount * floor(carried / courseCount);
    float station = 906.0 + place * pitch;
    float ahead = station - ride.y;
    float visible = (1.0 - smoothstep(169.0, 209.0, ahead))
                  * (1.0 - smoothstep(119.0, 154.0, -ahead));
    float taper = smoothstep(0.0, 1.35, endDistance) * visible * ride.w;

    float arc = profile.a;
    // The four-beat crest also runs from exit to entrance. During a drum
    // break the score keeps its phase and the stone keeps travelling.
    float quarter = beat.x + beat.y;
    float front = place / 6.25 + .25 * quarter + .10 * abs(2.0 * arc - 1.0);
    float wave = .5 + .5 * cos(6.2831853 * front);
    float crest = smoothstep(.19, .97, wave);
    gleam = saturate(crest * (.87 + .13 * beat.z));
    float dye = 2.39 * carried + .22 * (arc - .5) + .96 * (crest - .5);
    enamel = VaultEnamel(dye - .78 * echoCut);
    enamel = lerp(enamel, half3(.88h, .92h, .98h), .27h * echoCut * (.50h + .50h * crest));

    float2 m0 = rail.zw;
    float2 b = 3.0 * rail.xy - 2.0 * m0 - nextTangent;
    float2 a = m0 + nextTangent - 2.0 * rail.xy;
    float2 shift = u * (m0 + u * (b + u * a));
    float2 m = m0 + u * (2.0 * b + 3.0 * u * a);
    float2 h0 = normalize(m0), h = normalize(m);
    float2 cross0 = float2(h0.y, -h0.x), crossNow = float2(h.y, -h.x);
    float2 outward = profile.rg * 2.0 - 1.0;
    float knife = 1.0 - step(.25, profile.b);
    returnFace = step(.75, profile.b);
    float cut = 4.10 - 6.55 * knife - 1.05 * returnFace;
    float depth = -4.60 + 4.05 * knife + 8.0 * returnFace;
    float scale = 1.0 - .61 * echoCut;
    cut *= scale;
    depth *= scale;
    float baseHeight = vertex.y - outward.y * cut;
    taper *= smoothstep(-26.0, -5.0, baseHeight);
    float movingCut = (cut + .42 + 2.0 * crest) * taper;
    // Depth follows the local metric. Inside the hairpin the outside walls
    // of consecutive ribs have a shorter distance to travel between stations.
    vertex.xz += shift + outward.x * (crossNow * movingCut - cross0 * cut)
                       + (m * taper - m0) * (depth / pitch);
    vertex.y += outward.y * (movingCut - cut);

    // The vein chart travels with a physical rib when its draw slot changes.
    slab = float2(5.76 * arc + .337 * carried, 1.54 * arc - .38 * profile.b + .183 * carried);
    edgeAndLight = float2(knife, taper);
}

half3 VaultSpineFinish(sampler2D atlas, float2 slab, half3 enamel, half gleam, float silhouette,
                       float exposure, float returnFace, float3 toEye)
{
    // Draw the pyrite and graphite in the lapis specimen with one atlas tap.
    float2 f = frac(slab * .5) * 2.0;
    float2 mirror = 1.0 - abs(f - 1.0);
    float2 grad = .482 * (1.0 - 2.0 * step(1.0, f));
    half3 specimen = tex2Dgrad(atlas, float2(.009, .509) + .482 * mirror,
                              grad * ddx(slab), grad * ddy(slab)).rgb;
    half mineral = dot(specimen, half3(.21h, .39h, .40h));
    half pyrite = saturate(2.5h * (specimen.r - .79h * specimen.b));
    float3 plane = cross(ddy(toEye), ddx(toEye));
    half3 n = (half3)(plane * rsqrt(max(dot(plane, plane), 1.e-24)));
    half3 view = normalize(toEye);
    n *= dot(n, view) < 0.0h ? -1.0h : 1.0h;
    half facing = saturate(.52h + .48h * dot(n, half3(-.41h, .81h, -.42h)));
    half sheen = saturate(dot(reflect(-view, n), half3(.42h, .79h, .44h)));
    sheen *= sheen; sheen *= sheen;
    half3 colour = enamel * (.39h + .32h * facing + .26h * mineral + .21h * gleam)
                 * (1.0h - .28h * returnFace);
    colour += half3(.77h, .47h, .18h) * pyrite * (.27h + .22h * gleam);
    colour += (.09h + .15h * gleam) * sheen * lerp(enamel, half3(.98h, .91h, .77h), .48h);

    float footprint = max(.004, fwidth(silhouette));
    half lip = smoothstep(.86 - footprint, .94 + footprint, silhouette);
    half3 polished = lerp(enamel, half3(1.0h, .93h, .78h), .24h + .48h * gleam);
    return lerp(colour, polished * (.78h + .22h * gleam), lip) * exposure;
}

#endif


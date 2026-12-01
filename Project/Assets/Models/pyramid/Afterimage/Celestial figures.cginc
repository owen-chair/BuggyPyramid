#ifndef AFTERIMAGE_CELESTIAL_FIGURES_INCLUDED
#define AFTERIMAGE_CELESTIAL_FIGURES_INCLUDED

float CelestialCue(float4 ride)
{
    return ride.w * smoothstep(17.0, 18.6, ride.x) * (1.0 - smoothstep(39.72, 41.0, ride.x));
}

float2 CelestialTurn(float2 offset, float angle)
{
    float sn, cs;
    sincos(angle, sn, cs);
    return float2(cs * offset.x - sn * offset.y, sn * offset.x + cs * offset.y);
}

// Each satellite or barb catches the recorded kick a little later along its curve.
float CelestialEcho(float phase, float delay, float gain)
{
    float age = phase - delay;
    return gain * smoothstep(0, .10, age) * (1 - smoothstep(.11, .64, age));
}

// The sky meshes carry a rest offset from their own pivot in road coordinates,
// a signed instrument/voice number, the local heading, and a barb-tip weight.
void MoveCelestial(float4 part, float2 detail, float role, float metres, float4 ride,
                   float4 score, inout float3 position, inout half3 pigment)
{
    float kind = floor(abs(part.x) * .25);
    float voice = abs(part.x) - 4 * kind;
    float side = sign(part.x);
    float cue = CelestialCue(ride);
    float beat = max(0, score.x);
    float phase = score.y;
    float hit = score.z;
    float gain = score.w;

    // Let each foreground family unfold on approach. The long ribbons carry the horizon.
    float distance = abs(metres - ride.y);
    float proximity = 1 - smoothstep(53, 79, distance);
    cue *= proximity;
    if (cue <= 0)
    {
        // All vertices of every added face coincide, so the resting bays draw no sky fragments.
        position = 0;
        return;
    }

    float3 rest = part.yzw;
    float3 q = rest;
    float3 travel = 0;
    float stepBeat = beat + smoothstep(.03, .76, phase);
    float call = .70 + .30 * side * cos(UNITY_PI * beat);
    float accent = 0;
    half3 glint = half3(1, .86, .64);

    if (role > 17.5) // The head and each separate tail casting sample the same four-beat flight.
    {
        float age = score.x + phase - (abs(part.x) - 80) - detail.x;
        if (age <= 0 || age >= 4.45)
        {
            position = 0;
            return;
        }
        float step = frac(age);
        float progress = saturate((floor(age) + lerp(step, smoothstep(0, .74, step), .78)) * .25);
        float arch = 4 * progress * (1 - progress);
        float lift = 4 * step * (1 - step) * (1 - smoothstep(3.5, 4.2, age));
        float reveal = smoothstep(0, .30, age) * (1 - smoothstep(4.02, 4.45, age));
        if (detail.x < .01)
            q.xy = CelestialTurn(q.xy * (1 + .23 * hit), side * (.91 * progress + .12 * hit));
        q *= reveal;
        travel = float3(side * lerp(-1.65, 1.80, progress), 1.28 * arch + .66 * lift, 31.5 * progress);
        accent = gain * lift;
        pigment *= .57 + .43 * reveal;
    }
    else if (kind == 8) // Five-point ceiling stars with a cabochon and a cut reverse.
    {
        accent = hit * call;
        float tip = saturate(length(q.xy) * .56);
        q.xy = CelestialTurn(q.xy * (1 + .34 * accent), side * (.124 * stepBeat + .095 * accent));
        q.z -= tip * .43 * accent;
        travel = float3(-side * .31, .73, -.65) * accent;
        float edgeLight = saturate(.5 + .5 * dot(q.xy, float2(.64,.77)) * rsqrt(max(dot(q.xy,q.xy),.02)));
        pigment *= .90 + .29 * edgeLight;
    }
    else if (kind == 9 || kind == 11) // Blue companion stars and the short stitches between them.
    {
        float echo = CelestialEcho(phase, .045 + voice * .075 + (kind == 9 ? .045 : 0), gain);
        accent = echo * (.75 + .25 * call);
        if (kind == 9)
            q.xy = CelestialTurn(q.xy * (1 + .54 * accent), -side * (.089 * stepBeat + .21 * accent));
        else
            q.xy *= 1 + .65 * accent;
        travel = float3(-side * (.16 + .06 * voice), .43 + .15 * voice, -.48) * accent;
        glint = half3(.80, .94, 1);
    }
    else if (kind == 10) // Each feather opens from quill to tip on the answering beat.
    {
        float tip = abs(detail.x);
        float response = CelestialEcho(phase, .085 + .16 * tip + .10 * saturate(q.y * .14), gain);
        accent = (1.43 - call) * response + .21 * hit;
        q.xy = CelestialTurn(q.xy, -side * (.16 * accent + .048 * sin(.69 * stepBeat + voice)));
        q.x += side * detail.x * .68 * accent;
        q.y += tip * .78 * accent;
        q.z -= tip * (1.05 + .085 * q.y) * accent;
        travel.y = .26 * hit;
    }
    else if (kind == 12) // Two banks of pinions hinge at the winged sun.
    {
        float span = saturate(abs(q.x) * .102);
        float sweep = .50 - .50 * cos(UNITY_PI * (beat + phase));
        accent = (.65 * hit + .35 * CelestialEcho(phase, span * .17, gain));
        q.xy = CelestialTurn(q.xy, side * (.15 * sweep + .039 * accent));
        q.y += detail.x * (.27 * accent + .09 * sweep);
        q.z += span * span * (.54 * sweep - .70 * accent);
    }
    else // Copper sun boss between the moving wings.
    {
        accent = hit;
        q *= 1 + .13 * accent;
        glint = half3(1, .65, .38);
    }

    half light = saturate(accent) * .44;
    pigment = lerp(pigment, glint, light * (.26 + .74 * max(pigment.r, pigment.g)));
    pigment *= (.53 + .47 * cue) * (.78 + .22 * proximity);

    float3 shift = (q + travel) * cue - rest;
    float sn, cs;
    sincos(detail.y, sn, cs);
    position += float3(shift.x * cs + shift.z * sn, shift.y, shift.z * cs - shift.x * sn);
}
#endif

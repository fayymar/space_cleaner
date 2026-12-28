// Space Cleaner: shared pieces of the switchable graphics pass (LookSettings.cs sets every _Sc* global).
// All globals are zero until LookSettings runs, and zero always means "no change".
#ifndef SC_LOOK_INCLUDED
#define SC_LOOK_INCLUDED

float4 _ScDepth;      // x = full contrast up to (m), y = middle, z = far (m), w = strength 0..1
float4 _ScSunCap;     // x = 1 when on, y = knee start, z = ceiling (linear, below the bloom threshold)
float4 _ScVacuum;     // x = strength of the thin cold contour on shadow sides
float4 _ScRare;       // x = multiplier of the rare finds' far glow (0 = leave as is)

float4 _ScFlash;      // xyz = the recycler's mouth, w = strength of its flash (0 = none)

// Blue light of the delivery flash on hull and junk. Added after the sun cap, which would otherwise swallow it on sunlit faces.
half3 ScFlashLight(half3 albedo, half3 n, float3 p)
{
    if (_ScFlash.w <= 0.0) { return half3(0, 0, 0); }
    float3 d = _ScFlash.xyz - p;
    float q = dot(d, d);
    half fall = saturate(1.0 - q / 3600.0) / (1.0 + q / 260.0);
    return (albedo + 0.06h) * half3(0.22h, 0.62h, 1.0h) * (fall * _ScFlash.w * saturate(0.25h + 0.75h * dot(n, normalize(d))));
}

half ScLuma(half3 c) { return dot(c, half3(0.2126h, 0.7152h, 0.0722h)); }

// Brings a value above the knee down towards a ceiling; hue is kept.
half3 ScSoftCap(half3 c, half knee, half ceiling)
{
    half m = max(c.r, max(c.g, c.b));
    half span = max(ceiling - knee, 1e-3h);
    half over = max(m - knee, 0.0h);
    half capped = knee + span * over / (over + span);
    return m > knee ? c * (capped / m) : c;
}

// Sunlit white surfaces stay bright but stop just below the bloom threshold.
half3 ScSunCap(half3 c) { return _ScSunCap.x > 0.5 ? ScSoftCap(c, _ScSunCap.y, _ScSunCap.z) : c; }

// Separation of planes in the junk field: no fog colour is added, space stays black.
half3 ScDepthGrade(half3 c, float dist)
{
    half w = _ScDepth.w;
    if (w <= 0.0h) { return c; }
    half mid = smoothstep(_ScDepth.x, _ScDepth.y, dist);
    half fars = smoothstep(_ScDepth.y, _ScDepth.z, dist);
    half3 g = lerp(c, ScLuma(c).xxx, 0.18h * mid + 0.37h * fars);
    g *= lerp(half3(1, 1, 1), half3(0.80h, 0.87h, 0.98h), mid);
    g *= lerp(half3(1, 1, 1), half3(0.44h, 0.53h, 0.70h), fars);
    // distant white specks: the ceiling falls smoothly from "none" to a dim grey
    half ceiling = lerp(4.0h, 0.32h, saturate(0.45h * mid + 0.55h * fars));
    g = ScSoftCap(g, ceiling * 0.5h, ceiling);
    return lerp(c, g, w);
}

// Tinted by the surface: a plain blue contour washed the red and white stripes out to pink.
half3 ScContour(half3 albedo, half3 n, half3 v, half3 l)
{
    half rim = pow(1.0h - saturate(dot(n, v)), 4.0h);
    return half3(0.30h, 0.46h, 0.78h) * (0.12h + 1.2h * albedo) * (rim * saturate(1.0h - 2.0h * dot(n, l)) * _ScVacuum.x);
}
#endif

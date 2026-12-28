// Space Cleaner art pass (A11): additive atmosphere shell around the Earth. Analytic single-sphere scattering
// approximation: for every pixel the view ray's closest approach to the planet centre gives the altitude of
// the densest sample; density falls off exponentially with altitude, rays that hit the planet get a thin haze
// proportional to the path length through the shell. Blue Rayleigh-like colour on the day side, warm band at
// the terminator, forward-scatter boost towards the sun. Rendered on the shell's front faces only.
Shader "SpaceCleaner/Atmosphere"
{
    Properties
    {
        _Color ("Atmosphere", Color) = (0.30, 0.58, 1.0, 1)
        _Sunset ("Sunset", Color) = (1.0, 0.45, 0.18, 1)
        _Power ("Falloff", Float) = 5.0
        _Intensity ("Intensity", Float) = 1.0
        _PlanetRadius ("Planet radius (object space)", Float) = 0.9662
        _Haze ("Surface haze", Float) = 0.12
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Atmosphere"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float4 _ScEarth; // switchable graphics pass (LookSettings): x = on; 0 leaves the approved look
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _Sunset;
                half _Power;
                half _Intensity;
                float _PlanetRadius;
                half _Haze;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionOS : TEXCOORD0; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.positionOS = i.positionOS.xyz;
                return o;
            }
            // Weak polar light in the shell: green low, red high, on an oval around each pole, drifting slowly.
            half3 Aurora(float3 p, float altitude, float day)
            {
                float3 d = normalize(p);
                float lon = atan2(d.x, d.z);
                float t = _Time.y * 0.05;
                float oval = 0.905 + 0.012 * sin(lon * 3.0 + t) + 0.007 * sin(lon * 7.0 - t * 1.7);
                float x = (abs(d.y) - oval) / 0.016; // squared by hand: pow of a negative number is NaN
                float curtain = exp(-x * x);
                float rays = 0.7 + 0.3 * sin(lon * 60.0 + 6.0 * sin(lon * 11.0 + t * 2.0));
                half3 c = lerp(half3(0.10, 0.85, 0.35), half3(0.75, 0.08, 0.14), max(smoothstep(0.15, 0.7, altitude), smoothstep(0.1, 1.3, x))); // seen from above, the red top is the poleward side
                return c * (curtain * rays * exp(-altitude * 2.2) * lerp(0.2, 0.05, day));
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 ro = TransformWorldToObject(_WorldSpaceCameraPos);
                float3 rd = normalize(i.positionOS - ro);
                float3 l = normalize(TransformWorldToObjectDir(GetMainLight().direction));
                if (_ScEarth.y > 0.5)
                {
                    float3 w = normalize(ro); // the same mirrored sun as in SC_Earth
                    l -= 2.0 * dot(l, w) * w;
                }

                float rp = _PlanetRadius;
                float thick = 1.0 - rp;

                float tc = -dot(ro, rd);
                float3 pc = ro + rd * tc;               // closest approach to the centre
                float h = length(pc);
                float glow;
                float3 sample;
                if (h > rp)
                {
                    float a = saturate((h - rp) / thick);
                    // chord length through the shell, normalised, times exponential density
                    glow = exp(-a * _Power) * sqrt(saturate(1.0 - a)) * 1.6;
                    sample = pc;
                }
                else
                {
                    // ray hits the planet: haze ~ path length from the shell to the surface
                    float tEnter = tc - sqrt(max(1.0 - h * h, 0));
                    float tHit = tc - sqrt(max(rp * rp - h * h, 0));
                    float len = max(tHit - tEnter, 0) / thick;
                    glow = _Haze * (1.0 - exp(-len * 0.35)) * 2.2;
                    sample = ro + rd * tHit;
                }

                float ndl = dot(normalize(sample), l);
                float day = smoothstep(-0.28, 0.25, ndl);
                float band = exp(-pow((ndl - 0.02) / 0.16, 2));   // terminator
                if (_ScEarth.x > 0.5)
                {
                    float altitude = saturate((h - rp) / thick);
                    // one thin bright blue line that drops into black, instead of the wide soft halo
                    float limb = h > rp ? exp(-altitude * 13.0) * 2.4 : smoothstep(rp * 0.965, rp, h) * 0.55;
                    float lit = smoothstep(-0.06, 0.22, ndl);
                    float dusk = exp(-ndl * ndl * 400.0);
                    half3 air = _Color.rgb * (lit * (1.0 - dusk)) + half3(1.0, 0.32, 0.05) * (dusk * 0.3); // never both at once: their sum is pink
                    return half4((air * limb + Aurora(sample, h > rp ? altitude : 0.1, lit)) * _Intensity, 0);
                }

                float fwd = pow(saturate(dot(rd, l)), 6);           // looking towards the sun through the limb
                half3 c = _Color.rgb * day + _Sunset.rgb * band * 0.85;
                c *= 1.0 + fwd * 2.5;
                return half4(c * glow * _Intensity, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

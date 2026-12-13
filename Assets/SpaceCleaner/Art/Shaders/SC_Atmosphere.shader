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
            half4 frag(Varyings i) : SV_Target
            {
                float3 ro = TransformWorldToObject(_WorldSpaceCameraPos);
                float3 rd = normalize(i.positionOS - ro);
                float3 l = normalize(TransformWorldToObjectDir(GetMainLight().direction));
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

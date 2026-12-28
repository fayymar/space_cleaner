// Space Cleaner art pass (A6): stylised Earth for URP. Day side lit by the main (sun) light with a soft
// terminator, city lights on the night side, drifting clouds, ocean glint and an atmospheric rim.
// Unlit pass (computes its own lighting) - one draw call, no shadows needed for a planet 3 km away.
Shader "SpaceCleaner/Earth"
{
    Properties
    {
        _DayTex ("Day (RGB) Ocean mask (A)", 2D) = "white" {}
        _NightTex ("Night lights", 2D) = "black" {}
        _CloudTex ("Clouds (R)", 2D) = "black" {}
        _AtmoColor ("Atmosphere", Color) = (0.35, 0.62, 1.0, 1)
        _NightIntensity ("Night lights", Float) = 2.2
        _CloudSpeed ("Cloud drift", Float) = 0.0015
        _Exposure ("Exposure", Float) = 1.0
        _SunScale ("Sun scale", Float) = 0.42
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "EarthUnlit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_DayTex); SAMPLER(sampler_DayTex);
            TEXTURE2D(_NightTex); SAMPLER(sampler_NightTex);
            TEXTURE2D(_CloudTex); SAMPLER(sampler_CloudTex);
            float4 _ScEarth; // switchable graphics pass (LookSettings): x = on; 0 leaves the approved look

            CBUFFER_START(UnityPerMaterial)
                float4 _DayTex_ST;
                half4 _AtmoColor;
                half _NightIntensity;
                half _CloudSpeed;
                half _Exposure;
                half _SunScale;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = i.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                Light sun = GetMainLight();
                float3 l = sun.direction;
                if (_ScEarth.y > 0.5)
                {
                    // the approved bright planet: its sun is mirrored to the viewer's side, so the lit part of the disc stays large
                    float3 w = normalize(TransformObjectToWorld(float3(0, 0, 0)) - _WorldSpaceCameraPos);
                    l -= 2.0 * dot(l, w) * w;
                }
                float3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                float ndl = dot(n, l);
                float lit = saturate(ndl);
                float dayMask = smoothstep(-0.12, 0.18, ndl);

                half4 day = SAMPLE_TEXTURE2D(_DayTex, sampler_DayTex, i.uv);
                half3 night = SAMPLE_TEXTURE2D(_NightTex, sampler_NightTex, i.uv).rgb;
                float2 cuv = i.uv + float2(_Time.y * _CloudSpeed, 0);
                half cloud = SAMPLE_TEXTURE2D(_CloudTex, sampler_CloudTex, cuv).r;
                half cloudShadow = SAMPLE_TEXTURE2D(_CloudTex, sampler_CloudTex, cuv + l.xz * 0.002).r;

                // A11: NASA Blue Marble / Black Marble / GIBS-cloud textures. Sunlight reddens near the
                // terminator (long path through air), oceans get a broad + tight glint, clouds are lit with a
                // soft wrap and cast offset shadows, atmosphere haze thickens towards the limb.
                half3 sunCol = sun.color * _SunScale;
                float term = saturate(ndl * (_ScEarth.x > 0.5 ? 14.0 : 3.5)); // the wide reddening gave red patches of cloud
                half3 sunTint = lerp(half3(1.0, 0.55, 0.32), half3(1, 1, 1), term);
                half3 light = sunCol * sunTint;
                float wrapLit = saturate((ndl + 0.08) / 1.08);

                half3 col = day.rgb * (lit * light * (1 - cloudShadow * 0.45) + 0.006);
                float3 h = normalize(l + v);
                float nh = saturate(dot(n, h));
                float fresW = 0.02 + 0.98 * pow(1 - saturate(dot(n, v)), 5);
                half glint = pow(nh, 260) * 6.0 + pow(nh, 28) * 0.35 * (0.3 + fresW);
                if (_ScEarth.x > 0.5)
                {
                    glint = pow(nh, 60) * 0.10; // a full glint meets the brightness limit below and becomes a flat white spot
                    col += day.a * half3(0.018, 0.068, 0.145) * light * lit; // daylight in the water, otherwise the ocean is black
                }

                col += day.a * glint * light * (1 - cloud) * dayMask;

                half3 cloudCol = light * (wrapLit * 1.05) + _AtmoColor.rgb * 0.015;
                col = lerp(col, cloudCol, cloud * 0.95);
                col += night * (1 - dayMask) * (1 - cloud * 0.8) * _NightIntensity;

                if (_ScEarth.x > 0.5)
                {
                    // narrow red-orange band exactly at the day/night line, on the ground and on the clouds
                    float x = (ndl - 0.02) / 0.028;
                    float band = saturate(1.0 - x * x);
                    band *= band; // no long dim tails: the grading of shadows turns dim orange into purple
                    col = lerp(col, half3(0.44, 0.115, 0.01), band * 0.9); // replaces, not adds: red over blue ground turned pink
                    // thin air only at the very edge, no wide milky rim
                    float edge = pow(1 - saturate(dot(n, v)), 7.0);
                    col = col * (1 - edge * 0.35) + _AtmoColor.rgb * sunCol * edge * 0.55 * smoothstep(-0.05, 0.3, ndl);
                    col += night * (1 - dayMask) * (1 - cloud * 0.8) * _NightIntensity * 0.8;
                    // the planet never outshines the ship: white clouds stop at a calm grey
                    float m = max(col.r, max(col.g, col.b));
                    col *= m > 0.32 ? (0.32 + 0.26 * (m - 0.32) / (m - 0.32 + 0.26)) / m : 1.0;
                    return half4(col * _Exposure, 1);
                }

                float fres = pow(1 - saturate(dot(n, v)), 3.0);
                half3 haze = _AtmoColor.rgb * sunCol * (0.025 + fres * 0.45) * smoothstep(-0.2, 0.35, ndl);
                col = col * (1 - fres * 0.45) + haze;
                return half4(col * _Exposure, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

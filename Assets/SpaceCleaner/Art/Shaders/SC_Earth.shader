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
                float3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                float ndl = dot(n, l);
                float lit = saturate(ndl);
                float dayMask = smoothstep(-0.12, 0.18, ndl);

                half4 day = SAMPLE_TEXTURE2D(_DayTex, sampler_DayTex, i.uv);
                half3 night = SAMPLE_TEXTURE2D(_NightTex, sampler_NightTex, i.uv).rgb;
                float2 cuv = i.uv + float2(_Time.y * _CloudSpeed, 0);
                half cloud = SAMPLE_TEXTURE2D(_CloudTex, sampler_CloudTex, cuv).r;
                half cloudShadow = SAMPLE_TEXTURE2D(_CloudTex, sampler_CloudTex, cuv + l.xz * 0.002).r;

                half3 sunCol = sun.color * _SunScale;
                half3 col = day.rgb * (lit * sunCol * (1 - cloudShadow * 0.35) + 0.012);
                float3 h = normalize(l + v);
                col += day.a * pow(saturate(dot(n, h)), 80) * sunCol * 0.9 * (1 - cloud) * dayMask;
                col = lerp(col, (lit * 1.05 + 0.01) * sunCol, cloud * 0.9);
                col += night * (1 - dayMask) * (1 - cloud * 0.85) * _NightIntensity;

                float fres = pow(1 - saturate(dot(n, v)), 2.5);
                float twilight = saturate(ndl * 2.0 + 0.4);
                half3 rim = lerp(half3(1.0, 0.45, 0.2), _AtmoColor.rgb, saturate(ndl * 5 + 0.6));
                col += rim * fres * twilight * 0.75;
                col = lerp(col, _AtmoColor.rgb * lit * 0.35, fres * 0.35);
                return half4(col * _Exposure, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

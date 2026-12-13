// Space Cleaner M12 - hologram (strategic table: Earth, orbits, sector markers; lab research indicators).
// Additive and depth-tested (vessel walls and the table itself hide it), no lighting. The look: a tinted body with
// a Fresnel rim, horizontal scan lines that drift upwards and a faint flicker. With _MainTex (the Earth map) the
// continents show as brighter areas. Colour per object through a property block (_Color), so one material serves
// every holographic element.
Shader "SpaceCleaner/Hologram"
{
    Properties
    {
        _Color ("Color", Color) = (0.22, 0.87, 0.92, 1)
        _MainTex ("Mask (optional, luminance)", 2D) = "white" {}
        _TexStrength ("Mask strength", Range(0, 1)) = 0
        _Body ("Body", Range(0, 1)) = 0.25
        _Rim ("Rim", Range(0, 2)) = 0.9
        _RimPower ("Rim power", Range(0.5, 8)) = 2.5
        _Lines ("Scan lines per metre", Float) = 40
        _Flicker ("Flicker", Range(0, 0.5)) = 0.06
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+5" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Hologram"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _MainTex_ST;
                half _TexStrength;
                half _Body;
                half _Rim;
                half _RimPower;
                float _Lines;
                half _Flicker;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _MainTex);
                return o;
            }
            half4 frag(Varyings i, half facing : VFACE) : SV_Target
            {
                float3 n = normalize(i.normalWS) * (facing > 0 ? 1.0 : -1.0);
                float3 v = normalize(_WorldSpaceCameraPos - i.positionWS);
                half fres = pow(1.0h - saturate(abs(dot(n, v))), _RimPower);
                half mask = 1.0h;
                if (_TexStrength > 0.001h)
                {
                    half3 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb;
                    half lum = dot(c, half3(0.3h, 0.55h, 0.15h));
                    mask = lerp(1.0h, saturate(lum * 2.2h) * 1.6h + 0.15h, _TexStrength);
                }
                half lines = 0.72h + 0.28h * sin(i.positionWS.y * _Lines * 6.2832 - _Time.y * 2.4);
                half flick = 1.0h - _Flicker * step(0.93h, frac(sin(floor(_Time.y * 17.0) * 12.9898) * 43758.5453));
                half3 col = _Color.rgb * (_Body * mask + fres * _Rim) * lines * flick;
                return half4(col * _Color.a, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

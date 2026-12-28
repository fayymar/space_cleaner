// Space Cleaner: a light cone under a ceiling lamp of the hall. A plain additive mesh, no volumetric fog.
// Vertex colour alpha = 1 at the lamp, 0 at the open end; the silhouette and the space near the camera fade out.
Shader "SpaceCleaner/LampCone"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (1, 0.8, 0.58, 1)
        _Strength ("Strength", Float) = 0.1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "LampCone"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Strength;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; half fade : TEXCOORD2; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.fade = i.color.a;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 toCam = _WorldSpaceCameraPos - i.positionWS;
                float d = length(toCam);
                half facing = abs(dot(normalize(i.normalWS), toCam / max(d, 1e-3)));
                half k = i.fade * i.fade * smoothstep(0.0h, 0.75h, facing) * smoothstep(0.4, 1.6, d);
                return half4(_Color.rgb * (k * _Strength), 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

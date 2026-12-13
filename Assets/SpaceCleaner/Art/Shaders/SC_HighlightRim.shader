// Space Cleaner A12 — Debris Visibility System, mid-range rim / outline.
// Drawn as an extra instanced pass over the real debris mesh (the object's own material is never touched):
// the mesh is inflated about its pivot by a constant SCREEN-SPACE amount (per-instance scale factor computed on
// the CPU from distance and pixel size), and lit by a Fresnel term, so the silhouette gets a thin glowing
// contour while the face of the object stays clean. Additive, no depth write, depth-tested: never visible
// through opaque walls. Per-instance colour (rgb * intensity) and inflation come from instanced properties.
Shader "SpaceCleaner/HighlightRim"
{
    Properties
    {
        _Power ("Fresnel power", Float) = 2.4
        _Core ("Inner fill", Range(0, 1)) = 0.06
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "HighlightRim"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half _Power;
                half _Core;
            CBUFFER_END
            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _HLColor)
                UNITY_DEFINE_INSTANCED_PROP(float, _HLInflate)
            UNITY_INSTANCING_BUFFER_END(Props)
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                float inflate = UNITY_ACCESS_INSTANCED_PROP(Props, _HLInflate);
                float3 posOS = i.positionOS.xyz * (1.0 + inflate);
                float3 posWS = TransformObjectToWorld(posOS);
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.viewWS = GetWorldSpaceViewDir(posWS);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 c = UNITY_ACCESS_INSTANCED_PROP(Props, _HLColor);
                half ndv = saturate(dot(normalize(i.normalWS), normalize(i.viewWS)));
                half rim = pow(1.0h - ndv, _Power);
                half k = saturate(rim + _Core);
                return half4(c.rgb * k, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

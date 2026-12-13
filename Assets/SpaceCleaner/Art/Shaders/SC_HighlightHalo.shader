// Space Cleaner A12 — Debris Visibility System, long-range halo.
// A soft, camera-facing glow quad per detected far object (one instanced draw for all of them). The instance
// matrix carries only the object's position (translation) and the halo size (uniform scale); the quad is turned
// to the camera in the vertex shader and pulled towards the camera by the object's radius, so its own object
// does not cut it. Additive, depth-tested (hidden behind vessel walls), no textures.
Shader "SpaceCleaner/HighlightHalo"
{
    Properties
    {
        _Core ("Core size", Range(0.01, 0.5)) = 0.12
        _Falloff ("Falloff power", Float) = 2.2
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+11" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "HighlightHalo"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half _Core;
                half _Falloff;
            CBUFFER_END
            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _HLColor)
                UNITY_DEFINE_INSTANCED_PROP(float, _HLInflate)
            UNITY_INSTANCING_BUFFER_END(Props)
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                float3 centre = UNITY_MATRIX_M._m03_m13_m23;
                float size = length(UNITY_MATRIX_M._m00_m10_m20);
                float3 right = UNITY_MATRIX_V[0].xyz;
                float3 up = UNITY_MATRIX_V[1].xyz;
                float3 toCam = normalize(_WorldSpaceCameraPos - centre);
                float pull = UNITY_ACCESS_INSTANCED_PROP(Props, _HLInflate); // object radius: stay in front of it
                float3 posWS = centre + toCam * pull + (right * i.positionOS.x + up * i.positionOS.y) * size;
                o.positionCS = TransformWorldToHClip(posWS);
                o.uv = i.uv * 2.0 - 1.0;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 c = UNITY_ACCESS_INSTANCED_PROP(Props, _HLColor);
                half d = length(i.uv);
                half glow = pow(saturate(1.0h - d), _Falloff);
                half core = saturate(1.0h - d / _Core);
                return half4(c.rgb * (glow * 0.65h + core * core), 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

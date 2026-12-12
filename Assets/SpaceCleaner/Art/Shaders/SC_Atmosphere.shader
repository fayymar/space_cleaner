// Space Cleaner art pass (A6): additive atmosphere shell slightly larger than the Earth sphere. Glows at the
// limb, brighter on the sun side with a warm sunrise tint at the terminator.
Shader "SpaceCleaner/Atmosphere"
{
    Properties
    {
        _Color ("Atmosphere", Color) = (0.35, 0.62, 1.0, 1)
        _Sunset ("Sunset", Color) = (1.0, 0.5, 0.25, 1)
        _Power ("Rim power", Float) = 3.0
        _Intensity ("Intensity", Float) = 1.0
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
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 positionWS : TEXCOORD1; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                Light sun = GetMainLight();
                float ndl = dot(n, sun.direction);
                float rim = pow(1 - saturate(dot(n, v)), _Power);
                float sunSide = saturate(ndl * 1.5 + 0.35);
                half3 c = lerp(_Sunset.rgb, _Color.rgb, saturate(ndl * 5 + 0.6));
                return half4(c * rim * sunSide * _Intensity, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

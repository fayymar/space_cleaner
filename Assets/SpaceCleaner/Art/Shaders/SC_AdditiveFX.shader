// Space Cleaner art pass (A6/A7): cheap additive unlit shader for glows, beams, sparks and the sun sprite.
// Texture * tint * vertex colour * intensity, optional UV scroll (beams). Works with ParticleSystem,
// LineRenderer and plain meshes; GPU instancing and SRP Batcher compatible.
Shader "SpaceCleaner/AdditiveFX"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        [HDR] _TintColor ("Tint", Color) = (1, 1, 1, 1)
        _Intensity ("Intensity", Float) = 1
        _Scroll ("UV scroll (xy)", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "AdditiveFX"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _TintColor;
                half _Intensity;
                float4 _Scroll;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.uv = TRANSFORM_TEX(i.uv, _MainTex) + _Scroll.xy * _Time.y;
                o.color = i.color;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).r;
                half3 c = t * _TintColor.rgb * i.color.rgb * i.color.a * _Intensity;
                return half4(c, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

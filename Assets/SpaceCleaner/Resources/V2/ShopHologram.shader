// Space Cleaner: the hologram of an item on the shop screen. Drawn by V2ShopHologram into its own transparent texture, never
// into the world. Three passes, drawn one by one from a command buffer: depth only (so the far side does not shine through),
// a thin outline, the see-through body with bright edges. The part an upgrade changes is a box in the model's own space,
// tinted orange with a soft border. Written colour is straight (not premultiplied): IMGUI blends it by alpha.
Shader "SpaceCleaner/ShopHologram"
{
    Properties
    {
        _Color ("Colour", Color) = (0.22, 0.87, 0.92, 1)
        _Hot ("Changed part", Color) = (0.957, 0.467, 0.129, 1)
        _HotMin ("Changed part, min", Vector) = (2, 2, 2, 0)
        _HotMax ("Changed part, max", Vector) = (3, 3, 3, 0)
        _Mirror ("Changed part on both sides", Float) = 0
        _Flash ("Flash", Range(0, 1)) = 0
        _Outline ("Outline, share of the picture", Float) = 0.004
        _Fill ("Body opacity", Range(0, 1)) = 0.3
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half4 _Hot;
            float4 _HotMin;
            float4 _HotMax;
            float4x4 _ToModel;
            float _Mirror;
            half _Flash;
            float _Outline;
            half _Fill;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
        struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };
        Varyings vert(Attributes i)
        {
            Varyings o;
            o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
            o.positionCS = TransformWorldToHClip(o.positionWS);
            o.normalWS = TransformObjectToWorldNormal(i.normalOS);
            return o;
        }
        Varyings vertOutline(Attributes i)
        {
            Varyings o = vert(i);
            float2 n = mul((float3x3)UNITY_MATRIX_VP, o.normalWS).xy;
            o.positionCS.xy += n / max(1e-4, length(n)) * (_Outline * 2.0 * o.positionCS.w);
            return o;
        }
        half Hot(float3 positionWS)
        {
            float3 p = mul(_ToModel, float4(positionWS, 1)).xyz;
            p.x = lerp(p.x, abs(p.x), _Mirror);
            float3 k = smoothstep(_HotMin.xyz - 0.04, _HotMin.xyz + 0.04, p) * (1.0 - smoothstep(_HotMax.xyz - 0.04, _HotMax.xyz + 0.04, p));
            return k.x * k.y * k.z;
        }
        ENDHLSL

        Pass
        {
            Name "Depth"
            ColorMask 0
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "Outline"
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex vertOutline
            #pragma fragment frag
            half4 frag(Varyings i) : SV_Target
            {
                half3 c = lerp(_Color.rgb, _Hot.rgb, Hot(i.positionWS));
                return half4(lerp(c, 1, 0.25 + 0.5 * _Flash), 0.9);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Body"
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag(Varyings i) : SV_Target
            {
                float3 v = normalize(_WorldSpaceCameraPos - i.positionWS);
                float3 n = normalize(i.normalWS);
                n *= dot(n, v) < 0 ? -1.0 : 1.0;
                half rim = pow(1.0 - saturate(dot(n, v)), 2.2);
                half light = 0.55 + 0.45 * saturate(dot(n, normalize(float3(-0.4, 0.8, -0.45))));
                half edge = saturate(length(fwidth(n)) * 0.9);
                half hot = Hot(i.positionWS);
                half3 c = lerp(_Color.rgb, _Hot.rgb, hot);
                half a = saturate(_Fill * light + rim * 0.55 + edge * 0.5 + hot * 0.25 + _Flash * 0.4);
                c = lerp(c * (0.7 + 0.3 * light), 1, saturate(rim * 0.3 + edge * 0.35 + _Flash * 0.6));
                return half4(c, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

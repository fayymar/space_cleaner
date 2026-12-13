// Space Cleaner M12 - suit scanner pulse (augmented reality of the helmet, not a physical blast).
// Drawn on a unit sphere scaled to the current pulse radius around the player:
//  * "Shell": a faint translucent cyan bubble with a thin latitude/longitude grid. Depth-tested (LEqual), so vessel
//    walls hide it - the pulse never shows through the capsule or the ship.
//  * "Sweep": where the pulse front meets real surfaces (debris, wrecks, hull) a soft band of light runs over them;
//    world positions come from the camera depth texture, so only what is actually there lights up.
// Additive, no textures, two draws per frame while a pulse is running. _Intensity carries the player's effect setting
// (and the reduced-flashes mode: lower and softer front).
Shader "SpaceCleaner/ScanPulse"
{
    Properties
    {
        _Color ("Color", Color) = (0.22, 0.87, 0.92, 1)
        _Origin ("Origin (world)", Vector) = (0, 0, 0, 0)
        _Radius ("Radius", Float) = 10
        _Width ("Front width", Float) = 2.5
        _Intensity ("Intensity", Range(0, 2)) = 1
        _Shell ("Shell opacity", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float4 _Origin;
            float _Radius;
            float _Width;
            half _Intensity;
            half _Shell;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
        struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };
        Varyings vert(Attributes i)
        {
            Varyings o;
            float3 dir = normalize(i.positionOS.xyz);
            float3 ws = _Origin.xyz + dir * _Radius;
            o.positionWS = ws;
            o.positionCS = TransformWorldToHClip(ws);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "Shell"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Front
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragShell
            half Line(float v, float width)
            {
                float f = abs(frac(v) - 0.5);
                float w = fwidth(v) * width;
                return saturate(1.0 - (0.5 - f) / max(w, 1e-4));
            }
            half4 fragShell(Varyings i) : SV_Target
            {
                float3 d = normalize(i.positionWS - _Origin.xyz);
                float lat = asin(clamp(d.y, -1.0, 1.0)) / PI * 18.0;
                float lon = atan2(d.z, d.x) / PI * 24.0;
                half grid = max(Line(lat, 1.2), Line(lon, 1.2));
                half tint = 0.035h + grid * 0.22h;
                return half4(_Color.rgb * tint * _Intensity * _Shell, 0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Sweep"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest Always
            Cull Front
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragSweep
            half4 fragSweep(Varyings i) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float depth = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
                if (depth <= 1e-6) discard; // sky: nothing there
            #else
                depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
                if (depth >= 1.0 - 1e-6) discard;
            #endif
                float3 ws = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                float d = distance(ws, _Origin.xyz);
                float x = (d - _Radius) / max(_Width, 0.05);
                half front = exp(-x * x * 2.0);
                half trail = (d < _Radius) ? saturate(1.0 - (_Radius - d) / (_Width * 8.0)) * 0.22h : 0.0h;
                return half4(_Color.rgb * (front + trail) * _Intensity, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

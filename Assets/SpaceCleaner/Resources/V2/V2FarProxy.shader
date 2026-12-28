// Space Cleaner V2 - far-field debris proxies in ONE draw call.
// Every original ID has a fixed slot with its proxy transform (unit cube fitted to the model) and colour in GPU
// buffers that change only when a piece leaves or re-enters the field; each frame the CPU uploads only the list of
// visible slots (one uint per instance). Lit by the main light and the ambient probe, opaque, no shadows.
Shader "SpaceCleaner/V2FarProxy"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "V2FarProxy"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            ZTest LEqual
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/SpaceCleaner/Resources/Look/ScLook.hlsl"

            StructuredBuffer<float4x4> _V2Matrices;
            StructuredBuffer<float4> _V2Albedo;
            StructuredBuffer<float4> _V2Glow;
            StructuredBuffer<uint> _V2Visible;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                uint instanceID : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float4 albedo : TEXCOORD1;
                float4 glow : TEXCOORD2;
                float dist : TEXCOORD3;
                half3 flash : TEXCOORD4;
            };

            Varyings vert(Attributes i)
            {
                uint slot = _V2Visible[i.instanceID];
                float4x4 m = _V2Matrices[slot];
                Varyings o;
                float3 posWS = mul(m, float4(i.positionOS, 1.0)).xyz;
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = normalize(mul((float3x3)m, i.normalOS));
                o.albedo = _V2Albedo[slot];
                o.glow = _V2Glow[slot];
                o.dist = distance(_WorldSpaceCameraPos, posWS);
                o.flash = ScFlashLight(o.albedo.rgb, o.normalWS, posWS); // junk near the recycler is often in this tier
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                Light l = GetMainLight();
                half3 n = normalize(i.normalWS);
                half nd = saturate(dot(n, l.direction));
                half3 ambient = SampleSH(n);
                half3 c = i.albedo.rgb * (l.color * nd + ambient);
                // switchable graphics pass (LookSettings): zero globals leave the colour as it was; a rare find never darkens
                half rare = step(0.001h, i.glow.r + i.glow.g + i.glow.b);
                c = lerp(ScDepthGrade(ScSunCap(c), i.dist), c, rare);
                return half4(c + i.flash + i.glow.rgb * (_ScRare.x > 0.0 ? _ScRare.x : 1.0), 1.0h);
            }
            ENDHLSL
        }
    }
}

// Space Cleaner: URP PBR surface used by the switchable graphics pass on junk, the hull, the container and hall pipes.
// Same maps and lighting call as URP Lit, plus: wear in object space, frost, clear coat (the calculation of URP Complex Lit),
// distance separation of the field and a brightness ceiling below the bloom threshold. Only LookMaterials creates
// materials with it; with the pass off the original URP Lit materials are drawn.
// No shader_feature on purpose: the materials are made at run time, so the build would strip such variants.
Shader "SpaceCleaner/LookLit"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base", 2D) = "white" {}
        [MainColor] _BaseColor ("Base colour", Color) = (1, 1, 1, 1)
        [Normal] _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal scale", Float) = 1
        _MetallicGlossMap ("Metallic (R) smoothness (A)", 2D) = "white" {}
        _Metallic ("Metallic", Float) = 0
        _Smoothness ("Smoothness", Float) = 0.5
        _HasMask ("Has metallic map", Float) = 0
        _OcclusionMap ("Occlusion (G)", 2D) = "white" {}
        _OcclusionStrength ("Occlusion strength", Float) = 1
        _EmissionMap ("Emission", 2D) = "white" {}
        [HDR] _EmissionColor ("Emission colour", Color) = (0, 0, 0, 1)
        _DetailAlbedoMap ("Detail albedo x2", 2D) = "linearGrey" {}
        [Normal] _DetailNormalMap ("Detail normal", 2D) = "bump" {}
        _DetailNormalMapScale ("Detail normal scale", Float) = 0
        _Wear ("Wear", Float) = 0
        _WearFade ("Wear fade from, to (m), large, fine tile (m)", Vector) = (12, 45, 2.6, 0.7)
        _Frost ("Frost", Float) = 0
        _CoatMask ("Clear coat", Float) = 0
        _CoatSmoothness ("Clear coat smoothness", Float) = 0.85
        _Field ("Part of the junk field", Float) = 0
        _Lift ("Least light in shadow", Float) = 0
        _Contour ("Cold contour on shadow sides", Float) = 1
        [HDR] _RimGlow ("Glow of the outline (rare finds)", Color) = (0, 0, 0, 0)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        _Soot0 ("Soot 0 (object space, radius)", Vector) = (0, 0, 0, 0)
        _Soot1 ("Soot 1", Vector) = (0, 0, 0, 0)
        _Soot2 ("Soot 2", Vector) = (0, 0, 0, 0)
        _Soot3 ("Soot 3", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" }

        Cull [_Cull]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _DetailAlbedoMap_ST;
            half4 _BaseColor;
            half4 _EmissionColor;
            half4 _RimGlow;
            float4 _WearFade;
            float4 _Soot0;
            float4 _Soot1;
            float4 _Soot2;
            float4 _Soot3;
            half _BumpScale;
            half _Metallic;
            half _Smoothness;
            half _HasMask;
            half _OcclusionStrength;
            half _DetailNormalMapScale;
            half _Wear;
            half _Frost;
            half _CoatMask;
            half _CoatSmoothness;
            half _Field;
            half _Contour;
            half _Lift;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local_fragment _ _CLEARCOAT
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ScLook.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
            TEXTURE2D(_OcclusionMap); SAMPLER(sampler_OcclusionMap);
            TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);
            TEXTURE2D(_DetailAlbedoMap); SAMPLER(sampler_DetailAlbedoMap);
            TEXTURE2D(_DetailNormalMap); SAMPLER(sampler_DetailNormalMap);
            TEXTURE2D(_ScWearTex); SAMPLER(sampler_ScWearTex); // R soft patches, G scratches, B grain (LookMaterials)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 tangentWS : TEXCOORD3;
                float3 metric : TEXCOORD4;   // object space in metres
                half3 normalOS : TEXCOORD5;
                float3 positionOS : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                VertexNormalInputs n = GetVertexNormalInputs(i.normalOS, i.tangentOS);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = n.normalWS;
                o.tangentWS = half4(n.tangentWS, i.tangentOS.w * GetOddNegativeScale());
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                float4x4 m = GetObjectToWorldMatrix();
                o.metric = i.positionOS.xyz * length(float3(m._m00, m._m10, m._m20));
                o.normalOS = i.normalOS;
                o.positionOS = i.positionOS.xyz;
                return o;
            }

            half3 WearSample(float3 p, half3 w, float tile)
            {
                float3 q = p / tile;
                return SAMPLE_TEXTURE2D(_ScWearTex, sampler_ScWearTex, q.zy).rgb * w.x
                     + SAMPLE_TEXTURE2D(_ScWearTex, sampler_ScWearTex, q.xz).rgb * w.y
                     + SAMPLE_TEXTURE2D(_ScWearTex, sampler_ScWearTex, q.xy).rgb * w.z;
            }

            half SootAt(float3 p, float4 s, half noise)
            {
                return s.w > 0.0 ? 1.0h - smoothstep(0.45, 1.0, length(p - s.xyz) / s.w + (noise - 0.5h) * 0.5h) : 0.0h;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float dist = distance(_WorldSpaceCameraPos, i.positionWS);
                half4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                float2 duv = i.uv * _DetailAlbedoMap_ST.xy + _DetailAlbedoMap_ST.zw;
                half3 detail = SAMPLE_TEXTURE2D(_DetailAlbedoMap, sampler_DetailAlbedoMap, duv).rgb;
                half4 mask = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, i.uv);
                half metallic = lerp(_Metallic, mask.r, _HasMask);
                half smoothness = lerp(1.0h, mask.a, _HasMask) * _Smoothness;
                half occlusion = LerpWhiteTo(SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, i.uv).g, _OcclusionStrength);
                half3 emission = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, i.uv).rgb * _EmissionColor.rgb;
                half3 nts = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                half edge = smoothstep(0.10h, 0.40h, 1.0h - nts.z); // panel seams, hatches and bevels bend the normal map
                half3 dn = UnpackNormalScale(SAMPLE_TEXTURE2D(_DetailNormalMap, sampler_DetailNormalMap, duv), _DetailNormalMapScale);
                nts = normalize(half3(nts.xy + dn.xy, nts.z * dn.z));
                half3 albedo = base.rgb * detail * half(2.0);
                half coat = _CoatMask;

                half wearK = _Wear * (1.0h - smoothstep(_WearFade.x, _WearFade.y, dist));
                if (wearK > 0.001h || _Frost > 0.001h)
                {
                    half3 w = pow(abs(i.normalOS), 4.0h);
                    w /= max(w.x + w.y + w.z, 1e-4h);
                    half3 big = WearSample(i.metric, w, _WearFade.z);
                    // a second, turned and rescaled reading hides the repeat of the texture
                    half3 big2 = WearSample(i.metric.yzx * 1.0 + 7.31, w.yzx, _WearFade.z * 1.618);
                    half3 fine = WearSample(i.metric.zxy + 3.7, w.zxy, _WearFade.w);
                    half patch = smoothstep(0.42h, 0.72h, big.r * 0.6h + big2.r * 0.4h);
                    half paint = 1.0h - smoothstep(0.35h, 0.7h, metallic);

                    // 1. sun-bleached paint in large soft patches
                    half3 faded = lerp(albedo, ScLuma(albedo).xxx, 0.12h) * 1.06h + 0.01h; // the paint keeps its hue
                    // sunlit white paint is at its ceiling already, so the patches must also read as darker, dirtier paint between them
                    half3 dirty = albedo * half3(0.84h, 0.83h, 0.82h);
                    albedo = lerp(albedo, lerp(dirty, faded, patch), paint * wearK * (0.55h + 0.45h * abs(2.0h * patch - 1.0h)));
                    smoothness = lerp(smoothness, smoothness * 0.65h, paint * wearK);

                    // 2. fine scratches, and paint rubbed down to metal on edges
                    half scratch = fine.g * (0.25h + 0.5h * big2.r);
                    half rubbed = saturate(edge * 1.5h - (1.0h - big.b) * 0.7h);
                    // far away the scratches average into a grey film over the paint, so they belong to close range only
                    half closeUp = 1.0h - smoothstep(4.0, 16.0, dist);
                    half bare = saturate(max(scratch * closeUp, rubbed * (0.35h + 0.65h * closeUp))) * paint * wearK * 0.75h;
                    albedo = lerp(albedo, half3(0.60h, 0.61h, 0.62h), bare);
                    metallic = lerp(metallic, 0.95h, bare);
                    smoothness = lerp(smoothness, 0.62h, bare);
                    coat *= 1.0h - bare;

                    // 3. soot around the nozzles
                    half soot = max(max(SootAt(i.positionOS, _Soot0, big.r), SootAt(i.positionOS, _Soot1, big.r)),
                                    max(SootAt(i.positionOS, _Soot2, big.r), SootAt(i.positionOS, _Soot3, big.r))) * _Wear;
                    albedo *= lerp(1.0h, 0.14h, soot);
                    metallic *= 1.0h - 0.7h * soot;
                    smoothness = lerp(smoothness, 0.12h, soot);
                    coat *= 1.0h - soot;

                    // 4. frost: a thin crust of grains; their tilt gives the glints under a lamp
                    half frost = _Frost * smoothstep(0.38h, 0.62h, big.r * 0.65h + big2.b * 0.35h);
                    albedo = lerp(albedo, half3(0.70h, 0.80h, 0.88h), frost * 0.55h);
                    metallic *= 1.0h - 0.8h * frost;
                    smoothness = lerp(smoothness, 0.45h + 0.45h * step(0.72h, fine.b), frost);
                    nts = normalize(nts + half3(fine.b - 0.5h, big2.b - 0.5h, 0.0h) * (frost * 0.7h));
                }

                half3 nws = normalize(i.normalWS);
                half3 tws = i.tangentWS.xyz;
                half3 bws = cross(nws, tws) * i.tangentWS.w;
                half3x3 tbn = half3x3(tws, bws, nws);

                InputData input = (InputData)0;
                input.positionWS = i.positionWS;
                input.positionCS = i.positionCS;
                input.normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(nts, tbn));
                input.tangentToWorld = tbn;
                input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                input.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                #else
                input.shadowCoord = float4(0, 0, 0, 0);
                #endif
                input.bakedGI = SampleSH(input.normalWS);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                input.shadowMask = half4(1, 1, 1, 1);

                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo;
                s.metallic = saturate(metallic);
                s.smoothness = saturate(smoothness);
                s.normalTS = nts;
                s.occlusion = occlusion;
                s.alpha = 1.0h;
                s.clearCoatMask = saturate(coat);
                s.clearCoatSmoothness = _CoatSmoothness;

                half3 c = UniversalFragmentPBR(input, s).rgb;
                c += ScContour(input.normalWS, input.viewDirectionWS, GetMainLight().direction) * ((0.35h + ScLuma(albedo)) * _Contour);
                c += albedo * (_Lift * occlusion);
                // the scanner and hover tints raise the base colour above 1: those pieces keep their full strength
                half lit = step(1.05h, max(_BaseColor.r, max(_BaseColor.g, _BaseColor.b)));
                c = lerp(ScSunCap(c), c, lit);
                c = lerp(c, ScDepthGrade(c, dist), _Field * (1.0h - lit));
                // from afar an outline is thinner than a pixel, so a rare find then glows with its whole shape
                emission += _RimGlow.rgb * lerp(pow(1.0h - saturate(dot(input.normalWS, input.viewDirectionWS)), 3.0h), 0.55h, smoothstep(25.0, 75.0, dist));
                emission += ScFlashLight(albedo, input.normalWS, i.positionWS) * _Contour;
                return half4(c + emission, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                float3 p = TransformObjectToWorld(i.positionOS.xyz);
                float3 n = TransformObjectToWorldNormal(i.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 l = normalize(_LightPosition - p);
                #else
                float3 l = _LightDirection;
                #endif
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(p, n, l));
                #if UNITY_REVERSED_Z
                o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                return o;
            }
            half frag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; half3 normalWS : TEXCOORD0; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return half4(NormalizeNormalPerPixel(i.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}

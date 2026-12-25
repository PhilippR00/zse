Shader "ZSE/CharacterPBR"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo (sRGB)", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _AlbedoGain("Albedo Gain", Range(0.5, 4.0)) = 1.0
        [NoScaleOffset] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Scale", Range(0.0, 2.0)) = 1.0
        [NoScaleOffset] _MaskMap("MaskMap (R=Metallic, G=AO, B=DirtBloodMask, A=Smoothness)", 2D) = "white" {}
        _MetallicScale("Metallic Multiplier", Range(0.0, 1.5)) = 1.0
        _SmoothnessScale("Smoothness Multiplier", Range(0.0, 1.5)) = 1.0
        _OcclusionStrength("AO Strength", Range(0.0, 1.0)) = 0.85

        [Header(Close Range Micro Detail)]
        [NoScaleOffset] _DetailBumpMap("Detail Micro-Detail Normal", 2D) = "bump" {}
        _DetailTiling("Detail Tiling", Range(1.0, 48.0)) = 14.0
        _DetailBumpScale("Detail Normal Scale", Range(0.0, 1.0)) = 0.22

        [Header(Multi Zone Co op MPB Variation)]
        [NoScaleOffset] _ZoneMaskMap("ZoneMask (R=Primary, G=Secondary, B=PatchAccent)", 2D) = "black" {}
        _UseZoneMask("Use Zone Mask", Float) = 0.0
        _SecondaryTint("Secondary Tint", Color) = (1, 1, 1, 1)
        _PatchColor("Patch Accent Color", Color) = (1, 1, 1, 1)

        [Header(Dynamic Dirt and Blood MPB)]
        _DirtAmount("Dirt / Grime Amount", Range(0.0, 1.0)) = 0.0
        _DirtColor("Dry Dirt Color", Color) = (0.20, 0.17, 0.14, 1)
        _BloodAmount("Fresh Blood Amount", Range(0.0, 1.0)) = 0.0
        _BloodColor("Fresh Blood Color", Color) = (0.24, 0.022, 0.018, 1)

        [Header(Skin Fake SSS)]
        _SssStrength("SSS Strength", Range(0.0, 1.0)) = 0.42
        _SssColor("SSS Color", Color) = (0.86, 0.30, 0.18, 1)

        [Header(Cloth Fabric Sheen)]
        _SheenStrength("Sheen Strength", Range(0.0, 1.0)) = 0.32
        _SheenColor("Sheen Color", Color) = (0.74, 0.72, 0.68, 1)

        [Header(Hair Alpha Clip and Anisotropy)]
        _Cutoff("Hair Alpha Cutoff", Range(0.0, 1.0)) = 0.25
        _HairSpecStrength("Hair Aniso Specular Strength", Range(0.0, 1.0)) = 0.32
        _HairRootShadow("Hair Root Shadow Strength", Range(0.0, 1.0)) = 0.35

        [Header(Optional Emission)]
        [NoScaleOffset] _EmissionMap("Emission Map", 2D) = "black" {}
        [HDR] _EmissionColor("Emission Color", Color) = (0, 0, 0, 1)

        [Header(Culling)]
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull Mode", Float) = 2
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);
        SAMPLER(sampler_BumpMap);
        TEXTURE2D(_MaskMap);
        SAMPLER(sampler_MaskMap);
        TEXTURE2D(_DetailBumpMap);
        SAMPLER(sampler_DetailBumpMap);
        TEXTURE2D(_ZoneMaskMap);
        SAMPLER(sampler_ZoneMaskMap);
        TEXTURE2D(_EmissionMap);
        SAMPLER(sampler_EmissionMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _AlbedoGain;
            half _BumpScale;
            half _MetallicScale;
            half _SmoothnessScale;
            half _OcclusionStrength;
            float _DetailTiling;
            half _DetailBumpScale;
            half _UseZoneMask;
            half4 _SecondaryTint;
            half4 _PatchColor;
            half _DirtAmount;
            half4 _DirtColor;
            half _BloodAmount;
            half4 _BloodColor;
            half _SssStrength;
            half4 _SssColor;
            half _SheenStrength;
            half4 _SheenColor;
            half _Cutoff;
            half _HairSpecStrength;
            half _HairRootShadow;
            half4 _EmissionColor;
            float _Cull;
        CBUFFER_END

        half CharacterBayer4x4(float2 pixelPos)
        {
            int2 p = int2(floor(pixelPos)) & 3;
            int x0 = p.x & 1;
            int y0 = p.y & 1;
            int x1 = (p.x >> 1) & 1;
            int y1 = (p.y >> 1) & 1;
            int v = ((x0 ^ y0) << 3) | (y0 << 2) | ((x1 ^ y1) << 1) | y1;
            return (half(v) + 0.5h) * (1.0h / 16.0h);
        }

        void ClipHairDithered(half alpha, float2 pixelPos)
        {
            half edgeLow = max(0.001h, _Cutoff - 0.12h);
            half edgeHigh = max(edgeLow, saturate(_Cutoff + 0.12h));
            half dither = CharacterBayer4x4(pixelPos);
            half threshold = lerp(edgeLow, edgeHigh, dither);
            clip(alpha - threshold);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CharacterVert
            #pragma fragment CharacterFrag

            #pragma shader_feature_local _CHAR_MODE_SKIN _CHAR_MODE_CLOTH _CHAR_MODE_HAIR

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fragment _ _WRITE_RENDERING_LAYERS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ PROBE_VOLUMES_L1 PROBE_VOLUMES_L2
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                float2 lightmapUV : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3  normalWS   : TEXCOORD2;
                half4  tangentWS  : TEXCOORD3;
                half   fogFactor  : TEXCOORD4;
                half3  vertexSH   : TEXCOORD5;
                float2 lightmapUV : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings CharacterVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);

                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.normalWS = normInputs.normalWS;
                real sign = input.tangentOS.w * GetOddNegativeScale();
                output.tangentWS = half4(normInputs.tangentWS, sign);
                output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                output.lightmapUV = input.lightmapUV * unity_LightmapST.xy + unity_LightmapST.zw;
                output.vertexSH = SampleProbeSHVertex(posInputs.positionWS, normInputs.normalWS, viewDirWS);
                return output;
            }

            half3 EvaluateSkinSssLobe(half3 normalWS, half3 viewDirWS, Light light, half sssStrength, half3 sssColor, half3 albedo)
            {
                half rawNdotL = dot(normalWS, light.direction);
                const half wrap = 0.45h;
                half wrapped = saturate((rawNdotL + wrap) / (1.0h + wrap));
                half lambert = saturate(rawNdotL);
                // Focus fake-SSS strictly around the terminator so lit planes never blow out into wax
                half terminatorScatter = saturate(wrapped - lambert);

                half backDot = saturate(dot(viewDirWS, -light.direction));
                half fresnel = pow(saturate(1.0h - saturate(dot(normalWS, viewDirWS))), 2.2h);
                half backScatter = pow(backDot, 3.0h) * (0.25h + 0.75h * fresnel) * 0.45h;

                half distAtten = (half)light.distanceAttenuation;
                half shadowAtten = light.shadowAttenuation;
                half scatterAmt = terminatorScatter * lerp(0.32h, 1.0h, shadowAtten) + backScatter * shadowAtten;
                return light.color * (distAtten * scatterAmt * sssStrength) * sssColor * albedo;
            }

            half3 EvaluateHairKajiyaKay(half3 strandDirWS, half3 normalWS, half3 viewDirWS, Light light, half specStrength, half3 hairAlbedo)
            {
                half3 lightDir = light.direction;
                half3 halfVec = SafeNormalize(lightDir + viewDirWS);

                half3 tPrimary = SafeNormalize(strandDirWS + normalWS * 0.14h);
                half3 tSecondary = SafeNormalize(strandDirWS - normalWS * 0.22h);

                half t1DotH = dot(tPrimary, halfVec);
                half t2DotH = dot(tSecondary, halfVec);
                half sin1 = sqrt(saturate(1.0h - t1DotH * t1DotH));
                half sin2 = sqrt(saturate(1.0h - t2DotH * t2DotH));

                half specPrimary = pow(sin1, 56.0h) * smoothstep(-0.6h, 0.2h, t1DotH) * 0.30h;
                half specSecondary = pow(sin2, 18.0h) * 0.18h;

                half wrapNdotL = saturate(dot(normalWS, lightDir) * 0.70h + 0.30h);
                half atten = (half)(light.distanceAttenuation * light.shadowAttenuation);

                half3 hairTint = max(hairAlbedo * 1.45h, half3(0.10h, 0.08h, 0.06h));
                half3 aniso = specPrimary * lerp(hairTint, half3(0.75h, 0.70h, 0.65h), 0.30h) + specSecondary * hairTint;
                return light.color * (atten * wrapNdotL * specStrength) * aniso;
            }

            void CharacterFrag(
                Varyings input,
            #if defined(_CHAR_MODE_HAIR)
                FRONT_FACE_TYPE isFrontFace : FRONT_FACE_SEMANTIC,
            #endif
                out half4 outColor : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
            #if defined(_CHAR_MODE_HAIR)
                ClipHairDithered(baseSample.a, input.positionCS.xy);
            #endif

                half4 maskSample = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, input.uv);
                half3 albedo = baseSample.rgb * _AlbedoGain;
                half metallic = saturate(maskSample.r * _MetallicScale);
                half aoRaw = maskSample.g;
                half dirtBloodMask = maskSample.b;
                half smoothness = saturate(maskSample.a * _SmoothnessScale);

                half cavity = saturate((0.86h - aoRaw) * 1.85h);
                half bloodFactor = 0.0h;

            #if defined(_CHAR_MODE_SKIN)
                albedo *= _BaseColor.rgb;

                // Matte grime in recesses and mask channel
                half dirtFactor = saturate((cavity * 0.65h + dirtBloodMask * 0.65h) * _DirtAmount);
                albedo = lerp(albedo, _DirtColor.rgb, dirtFactor * 0.80h);
                metallic *= (1.0h - dirtFactor * 0.80h);
                smoothness *= (1.0h - dirtFactor * 0.65h);

                // Fresh wet blood raises local smoothness for realistic glistening highlights
                half bloodMask = saturate(dirtBloodMask * 0.85h + cavity * 0.45h);
                bloodFactor = saturate(bloodMask * _BloodAmount * 1.25h);
                albedo = lerp(albedo, _BloodColor.rgb, bloodFactor * 0.88h);
                smoothness = lerp(smoothness, max(smoothness, 0.76h), bloodFactor);
            #elif defined(_CHAR_MODE_HAIR)
                albedo *= _BaseColor.rgb;
                half cardEdge = sin(saturate(input.uv.y) * 3.14159265h);
                half rootShadow = lerp(1.0h - _HairRootShadow * 0.28h, 1.0h, smoothstep(0.0h, 1.0h, cardEdge));
                albedo *= rootShadow;
                metallic = 0.0h;
                smoothness = 0.14h;
            #else
                // Cloth / Outfit mode (default when no mode keyword is enabled)
                if (_UseZoneMask > 0.5h)
                {
                    half3 zoneMask = SAMPLE_TEXTURE2D(_ZoneMaskMap, sampler_ZoneMaskMap, input.uv).rgb;
                    half rW = saturate(zoneMask.r);
                    half gW = saturate(zoneMask.g);
                    half bW = saturate(zoneMask.b);
                    half clothLuma = dot(albedo, half3(0.299h, 0.587h, 0.114h));
                    half baseDelta = saturate(length(half3(1.0h, 1.0h, 1.0h) - _BaseColor.rgb) * 1.65h);
                    half3 primaryCol = lerp(albedo * _BaseColor.rgb, _BaseColor.rgb * (clothLuma * 2.15h), baseDelta * 0.85h);
                    half secDelta = saturate(length(half3(1.0h, 1.0h, 1.0h) - _SecondaryTint.rgb) * 1.65h);
                    half3 secondaryCol = lerp(albedo * _SecondaryTint.rgb, _SecondaryTint.rgb * (clothLuma * 2.15h), secDelta * 0.72h);
                    albedo = lerp(albedo, primaryCol, rW);
                    albedo = lerp(albedo, secondaryCol, gW);
                    half patchDetail = lerp(0.72h, 1.18h, saturate(dot(baseSample.rgb * _AlbedoGain, half3(0.299h, 0.587h, 0.114h))));
                    albedo = lerp(albedo, _PatchColor.rgb * patchDetail, bW);
                }
                else
                {
                    albedo *= _BaseColor.rgb;
                    half foldWeight = saturate((0.75h - aoRaw) * 0.45h);
                    albedo = lerp(albedo, albedo * _SecondaryTint.rgb, foldWeight * 0.28h);
                }

                // Matte dirt/grime accumulation
                half dirtFactor = saturate((cavity * 0.65h + dirtBloodMask * 0.65h) * _DirtAmount);
                albedo = lerp(albedo, _DirtColor.rgb, dirtFactor * 0.82h);
                metallic *= (1.0h - dirtFactor * 0.75h);
                smoothness *= (1.0h - dirtFactor * 0.62h);

                // Slightly glossy blood soak on cloth/leather
                half bloodMask = saturate(dirtBloodMask * 0.85h + cavity * 0.45h);
                bloodFactor = saturate(bloodMask * _BloodAmount * 1.25h);
                albedo = lerp(albedo, _BloodColor.rgb, bloodFactor * 0.86h);
                smoothness = lerp(smoothness, max(smoothness, 0.72h), bloodFactor);
            #endif

                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);

            #if !defined(_CHAR_MODE_HAIR)
                if (_DetailBumpScale > 0.004h)
                {
                    float camDist = distance(_WorldSpaceCameraPos, input.positionWS);
                #if defined(_CHAR_MODE_SKIN)
                    // Pore micro-normal fades softly between 0.4m and 4.2m
                    half detailFade = (half)saturate(1.0 - (camDist - 0.4) / 3.8);
                #else
                    // Fabric weave micro-normal fades softly between 0.4m and 4.6m
                    half detailFade = (half)saturate(1.0 - (camDist - 0.4) / 4.2);
                #endif
                    if (detailFade > 0.01h)
                    {
                        half3 detN = UnpackNormalScale(
                            SAMPLE_TEXTURE2D(_DetailBumpMap, sampler_DetailBumpMap, input.uv * _DetailTiling),
                            _DetailBumpScale * detailFade);
                        normalTS = NormalizeNormalPerPixel(half3(normalTS.xy + detN.xy, normalTS.z * detN.z));
                    }
                }
            #endif

                half3 nWS = NormalizeNormalPerPixel(input.normalWS);
            #if defined(_CHAR_MODE_HAIR)
                nWS = IS_FRONT_VFACE(isFrontFace, nWS, -nWS);
            #endif
                half3 tWS = NormalizeNormalPerPixel(input.tangentWS.xyz);
                half3 bWS = cross(nWS, tWS) * input.tangentWS.w;
                half3 finalN = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, half3x3(tWS, bWS, nWS)));

                half occlusion = lerp(1.0h, aoRaw, _OcclusionStrength);
                half3 emission = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, input.uv).rgb * _EmissionColor.rgb;

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.alpha = 1.0h;
                surfaceData.metallic = saturate(metallic);
                surfaceData.smoothness = saturate(smoothness);
                surfaceData.normalTS = normalTS;
                surfaceData.occlusion = occlusion;
                surfaceData.emission = emission;

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = finalN;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

                GIParams giParams = (GIParams)0;
                giParams.staticLightmapUV = input.lightmapUV;
                giParams.vertexSH = input.vertexSH;
                giParams.positionWS = inputData.positionWS;
                giParams.normalWS = inputData.normalWS;
                giParams.viewDirWS = inputData.viewDirectionWS;
                giParams.positionSS = input.positionCS.xy;
                giParams.isSurfaceTypeTransparent = false;
                InitializeBakedGI(giParams, inputData.bakedGI, inputData.shadowMask);

                URP_LIGHT_ACCUM4 color = UniversalFragmentPBR(
                    inputData, surfaceData,
                    /*isSpecularSetup*/ false,
                    /*useSpecularHighlights*/ true,
                    /*useAlphaPremultiply*/ false,
                    /*useClearCoat*/ false,
                    /*receiveShadows*/ true,
                    /*isSurfaceTypeTransparent*/ false,
                    /*useEnvironmentReflections*/ true);

                half3 extraLight = half3(0.0h, 0.0h, 0.0h);

            #if defined(_CHAR_MODE_SKIN)
                half effectiveSss = _SssStrength * (1.0h - metallic) * (1.0h - bloodFactor * 0.55h);
                if (effectiveSss > 0.004h)
                {
                    half4 shadowMask = CalculateShadowMask(inputData);
                    AmbientOcclusionFactor aoFactor = CreateAmbientOcclusionFactor(inputData, surfaceData, false);
                    uint meshRenderingLayers = GetMeshRenderingLayer();

                    Light mainLight = GetMainLight(inputData, shadowMask, aoFactor, true, false);
                    if (IsMatchingLightLayer(mainLight, meshRenderingLayers))
                    {
                        extraLight += EvaluateSkinSssLobe(finalN, inputData.viewDirectionWS, mainLight, effectiveSss, _SssColor.rgb, albedo);
                    }

                    #if defined(_ADDITIONAL_LIGHTS)
                        uint pixelLightCount = GetAdditionalLightsCount();

                        #if USE_CLUSTER_LIGHT_LOOP
                        [loop] for (uint lightIndex = 0u; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++lightIndex)
                        {
                            CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                            Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor, true, false);
                            if (IsMatchingLightLayer(light, meshRenderingLayers))
                            {
                                extraLight += EvaluateSkinSssLobe(finalN, inputData.viewDirectionWS, light, effectiveSss, _SssColor.rgb, albedo);
                            }
                        }
                        #endif

                        LIGHT_LOOP_BEGIN(pixelLightCount)
                            Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor, true, false);
                            if (IsMatchingLightLayer(light, meshRenderingLayers))
                            {
                                extraLight += EvaluateSkinSssLobe(finalN, inputData.viewDirectionWS, light, effectiveSss, _SssColor.rgb, albedo);
                            }
                        LIGHT_LOOP_END
                    #endif

                    // Subtle indirect GI subsurface warmth in ambient bounce light
                    extraLight += inputData.bakedGI * (_SssColor.rgb * effectiveSss * 0.14h) * albedo * occlusion;
                }
            #elif defined(_CHAR_MODE_HAIR)
                if (_HairSpecStrength > 0.004h)
                {
                    half4 shadowMask = CalculateShadowMask(inputData);
                    AmbientOcclusionFactor aoFactor = CreateAmbientOcclusionFactor(inputData, surfaceData, false);
                    uint meshRenderingLayers = GetMeshRenderingLayer();
                    half3 hairStrandDir = NormalizeNormalPerPixel(bWS);

                    Light mainLight = GetMainLight(inputData, shadowMask, aoFactor, true, false);
                    if (IsMatchingLightLayer(mainLight, meshRenderingLayers))
                    {
                        extraLight += EvaluateHairKajiyaKay(hairStrandDir, finalN, inputData.viewDirectionWS, mainLight, _HairSpecStrength, albedo);
                    }

                    #if defined(_ADDITIONAL_LIGHTS)
                        uint pixelLightCount = GetAdditionalLightsCount();

                        #if USE_CLUSTER_LIGHT_LOOP
                        [loop] for (uint lightIndex = 0u; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++lightIndex)
                        {
                            CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                            Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor, true, false);
                            if (IsMatchingLightLayer(light, meshRenderingLayers))
                            {
                                extraLight += EvaluateHairKajiyaKay(hairStrandDir, finalN, inputData.viewDirectionWS, light, _HairSpecStrength, albedo);
                            }
                        }
                        #endif

                        LIGHT_LOOP_BEGIN(pixelLightCount)
                            Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor, true, false);
                            if (IsMatchingLightLayer(light, meshRenderingLayers))
                            {
                                extraLight += EvaluateHairKajiyaKay(hairStrandDir, finalN, inputData.viewDirectionWS, light, _HairSpecStrength, albedo);
                            }
                        LIGHT_LOOP_END
                    #endif
                }
            #else
                if (_SheenStrength > 0.004h)
                {
                    half4 shadowMask = CalculateShadowMask(inputData);
                    AmbientOcclusionFactor aoFactor = CreateAmbientOcclusionFactor(inputData, surfaceData, false);
                    uint meshRenderingLayers = GetMeshRenderingLayer();

                    half NdotV = saturate(dot(finalN, inputData.viewDirectionWS));
                    half sheenMask = pow(saturate(1.0h - NdotV), 3.2h) * _SheenStrength * (1.0h - metallic) * (1.0h - smoothness * 0.75h);

                    half3 sheenLight = inputData.bakedGI;
                    Light mainLight = GetMainLight(inputData, shadowMask, aoFactor, true, false);
                    if (IsMatchingLightLayer(mainLight, meshRenderingLayers))
                    {
                        half wrapNdotL = saturate(dot(finalN, mainLight.direction) * 0.5h + 0.5h);
                        half atten = (half)(mainLight.distanceAttenuation * lerp(0.25h, 1.0h, mainLight.shadowAttenuation));
                        sheenLight = max(sheenLight, mainLight.color * (atten * wrapNdotL * 0.48h));
                    }

                    #if defined(_ADDITIONAL_LIGHTS)
                        uint pixelLightCount = GetAdditionalLightsCount();

                        #if USE_CLUSTER_LIGHT_LOOP
                        [loop] for (uint lightIndex = 0u; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++lightIndex)
                        {
                            CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                            Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor, true, false);
                            if (IsMatchingLightLayer(light, meshRenderingLayers))
                            {
                                half wrapNdotL = saturate(dot(finalN, light.direction) * 0.5h + 0.5h);
                                half atten = (half)(light.distanceAttenuation * lerp(0.25h, 1.0h, light.shadowAttenuation));
                                sheenLight += light.color * (atten * wrapNdotL * 0.48h);
                            }
                        }
                        #endif

                        LIGHT_LOOP_BEGIN(pixelLightCount)
                            Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor, true, false);
                            if (IsMatchingLightLayer(light, meshRenderingLayers))
                            {
                                half wrapNdotL = saturate(dot(finalN, light.direction) * 0.5h + 0.5h);
                                half atten = (half)(light.distanceAttenuation * lerp(0.25h, 1.0h, light.shadowAttenuation));
                                sheenLight += light.color * (atten * wrapNdotL * 0.48h);
                            }
                        LIGHT_LOOP_END
                    #endif

                    extraLight += sheenLight * _SheenColor.rgb * sheenMask * occlusion;
                }
            #endif

                color.rgb += extraLight;
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                outColor = half4(color.rgb, 1.0h);
            #ifdef _WRITE_RENDERING_LAYERS
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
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
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma shader_feature_local _CHAR_MODE_HAIR
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            #if defined(_CHAR_MODE_HAIR)
                float2 uv         : TEXCOORD0;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            #if defined(_CHAR_MODE_HAIR)
                float2 uv         : TEXCOORD0;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings ShadowPassVertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirWS = normalize(_LightPosition - posWS);
                #else
                    float3 lightDirWS = _LightDirection;
                #endif
                float4 posCS = TransformWorldToHClip(ApplyShadowBias(posWS, normWS, lightDirWS));
                #if UNITY_REVERSED_Z
                    posCS.z = min(posCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    posCS.z = max(posCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                output.positionCS = posCS;
            #if defined(_CHAR_MODE_HAIR)
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            #endif
                return output;
            }

            half4 ShadowPassFragment(Varyings input) : SV_Target
            {
            #if defined(_CHAR_MODE_HAIR)
                half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a;
                ClipHairDithered(alpha, input.positionCS.xy);
            #endif
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma shader_feature_local _CHAR_MODE_HAIR
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
            #if defined(_CHAR_MODE_HAIR)
                float2 uv         : TEXCOORD0;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            #if defined(_CHAR_MODE_HAIR)
                float2 uv         : TEXCOORD0;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
            #if defined(_CHAR_MODE_HAIR)
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            #endif
                return output;
            }

            half DepthFrag(Varyings input) : SV_Target
            {
            #if defined(_CHAR_MODE_HAIR)
                half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a;
                ClipHairDithered(alpha, input.positionCS.xy);
            #endif
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag
            #pragma shader_feature_local_fragment _CHAR_MODE_HAIR
            #pragma multi_compile_fragment _ _WRITE_RENDERING_LAYERS
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                half3  normalWS   : TEXCOORD1;
                half4  tangentWS  : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthNormalsVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.normalWS = normInputs.normalWS;
                real sign = input.tangentOS.w * GetOddNegativeScale();
                output.tangentWS = half4(normInputs.tangentWS, sign);
                return output;
            }

            void DepthNormalsFrag(
                Varyings input,
            #if defined(_CHAR_MODE_HAIR)
                FRONT_FACE_TYPE isFrontFace : FRONT_FACE_SEMANTIC,
            #endif
                out half4 outNormalWS : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
            #if defined(_CHAR_MODE_HAIR)
                half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a;
                ClipHairDithered(alpha, input.positionCS.xy);
            #endif
                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);
                half3 nWS = NormalizeNormalPerPixel(input.normalWS);
            #if defined(_CHAR_MODE_HAIR)
                nWS = IS_FRONT_VFACE(isFrontFace, nWS, -nWS);
            #endif
                half3 tWS = NormalizeNormalPerPixel(input.tangentWS.xyz);
                half3 bWS = cross(nWS, tWS) * input.tangentWS.w;
                half3 finalN = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, half3x3(tWS, bWS, nWS)));
                outNormalWS = half4(finalN, 0.0h);
            #ifdef _WRITE_RENDERING_LAYERS
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}

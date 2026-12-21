Shader "ZSE/EnvironmentPBR"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        [NoScaleOffset] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Scale", Range(0.0, 2.0)) = 1.0
        [NoScaleOffset] _MetallicGlossMap("Metallic (RGB) Smoothness (A)", 2D) = "white" {}
        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.18
        [NoScaleOffset] _OcclusionMap("Occlusion", 2D) = "white" {}
        _OcclusionStrength("Occlusion Strength", Range(0.0, 1.0)) = 0.72

        [Header(Dry Late Autumn Macro Breakup)]
        _MacroNoiseScale("World Macro Noise Scale", Range(0.01, 0.5)) = 0.085
        _MacroVariation("Macro Color Variation", Range(0.0, 0.35)) = 0.14
        _MicroRoughnessVar("Dry Micro Roughness Var", Range(0.0, 0.25)) = 0.08

        [Header(Dry Plinth Dirt and Moss)]
        _GroundDirtHeight("Plinth Dirt Height (m)", Range(0.0, 2.0)) = 0.75
        _GroundDirtStrength("Dry Plinth Dirt Strength", Range(0.0, 1.0)) = 0.42
        _GroundDirtColor("Dry Plinth Dirt Color", Color) = (0.28, 0.26, 0.22, 1)
        _DryMossStrength("Dry Plinth Moss Strength", Range(0.0, 1.0)) = 0.18
        _DryMossColor("Dry Plinth Moss Color", Color) = (0.24, 0.29, 0.20, 1)
        _UseObjectYPlinth("Use Object Local Y for Plinth (0=Off, 1=On)", Range(0.0, 1.0)) = 1.0

        [Header(V4 Weathering Streaks and Vertex Masks)]
        _VertexWeatheringStrength("Vertex Color Weathering Strength", Range(0.0, 1.5)) = 0.65
        _VertexGrimeColor("Vertex Grime Color (R invert mask)", Color) = (0.17, 0.16, 0.14, 1)
        _VertexMossColor("Vertex Moss Color (G invert mask)", Color) = (0.20, 0.27, 0.16, 1)
        _VertexEdgeWearColor("Vertex Edge Wear Color (B invert mask)", Color) = (0.58, 0.55, 0.50, 1)
        _StreakScale("Vertical Streak Scale", Range(0.05, 2.0)) = 0.42
        _StreakStrength("Vertical Streak Strength", Range(0.0, 1.0)) = 0.26
        _StreakColor("Vertical Streak Color", Color) = (0.16, 0.15, 0.13, 1)
        _MoistureVar("Subtle Moisture Smoothness Var", Range(0.0, 0.25)) = 0.06

        [Header(Close Range Detail Normal)]
        [NoScaleOffset] _DetailBumpMap("Detail Normal Map", 2D) = "bump" {}
        _DetailTiling("Detail Tiling", Range(1.0, 16.0)) = 4.5
        _DetailBumpScale("Detail Normal Scale", Range(0.0, 1.0)) = 0.25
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
        TEXTURE2D(_MetallicGlossMap);
        SAMPLER(sampler_MetallicGlossMap);
        TEXTURE2D(_OcclusionMap);
        SAMPLER(sampler_OcclusionMap);
        TEXTURE2D(_DetailBumpMap);
        SAMPLER(sampler_DetailBumpMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _BumpScale;
            half _Metallic;
            half _Smoothness;
            half _OcclusionStrength;
            float _MacroNoiseScale;
            half _MacroVariation;
            half _MicroRoughnessVar;
            float _GroundDirtHeight;
            half _GroundDirtStrength;
            half4 _GroundDirtColor;
            half _DryMossStrength;
            half4 _DryMossColor;
            half _UseObjectYPlinth;
            half _VertexWeatheringStrength;
            half4 _VertexGrimeColor;
            half4 _VertexMossColor;
            half4 _VertexEdgeWearColor;
            float _StreakScale;
            half _StreakStrength;
            half4 _StreakColor;
            half _MoistureVar;
            float _DetailTiling;
            half _DetailBumpScale;
        CBUFFER_END

        // Fast analytic 2D value noise (zero extra texture fetch, SRP-batcher safe)
        float ZseHash21(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float ZseValueNoise2D(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            float2 u = f * f * (3.0 - 2.0 * f);
            float a = ZseHash21(i);
            float b = ZseHash21(i + float2(1.0, 0.0));
            float c = ZseHash21(i + float2(0.0, 1.0));
            float d = ZseHash21(i + float2(1.0, 1.0));
            return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
        }

        float ZseFbm2D(float2 p)
        {
            float n = 0.0;
            n += 0.60 * ZseValueNoise2D(p);
            n += 0.28 * ZseValueNoise2D(p * 2.17 + float2(13.7, 7.3));
            n += 0.12 * ZseValueNoise2D(p * 4.61 + float2(5.1, 19.4));
            return n;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex EnvVert
            #pragma fragment EnvFrag

            #pragma shader_feature_local_fragment _NORMALMAP
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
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
            #if defined(_DBUFFER)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
            #endif

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float4 color      : COLOR;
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
                float  localY     : TEXCOORD5;
                half3  vertexSH   : TEXCOORD6;
                float2 lightmapUV : TEXCOORD7;
                half4  color      : TEXCOORD8;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings EnvVert(Attributes input)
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
                output.localY = input.positionOS.y;
                output.lightmapUV = input.lightmapUV * unity_LightmapST.xy + unity_LightmapST.zw;
                output.vertexSH = SampleProbeSHVertex(posInputs.positionWS, normInputs.normalWS, viewDirWS);
                output.color = (half4)input.color;
                return output;
            }

            void EnvFrag(
                Varyings input,
                out half4 outColor : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half3 albedo = baseSample.rgb * _BaseColor.rgb;

                // 1. World-space macro breakup (eliminates tiling repetition on long walls, asphalt & roofs)
                float2 macroCoord = (input.positionWS.xz + input.positionWS.y * 0.45) * _MacroNoiseScale;
                half macroN = (half)ZseFbm2D(macroCoord);
                half wearMacroN = (half)ZseFbm2D(input.positionWS.xz * (_MacroNoiseScale * 2.35) + float2(7.1, 3.9));
                half breakup = 1.0h + (macroN - 0.5h) * (2.0h * _MacroVariation) + (wearMacroN - 0.5h) * (_MacroVariation * 0.45h);
                // Subtle warm-dust / cool-shadow micro shift (late autumn overcast)
                half3 dryTint = lerp(half3(0.94h, 0.96h, 0.99h), half3(1.05h, 1.01h, 0.95h), macroN);
                albedo *= breakup * dryTint;

                // 2. Metallic, smoothness & micro-roughness variation
                half metallic = _Metallic;
                half smoothness = _Smoothness;
                #if defined(_METALLICSPECGLOSSMAP)
                    half4 msSample = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, input.uv);
                    metallic = msSample.r * max(0.01h, _Metallic > 0.001h ? 1.0h : 0.0h) + (_Metallic * (1.0h - step(0.001h, msSample.r)));
                    smoothness = msSample.a * _Smoothness * 2.2h;
                #endif
                half microN = (half)ZseValueNoise2D(input.positionWS.xz * 0.75 + input.positionWS.y * 0.65);
                smoothness = saturate(smoothness + (microN - 0.5h) * _MicroRoughnessVar);

                // Subtle oil/moisture smoothness variation (broad low-frequency patches, restrained matte-satin)
                half moisturePatch = (half)ZseFbm2D(input.positionWS.xz * 0.14 + input.positionWS.y * 0.08 + float2(21.4, 9.2));
                half moistureMask = smoothstep(0.54h, 0.86h, moisturePatch);
                smoothness = saturate(smoothness + moistureMask * _MoistureVar);
                albedo *= (1.0h - moistureMask * 0.055h);

                half wallMask = saturate(1.0h - abs(input.normalWS.y) * 0.78h);
                half extraAO = 0.0h;

                // 3. World-space vertical rain / dirt streaks on vertical walls
                if (_StreakStrength > 0.005h)
                {
                    float2 streakCoord = float2(input.positionWS.x + input.positionWS.z, input.positionWS.y * 0.18) * _StreakScale;
                    half broadStreak = (half)ZseFbm2D(streakCoord);
                    half fineStreak = (half)ZseValueNoise2D(float2(streakCoord.x * 2.65 + 4.3, streakCoord.y * 0.48));
                    half streakCombined = broadStreak * 0.65h + fineStreak * 0.35h;
                    half streakMask = smoothstep(0.45h, 0.84h, streakCombined) * wallMask;
                    half streakFactor = streakMask * _StreakStrength;
                    albedo = lerp(albedo, _StreakColor.rgb * (0.82h + 0.32h * microN), streakFactor);
                    smoothness = lerp(smoothness, max(smoothness * 0.78h, 0.08h), streakFactor * 0.6h);
                    extraAO += streakFactor * 0.22h;
                }

                // 4. Reinforced plinth dirt splash & patchy moss gradient near ground contact
                if (_UseObjectYPlinth > 0.5h && _GroundDirtHeight > 0.01f)
                {
                    half noiseH = (macroN - 0.5h) * 0.42h;
                    half hNorm = saturate((half)(input.localY / _GroundDirtHeight) + noiseH);
                    half plinthMask = (1.0h - hNorm) * (1.0h - hNorm);
                    half dirtSplash = saturate(0.75h + 0.55h * wearMacroN);
                    half dirtFactor = saturate(plinthMask * wallMask * dirtSplash * _GroundDirtStrength);
                    albedo = lerp(albedo, _GroundDirtColor.rgb * (0.82h + 0.34h * microN), dirtFactor);

                    // Patchy moss pockets near base
                    half mossNoise = saturate((macroN * 0.65h + wearMacroN * 0.35h - 0.34h) * 2.8h);
                    half mossFactor = saturate(plinthMask * wallMask * mossNoise * _DryMossStrength * 1.15h);
                    albedo = lerp(albedo, _DryMossColor.rgb * (0.84h + 0.28h * microN), mossFactor);

                    // Plinth grime & moss stay matte
                    smoothness *= (1.0h - saturate(dirtFactor + mossFactor) * 0.58h);
                    extraAO += saturate(dirtFactor * 0.18h + mossFactor * 0.14h);
                }

                // 5. Inverted Vertex-Color weathering mask: white (1,1,1,1) = 0 weathering (100% legacy & Map02 safe!)
                //    R = grime under sills/eaves, G = plinth/damp moss, B = edge wear / chipped trim
                if (_VertexWeatheringStrength > 0.005h)
                {
                    half3 vcMask = saturate(1.0h - input.color.rgb) * _VertexWeatheringStrength;
                    half vGrime = saturate(vcMask.r * (0.72h + 0.48h * wearMacroN));
                    half vMoss = saturate(vcMask.g * (0.55h + 0.85h * saturate(macroN * 0.8h + 0.2h)));
                    half vWear = saturate(vcMask.b * (0.70h + 0.45h * microN));

                    albedo = lerp(albedo, _VertexGrimeColor.rgb * (0.82h + 0.32h * microN), saturate(vGrime * 0.72h));
                    albedo = lerp(albedo, _VertexMossColor.rgb * (0.80h + 0.35h * wearMacroN), saturate(vMoss * 0.68h));
                    albedo = lerp(albedo, lerp(albedo * 1.16h, _VertexEdgeWearColor.rgb, 0.55h), saturate(vWear * 0.48h));

                    smoothness *= (1.0h - saturate(vGrime * 0.52h + vMoss * 0.60h));
                    smoothness = saturate(smoothness + vWear * 0.04h);
                    extraAO += saturate(vGrime * 0.28h + vMoss * 0.20h);
                }

                // 6. Primary normal + close-range micro detail normal (fades smoothly by 12m)
                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);
                if (_DetailBumpScale > 0.005h)
                {
                    float camDist = distance(_WorldSpaceCameraPos, input.positionWS);
                    half detailFade = (half)saturate(1.0 - (camDist - 3.5) / 8.5);
                    if (detailFade > 0.01h)
                    {
                        half3 detN = UnpackNormalScale(
                            SAMPLE_TEXTURE2D(_DetailBumpMap, sampler_DetailBumpMap, input.uv * _DetailTiling),
                            _DetailBumpScale * detailFade);
                        normalTS = NormalizeNormalPerPixel(half3(normalTS.xy + detN.xy, normalTS.z * detN.z));
                    }
                }

                half3 nWS = NormalizeNormalPerPixel(input.normalWS);
                half3 tWS = NormalizeNormalPerPixel(input.tangentWS.xyz);
                half3 bWS = cross(nWS, tWS) * input.tangentWS.w;
                half3 finalN = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, half3x3(tWS, bWS, nWS)));

                half aoSample = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, input.uv).g;
                half occlusion = lerp(1.0h, aoSample, _OcclusionStrength) * (1.0h - saturate(extraAO));

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.alpha = 1.0h;
                surfaceData.metallic = saturate(metallic);
                surfaceData.smoothness = saturate(smoothness);
                surfaceData.normalTS = normalTS;
                surfaceData.occlusion = saturate(occlusion);

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = finalN;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

                // Receive URP DBuffer decals (cracks, dry moss, quarantine stencils, dry leaves, oil stains)
                #if defined(_DBUFFER)
                    ApplyDecalToSurfaceData(input.positionCS, surfaceData, inputData, false);
                #endif

                GIParams giParams = (GIParams)0;
                giParams.staticLightmapUV = input.lightmapUV;
                giParams.vertexSH = input.vertexSH;
                giParams.positionWS = inputData.positionWS;
                giParams.normalWS = inputData.normalWS;
                giParams.viewDirWS = inputData.viewDirectionWS;
                giParams.positionSS = input.positionCS.xy;
                giParams.isSurfaceTypeTransparent = false;
                InitializeBakedGI(giParams, inputData.bakedGI, inputData.shadowMask);

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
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
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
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
                return output;
            }

            half4 ShadowPassFragment(Varyings input) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half DepthFrag(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag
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
                out half4 outNormalWS : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);
                half3 nWS = NormalizeNormalPerPixel(input.normalWS);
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

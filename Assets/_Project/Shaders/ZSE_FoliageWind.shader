Shader "ZSE/FoliageWind"
{
    Properties
    {
        [MainTexture] _BaseMap("Foliage Atlas (RGBA)", 2D) = "white" {}
        [MainColor] _BaseColor("Color Tint", Color) = (1, 1, 1, 1)
        [NoScaleOffset] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Scale", Range(0.0, 2.0)) = 0.65
        _Cutoff("Alpha Cutoff", Range(0.05, 0.95)) = 0.42
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.14
        _TranslucencyStrength("Backlight Translucency", Range(0.0, 1.5)) = 0.42
        _TranslucencyColor("Translucency Tint", Color) = (0.95, 0.72, 0.36, 1)
        _WindSpeed("Wind Speed", Range(0.0, 5.0)) = 1.35
        _WindStrength("Wind Strength", Range(0.0, 0.4)) = 0.075
        _WindTurbulence("Wind Flutter", Range(0.0, 0.25)) = 0.03
        _GroundTintStrength("Root Ground Blend", Range(0.0, 1.0)) = 0.0
        _GroundTintColor("Root Ground Color", Color) = (0.28, 0.30, 0.18, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "TransparentCutout"
            "Queue" = "AlphaTest"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);
        SAMPLER(sampler_BumpMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _BumpScale;
            half _Cutoff;
            half _Smoothness;
            half _TranslucencyStrength;
            half4 _TranslucencyColor;
            float _WindSpeed;
            float _WindStrength;
            float _WindTurbulence;
            half _GroundTintStrength;
            half4 _GroundTintColor;
        CBUFFER_END

        float3 ComputeFoliageWindOffsetWS(float3 positionWS, float weight)
        {
            float t = _Time.y * _WindSpeed;
            float phase = positionWS.x * 0.23 + positionWS.z * 0.19;
            float gust = sin(t + phase) + 0.45 * sin(t * 1.73 + phase * 1.9);
            float flutter = sin(t * 3.1 + positionWS.x * 2.4 + positionWS.y * 1.7 + positionWS.z * 2.1);
            float w = saturate(weight);
            float3 offset;
            offset.x = (gust * _WindStrength + flutter * _WindTurbulence) * w;
            offset.y = (flutter * _WindTurbulence * 0.35) * w;
            offset.z = (cos(t * 0.85 + phase * 1.3) * _WindStrength * 0.7 + flutter * _WindTurbulence * 0.6) * w;
            return offset;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex FoliageVert
            #pragma fragment FoliageFrag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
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
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float3 positionWS  : TEXCOORD1;
                half3  normalWS    : TEXCOORD2;
                half4  tangentWS   : TEXCOORD3;
                half   fogFactor   : TEXCOORD4;
                half   rootWeight  : TEXCOORD5;
                half3  vertexSH    : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings FoliageVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                // Vertex color R carries explicit wind weight (0 at roots/trunk, 1 at branch/blade tips);
                // default vertex color is white (1) when absent, modulated cleanly by local height.
                float windWeight = input.color.r * saturate(input.positionOS.y * 0.65 + 0.15);
                posWS += ComputeFoliageWindOffsetWS(posWS, windWeight);

                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(posWS);

                output.positionWS = posWS;
                output.positionCS = TransformWorldToHClip(posWS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.normalWS = normInputs.normalWS;
                real sign = input.tangentOS.w * GetOddNegativeScale();
                output.tangentWS = half4(normInputs.tangentWS, sign);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                output.rootWeight = input.color.g; // 0 at ground root, 1 at tip for ground cover
                output.vertexSH = SampleProbeSHVertex(posWS, normInputs.normalWS, viewDirWS);
                return output;
            }

            half4 FoliageFrag(Varyings input, half facing : VFACE) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 albedoAlpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                clip(albedoAlpha.a - _Cutoff);

                half3 albedo = albedoAlpha.rgb * _BaseColor.rgb;
                if (_GroundTintStrength > 0.001h)
                {
                    half rootMask = saturate(1.0h - input.rootWeight) * _GroundTintStrength;
                    albedo = lerp(albedo, _GroundTintColor.rgb, rootMask);
                }

                // Subtle normal-map micro detail blended onto spherical outward canopy normals
                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);
                half3 nWS = NormalizeNormalPerPixel(input.normalWS);
                half3 tWS = NormalizeNormalPerPixel(input.tangentWS.xyz);
                half3 bWS = cross(nWS, tWS) * input.tangentWS.w;
                half3 mappedN = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, half3x3(tWS, bWS, nWS)));
                // Keep spherical outward normal mostly intact on backfaces so foliage canopies stay softly volumetric
                half3 finalN = facing < 0 ? NormalizeNormalPerPixel(lerp(nWS, -mappedN, 0.25h)) : mappedN;

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = finalN;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

                GIParams giParams = (GIParams)0;
                giParams.vertexSH = input.vertexSH;
                giParams.positionWS = inputData.positionWS;
                giParams.normalWS = inputData.normalWS;
                giParams.viewDirWS = inputData.viewDirectionWS;
                giParams.positionSS = input.positionCS.xy;
                giParams.isSurfaceTypeTransparent = false;
                InitializeBakedGI(giParams, inputData.bakedGI, inputData.shadowMask);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.alpha = 1.0h;
                surfaceData.metallic = 0.0h;
                surfaceData.smoothness = _Smoothness;
                surfaceData.normalTS = half3(0, 0, 1);
                surfaceData.occlusion = 1.0h;

                half4 color = UniversalFragmentPBR(inputData, surfaceData);

                // Warm late-autumn sun translucency / subsurface leaf scatter
                Light mainLight = GetMainLight(inputData.shadowCoord, inputData.positionWS, inputData.shadowMask);
                half backDot = saturate(dot(inputData.viewDirectionWS, -mainLight.direction));
                half wrapLight = saturate(dot(finalN, mainLight.direction) * 0.5h + 0.5h);
                half transTerm = (pow(backDot, 2.5h) * 0.75h + wrapLight * 0.25h) * mainLight.shadowAttenuation;
                color.rgb += albedo * mainLight.color * _TranslucencyColor.rgb * (transTerm * _TranslucencyStrength);

                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return half4(color.rgb, 1.0h);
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
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float windWeight = input.color.r * saturate(input.positionOS.y * 0.65 + 0.15);
                posWS += ComputeFoliageWindOffsetWS(posWS, windWeight);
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
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a;
                clip(alpha - _Cutoff);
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
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float windWeight = input.color.r * saturate(input.positionOS.y * 0.65 + 0.15);
                posWS += ComputeFoliageWindOffsetWS(posWS, windWeight);
                output.positionCS = TransformWorldToHClip(posWS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half DepthFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a;
                clip(alpha - _Cutoff);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthNormVert
            #pragma fragment DepthNormFrag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                half3  normalWS   : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthNormVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float windWeight = input.color.r * saturate(input.positionOS.y * 0.65 + 0.15);
                posWS += ComputeFoliageWindOffsetWS(posWS, windWeight);
                output.positionCS = TransformWorldToHClip(posWS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 DepthNormFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a;
                clip(alpha - _Cutoff);
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0h);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}

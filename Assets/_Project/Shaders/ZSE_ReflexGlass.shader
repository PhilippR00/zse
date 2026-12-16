Shader "ZSE/ReflexGlass"
{
    Properties
    {
        _TintColor("Anti-Reflective Glass Tint (A = Base Opacity)", Color) = (0.28, 0.62, 0.68, 0.10)
        _FresnelColor("Fresnel Coating Sheen Color", Color) = (0.48, 0.80, 0.88, 1.0)
        _FresnelPower("Fresnel Power", Range(1.0, 8.0)) = 4.0
        _FresnelStrength("Fresnel Edge Sheen Strength", Range(0.0, 0.6)) = 0.22
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ReflexGlassForward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex GlassVert
            #pragma fragment GlassFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TintColor;
                half4 _FresnelColor;
                half _FresnelPower;
                half _FresnelStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3  normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings GlassVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            half4 GlassFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 nWS = normalize(input.normalWS);
                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half ndotv = saturate(abs(dot(nWS, viewDirWS)));
                half fresnel = pow(1.0h - ndotv, _FresnelPower) * _FresnelStrength;

                // Subtle lens vignette at rim so optic glass reads cleanly without blocking center sightline (>85% clear!)
                float2 centered = input.uv - 0.5;
                half radial = (half)saturate(length(centered) * 2.0);
                half rimGlow = smoothstep(0.65h, 1.0h, radial) * 0.08h;

                half alpha = saturate(_TintColor.a + fresnel + rimGlow);
                half3 col = lerp(_TintColor.rgb, _FresnelColor.rgb, saturate(fresnel * 3.0h + rimGlow * 2.0h));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}

Shader "ZSE/FlashlightCone"
{
    Properties
    {
        _BaseColor("Beam Color", Color) = (1.0, 0.92, 0.76, 1.0)
        _Intensity("Peak Opacity", Range(0.0, 0.5)) = 0.14
        _EdgeSoftness("Fresnel Edge Power", Range(0.5, 6.0)) = 2.0
        _FarFalloff("Axial Far Falloff", Range(0.5, 5.0)) = 2.2
        _NearFade("Near Emitter Fade (UV.y)", Range(0.0, 0.25)) = 0.045
        _CameraFadeNear("Camera Fade Near (m)", Range(0.0, 2.0)) = 0.35
        _CameraFadeFar("Camera Fade Far (m)", Range(0.5, 5.0)) = 1.6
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
            Name "FlashlightConeForward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ConeVert
            #pragma fragment ConeFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Intensity;
                half _EdgeSoftness;
                half _FarFalloff;
                half _NearFade;
                half _CameraFadeNear;
                half _CameraFadeFar;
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

            Varyings ConeVert(Attributes input)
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

            half4 ConeFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 nWS = normalize(input.normalWS);
                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half ndotv = saturate(abs(dot(nWS, viewDirWS)));
                half edgeFade = pow(ndotv, _EdgeSoftness);

                half uvY = saturate((half)input.uv.y);
                half nearFade = smoothstep(0.0h, max(_NearFade, 0.001h), uvY);
                half farFade = pow(saturate(1.0h - uvY), _FarFalloff);

                half camDist = (half)length(_WorldSpaceCameraPos - input.positionWS);
                half camFade = smoothstep(_CameraFadeNear, max(_CameraFadeFar, _CameraFadeNear + 0.01h), camDist);

                half alpha = saturate(_Intensity * edgeFade * nearFade * farFade * camFade * _BaseColor.a);
                return half4(_BaseColor.rgb, alpha);
            }
            ENDHLSL
        }
    }
}

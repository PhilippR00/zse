Shader "ZSE/ReflexReticle"
{
    Properties
    {
        [HDR] _ReticleColor("Reticle HDR Color", Color) = (3.40, 0.52, 0.36, 1.0)
        _DotRadius("Center 2-MOA Dot Radius", Range(0.008, 0.12)) = 0.036
        _RingRadius("Outer Ring Radius", Range(0.10, 0.45)) = 0.25
        _RingThickness("Outer Ring Thickness", Range(0.004, 0.05)) = 0.014
        _RingIntensity("Outer Ring Intensity", Range(0.0, 1.0)) = 0.55
        _ParallaxStrength("Optical Parallax Depth", Range(0.0, 0.35)) = 0.12
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+1"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ReflexReticleForward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ReticleVert
            #pragma fragment ReticleFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ReticleColor;
                half _DotRadius;
                half _RingRadius;
                half _RingThickness;
                half _RingIntensity;
                half _ParallaxStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 viewDirOS  : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings ReticleVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                float3 camOS = TransformWorldToObject(_WorldSpaceCameraPos);
                output.viewDirOS = camOS - input.positionOS.xyz;
                return output;
            }

            half4 ReticleFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 pRaw = input.uv - 0.5;
                // Circular optical window clip so reticle never bleeds past the reflex housing aperture
                float apertureDist = length(pRaw);
                half apertureMask = (half)(1.0 - smoothstep(0.42, 0.48, apertureDist));

                // Subtle view-ray optical parallax so the dot floats inside the sight glass
                float3 vOS = normalize(input.viewDirOS);
                float2 parallaxShift = clamp(vOS.xy * _ParallaxStrength, -0.14, 0.14);
                float2 p = pRaw + parallaxShift;

                float r = length(p);
                float aa = max(fwidth(r), 0.003);

                // Crisp analytic 2-MOA center dot + soft halo
                half dotCore = (half)(1.0 - smoothstep(_DotRadius - aa, _DotRadius + aa, r));
                half dotHalo = (half)exp(-r * r / max(1e-4, _DotRadius * _DotRadius * 3.8)) * 0.35h;

                // Subtle segmented 40-MOA outer tactical ring (4 clean ticks at N/S/E/W gaps)
                float ringDist = abs(r - _RingRadius);
                half ringLine = (half)(1.0 - smoothstep(_RingThickness * 0.5 - aa, _RingThickness * 0.5 + aa, ringDist));
                // Clean cardinal breaks around the ring for uncluttered target picture
                float ax = abs(p.x);
                float ay = abs(p.y);
                half gapMask = (half)(smoothstep(0.018, 0.036, min(ax, ay)));
                half outerRing = ringLine * gapMask * _RingIntensity;

                half intensity = saturate(dotCore + dotHalo + outerRing) * apertureMask;
                return half4(_ReticleColor.rgb * intensity, intensity);
            }
            ENDHLSL
        }
    }
}

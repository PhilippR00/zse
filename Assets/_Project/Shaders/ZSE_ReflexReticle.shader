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
        _ReticleStyle("Reticle Style (0=RedDot, 1=3xACOG, 2=6xMilDot)", Range(0, 2)) = 0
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
                half _ReticleStyle;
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

            float DistToSegment(float2 p, float2 a, float2 b)
            {
                float2 pa = p - a;
                float2 ba = b - a;
                float denom = max(dot(ba, ba), 1e-6);
                float h = saturate(dot(pa, ba) / denom);
                return length(pa - ba * h);
            }

            half4 ReticleFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 pRaw = input.uv - 0.5;
                // Circular optical window clip so reticle never bleeds past the reflex housing aperture
                float apertureDist = length(pRaw);
                half apertureMask = (half)(1.0 - smoothstep(0.42, 0.48, apertureDist));

                // Subtle view-ray optical parallax so the reticle floats inside the sight glass
                float3 vOS = normalize(input.viewDirOS);
                float2 parallaxShift = clamp(vOS.xy * _ParallaxStrength, -0.14, 0.14);
                float2 p = pRaw + parallaxShift;

                float r = length(p);
                float aa = max(fwidth(r), 0.003);
                float aaX = max(fwidth(p.x), 0.002);
                float aaY = max(fwidth(p.y), 0.002);
                float ax = abs(p.x);
                float ay = abs(p.y);

                half intensity = 0.0h;

                // Style 0: Analytic 2-MOA center dot + segmented 40-MOA outer tactical ring
                half dotCore = (half)(1.0 - smoothstep(_DotRadius - aa, _DotRadius + aa, r));
                half dotHalo = (half)exp(-r * r / max(1e-4, _DotRadius * _DotRadius * 3.8)) * 0.35h;
                float ringDist = abs(r - _RingRadius);
                half ringLine = (half)(1.0 - smoothstep(_RingThickness * 0.5 - aa, _RingThickness * 0.5 + aa, ringDist));
                half gapMask = (half)(smoothstep(0.018, 0.036, min(ax, ay)));
                half outerRing = ringLine * gapMask * _RingIntensity;
                half style0 = saturate(dotCore + dotHalo + outerRing);

                // Style 1: 3x Tactical ACOG chevron + vertical BDC ladder (3 distance ticks) + fine side stadia
                float2 apex = float2(0.0, 0.014);
                float2 legL = float2(-0.056, -0.044);
                float2 legR = float2(0.056, -0.044);
                float chevDist = min(DistToSegment(p, apex, legL), DistToSegment(p, apex, legR));
                half chevCore = (half)(1.0 - smoothstep(0.0075 - aa, 0.0075 + aa, chevDist));
                half chevHalo = (half)exp(-chevDist * chevDist / 0.00055) * 0.28h;

                half bdcSpine = (half)(1.0 - smoothstep(0.0038 - aaX, 0.0038 + aaX, ax))
                    * (half)(smoothstep(-0.36, -0.345, p.y) * (1.0 - smoothstep(-0.055, -0.048, p.y)));
                half tick1 = (half)(1.0 - smoothstep(0.0034 - aaY, 0.0034 + aaY, abs(p.y + 0.12)))
                    * (half)(1.0 - smoothstep(0.048 - aaX, 0.048 + aaX, ax));
                half tick2 = (half)(1.0 - smoothstep(0.0032 - aaY, 0.0032 + aaY, abs(p.y + 0.20)))
                    * (half)(1.0 - smoothstep(0.036 - aaX, 0.036 + aaX, ax));
                half tick3 = (half)(1.0 - smoothstep(0.0030 - aaY, 0.0030 + aaY, abs(p.y + 0.28)))
                    * (half)(1.0 - smoothstep(0.026 - aaX, 0.026 + aaX, ax));
                half horizLine1 = (half)(1.0 - smoothstep(0.0032 - aaY, 0.0032 + aaY, ay))
                    * (half)(smoothstep(0.092, 0.100, ax) * (1.0 - smoothstep(0.37, 0.39, ax)));
                half style1 = saturate(chevCore + chevHalo + max(max(bdcSpine, horizLine1), max(tick1, max(tick2, tick3))) * 0.78h);

                // Style 2: 6x Sniper Mil-Dot full precision crosshair + outer duplex posts + Mil-Dots + illuminated dot
                half innerH = (half)(1.0 - smoothstep(0.0026 - aaY, 0.0026 + aaY, ay))
                    * (half)(1.0 - smoothstep(0.41, 0.43, ax));
                half innerV = (half)(1.0 - smoothstep(0.0026 - aaX, 0.0026 + aaX, ax))
                    * (half)(1.0 - smoothstep(0.41, 0.43, ay));
                half postH = (half)(1.0 - smoothstep(0.0105 - aaY, 0.0105 + aaY, ay))
                    * (half)(smoothstep(0.225, 0.238, ax) * (1.0 - smoothstep(0.42, 0.44, ax)));
                half postV = (half)(1.0 - smoothstep(0.0105 - aaX, 0.0105 + aaX, ax))
                    * (half)(smoothstep(0.225, 0.238, ay) * (1.0 - smoothstep(0.42, 0.44, ay)));

                half milDots = 0.0h;
                [unroll]
                for (int i = 1; i <= 3; i++)
                {
                    float offset = i * 0.06;
                    float dMin = min(
                        min(length(p - float2(offset, 0.0)), length(p + float2(offset, 0.0))),
                        min(length(p - float2(0.0, offset)), length(p + float2(0.0, offset))));
                    milDots = max(milDots, (half)(1.0 - smoothstep(0.0075 - aa, 0.0075 + aa, dMin)));
                }

                half centerDot2 = (half)(1.0 - smoothstep(max(_DotRadius, 0.014h) - aa, max(_DotRadius, 0.014h) + aa, r));
                half centerHalo2 = (half)exp(-r * r / max(1e-4, _DotRadius * _DotRadius * 3.0)) * 0.30h;
                half reticleLines2 = max(max(innerH, innerV) * 0.62h, max(max(postH, postV) * 0.85h, milDots * 0.82h));
                half style2 = saturate(max(reticleLines2, centerDot2 + centerHalo2));

                if (_ReticleStyle < 0.5h)
                {
                    intensity = style0;
                }
                else if (_ReticleStyle < 1.5h)
                {
                    intensity = style1;
                }
                else
                {
                    intensity = style2;
                }

                intensity *= apertureMask;
                return half4(_ReticleColor.rgb * intensity, intensity);
            }
            ENDHLSL
        }
    }
}

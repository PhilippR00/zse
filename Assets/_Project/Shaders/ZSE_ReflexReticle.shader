Shader "ZSE/ReflexReticle"
{
    Properties
    {
        [HDR] _ReticleColor("Reticle HDR Color", Color) = (2.40, 0.08, 0.06, 1.0)
        _DotRadius("Center Dot Radius", Range(0.004, 0.12)) = 0.018
        _RingRadius("Outer Ring Radius", Range(0.10, 0.45)) = 0.26
        _RingThickness("Outer Ring Thickness", Range(0.004, 0.05)) = 0.012
        _RingIntensity("Outer Ring Intensity", Range(0.0, 1.0)) = 0.0
        _ParallaxStrength("Optical Parallax Depth", Range(0.0, 0.35)) = 0.06
        _ReticleStyle("Reticle Style (0=RedDot, 1=3xCrosshair, 2=6xCrosshair)", Range(0, 2)) = 0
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

            half4 ReticleFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 pRaw = input.uv - 0.5;
                // Subtle view-ray optical parallax so the reticle floats inside the sight glass
                float3 vOS = normalize(input.viewDirOS);
                float2 parallaxShift = clamp(vOS.xy * _ParallaxStrength, -0.08, 0.08);
                float2 p = pRaw + parallaxShift;

                float r = length(p);
                float aa = max(fwidth(r), 0.0022);
                float aaX = max(fwidth(p.x), 0.0018);
                float aaY = max(fwidth(p.y), 0.0018);
                float ax = abs(p.x);
                float ay = abs(p.y);

                half apertureMask = 1.0h;
                half intensity = 0.0h;

                if (_ReticleStyle < 0.5h)
                {
                    // Style 0: Small crisp red dot only (open reflex window, rectangular-rounded aperture clip)
                    float2 boxD = abs(pRaw) - float2(0.42, 0.39);
                    float boxDist = length(max(boxD, 0.0)) + min(max(boxD.x, boxD.y), 0.0);
                    apertureMask = (half)(1.0 - smoothstep(0.0, 0.035, boxDist));

                    half dotCore = (half)(1.0 - smoothstep(_DotRadius - aa, _DotRadius + aa, r));
                    half dotHalo = (half)exp(-r * r / max(1e-5, _DotRadius * _DotRadius * 1.45)) * 0.14h;
                    half outerRing = 0.0h;
                    if (_RingIntensity > 0.001h)
                    {
                        float ringDist = abs(r - _RingRadius);
                        half ringLine = (half)(1.0 - smoothstep(_RingThickness * 0.5 - aa, _RingThickness * 0.5 + aa, ringDist));
                        half gapMask = (half)(smoothstep(0.018, 0.036, min(ax, ay)));
                        outerRing = ringLine * gapMask * _RingIntensity;
                    }
                    intensity = saturate(dotCore + dotHalo + outerRing);
                }
                else if (_ReticleStyle < 1.5h)
                {
                    // Style 1: 3x scope thin crisp red crosshair + subtle fine BDC ticks + slim outer posts
                    float apertureDist = length(pRaw);
                    apertureMask = (half)(1.0 - smoothstep(0.42, 0.48, apertureDist));

                    float halfLineW = 0.0016;
                    half innerH = (half)(1.0 - smoothstep(halfLineW - aaY, halfLineW + aaY, ay))
                        * (half)(1.0 - smoothstep(0.42, 0.45, ax));
                    half innerV = (half)(1.0 - smoothstep(halfLineW - aaX, halfLineW + aaX, ax))
                        * (half)(1.0 - smoothstep(0.42, 0.45, ay));

                    half tick1 = (half)(1.0 - smoothstep(0.0014 - aaY, 0.0014 + aaY, abs(p.y + 0.10)))
                        * (half)(1.0 - smoothstep(0.032 - aaX, 0.032 + aaX, ax));
                    half tick2 = (half)(1.0 - smoothstep(0.0014 - aaY, 0.0014 + aaY, abs(p.y + 0.19)))
                        * (half)(1.0 - smoothstep(0.024 - aaX, 0.024 + aaX, ax));
                    half tick3 = (half)(1.0 - smoothstep(0.0014 - aaY, 0.0014 + aaY, abs(p.y + 0.28)))
                        * (half)(1.0 - smoothstep(0.016 - aaX, 0.016 + aaX, ax));

                    half postH = (half)(1.0 - smoothstep(0.0046 - aaY, 0.0046 + aaY, ay))
                        * (half)(smoothstep(0.28, 0.292, ax) * (1.0 - smoothstep(0.43, 0.46, ax)));
                    half postV = (half)(1.0 - smoothstep(0.0046 - aaX, 0.0046 + aaX, ax))
                        * (half)(smoothstep(0.28, 0.292, ay) * (1.0 - smoothstep(0.43, 0.46, ay)));

                    half centerDot = (half)(1.0 - smoothstep(_DotRadius - aa, _DotRadius + aa, r));
                    half centerHalo = (half)exp(-r * r / max(1e-5, _DotRadius * _DotRadius * 1.4)) * 0.10h;
                    half lines = max(max(innerH, innerV) * 0.85h, max(max(tick1, max(tick2, tick3)) * 0.72h, max(postH, postV) * 0.90h));
                    intensity = saturate(max(lines, centerDot + centerHalo));
                }
                else
                {
                    // Style 2: 6x sniper thin crisp red Mil-Dot precision crosshair + slim outer duplex posts
                    float apertureDist = length(pRaw);
                    apertureMask = (half)(1.0 - smoothstep(0.42, 0.48, apertureDist));

                    float halfLineW = 0.0014;
                    half innerH = (half)(1.0 - smoothstep(halfLineW - aaY, halfLineW + aaY, ay))
                        * (half)(1.0 - smoothstep(0.43, 0.46, ax));
                    half innerV = (half)(1.0 - smoothstep(halfLineW - aaX, halfLineW + aaX, ax))
                        * (half)(1.0 - smoothstep(0.43, 0.46, ay));
                    half postH = (half)(1.0 - smoothstep(0.0040 - aaY, 0.0040 + aaY, ay))
                        * (half)(smoothstep(0.30, 0.312, ax) * (1.0 - smoothstep(0.43, 0.46, ax)));
                    half postV = (half)(1.0 - smoothstep(0.0040 - aaX, 0.0040 + aaX, ax))
                        * (half)(smoothstep(0.30, 0.312, ay) * (1.0 - smoothstep(0.43, 0.46, ay)));

                    half milDots = 0.0h;
                    [unroll]
                    for (int i = 1; i <= 4; i++)
                    {
                        float offset = i * 0.06;
                        float dMin = min(
                            min(length(p - float2(offset, 0.0)), length(p + float2(offset, 0.0))),
                            min(length(p - float2(0.0, offset)), length(p + float2(0.0, offset))));
                        milDots = max(milDots, (half)(1.0 - smoothstep(0.0038 - aa, 0.0038 + aa, dMin)));
                    }

                    half centerDot2 = (half)(1.0 - smoothstep(_DotRadius - aa, _DotRadius + aa, r));
                    half centerHalo2 = (half)exp(-r * r / max(1e-5, _DotRadius * _DotRadius * 1.4)) * 0.10h;
                    half lines2 = max(max(innerH, innerV) * 0.85h, max(max(postH, postV) * 0.90h, milDots * 0.78h));
                    intensity = saturate(max(lines2, centerDot2 + centerHalo2));
                }

                intensity *= apertureMask;
                return half4(_ReticleColor.rgb * intensity, intensity);
            }
            ENDHLSL
        }
    }
}

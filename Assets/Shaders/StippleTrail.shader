Shader "Custom/StippleTrail"
{
    Properties
    {
        _BaseColor ("Tint Color", Color) = (0.90, 0.94, 1.0, 1.0)
        _Intensity ("HDR Intensity", Range(0.2, 5.0)) = 1.85
        _GrainDensity ("Stipple Density", Range(20.0, 260.0)) = 120.0
        _GrainContrast ("Stipple Contrast", Range(0.0, 1.0)) = 0.72
        _EdgeSoftness ("Cross-Section Softness", Range(1.2, 6.0)) = 2.6
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+18"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Blend SrcAlpha One
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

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
                half4  color      : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Intensity;
                half _GrainDensity;
                half _GrainContrast;
                half _EdgeSoftness;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float u = input.uv.x; // 0 = head (orb), 1 = tail end
                float v = input.uv.y; // 0..1 across width

                // Soft cross-section glow (bright thin spine + airy mist edges)
                float distCenter = abs(v * 2.0 - 1.0);
                float crossMask = pow(saturate(1.0 - distCenter), _EdgeSoftness);

                // Fine stipple dust breaking up the tail so it feels like light-smoke / sand afterimage
                float2 gUv1 = float2(u * _GrainDensity * 1.4 - _Time.y * 2.5, v * _GrainDensity * 0.55);
                float2 gUv2 = float2(u * _GrainDensity * 2.6 + _Time.y * 1.8, v * _GrainDensity * 0.95);
                float g1 = Hash21(floor(gUv1));
                float g2 = Hash21(floor(gUv2));
                float stipple = pow(g1, 1.8) * 0.65 + pow(g2, 2.6) * 0.55;
                // Keep head smoother, dissolve tail into fine stipple dust
                float tailDissolve = lerp(0.35, 1.0, saturate(u));
                float grainMask = lerp(1.0, stipple * 2.4, _GrainContrast * tailDissolve);

                // Smooth fade along tail
                float headSoft = smoothstep(0.0, 0.06, u);
                float tailFade = pow(saturate(1.0 - u), 1.6);

                half4 col = _BaseColor * input.color;
                half3 rgb = lerp(col.rgb, half3(1.0h, 1.0h, 1.0h), saturate(crossMask * 0.45h * (1.0h - u)));
                half alpha = saturate(col.a * crossMask * headSoft * tailFade * grainMask);

                return half4(rgb * _Intensity, alpha);
            }
            ENDHLSL
        }
    }
}

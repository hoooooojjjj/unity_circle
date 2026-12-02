Shader "Custom/EtherealStippleVeil"
{
    Properties
    {
        _BaseColor ("Base Mist Color", Color) = (0.85, 0.91, 0.95, 1.0)
        _CausticColor ("Fold Caustic Color", Color) = (1.0, 1.0, 1.0, 1.0)
        _Intensity ("HDR Intensity", Range(0.2, 6.0)) = 2.4
        _FoldPower ("Fold Caustic Sharpness", Range(1.0, 6.0)) = 2.6
        _CausticBoost ("Fold Caustic Boost", Range(0.5, 6.0)) = 3.2
        _GrainDensity ("Stipple Grain Density", Range(30.0, 320.0)) = 165.0
        _GrainContrast ("Stipple Contrast", Range(0.1, 1.0)) = 0.78
        _FlowSpeed ("Silk Drift Speed", Range(0.0, 2.0)) = 0.35
        _EndFade ("Length End Fade", Range(0.04, 0.35)) = 0.16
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
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                half4  color      : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _CausticColor;
                half _Intensity;
                half _FoldPower;
                half _CausticBoost;
                half _GrainDensity;
                half _GrainContrast;
                half _FlowSpeed;
                half _EndFade;
            CBUFFER_END

            // Fast GPU-friendly 2D hash for fine sand-like stipple grains
            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);

                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = normInputs.normalWS;
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float u = input.uv.x; // along veil length 0..1
                float v = input.uv.y; // across veil width 0..1
                float t = _Time.y * _FlowSpeed;

                float3 viewDirWS = normalize(GetWorldSpaceViewDir(input.positionWS));
                float3 normalWS = normalize(input.normalWS);

                // 1) Optical grazing-angle caustic: blazes pure white where the 3D veil folds edge-on
                float ndotv = saturate(abs(dot(normalWS, viewDirWS)));
                float foldCaustic = pow(1.0 - ndotv, _FoldPower);

                // 2) Fine-grain stipple sand texture (two scrolling micro-grain layers)
                float2 gUv1 = float2(u * _GrainDensity * 2.2 - t * 6.0, v * _GrainDensity * 0.85 + sin(u * 6.0 - t) * 1.4);
                float2 gUv2 = float2(u * _GrainDensity * 3.8 + t * 3.5, v * _GrainDensity * 1.50 - cos(u * 9.0 + t) * 1.1);
                float grain1 = Hash21(floor(gUv1));
                float grain2 = Hash21(floor(gUv2));
                // Sparse bright pinpoint grains + fine misty dust
                float stipple = pow(grain1, 2.2) * 0.72 + pow(grain2, 3.0) * 0.58;
                float grainMask = lerp(1.0, stipple * 2.35, _GrainContrast);

                // 3) Organic silky density undulation (like smoke/fine-art generative veil)
                float silkA = ValueNoise(float2(u * 7.5 - t * 0.7, v * 3.2 + sin(u * 4.0) * 0.5));
                float silkB = ValueNoise(float2(u * 15.0 + t * 0.45, v * 6.4));
                float silkFlow = lerp(0.35, 1.15, silkA * 0.65 + silkB * 0.35);

                // 4) Soft cross-section + delicate glowing caustic ridge near edges
                float distCenter = abs(v * 2.0 - 1.0);
                float crossFade = smoothstep(1.0, 0.72, distCenter);
                float edgeSpine = exp(-pow((distCenter - 0.78) * 7.5, 2.0)) * 0.65;
                float endFade = smoothstep(0.0, _EndFade, u) * smoothstep(1.0, 1.0 - _EndFade, u);

                // Combine airy stippled body + blazing caustic fold ridge
                float bodyDensity = (0.24 * crossFade * silkFlow + edgeSpine * 0.55) * grainMask;
                float causticRidge = (foldCaustic * _CausticBoost + edgeSpine * 0.45) * lerp(0.55, 1.35, grain1);

                half4 col = _BaseColor * input.color;
                half3 rgb = lerp(col.rgb, _CausticColor.rgb, saturate(foldCaustic * 0.9 + edgeSpine * 0.5));
                half alpha = saturate(col.a * endFade * (bodyDensity + causticRidge * crossFade));

                return half4(rgb * _Intensity, alpha);
            }
            ENDHLSL
        }
    }
}

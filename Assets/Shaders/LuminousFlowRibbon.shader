Shader "Custom/LuminousFlowRibbon"
{
    Properties
    {
        _BaseColor ("Tint Color", Color) = (0.86, 0.90, 1.0, 1.0)
        _Intensity ("HDR Intensity", Range(0.2, 6.0)) = 2.0
        _EdgeSoftness ("Cross-Section Softness", Range(1.0, 6.0)) = 2.4
        _FlowSpeed ("Filament Flow Speed", Range(0.0, 4.0)) = 0.85
        _FilamentFreq ("Filament Density", Range(1.0, 16.0)) = 6.5
        _EndFade ("Head/Tail Fade", Range(0.02, 0.35)) = 0.14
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
                half _EdgeSoftness;
                half _FlowSpeed;
                half _FilamentFreq;
                half _EndFade;
            CBUFFER_END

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

                float u = input.uv.x; // along ribbon length 0..1
                float v = input.uv.y; // across ribbon width 0..1

                // Soft silky cross-section
                float distFromCenter = abs(v * 2.0 - 1.0);
                float crossMask = pow(saturate(1.0 - distFromCenter), _EdgeSoftness);

                // Multi-strand gossamer filaments streaming along u
                float t = _Time.y * _FlowSpeed;
                float strandA = sin(v * 3.14159 * 3.0 + sin(u * _FilamentFreq - t * 1.4) * 1.6) * 0.5 + 0.5;
                float strandB = sin(v * 3.14159 * 5.0 - cos(u * (_FilamentFreq * 1.7) - t * 2.1) * 1.3) * 0.5 + 0.5;
                float shimmer = 0.65 + 0.35 * sin(u * 14.0 - t * 2.6 + v * 4.0);
                float filament = lerp(0.55, 1.35, strandA * 0.65 + strandB * 0.35) * shimmer;

                // Tapered head & tail fade
                float endFade = smoothstep(0.0, _EndFade, u) * smoothstep(1.0, 1.0 - _EndFade, u);

                half4 col = _BaseColor * input.color;
                half alpha = saturate(col.a * crossMask * endFade * filament);
                half3 rgb = lerp(col.rgb, half3(1.0h, 1.0h, 1.0h), saturate(crossMask * 0.35h));
                return half4(rgb * _Intensity, alpha);
            }
            ENDHLSL
        }
    }
}

Shader "Custom/LuminousStarParticle"
{
    Properties
    {
        _BaseColor ("Tint Color", Color) = (0.85, 0.90, 1.0, 1.0)
        _CoreSharpness ("Core Sharpness", Range(4.0, 24.0)) = 12.0
        _HaloSoftness ("Halo Softness", Range(1.2, 8.0)) = 3.2
        _CoreWeight ("Core Weight", Range(0.0, 2.0)) = 0.85
        _HaloWeight ("Halo Weight", Range(0.0, 2.0)) = 0.55
        _Intensity ("HDR Glow Intensity", Range(0.2, 6.0)) = 1.9
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+20"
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
                half _CoreSharpness;
                half _HaloSoftness;
                half _CoreWeight;
                half _HaloWeight;
                half _Intensity;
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

                float2 centered = input.uv * 2.0 - 1.0;
                float r2 = dot(centered, centered);
                if (r2 >= 1.0) discard;

                half edgeMask = saturate(1.0 - r2);
                edgeMask *= edgeMask;

                half core = exp(-r2 * _CoreSharpness) * _CoreWeight;
                half halo = exp(-r2 * _HaloSoftness) * _HaloWeight;
                half shape = (core + halo) * edgeMask;

                half4 col = _BaseColor * input.color;
                // Slightly whiten the bright core for ethereal stardust sparkle
                half3 coreWhiten = lerp(col.rgb, half3(1.0h, 1.0h, 1.0h), saturate(core * 0.55h));
                half alpha = saturate(col.a * shape);
                return half4(coreWhiten * _Intensity, alpha);
            }
            ENDHLSL
        }
    }
}

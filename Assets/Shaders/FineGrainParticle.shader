Shader "Custom/FineGrainParticle"
{
    Properties
    {
        _BaseColor ("Tint Color", Color) = (0.90, 0.95, 0.98, 1.0)
        _CoreSharpness ("Pinpoint Sharpness", Range(8.0, 36.0)) = 26.0
        _HaloSoftness ("Subtle Dust Halo", Range(3.0, 14.0)) = 7.5
        _Intensity ("HDR Intensity", Range(0.2, 6.0)) = 2.2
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
                half pinpoint = exp(-r2 * _CoreSharpness);
                half microHalo = exp(-r2 * _HaloSoftness) * 0.22h;
                half shape = (pinpoint + microHalo) * edgeMask;

                half4 col = _BaseColor * input.color;
                half3 rgb = lerp(col.rgb, half3(1.0h, 1.0h, 1.0h), saturate(pinpoint * 0.75h));
                half alpha = saturate(col.a * shape);
                return half4(rgb * _Intensity, alpha);
            }
            ENDHLSL
        }
    }
}

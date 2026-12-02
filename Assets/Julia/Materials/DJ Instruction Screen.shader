Shader "Living Room/DJ Instruction Screen"
{
    Properties { _Screen ("Live instructions", 2D) = "black" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Screen);
            SAMPLER(sampler_Screen);
            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half front : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.positionOS.xy + 0.5;
                o.front = saturate(-v.normalOS.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half3 screen = SAMPLE_TEXTURE2D(_Screen, sampler_Screen, i.uv).rgb;
                return half4(lerp(half3(0.025, 0.022, 0.04), screen, i.front), 1);
            }
            ENDHLSL
        }
    }
}

Shader "Living Room/DJ Song Button"
{
    Properties
    {
        _Labels ("Song labels", 2D) = "black" {}
        _PadIndex ("Control label column", Float) = -1
        _FaceDirection ("Label direction", Float) = 1
        _PadColor ("Control colour", Color) = (0,0,0,1)
        _Track ("Song row", Range(0,2)) = 0
        _Deck ("Deck (0, A, B)", Range(0,2)) = 0
        _Hover ("Highlighted", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Labels);
            SAMPLER(sampler_Labels);
            CBUFFER_START(UnityPerMaterial)
                float _Track, _Deck, _Hover, _PadIndex, _FaceDirection;
                half4 _PadColor;
            CBUFFER_END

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
                half top : TEXCOORD1;
                float2 face : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                // The cube is one unit wide. Read across -Z and up +X on its upper face.
                float2 face = float2(-v.positionOS.z, v.positionOS.x) * _FaceDirection + 0.5;
                o.face = face;
                float2 cell = _PadIndex >= 0 ? float2(_PadIndex, 0) : float2(_Deck, 3 - _Track);
                o.uv = (cell + face) * 0.25;
                o.top = saturate(v.normalOS.y);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half ink = SAMPLE_TEXTURE2D(_Labels, sampler_Labels, i.uv).r * i.top;
                float2 edge = min(i.face, 1.0 - i.face) * float2(2.42, 1.38);
                float distanceToEdge = min(edge.x, edge.y);
                float aa = max(fwidth(distanceToEdge), 0.001);
                half outline = (1.0 - smoothstep(0.045 - aa, 0.045 + aa, distanceToEdge)) * i.top;
                half selected = step(0.5, _Deck);
                half pink = max(selected, max(outline, _Hover * 0.28));
                half3 body = lerp(half3(0.036, 0.032, 0.064), half3(0.72, 0.018, 0.21), pink);
                if (_PadIndex >= 0)
                    body = _PadColor.rgb;
                body *= lerp(0.5, 1.0, i.top);
                return half4(lerp(body, half3(0.97, 0.95, 1.0), ink), 1);
            }
            ENDHLSL
        }
    }
}

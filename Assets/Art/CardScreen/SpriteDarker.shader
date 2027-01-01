// 빛을 받지 않는 스프라이트를 팩 색상표 안에서 한 단계 어둡게 바꿔 그린다. 카드 화면의 어두운 전장과 고르지 않은 카드에 쓴다.
// 시안의 design_art.DARKER 표와 같다. 표에 없는 색은 #483b3a 가 된다. 알파는 그림 그대로다.
Shader "DungeonGO2/SpriteDarker"
{
    Properties
    {
        _MainTex ("Sprite", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
            CBUFFER_END

            struct Attributes
            {
                COMMON_2D_INPUTS
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                // 선형 색 공간이면 표본은 선형 값이라 sRGB 0~255 로 되돌려 잰다.
                #if !defined(UNITY_COLORSPACE_GAMMA)
                float3 srgb = LinearToSRGB(color.rgb) * 255.0;
                #else
                float3 srgb = color.rgb * 255.0;
                #endif
                srgb = round(srgb);
                static const int Count = 32;
                float3 from[Count] = {
                    float3(253, 247, 237),
                    float3(211, 191, 169),
                    float3(170, 141, 122),
                    float3(119, 92, 85),
                    float3(72, 59, 58),
                    float3(250, 203, 62),
                    float3(238, 142, 46),
                    float3(197, 96, 37),
                    float3(143, 64, 41),
                    float3(98, 35, 47),
                    float3(218, 78, 56),
                    float3(159, 41, 78),
                    float3(95, 45, 86),
                    float3(151, 218, 63),
                    float3(75, 167, 71),
                    float3(61, 115, 79),
                    float3(49, 65, 82),
                    float3(114, 214, 206),
                    float3(86, 152, 204),
                    float3(65, 112, 137),
                    float3(36, 63, 76),
                    float3(85, 168, 148),
                    float3(89, 86, 189),
                    float3(182, 203, 207),
                    float3(123, 137, 148),
                    float3(220, 74, 123),
                    float3(252, 203, 163),
                    float3(195, 141, 112),
                    float3(181, 128, 87),
                    float3(255, 173, 59),
                    float3(34, 34, 34),
                    float3(42, 42, 58)
                };
                float3 to[Count] = {
                    float3(211, 191, 169),
                    float3(170, 141, 122),
                    float3(119, 92, 85),
                    float3(72, 59, 58),
                    float3(34, 34, 34),
                    float3(238, 142, 46),
                    float3(197, 96, 37),
                    float3(143, 64, 41),
                    float3(98, 35, 47),
                    float3(34, 34, 34),
                    float3(159, 41, 78),
                    float3(95, 45, 86),
                    float3(34, 34, 34),
                    float3(75, 167, 71),
                    float3(61, 115, 79),
                    float3(49, 65, 82),
                    float3(34, 34, 34),
                    float3(86, 152, 204),
                    float3(65, 112, 137),
                    float3(36, 63, 76),
                    float3(34, 34, 34),
                    float3(65, 112, 137),
                    float3(31, 24, 51),
                    float3(123, 137, 148),
                    float3(65, 72, 89),
                    float3(159, 41, 78),
                    float3(216, 165, 125),
                    float3(181, 128, 87),
                    float3(138, 80, 62),
                    float3(238, 142, 46),
                    float3(34, 34, 34),
                    float3(34, 34, 34)
                };
                // 표에 없는 색은 #483b3a 다.
                float3 result = float3(72, 59, 58);
                for (int i = 0; i < Count; i++)
                {
                    if (all(srgb == from[i])) result = to[i];
                }

                result /= 255.0;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                result = SRGBToLinear(result);
                #endif
                return float4(result, color.a);
            }
            ENDHLSL
        }
    }
}

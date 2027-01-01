// 빛을 받지 않는 스프라이트를 돌 계열 색으로 바꿔 그린다. 행동 불가(기절)의 초상화와 패배 창의 기사에 쓴다.
// 시안의 to_stone 과 같다: 외곽선 #222222 는 그대로, 나머지는 밝기(0.3R + 0.59G + 0.11B, 0~255)를 52 로 나눈 칸의
// 돌 색(#483b3a #775c55 #aa8d7a #d3bfa9 #fdf7ed)이 된다. 알파는 그림 그대로다.
Shader "DungeonGO2/SpriteStone"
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
                if (all(srgb == float3(34, 34, 34))) return color;
                float lum = 0.3 * srgb.r + 0.59 * srgb.g + 0.11 * srgb.b;
                int band = min(4, (int)floor(lum / 52.0));
                float3 stone[5] = {
                    float3(72, 59, 58), float3(119, 92, 85), float3(170, 141, 122), float3(211, 191, 169), float3(253, 247, 237)
                };
                float3 result = stone[band] / 255.0;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                result = SRGBToLinear(result);
                #endif
                return float4(result, color.a);
            }
            ENDHLSL
        }
    }
}

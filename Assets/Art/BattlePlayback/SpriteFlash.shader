// 빛을 받지 않는 스프라이트. 색과 알파는 그림 그대로 나간다(빛, 정점 색을 곱하지 않는다).
// _Flash 가 1 인 재질은 보이는 픽셀을 _FlashColor 한 색으로 칠한다. 피격 번쩍임은 재질을 바꿔 낀다.
// 뒤집기와 SRP Batcher 는 URP 의 Sprite-Unlit-Default 와 같은 방식으로 받는다.
Shader "DungeonGO2/SpriteFlash"
{
    Properties
    {
        _MainTex ("Sprite", 2D) = "white" {}
        _FlashColor ("Flash Color", Color) = (0.992, 0.969, 0.929, 1)
        _Flash ("Flash", Float) = 0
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

            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _FlashColor;
                half _Flash;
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

            half4 Frag(Varyings input) : SV_Target
            {
                half4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                color.rgb = lerp(color.rgb, _FlashColor.rgb, step(0.5, _Flash));
                return color;
            }
            ENDHLSL
        }
    }
}

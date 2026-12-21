Shader "SecretGame/2D/Sprite Color Replacer"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture", 2D) = "white" {}
        _RedReplacement("Red Replacement (255, 0, 0)", Color) = (1, 0, 0, 1)
        _GreenReplacement("Green Replacement (0, 255, 0)", Color) = (0, 1, 0, 1)
        _BlueReplacement("Blue Replacement (0, 0, 255)", Color) = (0, 0, 1, 1)
        _YellowReplacement("Yellow Replacement (255, 255, 0)", Color) = (1, 1, 0, 1)
        _WhiteReplacement("White Replacement (255, 255, 255)", Color) = (1, 1, 1, 1)
        _BlackReplacement("Black Replacement (0, 0, 0)", Color) = (0, 0, 0, 1)
        _PurpleReplacement("Purple Replacement (255, 0, 255)", Color) = (1, 0, 1, 1)
        [Toggle] _ReceivePaletteShadows("Receive Forest Palette Shadows", Float) = 0
        [HideInInspector] _MaskTex("Mask", 2D) = "white" {}
        [HideInInspector] _NormalMap("Normal Map", 2D) = "bump" {}
        [HideInInspector] _ZWrite("ZWrite", Float) = 0
        [HideInInspector] _Color("Tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "CanUseSpriteAtlas" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite [_ZWrite]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

        // Keep the same material buffer layout in every pass for the SRP Batcher.
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half4 _RedReplacement;
            half4 _GreenReplacement;
            half4 _BlueReplacement;
            half4 _YellowReplacement;
            half4 _WhiteReplacement;
            half4 _BlackReplacement;
            half4 _PurpleReplacement;
            half _ReceivePaletteShadows;
        CBUFFER_END

        TEXTURE2D(_ForestShadowMask);
        SAMPLER(sampler_ForestShadowMask);
        float4 _ForestShadowBounds;
        half _ForestShadowEnabled;
        half4 _ForestShadowRed, _ForestShadowGreen, _ForestShadowBlue, _ForestShadowYellow;
        half4 _ForestShadowWhite, _ForestShadowBlack, _ForestShadowPurple;

        half ForestShadowAt(float2 worldPosition)
        {
            if (_ForestShadowEnabled < 0.5 || _ReceivePaletteShadows < 0.5) return 0;
            float2 uv = (worldPosition - _ForestShadowBounds.xy) * _ForestShadowBounds.zw;
            if (any(uv < 0) || any(uv >= 1)) return 0;
            return SAMPLE_TEXTURE2D_LOD(_ForestShadowMask, sampler_ForestShadowMask, uv, 0).r;
        }

        half4 ReplaceSpriteColors(half4 source, float2 worldPosition)
        {
            half shadow = source.a > 0 ? ForestShadowAt(worldPosition) : 0;
            // Test the original texture sample before tinting or lighting. The seven
            // source colors have identical endpoints in gamma and linear space.
            // Use exclusive branches so a replacement cannot trigger another swap.
            if (all(source.rgb == half3(1, 0, 0)))
                source.rgb = lerp(_RedReplacement.rgb, _ForestShadowRed.rgb, shadow);
            else if (all(source.rgb == half3(0, 1, 0)))
                source.rgb = lerp(_GreenReplacement.rgb, _ForestShadowGreen.rgb, shadow);
            else if (all(source.rgb == half3(0, 0, 1)))
                source.rgb = lerp(_BlueReplacement.rgb, _ForestShadowBlue.rgb, shadow);
            else if (all(source.rgb == half3(1, 1, 0)))
                source.rgb = lerp(_YellowReplacement.rgb, _ForestShadowYellow.rgb, shadow);
            else if (all(source.rgb == half3(1, 1, 1)))
                source.rgb = lerp(_WhiteReplacement.rgb, _ForestShadowWhite.rgb, shadow);
            else if (all(source.rgb == half3(0, 0, 0)))
                source.rgb = lerp(_BlackReplacement.rgb, _ForestShadowBlack.rgb, shadow);
            else if (all(source.rgb == half3(1, 0, 1)))
                source.rgb = lerp(_PurpleReplacement.rgb, _ForestShadowPurple.rgb, shadow);

            // Preserve the texture alpha, including transparent sprite edges.
            return source;
        }
        ENDHLSL

        Pass
        {
            Name "SpriteLit"
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex LitVertex
            #pragma target 3.5
            #pragma fragment LitFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile _ SKINNED_SPRITE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_LIT_OUTPUTS
                half4 color : COLOR;
                float2 shadowPositionWS : TEXCOORD4;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Lit2DCommon.hlsl"

            Varyings LitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                Varyings output = CommonLitVertex(input);
                output.shadowPositionWS = TransformObjectToWorld(input.positionOS).xy;
                output.color = input.color * _Color * unity_SpriteColor;
                return output;
            }

            half4 LitFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 main = ReplaceSpriteColors(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv), input.shadowPositionWS);
                main *= input.color;
                half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv);
                half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));

                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(main.rgb, main.a, mask, normalTS, surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);

                #if defined(DEBUG_DISPLAY)
                    SETUP_DEBUG_TEXTURE_DATA_2D_NO_TS(inputData, input.positionWS, input.positionCS, _MainTex);
                    surfaceData.normalWS = input.normalWS;
                #endif

                return CombinedShapeLightShared(surfaceData, inputData);
            }
            ENDHLSL
        }

        Pass
        {
            Name "SpriteNormals"
            Tags { "LightMode" = "NormalsRendering" }

            HLSLPROGRAM
            #pragma vertex NormalsVertex
            #pragma fragment NormalsFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_NORMALS_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_NORMALS_OUTPUTS
                half4 color : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Normals2DCommon.hlsl"

            Varyings NormalsVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                Varyings output = CommonNormalsVertex(input);
                output.color = input.color * _Color * unity_SpriteColor;
                return output;
            }

            half4 NormalsFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                // RGB replacement does not change the sprite's alpha or normals.
                return CommonNormalsFragment(input, input.color);
            }
            ENDHLSL
        }

        Pass
        {
            Name "SpriteForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex ForwardVertex
            #pragma target 3.5
            #pragma fragment ForwardFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_OUTPUTS
                half4 color : COLOR;
                float2 shadowPositionWS : TEXCOORD4;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/2DCommon.hlsl"

            Varyings ForwardVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                Varyings output = CommonUnlitVertex(input);
                output.shadowPositionWS = TransformObjectToWorld(input.positionOS).xy;
                output.color = input.color * _Color * unity_SpriteColor;
                return output;
            }

            half4 ForwardFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 main = ReplaceSpriteColors(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv), input.shadowPositionWS);
                return main * input.color;
            }
            ENDHLSL
        }
    }
    Fallback Off
}

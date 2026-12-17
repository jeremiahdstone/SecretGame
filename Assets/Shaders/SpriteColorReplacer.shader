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
        CBUFFER_END

        half4 ReplaceSpriteColors(half4 source)
        {
            // Test the original texture sample before tinting or lighting. The seven
            // source colors have identical endpoints in gamma and linear space.
            // Use exclusive branches so a replacement cannot trigger another swap.
            if (all(source.rgb == half3(1, 0, 0)))
                source.rgb = _RedReplacement.rgb;
            else if (all(source.rgb == half3(0, 1, 0)))
                source.rgb = _GreenReplacement.rgb;
            else if (all(source.rgb == half3(0, 0, 1)))
                source.rgb = _BlueReplacement.rgb;
            else if (all(source.rgb == half3(1, 1, 0)))
                source.rgb = _YellowReplacement.rgb;
            else if (all(source.rgb == half3(1, 1, 1)))
                source.rgb = _WhiteReplacement.rgb;
            else if (all(source.rgb == half3(0, 0, 0)))
                source.rgb = _BlackReplacement.rgb;
            else if (all(source.rgb == half3(1, 0, 1)))
                source.rgb = _PurpleReplacement.rgb;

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
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Lit2DCommon.hlsl"

            Varyings LitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                Varyings output = CommonLitVertex(input);
                output.color = input.color * _Color * unity_SpriteColor;
                return output;
            }

            half4 LitFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 main = ReplaceSpriteColors(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv));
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
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/2DCommon.hlsl"

            Varyings ForwardVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                Varyings output = CommonUnlitVertex(input);
                output.color = input.color * _Color * unity_SpriteColor;
                return output;
            }

            half4 ForwardFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 main = ReplaceSpriteColors(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv));
                return main * input.color;
            }
            ENDHLSL
        }
    }
    Fallback Off
}

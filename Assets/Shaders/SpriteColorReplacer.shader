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
        [Toggle(_MATCH_BAKED_COLORS)] _MatchBakedColors("Match Baked Source Colors", Float) = 0
        _BakedRed("Baked Red Source", Color) = (1, 0, 0, 1)
        _BakedGreen("Baked Green Source", Color) = (0, 1, 0, 1)
        _BakedBlue("Baked Blue Source", Color) = (0, 0, 1, 1)
        _BakedYellow("Baked Yellow Source", Color) = (1, 1, 0, 1)
        _BakedPurple("Baked Purple Source", Color) = (1, 0, 1, 1)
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
        ENDHLSL

        Pass
        {
            Name "SpriteLit"
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex LitVertex
            #pragma target 3.5
            #pragma fragment LitFragment
            #pragma shader_feature_local_fragment _MATCH_BAKED_COLORS
            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile _ SKINNED_SPRITE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            #define REPLACER_LIT
            #include "SpriteColorReplacerPass.hlsl"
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

            #define REPLACER_NORMALS
            #include "SpriteColorReplacerPass.hlsl"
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
            #pragma shader_feature_local_fragment _MATCH_BAKED_COLORS
            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile _ SKINNED_SPRITE

            #define REPLACER_FORWARD
            #include "SpriteColorReplacerPass.hlsl"
            ENDHLSL
        }
    }
    Fallback Off
}

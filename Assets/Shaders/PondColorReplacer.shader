Shader "SecretGame/2D/Pond Color Replacer"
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
        outlineColor("outlineColor", Color) = (0.0588235294, 0.0431372549, 0.0901960784, 1)
        _WaterPixelsPerUnit("Water Pixels Per Unit", Float) = 16
        _WaterSpeed("Water Animation Speed", Range(0, 2)) = 1
        [Toggle] _WaterDarkWaves("Diagonal Dark Waves", Float) = 1
        _WaterDarkWaveScale("Dark Wave Scale", Range(0.5, 2)) = 1
        _WaterDarkWaveCoverage("Dark Wave Coverage", Range(0, 1)) = 0.5
        _WaterDarkWaveSpeed("Dark Wave Speed", Range(0, 2)) = 1
        _WaterDarkWaveNoise("Dark Wave Noise", Range(0, 0.8)) = 0.3
        _WaterWaveCoverage("Water Wave Coverage", Range(0, 1)) = 0.5
        _WaterNoiseScale("Water Noise Scale", Vector) = (17, 11, 0, 0)
        _WaterNoiseWarp("Water Noise Warp", Range(0, 0.5)) = 0.18
        _WaterNoiseDetail("Water Noise Detail", Range(0, 0.25)) = 0.07
        _WaterCellVariation("Water Cell Variation", Range(0, 0.5)) = 0.16
        _WaterShadowWarp("Water Shadow Warp", Range(0, 0.5)) = 0.08
        _WaterBaseColor("Water Base Color", Color) = (0.250980, 0.654902, 0.792157, 1)
        _WaterShadowColor("Water Shadow Color", Color) = (0.215686, 0.607843, 0.756863, 1)
        _WaterHighlightColor("Water Highlight Color", Color) = (0.368627, 0.729412, 0.815686, 1)
        _WaterBrightHighlightColor("Water Bright Highlight Color", Color) = (0.517647, 0.803922, 0.850980, 1)
        [Toggle] _ReceivePaletteShadows("Receive Forest Palette Shadows", Float) = 1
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
        #define POND_WATER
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

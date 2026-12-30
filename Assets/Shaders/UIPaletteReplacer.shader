Shader "SecretGame/UI/Sprite Color Replacer"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture", 2D) = "white" {}
        _Color("Tint", Color) = (1, 1, 1, 1)
        _RedReplacement("Red Replacement", Color) = (1, 0, 0, 1)
        _GreenReplacement("Green Replacement", Color) = (0, 1, 0, 1)
        _BlueReplacement("Blue Replacement", Color) = (0, 0, 1, 1)
        _YellowReplacement("Yellow Replacement", Color) = (1, 1, 0, 1)
        _WhiteReplacement("White Replacement", Color) = (1, 1, 1, 1)
        _BlackReplacement("Black Replacement", Color) = (0, 0, 0, 1)
        _PurpleReplacement("Purple Replacement", Color) = (1, 0, 1, 1)
        [Toggle(_MATCH_BAKED_COLORS)] _MatchBakedColors("Match Baked Source Colors", Float) = 0
        _BakedRed("Baked Red Source", Color) = (1, 0, 0, 1)
        _BakedGreen("Baked Green Source", Color) = (0, 1, 0, 1)
        _BakedBlue("Baked Blue Source", Color) = (0, 0, 1, 1)
        _BakedYellow("Baked Yellow Source", Color) = (1, 1, 0, 1)
        _BakedPurple("Baked Purple Source", Color) = (1, 0, 1, 1)

        [HideInInspector] _StencilComp("Stencil Comparison", Float) = 8
        [HideInInspector] _Stencil("Stencil ID", Float) = 0
        [HideInInspector] _StencilOp("Stencil Operation", Float) = 0
        [HideInInspector] _StencilWriteMask("Stencil Write Mask", Float) = 255
        [HideInInspector] _StencilReadMask("Stencil Read Mask", Float) = 255
        [HideInInspector] _ColorMask("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "CanUseSpriteAtlas" = "True" }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_local_fragment _ _MATCH_BAKED_COLORS
            #pragma multi_compile_local_fragment _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local_fragment _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            sampler2D _MainTex;
            half4 _Color;
            half4 _TextureSampleAdd;
            float4 _ClipRect;
            float _UIMaskSoftnessX, _UIMaskSoftnessY;
            int _UIVertexColorAlwaysGammaSpace;
            half4 _RedReplacement, _GreenReplacement, _BlueReplacement, _YellowReplacement;
            half4 _WhiteReplacement, _BlackReplacement, _PurpleReplacement;
            half4 _BakedRed, _BakedGreen, _BakedBlue, _BakedYellow, _BakedPurple;
            #include "SpritePalette.hlsl"

            struct Attributes
            {
                float4 position : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 mask : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.position = UnityObjectToClipPos(input.position);
                output.uv = input.uv;
                if (_UIVertexColorAlwaysGammaSpace && !IsGammaSpace())
                    input.color.rgb = UIGammaToLinear(input.color.rgb);
                output.color = input.color * _Color;
                float2 pixelSize = output.position.w / abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));
                float4 rect = clamp(_ClipRect, -2e10, 2e10);
                output.mask = float4(2 * input.position.xy - rect.xy - rect.zw,
                    0.25 / (0.25 * float2(_UIMaskSoftnessX, _UIMaskSoftnessY) + abs(pixelSize)));
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 color = tex2D(_MainTex, input.uv) + _TextureSampleAdd;
                color.rgb = ReplacePaletteColor(color.rgb, 0);
                color *= input.color;
                #ifdef UNITY_UI_CLIP_RECT
                    half2 mask = saturate((_ClipRect.zw - _ClipRect.xy - abs(input.mask.xy)) * input.mask.zw);
                    color.a *= mask.x * mask.y;
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                    clip(color.a - 0.001);
                #endif
                color.rgb *= color.a;
                return color;
            }
            ENDCG
        }
    }
}

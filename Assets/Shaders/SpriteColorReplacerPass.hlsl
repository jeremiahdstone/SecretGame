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
#ifdef POND_WATER
    float _WaterPixelsPerUnit;
    float _WaterSpeed;
    half _WaterDarkWaves;
    half _WaterDarkWaveScale;
    half _WaterDarkWaveCoverage;
    half _WaterDarkWaveSpeed;
    half _WaterDarkWaveNoise;
    half _WaterWaveCoverage;
    float4 _WaterNoiseScale;
    half _WaterNoiseWarp;
    half _WaterNoiseDetail;
    half _WaterCellVariation;
    half _WaterShadowWarp;
    half4 _WaterBaseColor;
    half4 _WaterShadowColor;
    half4 _WaterHighlightColor;
    half4 _WaterBrightHighlightColor;
#endif
CBUFFER_END

TEXTURE2D(_ForestShadowMask);
SAMPLER(sampler_ForestShadowMask);
float4 _MainTex_TexelSize;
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

#ifdef POND_WATER
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

float2 PondShadowWarp(float2 p, float t)
{
    return _WaterShadowWarp * float2(sin(p.y * 1.7 + t), cos(p.x * 1.9 - t));
}

float2 PondShadowOffset(float2 worldPosition)
{
    float pixelsPerUnit = max(1.0, _WaterPixelsPerUnit);
    float2 noiseScale = max(float2(1.0, 1.0), _WaterNoiseScale.xy);
    float2 pixel = floor(worldPosition * pixelsPerUnit) + 0.5;
    float2 p = pixel / noiseScale;
    float t = floor(_Time.y * _WaterSpeed * 6.0) * 0.05;
    return PondShadowWarp(p, t) * noiseScale / pixelsPerUnit;
}

half3 PondWater(float2 worldPosition, half shadow, bool topEdge)
{
    // Sample at the center of a world-space art pixel, shared by adjacent pond tiles.
    float2 pixel = floor(worldPosition * max(1.0, _WaterPixelsPerUnit)) + 0.5;
    float t = floor(_Time.y * _WaterSpeed * 6.0) * 0.05;
    float2 p = pixel / max(float2(1.0, 1.0), _WaterNoiseScale.xy);
    p += shadow * PondShadowWarp(p, t);
    float swell = sin(p.x * 0.89 + p.y * 1.13 - t);
    float darkWaveTime = floor(_Time.y * _WaterSpeed * _WaterDarkWaveSpeed * 6.0) * 0.05;
    float darkWave = sin((p.x * 0.89 + p.y * 1.13) * _WaterDarkWaveScale - darkWaveTime);
    p += _WaterNoiseWarp * float2(sin(p.y * 2.4 + t), sin(p.x * 2.1 - t));
    p += _WaterNoiseDetail * float2(swell, cos(p.x * 3.3 + p.y + t));

    // Warp a staggered field of cells to form connected, gently bending light bands.
    float2 cell = floor(p);
    float2 local = frac(p);
    float nearest = 8.0;
    float second = 8.0;
    [unroll] for (int y = -1; y <= 1; y++)
    {
        [unroll] for (int x = -1; x <= 1; x++)
        {
            float2 neighbor = float2(x, y);
            float2 id = cell + neighbor;
            float2 randomSeed = float2(
                dot(id, float2(127.1, 311.7)),
                dot(id, float2(269.5, 183.3)));
            float2 randomOffset = frac(sin(randomSeed) * 43758.5453) * 2.0 - 1.0;
            float2 center = float2(0.3 + 0.8 * frac(id.y * 0.5), 0.5);
            float2 cellWobble = sin(float2(dot(id, float2(2.3, 1.7)), dot(id, float2(1.3, 2.9))));
            center += _WaterCellVariation * (0.65 * randomOffset + 0.35 * cellWobble);
            float2 delta = neighbor + center - local;
            float d = dot(delta, delta);
            second = min(second, max(nearest, d));
            nearest = min(nearest, d);
        }
    }

    // Keep each art pixel a solid color. Broken arcs leave calm water between highlights.
    float edge = second - nearest;
    float bandVariation = 0.025 * sin(p.x * 1.31 - p.y * 0.82 + t)
        + 0.015 * sin(p.y * 1.07 + p.x * 0.47 - t * 0.7);
    float brightEdgeThreshold = lerp(0.025, 0.105, _WaterWaveCoverage);
    float brightSwellThreshold = lerp(0.5, 0.1, _WaterWaveCoverage);
    float highlightEdgeThreshold = lerp(0.05, 0.21, _WaterWaveCoverage);
    float highlightSwellThreshold = lerp(-0.25, -0.87, _WaterWaveCoverage);
    bool brightHighlight = edge < brightEdgeThreshold + bandVariation * 0.5
        && swell > brightSwellThreshold + bandVariation * 3.0;
    bool highlight = edge < highlightEdgeThreshold + bandVariation
        && swell > highlightSwellThreshold + bandVariation * 3.0;
    float darkWaveNoise = 0.5 + 0.5 * sin(p.x * 2.7 + p.y * 3.1 + t * 0.65)
        * sin(p.y * 3.9 - p.x * 2.4 - t * 0.45);
    float darkWaveThreshold = lerp(-0.95, 0.0, _WaterDarkWaveCoverage)
        + bandVariation * 0.5 + (darkWaveNoise - 0.5) * _WaterDarkWaveNoise * 0.35;
    bool darkWaveBand = _WaterDarkWaves > 0.5 && darkWave < darkWaveThreshold
        && nearest < 0.22 && darkWaveNoise > _WaterDarkWaveNoise;
    half3 rgb = _WaterBaseColor.rgb;
    if (darkWaveBand) rgb = _WaterShadowColor.rgb;
    if (highlight) rgb = _WaterHighlightColor.rgb;
    if (brightHighlight) rgb = _WaterBrightHighlightColor.rgb;
    if (topEdge) rgb = _WaterBrightHighlightColor.rgb;
    if (shadow >= 0.5)
    {
        if (topEdge || brightHighlight) rgb = _WaterHighlightColor.rgb;
        else if (highlight) rgb = _WaterBaseColor.rgb;
        else rgb = _WaterShadowColor.rgb;
    }
    return rgb;
}
#endif

half4 ReplaceSpriteColors(half4 source, float2 worldPosition, bool topEdge)
{
#ifdef POND_WATER
    if (all(source.rgb == half3(0, 1, 1)))
    {
        half initialShadow = source.a > 0 ? ForestShadowAt(worldPosition) : 0;
        float2 shadowPosition = worldPosition + PondShadowOffset(worldPosition) * initialShadow;
        half shadow = source.a > 0 ? ForestShadowAt(shadowPosition) : 0;
        source.rgb = PondWater(worldPosition, shadow, topEdge);
        return source;
    }
#endif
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

#if defined(REPLACER_LIT)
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
    half4 source = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
    bool topEdge = false;
#ifdef POND_WATER
    if (all(source.rgb == half3(0, 1, 1)))
    {
        half4 above = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv + float2(0, _MainTex_TexelSize.y));
        topEdge = !all(above.rgb == half3(0, 1, 1));
    }
#endif
    half4 main = ReplaceSpriteColors(source, input.shadowPositionWS, topEdge);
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

#elif defined(REPLACER_NORMALS)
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

#elif defined(REPLACER_FORWARD)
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
    half4 source = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
    bool topEdge = false;
#ifdef POND_WATER
    if (all(source.rgb == half3(0, 1, 1)))
    {
        half4 above = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv + float2(0, _MainTex_TexelSize.y));
        topEdge = !all(above.rgb == half3(0, 1, 1));
    }
#endif
    half4 main = ReplaceSpriteColors(source, input.shadowPositionWS, topEdge);
    return main * input.color;
}
#endif

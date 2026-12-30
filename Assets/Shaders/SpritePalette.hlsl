#ifndef SECRET_GAME_SPRITE_PALETTE_INCLUDED
#define SECRET_GAME_SPRITE_PALETTE_INCLUDED

#ifdef _MATCH_BAKED_COLORS
half3 BakedSourceMarker(half3 color)
{
    // Allow for the difference between a sampled sRGB texel and a material color.
    const half tolerance = 0.001;
    if (all(abs(color - _BakedRed.rgb) <= tolerance)) return half3(1, 0, 0);
    if (all(abs(color - _BakedGreen.rgb) <= tolerance)) return half3(0, 1, 0);
    if (all(abs(color - _BakedBlue.rgb) <= tolerance)) return half3(0, 0, 1);
    if (all(abs(color - _BakedYellow.rgb) <= tolerance)) return half3(1, 1, 0);
    if (all(abs(color - _BakedPurple.rgb) <= tolerance)) return half3(1, 0, 1);
    return color;
}
#endif

#ifdef SPRITE_PALETTE_SHADOWS
    #define SPRITE_PALETTE_COLOR(name) lerp(_##name##Replacement.rgb, _ForestShadow##name.rgb, shadow)
#else
    #define SPRITE_PALETTE_COLOR(name) _##name##Replacement.rgb
#endif

half3 ReplacePaletteColor(half3 source, half shadow)
{
    // Match the original texel before tinting so a replacement cannot trigger another swap.
    half3 marker = source;
#ifdef _MATCH_BAKED_COLORS
    marker = BakedSourceMarker(marker);
#endif
    if (all(marker == half3(1, 0, 0))) return SPRITE_PALETTE_COLOR(Red);
    if (all(marker == half3(0, 1, 0))) return SPRITE_PALETTE_COLOR(Green);
    if (all(marker == half3(0, 0, 1))) return SPRITE_PALETTE_COLOR(Blue);
    if (all(marker == half3(1, 1, 0))) return SPRITE_PALETTE_COLOR(Yellow);
    if (all(marker == half3(1, 1, 1))) return SPRITE_PALETTE_COLOR(White);
    if (all(marker == half3(0, 0, 0))) return SPRITE_PALETTE_COLOR(Black);
    if (all(marker == half3(1, 0, 1))) return SPRITE_PALETTE_COLOR(Purple);
    return source;
}

#undef SPRITE_PALETTE_COLOR
#endif

#ifndef SECRET_GAME_SPRITE_PALETTE_INCLUDED
#define SECRET_GAME_SPRITE_PALETTE_INCLUDED

#ifdef SPRITE_PALETTE_SHADOWS
    #define SPRITE_PALETTE_COLOR(name) lerp(_##name##Replacement.rgb, _ForestShadow##name.rgb, shadow)
#else
    #define SPRITE_PALETTE_COLOR(name) _##name##Replacement.rgb
#endif

half3 ReplacePaletteColor(half3 source, half shadow)
{
    // Match only exact marker colors before tinting; preserve all other source colors.
    half3 marker = source;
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

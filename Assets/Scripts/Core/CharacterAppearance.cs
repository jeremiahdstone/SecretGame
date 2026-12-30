using UnityEngine;

internal static class CharacterAppearance
{
    internal readonly struct Hair
    {
        internal readonly Color Light, Dark;

        internal Hair(int light, int dark)
        {
            Light = Swatch(light);
            Dark = Swatch(dark);
        }
    }

    internal readonly struct Skin
    {
        internal readonly Color Light, Dark, Cheeks;

        internal Skin(int light, int dark, int cheeks)
        {
            Light = Swatch(light);
            Dark = Swatch(dark);
            Cheeks = Swatch(cheeks);
        }
    }

    internal static readonly Hair[] HairColors =
    {
        new(0xfbb954, 0xe6904e),
        new(0xe6904e, 0xcd683d),
        new(0xcd683d, 0x9e4539),
        new(0x9e5639, 0x733733),
        new(0x91643b, 0x6e4627),
        new(0x6e3027, 0x412429),
        new(0x2e222f, 0x1f1724),
        new(0x0eaf9b, 0x0b8a8f),
        new(0x374e4a, 0x313638),
        new(0x3e3546, 0x2e222f),
        new(0x8fd3ff, 0x4d9be6),
        new(0x91db69, 0x1ebc73),
        new(0x753c54, 0x45293f),
        new(0xed8099, 0xcf657f),
        new(0xb33831, 0x6e2727),
        new(0x4d9be6, 0x4d65b4),
    };

    internal static readonly Skin[] SkinColors =
    {
        new(0xffeacf, 0xfdcbb0, 0xfca790),
        new(0xfdcbb0, 0xfca790, 0xf68181),
        new(0xfca790, 0xf68181, 0xcf657f),
        new(0xcc8250, 0xc27045, 0xcc6460),
        new(0xa1553a, 0x944738, 0xc05f59),
        new(0x60322b, 0x552a27, 0xa34f40),
    };

    private static readonly int Green = Shader.PropertyToID("_GreenReplacement");
    private static readonly int Blue = Shader.PropertyToID("_BlueReplacement");
    private static readonly int Yellow = Shader.PropertyToID("_YellowReplacement");
    private static readonly int Red = Shader.PropertyToID("_RedReplacement");
    private static readonly int Purple = Shader.PropertyToID("_PurpleReplacement");

    internal const int DefaultSkin = 1;
    internal static int DefaultHair(CharacterId character) => character == CharacterId.Nina ? 3 : 4;

    internal static bool IsDefault(CharacterId character, int hair, int skin) => hair == DefaultHair(character) && skin == DefaultSkin;

    internal static void Apply(Material material, CharacterId character, int hair, int skin)
    {
        if (hair != DefaultHair(character))
        {
            material.SetColor(Green, HairColors[hair].Light);
            material.SetColor(Blue, HairColors[hair].Dark);
        }
        if (skin != DefaultSkin)
        {
            material.SetColor(Yellow, SkinColors[skin].Light);
            material.SetColor(Red, SkinColors[skin].Dark);
            material.SetColor(Purple, SkinColors[skin].Cheeks);
        }
    }

    private static Color Swatch(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
}

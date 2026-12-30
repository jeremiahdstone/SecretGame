using System;
using UnityEngine;

[Serializable]
public class FrogPalette
{
    public Color32 body;       // Green  (#00FF00)
    public Color32 bodyDetail; // Blue   (#0000FF)
    public Color32 belly;      // Yellow (#FFFF00)
    public Color32 eyes;       // White  (#FFFFFF)

    public Color32 pupils = new Color32(5, 4, 3, 255);  // Red   (#FF0000)
    public Color32 outline = new Color32(5, 4, 3, 255); // Black (#000000)
}

public enum FrogRarity
{
    Common,
    Uncommon,
    Rare,
    Legendary
}



[CreateAssetMenu(menuName = "Frogs/Frog Data")]

public class FrogData : ScriptableObject
{
    public string id;
    public string displayName;
    public string ToadName => string.IsNullOrWhiteSpace(displayName) ? "Toad" :
        displayName.Replace("Frog", "Toad").Replace("frog", "toad");
    public FrogRarity rarity;
    [Min(0), Tooltip("Base sell value for a large frog.")]
    public int sellValue;
    public FrogPalette palette;
}

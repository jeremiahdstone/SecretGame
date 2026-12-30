using System;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-10), DisallowMultipleComponent, RequireComponent(typeof(SpriteRenderer))]
public sealed class PlayerCharacter : MonoBehaviour
{
    [SerializeField] private OutfitData[] outfits = Array.Empty<OutfitData>();
    [SerializeField] private Transform headAnchor;
    [SerializeField] private Material ninaPalette;
    [SerializeField] private Material jeremiahPalette;
    [SerializeField] private Shader uiPaletteShader;

    private Animator animator;
    private RuntimeAnimatorController defaultController;
    private float? defaultHeadAnchorY;
    private Material mapIconMaterial;
    private Material appearanceMaterial;
    private SpriteRenderer spriteRenderer;
    private readonly Dictionary<Vector2, Sprite> spriteFrames = new();

    public CharacterData Data { get; private set; }
    internal OutfitData EquippedOutfit => Data != null ? ResolveOutfit(Data.characterId, Data.equippedOutfitId) : null;
    public Sprite MapIcon => EquippedOutfit?.mapIcon;

    internal Material MapIconMaterial
    {
        get
        {
            if (mapIconMaterial == null && Data != null)
                mapIconMaterial = CreateUiPalette(Data.characterId, Data.hairColor, Data.skinColor);
            return mapIconMaterial;
        }
    }

    internal void Assign(CharacterId id) => Assign(CharacterData.Load(id));

    internal void Assign(CharacterData data)
    {
        var id = data.characterId;
        if (Data != null && Data.characterId != id && mapIconMaterial != null)
        {
            Destroy(mapIconMaterial);
            mapIconMaterial = null;
        }
        Data = data;
        if (!IsUnlocked(FindOutfit(id, Data.equippedOutfitId))) Data.equippedOutfitId = CharacterData.DefaultOutfitId(id);
        spriteRenderer = GetComponent<SpriteRenderer>();
        ApplyAppearance();
        var preview = ApplyOutfitAnimation();
        if (preview != null)
            spriteRenderer.sprite = preview;
        gameObject.name = id.ToString();
    }

    public void EquipOutfit(string outfitId)
    {
        if (Data == null || !IsUnlocked(FindOutfit(Data.characterId, outfitId))) return;
        Data.equippedOutfitId = outfitId;
        var preview = ApplyOutfitAnimation();
        if (preview != null) spriteRenderer.sprite = preview;
        Data.Save();
    }

    public bool UnlockOutfit(string outfitId)
    {
        if (Data == null || FindOutfit(Data.characterId, outfitId) == null) return false;
        SaveOutfitUnlock(outfitId, 0);
        return true;
    }

    internal static bool TryPurchaseOutfit(OutfitData outfit)
    {
        if (outfit == null || outfit.controller == null || string.IsNullOrEmpty(outfit.outfitId) || IsUnlocked(outfit))
            return false;
        int price = Mathf.Max(0, outfit.price);
        if (GameSession.BankedMoney < price) return false;
        SaveOutfitUnlock(outfit.outfitId, price);
        return true;
    }

    private static void SaveOutfitUnlock(string outfitId, int price)
    {
        if (SaveSlots.Progress is GameData progress)
        {
            if (progress.unlockedOutfitIds.Contains(outfitId)) return;
            progress.money -= price;
            progress.unlockedOutfitIds.Add(outfitId);
            SaveSlots.Checkpoint();
        }
        else
        {
            if (price > 0) PlayerPrefs.SetInt(GameSession.BankedMoneyKey, GameSession.BankedMoney - price);
            PlayerPrefs.SetInt("outfits.unlocked." + outfitId, 1);
            PlayerPrefs.Save();
        }
    }

    internal void ReadLegacyOutfits(List<string> unlocked)
    {
        foreach (var outfit in outfits)
            if (outfit != null && PlayerPrefs.GetInt("outfits.unlocked." + outfit.outfitId) != 0 && !unlocked.Contains(outfit.outfitId))
                unlocked.Add(outfit.outfitId);
    }

    internal IEnumerable<OutfitData> UnlockedOutfits()
    {
        foreach (var outfit in outfits)
            if (IsUnlocked(outfit) && outfit.character == Data.characterId) yield return outfit;
    }

    internal static bool IsUnlocked(OutfitData outfit) => outfit != null && outfit.controller != null &&
        (outfit.outfitId == CharacterData.DefaultOutfitId(outfit.character) ||
         (SaveSlots.Progress?.unlockedOutfitIds.Contains(outfit.outfitId) ??
             (PlayerPrefs.GetInt("outfits.unlocked." + outfit.outfitId) != 0)));

    internal OutfitData PickLockedOutfit(CharacterId character)
    {
        OutfitData selected = null;
        int count = 0;
        foreach (var outfit in outfits)
            if (outfit != null && outfit.character == character && outfit.controller != null && outfit.podiumSprite != null &&
                !IsUnlocked(outfit) && UnityEngine.Random.Range(0, ++count) == 0)
                selected = outfit;
        return selected;
    }

    internal void EquipColors(int hair, int skin)
    {
        Data.hairColor = hair;
        Data.skinColor = skin;
        ApplyAppearance();
        Data.Save();
    }

    internal Sprite DefaultOutfitPreview(CharacterId character) =>
        FindOutfit(character, CharacterData.DefaultOutfitId(character))?.preview;

    internal Sprite ProfilePreview(CharacterData data) => ResolveOutfit(data.characterId, data.equippedOutfitId)?.preview;

    internal Material CreateUiPalette(CharacterId character)
    {
        var data = CharacterData.Load(character);
        return CreateUiPalette(character, data.hairColor, data.skinColor);
    }

    internal Material CreateUiPalette(CharacterId character, int hair, int skin)
    {
        var palette = PaletteFor(character);
        if (palette == null || uiPaletteShader == null) return null;
        var material = new Material(uiPaletteShader) { name = character + " UI Palette", hideFlags = HideFlags.DontSave };
        material.CopyMatchingPropertiesFromMaterial(palette);
        CharacterAppearance.Apply(material, character, hair, skin);
        return material;
    }

    internal Material PaletteFor(CharacterId character) => character == CharacterId.Nina ? ninaPalette : jeremiahPalette;

    private void ApplyAppearance()
    {
        var palette = PaletteFor(Data.characterId);
        if (palette == null) return;
        if (CharacterAppearance.IsDefault(Data.characterId, Data.hairColor, Data.skinColor))
            spriteRenderer.sharedMaterial = palette;
        else
        {
            if (appearanceMaterial == null) appearanceMaterial = new Material(palette) { hideFlags = HideFlags.DontSave };
            appearanceMaterial.CopyMatchingPropertiesFromMaterial(palette);
            CharacterAppearance.Apply(appearanceMaterial, Data.characterId, Data.hairColor, Data.skinColor);
            spriteRenderer.sharedMaterial = appearanceMaterial;
        }
        if (mapIconMaterial != null)
        {
            mapIconMaterial.CopyMatchingPropertiesFromMaterial(palette);
            CharacterAppearance.Apply(mapIconMaterial, Data.characterId, Data.hairColor, Data.skinColor);
        }
    }

    private void LateUpdate()
    {
        if (spriteFrames.Count == 0 || spriteRenderer.sprite == null) return;
        // Outfits with matching sheet layouts can reuse the character's animation clips and events.
        if (spriteFrames.TryGetValue(spriteRenderer.sprite.rect.position, out var sprite) && spriteRenderer.sprite != sprite)
            spriteRenderer.sprite = sprite;
    }

    private void OnDestroy()
    {
        Destroy(mapIconMaterial);
        Destroy(appearanceMaterial);
    }

    private OutfitData FindOutfit(CharacterId character, string outfitId)
    {
        if (!string.IsNullOrEmpty(outfitId))
            foreach (var entry in outfits)
                if (entry != null && entry.character == character && entry.outfitId == outfitId && entry.controller != null)
                    return entry;
        return null;
    }

    private OutfitData ResolveOutfit(CharacterId character, string outfitId)
    {
        var outfit = FindOutfit(character, outfitId);
        return outfit != null ? outfit : FindOutfit(character, CharacterData.DefaultOutfitId(character));
    }

    private Sprite ApplyOutfitAnimation()
    {
        var outfit = EquippedOutfit;
        spriteFrames.Clear();
        if (outfit?.spriteFrames != null)
            foreach (var sprite in outfit.spriteFrames)
                if (sprite != null) spriteFrames[sprite.rect.position] = sprite;
        if (headAnchor != null)
        {
            var position = headAnchor.localPosition;
            defaultHeadAnchorY ??= position.y;
            position.y = defaultHeadAnchorY.Value + (outfit?.headAnchorOffset ?? 0f);
            headAnchor.localPosition = position;
        }

        // PlayerInput can notify the join manager before this component's Awake.
        if (animator == null)
        {
            if (!TryGetComponent(out animator))
                return outfit?.preview;
            defaultController = animator.runtimeAnimatorController;
        }

        RuntimeAnimatorController controller = outfit != null ? outfit.controller : defaultController;
        if (animator.runtimeAnimatorController != controller)
            animator.runtimeAnimatorController = controller;
        return outfit?.preview;
    }
}

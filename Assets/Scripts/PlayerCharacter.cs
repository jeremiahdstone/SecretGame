using System;
using UnityEngine;

[DisallowMultipleComponent, RequireComponent(typeof(SpriteRenderer))]
public sealed class PlayerCharacter : MonoBehaviour
{
    [Serializable]
    private struct OutfitAnimation
    {
        public CharacterId character;
        public string outfitId;
        public AnimatorOverrideController controller;
        public Sprite preview;
        [Tooltip("Sprite 0 from this outfit's spritesheet.")]
        public Sprite mapIcon;
        public float headAnchorOffset;
    }

    [SerializeField] private OutfitAnimation[] outfitAnimations = Array.Empty<OutfitAnimation>();
    [SerializeField] private Transform headAnchor;
    [Header("Waypoint icons")]
    [SerializeField] private Sprite ninaWaypointIcon;
    [SerializeField] private Sprite jeremiahWaypointIcon;

    private Animator animator;
    private RuntimeAnimatorController defaultController;
    private float? defaultHeadAnchorY;

    public CharacterData Data { get; private set; }
    public Sprite MapIcon => Data != null
        ? ResolveOutfit(Data.characterId, Data.equippedOutfitId).mapIcon : null;
    public Sprite WaypointIcon => Data != null && Data.characterId == CharacterId.Jeremiah
        ? jeremiahWaypointIcon : ninaWaypointIcon;

    internal void Assign(CharacterId id)
    {
        Data = CharacterData.Load(id);
        var preview = ApplyOutfitAnimation();
        if (preview != null)
            GetComponent<SpriteRenderer>().sprite = preview;
        gameObject.name = id.ToString();
    }

    public void EquipOutfit(string outfitId)
    {
        Data.equippedOutfitId = outfitId;
        ApplyOutfitAnimation();
        Data.Save();
    }

    internal Sprite DefaultOutfitPreview(CharacterId character) =>
        FindOutfit(character, CharacterData.DefaultOutfitId(character)).preview;

    private OutfitAnimation FindOutfit(CharacterId character, string outfitId)
    {
        if (!string.IsNullOrEmpty(outfitId))
            foreach (var entry in outfitAnimations)
                if (entry.character == character && entry.outfitId == outfitId && entry.controller != null)
                    return entry;
        return default;
    }

    private OutfitAnimation ResolveOutfit(CharacterId character, string outfitId)
    {
        var outfit = FindOutfit(character, outfitId);
        return outfit.controller != null ? outfit : FindOutfit(character, CharacterData.DefaultOutfitId(character));
    }

    private Sprite ApplyOutfitAnimation()
    {
        var outfit = ResolveOutfit(Data.characterId, Data.equippedOutfitId);
        if (headAnchor != null)
        {
            var position = headAnchor.localPosition;
            defaultHeadAnchorY ??= position.y;
            position.y = defaultHeadAnchorY.Value + outfit.headAnchorOffset;
            headAnchor.localPosition = position;
        }

        // PlayerInput can notify the join manager before this component's Awake.
        if (animator == null)
        {
            if (!TryGetComponent(out animator))
                return outfit.preview;
            defaultController = animator.runtimeAnimatorController;
        }

        RuntimeAnimatorController controller = outfit.controller != null ? outfit.controller : defaultController;
        if (animator.runtimeAnimatorController != controller)
            animator.runtimeAnimatorController = controller;
        return outfit.preview;
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Gently fades the canopy when it covers a player or optional enemy behind the tree.</summary>
[DisallowMultipleComponent]
public class TreeFoliageFade : MonoBehaviour
{
    [SerializeField] private SpriteRenderer foliage;
    [Tooltip("Also fade for enemies behind the foliage. Players are always checked.")]
    [SerializeField] private bool checkEnemies;
    [Tooltip("Fraction of the foliage's normal opacity while a checked character is behind it.")]
    [SerializeField, Range(0f, 1f)] private float fadedOpacity = 0.85f;
    [SerializeField, Min(0f)] private float fadeDuration = 0.2f;

    private float originalAlpha;
    private float fadeAmount;
    private bool warnedAboutTexture;
    private static readonly Dictionary<Texture2D, Color32[]> pixelCache = new Dictionary<Texture2D, Color32[]>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPixelCache() => pixelCache.Clear();

    private void OnEnable()
    {
        if (foliage == null)
        {
            var canopy = transform.Find("Foliage");
            if (canopy != null)
                foliage = canopy.GetComponent<SpriteRenderer>();
        }
        if (foliage != null)
            originalAlpha = foliage.color.a;
        fadeAmount = 0f;
    }

    private void LateUpdate()
    {
        if (foliage == null || !foliage.isVisible) return;
        float targetFade = IsCharacterBehindFoliage() ? 1f : 0f;
        fadeAmount = fadeDuration > 0f
            ? Mathf.MoveTowards(fadeAmount, targetFade, Time.deltaTime / fadeDuration)
            : targetFade;
        Color color = foliage.color;
        color.a = originalAlpha * Mathf.Lerp(1f, fadedOpacity, fadeAmount);
        foliage.color = color;
    }

    private bool IsCharacterBehindFoliage()
    {
        Bounds canopy = foliage.bounds;
        foreach (var player in PlayerInput.all)
            if (IsCharacterBehindFoliage(player, canopy))
                return true;
        if (checkEnemies)
            foreach (var enemy in StealthEnemyAI.ActiveEnemies)
                if (IsCharacterBehindFoliage(enemy, canopy))
                    return true;
        return false;
    }

    private bool IsCharacterBehindFoliage(Behaviour character, Bounds canopy)
    {
        if (character == null || !character.isActiveAndEnabled ||
            character.transform.position.y <= transform.position.y)
            return false;
        // Use the character sprite, excluding carried frogs, reactions, and button prompts.
        var characterSprite = character.GetComponent<SpriteRenderer>();
        if (characterSprite == null || characterSprite.sprite == null)
            return false;
        Bounds bounds = characterSprite.bounds;
        // Check XY only: sprite Z offsets must not prevent an otherwise visible overlap.
        return bounds.max.x >= canopy.min.x && bounds.min.x <= canopy.max.x &&
            bounds.max.y >= canopy.min.y && bounds.min.y <= canopy.max.y &&
            OverlapsVisibleFoliage(bounds);
    }

    private bool OverlapsVisibleFoliage(Bounds character)
    {
        var sprite = foliage.sprite;
        if (sprite == null)
            return false;
        var texture = sprite.texture;
        if (!texture.isReadable)
        {
            if (!warnedAboutTexture)
            {
                Debug.LogWarning("Tree foliage fading needs Read/Write enabled on its sprite texture.", this);
                warnedAboutTexture = true;
            }
            return false;
        }
        Matrix4x4 matrix = foliage.transform.localToWorldMatrix * Matrix4x4.Scale(
            new Vector3(foliage.flipX ? -1f : 1f, foliage.flipY ? -1f : 1f, 1f));
        return VisibleSpriteOverlaps(sprite, matrix, character);
    }

    internal static bool VisibleSpriteOverlaps(Sprite sprite, Matrix4x4 matrix, Bounds character)
    {
        if (sprite == null || !sprite.texture.isReadable) return false;
        var texture = sprite.texture;
        if (!pixelCache.TryGetValue(texture, out var pixels))
        {
            pixels = texture.GetPixels32();
            pixelCache.Add(texture, pixels);
        }

        // Limit sampling to the character's rectangle, expressed in the canopy's local space.
        // Transform all corners so rotated, scaled, or flipped trees still work.
        Vector2 min = Vector2.positiveInfinity;
        Vector2 max = Vector2.negativeInfinity;
        Matrix4x4 inverse = matrix.inverse;
        for (int corner = 0; corner < 4; corner++)
        {
            Vector3 point = new Vector3((corner & 1) == 0 ? character.min.x : character.max.x,
                (corner & 2) == 0 ? character.min.y : character.max.y, matrix.m23);
            Vector2 local = inverse.MultiplyPoint3x4(point);
            min = Vector2.Min(min, local);
            max = Vector2.Max(max, local);
        }
        Rect rect = sprite.rect;
        float ppu = sprite.pixelsPerUnit;
        int xMin = Mathf.Max(0, Mathf.FloorToInt(min.x * ppu + sprite.pivot.x));
        int yMin = Mathf.Max(0, Mathf.FloorToInt(min.y * ppu + sprite.pivot.y));
        int xMax = Mathf.Min((int)rect.width - 1, Mathf.FloorToInt(max.x * ppu + sprite.pivot.x));
        int yMax = Mathf.Min((int)rect.height - 1, Mathf.FloorToInt(max.y * ppu + sprite.pivot.y));
        for (int y = yMin; y <= yMax; y++)
            for (int x = xMin; x <= xMax; x++)
            {
                // Ignore transparent padding (and faint edge pixels) in this sprite's slice.
                int index = ((int)rect.y + y) * texture.width + (int)rect.x + x;
                if (pixels[index].a < 26)
                    continue;
                Vector3 local = new Vector3((x + 0.5f - sprite.pivot.x) / ppu,
                    (y + 0.5f - sprite.pivot.y) / ppu, 0f);
                Vector3 world = matrix.MultiplyPoint3x4(local);
                float halfPixel = 0.5f / ppu;
                // Include pixels whose area touches the character, including subpixel overlaps.
                Vector3 axisX = matrix.MultiplyVector(Vector3.right * halfPixel);
                Vector3 axisY = matrix.MultiplyVector(Vector3.up * halfPixel);
                float extentX = Mathf.Abs(axisX.x) + Mathf.Abs(axisY.x);
                float extentY = Mathf.Abs(axisX.y) + Mathf.Abs(axisY.y);
                if (world.x + extentX >= character.min.x && world.x - extentX <= character.max.x &&
                    world.y + extentY >= character.min.y && world.y - extentY <= character.max.y)
                    return true;
            }
        return false;
    }

    private void OnDisable()
    {
        if (foliage == null)
            return;
        Color color = foliage.color;
        color.a = originalAlpha;
        foliage.color = color;
    }
}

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
    [Tooltip("Fraction of normal opacity behind one character. Divided by the number of canopies covering the same player.")]
    [SerializeField, Range(0f, 1f)] private float fadedOpacity = 0.85f;
    [SerializeField, Min(0f)] private float fadeDuration = 0.2f;

    private float originalAlpha;
    private float opacity = 1f;
    private float targetOpacity = 1f;
    private float previousTargetOpacity = 1f;
    private float fadeStartOpacity = 1f;
    private float fadeElapsed;
    private bool warnedAboutTexture;
    private static readonly Dictionary<Texture2D, Color32[]> pixelCache = new Dictionary<Texture2D, Color32[]>();
    private static readonly List<TreeFoliageFade> activeTrees = new List<TreeFoliageFade>();
    private static readonly List<TreeFoliageFade> coveringTrees = new List<TreeFoliageFade>();
    private static int lastEvaluationFrame = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPixelCache()
    {
        pixelCache.Clear();
        activeTrees.Clear();
        coveringTrees.Clear();
        lastEvaluationFrame = -1;
    }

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
        opacity = targetOpacity = previousTargetOpacity = fadeStartOpacity = 1f;
        fadeElapsed = 0f;
        if (!activeTrees.Contains(this)) activeTrees.Add(this);
        lastEvaluationFrame = -1;
    }

    private void LateUpdate()
    {
        if (foliage == null || !foliage.isVisible) return;
        if (lastEvaluationFrame != Time.frameCount)
        {
            RefreshOpacityTargets();
            lastEvaluationFrame = Time.frameCount;
        }
        ApplyOpacity(Time.deltaTime);
    }

    private void ApplyOpacity(float deltaTime)
    {
        // Start from the current alpha when the overlap count changes, so entering
        // or leaving a second canopy never causes an abrupt opacity jump.
        if (targetOpacity != previousTargetOpacity)
        {
            fadeStartOpacity = opacity;
            fadeElapsed = 0f;
            previousTargetOpacity = targetOpacity;
        }
        fadeElapsed += deltaTime;
        opacity = fadeDuration > 0f
            ? Mathf.Lerp(fadeStartOpacity, targetOpacity, fadeElapsed / fadeDuration)
            : targetOpacity;
        Color color = foliage.color;
        color.a = originalAlpha * opacity;
        foliage.color = color;
    }

    private static void RefreshOpacityTargets()
    {
        bool checkAnyEnemies = false;
        foreach (var tree in activeTrees)
        {
            tree.targetOpacity = 1f;
            checkAnyEnemies |= tree.checkEnemies;
        }
        foreach (var player in PlayerInput.all)
            FadeForCharacter(player, false);
        if (checkAnyEnemies)
            foreach (var enemy in StealthEnemyAI.ActiveEnemies)
                FadeForCharacter(enemy, true);
    }

    private static void FadeForCharacter(Behaviour character, bool isEnemy)
    {
        if (character == null || !character.isActiveAndEnabled) return;
        // Use the character sprite, excluding carried frogs, reactions, and button prompts.
        var characterSprite = character.GetComponent<SpriteRenderer>();
        if (characterSprite == null || characterSprite.sprite == null)
            return;
        Bounds bounds = characterSprite.bounds;
        Vector3 position = character.transform.position;
        coveringTrees.Clear();
        foreach (var tree in activeTrees)
        {
            var renderer = tree.foliage;
            if ((isEnemy && !tree.checkEnemies) || renderer == null || !renderer.enabled ||
                !renderer.gameObject.activeInHierarchy || renderer.forceRenderingOff)
                continue;
            if (tree.CoversCharacter(position, bounds))
                coveringTrees.Add(tree);
        }
        // Count only canopies actually covering this character, rather than all
        // trees that touch each other elsewhere. Use the clearest result if a
        // shared canopy covers multiple players with different overlap counts.
        int divisor = isEnemy ? 1 : coveringTrees.Count;
        foreach (var tree in coveringTrees)
            tree.targetOpacity = Mathf.Min(tree.targetOpacity, tree.fadedOpacity / divisor);
    }

    private bool CoversCharacter(Vector3 position, Bounds bounds)
    {
        if (position.y <= transform.position.y) return false;
        Bounds canopy = foliage.bounds;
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
        activeTrees.Remove(this);
        lastEvaluationFrame = -1;
        if (foliage == null)
            return;
        Color color = foliage.color;
        color.a = originalAlpha;
        foliage.color = color;
    }
}

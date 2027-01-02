using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent, RequireComponent(typeof(LevelCameraRig))]
[DefaultExecutionOrder(120)]
public sealed class PlayerControlHints : MonoBehaviour
{
    [SerializeField] private TMP_FontAsset font;

    private const int Inset = 8;
    private const int Padding = 2;
    private const int IconPixels = 16;
    private const int BadgeHeight = IconPixels + Padding * 2;
    private const int Gap = 5;
    private readonly View[] views = new View[LevelCameraRig.ViewCount];
    private LevelCameraRig cameras;
    private Canvas overlay;

    private sealed class View
    {
        internal RectTransform Root;
        internal PlayerInput Owner;
        internal PlayerInteractionPrompts Prompts;
        internal PlayerCarry Carry;
        internal Movement Movement;
        internal InputAction MapAction, PauseAction, InteractAction, DropAction, ThrowAction, AttackAction;
        internal InputAction ZoomInAction, ZoomOutAction;
        internal Hint Map, Pause, Interact, Drop, Struggle, Throw, Attack;
        internal Hint ZoomIn, ZoomOut;
        internal float Clearance;
    }

    private sealed class Hint
    {
        internal RectTransform Rect;
        internal Image Icon;
        internal TextMeshProUGUI Label;
        internal string BindingName;
        internal string Caption;
        internal Sprite Sprite;
        internal int PixelScale;
    }

    private void Awake() => cameras = GetComponent<LevelCameraRig>();

    private static int PixelScale(Canvas hud) => Mathf.Max(1, Mathf.RoundToInt(hud.pixelRect.height / 480f));

    internal float BottomClearance(Canvas hud)
    {
        if (!isActiveAndEnabled || overlay == null || !overlay.enabled)
            return 0f;
        float clearance = 0f;
        foreach (var view in views)
            if (view != null && view.Root.gameObject.activeSelf)
                clearance = Mathf.Max(clearance, view.Clearance);
        return clearance / Mathf.Max(0.01f, hud.scaleFactor);
    }

    private void LateUpdate()
    {
        var hud = cameras.SharedHud;
        bool visible = font != null && hud != null && hud.isActiveAndEnabled && !FadeHandler.IsTransitioning &&
            !LocalMultiplayer.IsChoosingCharacter && !PauseMenu.IsOpen && !GameMenu.BlocksGameplay;
        if (overlay != null) overlay.enabled = visible;
        if (!visible) return;

        int scale = PixelScale(hud);
        for (int i = 0; i < views.Length; i++)
        {
            var view = views[i];
            if (!cameras.TryGetPlayerView(i, out var camera, out var owner) || !owner.inputIsActive ||
                owner.hasMissingRequiredDevices || PlayerMapOverlay.BlocksGameplay(owner) || OutfitPodium.BlocksGameplay(owner))
            {
                if (view != null) view.Root.gameObject.SetActive(false);
                continue;
            }
            view ??= views[i] = CreateView(i);
            if (view.Owner != owner)
            {
                view.Owner = owner;
                view.Prompts = owner.GetComponent<PlayerInteractionPrompts>();
                view.Carry = owner.GetComponent<PlayerCarry>();
                view.Movement = owner.GetComponent<Movement>();
                view.MapAction = owner.actions?.FindAction("Player/Map");
                view.PauseAction = owner.actions?.FindAction("Player/Pause");
                view.InteractAction = owner.actions?.FindAction("Player/Interact");
                view.DropAction = owner.actions?.FindAction("Player/Drop");
                view.ThrowAction = owner.actions?.FindAction("Player/Throw");
                view.AttackAction = owner.actions?.FindAction("Player/Attack");
                view.ZoomInAction = owner.actions?.FindAction("Player/ZoomIn");
                view.ZoomOutAction = owner.actions?.FindAction("Player/ZoomOut");
            }
            view.Root.gameObject.SetActive(view.Prompts != null);
            if (view.Prompts == null) continue;

            Rect viewport = camera.pixelRect;
            Vector2 min = new Vector2(Mathf.Round(viewport.xMin), Mathf.Round(viewport.yMin));
            Vector2 max = new Vector2(Mathf.Round(viewport.xMax), Mathf.Round(viewport.yMax));
            view.Root.anchoredPosition = min;
            view.Root.sizeDelta = max - min;

            Vector2 cursor = Vector2.one * (Inset * scale);
            bool canOpenMap = !BushHideout.IsTransitioning(owner) && (view.Movement == null ||
                (!view.Movement.IsTransported && !view.Movement.IsHitReacting && !view.Movement.IsAttacking));
            Draw(view, view.Map, canOpenMap ? view.MapAction : null, "Map", ref cursor, scale);
            Draw(view, view.Pause, view.PauseAction, "Pause", ref cursor, scale);
            string interactCaption = view.Prompts.PickupTarget != null ? "Pick Up" : "Interact";
            Draw(view, view.Interact, view.Prompts.CanInteract ? view.InteractAction : null, interactCaption, ref cursor, scale);
            Draw(view, view.Drop, view.Carry?.CanDrop == true ? view.DropAction : null, "Drop", ref cursor, scale);
            Draw(view, view.Throw, view.Carry?.CanThrow == true ? view.ThrowAction : null, "Throw", ref cursor, scale);
            Draw(view, view.Struggle, view.Carry?.CanStruggle == true ? view.DropAction : null, "Struggle", ref cursor, scale);
            Draw(view, view.Attack, view.Prompts.TakedownTarget != null ? view.AttackAction : null, "Attack", ref cursor, scale);
            Draw(view, view.ZoomIn, view.ZoomInAction, "Zoom In", ref cursor, scale);
            Draw(view, view.ZoomOut, view.ZoomOutAction, "Zoom Out", ref cursor, scale);
            view.Clearance = cursor.x > Inset * scale ? cursor.y + BadgeHeight * scale : 0f;
        }
    }

    private void Draw(View view, Hint hint, InputAction action, string caption, ref Vector2 cursor, int scale)
    {
        bool bound = view.Prompts.TryGetBindingHint(action, out var sprite, out var bindingName);
        hint.Rect.gameObject.SetActive(bound);
        if (!bound) return;

        if (hint.PixelScale != scale || hint.Sprite != sprite || hint.BindingName != bindingName || hint.Caption != caption)
        {
            hint.PixelScale = scale;
            hint.Sprite = sprite;
            hint.BindingName = bindingName;
            hint.Caption = caption;
            hint.Icon.sprite = sprite;
            hint.Icon.enabled = sprite != null;
            Vector2 iconSize = sprite != null ? sprite.rect.size * scale : Vector2.zero;
            hint.Icon.rectTransform.sizeDelta = iconSize;
            hint.Icon.rectTransform.anchoredPosition = new Vector2(Padding * scale,
                Mathf.Floor((BadgeHeight * scale - iconSize.y) * 0.5f));

            hint.Label.text = sprite != null ? caption : $"{bindingName}  {caption}";
            hint.Label.fontSize = font.faceInfo.pointSize * scale;
            float textX = Padding * scale + (sprite != null ? iconSize.x + Padding * scale : 0f);
            float textWidth = Mathf.Ceil(hint.Label.GetPreferredValues(hint.Label.text).x);
            hint.Label.rectTransform.anchoredPosition = new Vector2(textX, 0f);
            hint.Label.rectTransform.sizeDelta = new Vector2(textWidth, BadgeHeight * scale);
            hint.Rect.sizeDelta = new Vector2(textX + textWidth + Padding * scale, BadgeHeight * scale);
        }
        float inset = Inset * scale;
        if (cursor.x > inset && cursor.x + hint.Rect.rect.width + inset > view.Root.rect.width)
        {
            cursor.x = inset;
            cursor.y += (BadgeHeight + Gap) * scale;
        }
        hint.Rect.anchoredPosition = cursor;
        cursor.x += hint.Rect.rect.width + Gap * scale;
    }

    private View CreateView(int index)
    {
        if (overlay == null)
        {
            var root = new GameObject("Player Control Hints", typeof(RectTransform), typeof(Canvas));
            if (root.scene != gameObject.scene) SceneManager.MoveGameObjectToScene(root, gameObject.scene);
            overlay = root.GetComponent<Canvas>();
            overlay.renderMode = RenderMode.ScreenSpaceOverlay;
            overlay.pixelPerfect = true;
            overlay.sortingOrder = -1;
        }

        var viewRoot = NewRect($"Player {index + 1} Control Hints", overlay.transform);
        viewRoot.gameObject.AddComponent<RectMask2D>();
        return new View
        {
            Root = viewRoot,
            Map = CreateHint(viewRoot, "Map"),
            Pause = CreateHint(viewRoot, "Pause"),
            Interact = CreateHint(viewRoot, "Interact"),
            Drop = CreateHint(viewRoot, "Drop"),
            Throw = CreateHint(viewRoot, "Throw"),
            Struggle = CreateHint(viewRoot, "Struggle"),
            Attack = CreateHint(viewRoot, "Attack"),
            ZoomIn = CreateHint(viewRoot, "Zoom In"),
            ZoomOut = CreateHint(viewRoot, "Zoom Out")
        };
    }

    private Hint CreateHint(RectTransform root, string name)
    {
        var rect = NewRect(name, root);
        var background = rect.gameObject.AddComponent<Image>();
        background.raycastTarget = false;
        background.color = new Color32(18, 15, 25, 185);
        var icon = NewRect("Glyph", rect).gameObject.AddComponent<Image>();
        icon.raycastTarget = false;
        var label = NewRect("Label", rect).gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.raycastTarget = false;
        label.richText = false;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.gameObject.AddComponent<PixelTextOutline>().UseLocalPixelGrid();
        return new Hint { Rect = rect, Icon = icon, Label = label };
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
        return rect;
    }

    private void OnDisable()
    {
        if (overlay != null) overlay.enabled = false;
    }

    private void OnDestroy()
    {
        if (overlay != null) Destroy(overlay.gameObject);
    }
}

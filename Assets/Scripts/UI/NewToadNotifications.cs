using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>One clipped, independently queued stack per local player's camera viewport.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(LevelCameraRig))]
public sealed class NewToadNotifications : MonoBehaviour
{
    [SerializeField, Min(0.1f)] private float popupScale = 0.6f;
    [SerializeField, Min(0f)] private float margin = 24f;
    [SerializeField, Min(0f)] private float spacing = 10f;
    [SerializeField, Min(0f)] private float entranceInterval = 0.2f;

    private static readonly List<NewToadNotifications> active = new();
    private readonly Dictionary<PlayerInput, Stack> stacks = new();
    private readonly HashSet<PlayerInput> visiblePlayers = new();
    private readonly List<PlayerInput> removedPlayers = new();
    private LevelCameraRig cameras;
    private PlayerControlHints controlHints;
    private NewToadPopup template;
    private NewToadPopup duckTemplate;

    private sealed class Stack
    {
        internal RectTransform Root;
        internal readonly Queue<Discovery> Pending = new();
        internal readonly List<Entry> Entries = new();
        internal float NextEntrance;
        internal Vector2 ViewportSize;
        internal float Bottom;
    }

    private struct Discovery
    {
        internal FrogData Data;
        internal FrogSize Size;
        internal Sprite Sprite;
        internal string DuckName;
        internal DuckPalette DuckPalette;
    }

    private sealed class Entry
    {
        internal RectTransform Slot;
        internal NewToadPopup Popup;
        internal float Height;
    }

    private void Awake()
    {
        cameras = GetComponent<LevelCameraRig>();
        controlHints = GetComponent<PlayerControlHints>();
        template = Resources.Load<NewToadPopup>("NewToadPopup");
        duckTemplate = Resources.Load<NewToadPopup>("NewDuckPopup");
    }

    private void OnEnable() => active.Add(this);

    internal static void Notify(PlayerInput player, Frog frog)
    {
        if (player == null || frog == null || frog.Data == null) return;
        Enqueue(player, new Discovery { Data = frog.Data, Size = frog.Size, Sprite = frog.VisualRenderer?.sprite });
    }

    internal static void Notify(PlayerInput player, Duck duck)
    {
        if (player == null || duck == null) return;
        Enqueue(player, new Discovery { DuckName = duck.DisplayName, Sprite = duck.Icon, DuckPalette = duck.Palette });
    }

    private static void Enqueue(PlayerInput player, Discovery discovery)
    {
        foreach (var notifications in active)
        {
            var prefab = discovery.Data != null ? notifications.template : notifications.duckTemplate;
            if (notifications.gameObject.scene != player.gameObject.scene || prefab == null || notifications.cameras.SharedHud == null) continue;
            notifications.GetStack(player).Pending.Enqueue(discovery);
            return;
        }
    }

    private Stack GetStack(PlayerInput player)
    {
        if (stacks.TryGetValue(player, out var stack)) return stack;
        var root = new GameObject($"New Toad Notifications - Player {player.playerIndex + 1}", typeof(RectTransform), typeof(RectMask2D));
        root.transform.SetParent(cameras.SharedHud.transform, false);
        stack = new Stack { Root = (RectTransform)root.transform };
        stack.Root.offsetMin = stack.Root.offsetMax = Vector2.zero;
        stacks.Add(player, stack);
        return stack;
    }

    private void LateUpdate()
    {
        if (cameras.SharedHud == null) return;
        float clearance = controlHints != null ? controlHints.BottomClearance(cameras.SharedHud) : 0f;
        float bottom = clearance > 0f ? Mathf.Max(margin, clearance + spacing) : margin;
        visiblePlayers.Clear();
        for (int i = 0; i < LevelCameraRig.ViewCount; i++)
        {
            if (!cameras.TryGetPlayerView(i, out var camera, out var owner)) continue;
            visiblePlayers.Add(owner);
            if (!stacks.TryGetValue(owner, out var stack)) continue;
            stack.Root.anchorMin = camera.rect.min;
            stack.Root.anchorMax = camera.rect.max;
            stack.Root.offsetMin = stack.Root.offsetMax = Vector2.zero;
            if (stack.ViewportSize != stack.Root.rect.size || stack.Bottom != bottom)
            {
                stack.Bottom = bottom;
                ResizeStack(stack);
            }
            if (stack.Pending.Count > 0 && Time.unscaledTime >= stack.NextEntrance && !FadeHandler.IsTransitioning)
                TryShow(stack);
        }
        removedPlayers.Clear();
        foreach (var pair in stacks)
            if (pair.Key == null || !visiblePlayers.Contains(pair.Key)) removedPlayers.Add(pair.Key);
        foreach (var player in removedPlayers)
        {
            Clear(stacks[player]);
            stacks.Remove(player);
        }
    }

    private float ScaleFor(Stack stack, NewToadPopup popup) => Mathf.Min(popupScale,
        Mathf.Max(1f, stack.Root.rect.width - margin * 2f) / Mathf.Max(1f, popup.Rect.rect.width));

    private void ResizeStack(Stack stack)
    {
        stack.ViewportSize = stack.Root.rect.size;
        float y = stack.Bottom;
        foreach (var entry in stack.Entries)
        {
            float scale = ScaleFor(stack, entry.Popup);
            entry.Slot.DOKill();
            entry.Slot.localScale = Vector3.one * scale;
            entry.Slot.anchoredPosition = new Vector2(margin, y);
            entry.Height = entry.Popup.Rect.rect.height * scale;
            y += entry.Height + spacing;
        }
    }

    private void TryShow(Stack stack)
    {
        // Keep overflow queued so even a full stack of discoveries remains readable.
        float y = stack.Bottom;
        foreach (var existing in stack.Entries) y += existing.Height + spacing;
        var discovery = stack.Pending.Peek();
        var prefab = discovery.Data != null ? template : duckTemplate;
        if (y + prefab.Rect.rect.height * popupScale + margin > stack.Root.rect.height && stack.Entries.Count > 0) return;
        var slot = new GameObject("Toad Notification Slot", typeof(RectTransform)).GetComponent<RectTransform>();
        slot.SetParent(stack.Root, false);
        slot.anchorMin = slot.anchorMax = slot.pivot = Vector2.zero;
        stack.Pending.Dequeue();
        var popup = Instantiate(prefab, slot);
        if (discovery.Data != null) popup.Populate(discovery.Data, discovery.Size, discovery.Sprite);
        else popup.PopulateDuck(discovery.DuckName, discovery.Sprite, discovery.DuckPalette);
        float scale = ScaleFor(stack, popup);
        slot.localScale = Vector3.one * scale;
        slot.anchoredPosition = new Vector2(margin, y);
        var entry = new Entry { Slot = slot, Popup = popup, Height = popup.Rect.rect.height * scale };
        stack.Entries.Add(entry);
        popup.gameObject.SetActive(true);
        popup.Play(margin / scale, () => Remove(stack, entry));
        UIAudio.PlaySuccess();
        stack.NextEntrance = Time.unscaledTime + entranceInterval;
    }

    private void Remove(Stack stack, Entry entry)
    {
        stack.Entries.Remove(entry);
        entry.Slot.DOKill();
        Destroy(entry.Slot.gameObject);
        float y = stack.Bottom;
        foreach (var remaining in stack.Entries)
        {
            remaining.Slot.DOKill();
            DOTween.To(() => remaining.Slot.anchoredPosition, value => remaining.Slot.anchoredPosition = value,
                new Vector2(margin, y), 0.2f).SetTarget(remaining.Slot).SetEase(Ease.OutQuad).SetUpdate(true);
            y += remaining.Height + spacing;
        }
    }

    private void Clear(Stack stack)
    {
        foreach (var entry in stack.Entries) entry.Slot.DOKill();
        if (stack.Root != null) Destroy(stack.Root.gameObject);
    }

    private void OnDisable()
    {
        active.Remove(this);
        foreach (var stack in stacks.Values) Clear(stack);
        stacks.Clear();
    }
}

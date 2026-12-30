using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Scene-owned scorecard. The footer and each player's Submit action advance the same reveal.</summary>
public sealed class RunResultsPanel : MonoBehaviour
{
    [SerializeField] private RectTransform card;
    [SerializeField] private TMP_Text title;
    [SerializeField] private TMP_Text footer;
    [SerializeField] private Image footerIcon;
    [SerializeField] private Button advanceButton;
    [Header("Reveal")]
    [SerializeField, Min(0.05f)] private float countDuration = 0.48f;
    [SerializeField, Min(0f)] private float rowPause = 0.36f;
    [SerializeField, Min(0f)] private float headBounce = 0.22f;
    [SerializeField] private Color winnerColor = new Color32(255, 221, 134, 255);
    [SerializeField] private Color rowColor = new Color32(55, 49, 60, 255);
    [SerializeField] private Sprite rowPanel;

    private static readonly string[] Labels = { "Common", "Uncommon", "Rare", "Legendary", "Time collected", "Total toads", "Coins earned" };
    private const float LabelWidth = 0.34f;
    private readonly List<InputAction> submitActions = new();
    private readonly List<InputAction> enabledHere = new();
    private readonly List<Material> portraitMaterials = new();
    private PlayerInputManager joinManager;
    private string submitHint;
    private RectTransform[] heads;
    private Row[] rows;
    private GameObject summary;
    private Func<bool> returnToHub;
    private Coroutine reveal;
    private int lastPressFrame;
    private float previousScale;
    private bool showing;

    private sealed class Row
    {
        internal RectTransform Root;
        internal TMP_Text[] Cells;
        internal long[] Values;
        internal long Highest;
        internal int Index;
    }

    internal void Show(RunResult result, Func<bool> onContinue)
    {
        returnToHub = onContinue;
        previousScale = Time.timeScale;
        Time.timeScale = 0f;
        showing = true;
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        joinManager = PlayerInputManager.instance;
        if (joinManager != null && joinManager.joiningEnabled) joinManager.DisableJoining();
        else joinManager = null;
        title.text = "OUTING COMPLETE!";
        footerIcon.gameObject.SetActive(false);
        advanceButton.onClick.AddListener(Advance);
        lastPressFrame = Time.frameCount;
        heads = new RectTransform[result.Players.Count];
        for (int i = 0; i < heads.Length; i++)
            AddPlayer(i, result.Players[i]);
        footer.text = submitHint + "Skip reveal";

        rows = new Row[Labels.Length];
        for (int i = 0; i < rows.Length; i++)
            rows[i] = AddRow(i, result);
        var team = Label(card, "Team summary", 0.04f, 0.105f, 0.96f, 0.245f, 35);
        string adjustment = result.PayoutPercent == 100 ? "" : $" ({result.PayoutPercent}% payout)";
        team.text = $"Team earnings  ${result.FinalEarnings}{adjustment}     Toads  {result.TotalToads}     Extra time  +{result.BonusSeconds}s";
        if (result.NewSpecies.Count > 0)
            team.text += "\nNew species: " + string.Join(", ", result.NewSpecies);
        team.color = winnerColor;
        team.transform.SetAsLastSibling();
        summary = team.gameObject;
        summary.SetActive(false);
        reveal = StartCoroutine(Reveal());
    }

    private void AddPlayer(int column, PlayerRunStats stats)
    {
        int index = stats.PlayerIndex;
        float left = ColumnEdge(column);
        float right = ColumnEdge(column + 1);
        var head = Rect(card, $"P{index + 1} head", left, 0.795f, right, 0.872f);
        heads[column] = head;
        var player = PlayerInput.GetPlayerByIndex(index);
        if (player != null && player.GetInstanceID() != stats.OwnerId) player = null;
        var character = player != null ? player.GetComponent<PlayerCharacter>() : null;
        var icon = head.gameObject.AddComponent<Image>();
        icon.sprite = stats.Head;
        icon.material = character != null ? character.MapIconMaterial : null;
        if (character == null && stats.Profile != null && PlayerInputManager.instance != null &&
            PlayerInputManager.instance.playerPrefab.TryGetComponent<PlayerCharacter>(out var template))
        {
            var profile = stats.Profile;
            var palette = template.CreateUiPalette(profile.characterId, profile.hairColor, profile.skinColor);
            icon.material = palette;
            if (palette != null) portraitMaterials.Add(palette);
        }
        icon.preserveAspect = true;
        icon.enabled = icon.sprite != null;
        icon.raycastTarget = false;
        var nameLabel = Label(card, "Player label", left, 0.749f, right, 0.797f, 32);
        nameLabel.text = stats.Profile == null ? $"P{index + 1}" : $"P{index + 1}  {stats.Profile.characterId}";
        var submit = player != null ? player.actions?.FindAction("UI/Submit") : null;
        if (submit == null) return;
        submitActions.Add(submit);
        // Extraction deactivates the escaping player's gameplay map before the panel opens.
        if (!submit.enabled)
        {
            submit.Enable();
            enabledHere.Add(submit);
        }
        if (submitActions.Count == 1 && player.TryGetComponent<PlayerInteractionPrompts>(out var prompts) &&
            prompts.TryGetBindingHint(submit, out var sprite, out var binding))
        {
            footerIcon.sprite = sprite;
            footerIcon.gameObject.SetActive(sprite != null);
            if (sprite == null) submitHint = binding + "  ";
        }
    }

    private float ColumnEdge(int column) => LabelWidth + (0.97f - LabelWidth) * column / heads.Length;

    private Row AddRow(int index, RunResult result)
    {
        float top = 0.745f - index * 0.071f;
        var root = Rect(card, Labels[index], 0.03f, top - 0.066f, 0.97f, top);
        var band = root.gameObject.AddComponent<Image>();
        if (rowPanel != null)
        {
            band.sprite = rowPanel;
            band.type = Image.Type.Sliced;
        }
        band.color = index % 2 == 0 ? rowColor : Color.Lerp(rowColor, Color.black, 0.18f);
        band.raycastTarget = false;
        var label = Label(root, "Category", 0.02f, 0f, 0.32f, 1f, 35);
        label.text = Labels[index];
        label.alignment = TextAlignmentOptions.MidlineLeft;
        if (index < 4) label.color = NewToadPopup.RarityColor((FrogRarity)index);
        var row = new Row { Root = root, Index = index, Cells = new TMP_Text[heads.Length], Values = new long[heads.Length] };
        for (int i = 0; i < heads.Length; i++)
        {
            var player = result.Players[i];
            long value = index switch { < 4 => player.Count((FrogRarity)index), 4 => player.Seconds, 5 => player.Toads, _ => player.Coins };
            row.Values[i] = value;
            row.Highest = Math.Max(row.Highest, value);
            row.Cells[i] = Label(root, $"P{player.PlayerIndex + 1}", (ColumnEdge(i) - 0.03f) / 0.94f, 0f,
                (ColumnEdge(i + 1) - 0.03f) / 0.94f, 1f, 38);
        }
        root.gameObject.SetActive(false);
        return row;
    }

    private IEnumerator Reveal()
    {
        foreach (var row in rows)
        {
            row.Root.gameObject.SetActive(true);
            int tier = row.Highest > 0 && row.Index < 4 ? row.Index : 0;
            float duration = countDuration * (1f + 0.23f * tier);
            UIAudio.PlayPress(0.85f + tier * 0.12f, 0.9f + tier * 0.12f);
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                float t = elapsed / duration;
                Render(row, 1d - (1d - t) * (1d - t));
                row.Root.localScale = Vector3.one * (1f + (0.025f + 0.02f * tier) * Mathf.Sin(t * Mathf.PI));
                yield return null;
            }
            Finish(row, true);
            if (tier == 3) UIAudio.PlaySuccess();
            yield return new WaitForSecondsRealtime(rowPause + tier * 0.08f);
        }
        ShowSummary();
    }

    private static void Render(Row row, double progress)
    {
        for (int i = 0; i < row.Cells.Length; i++)
        {
            long value = (long)(row.Values[i] * progress);
            row.Cells[i].text = row.Index == 4 ? $"+{value}s" : value.ToString();
        }
    }

    private void Finish(Row row, bool animate)
    {
        row.Root.gameObject.SetActive(true);
        row.Root.localScale = Vector3.one;
        Render(row, 1d);
        for (int i = 0; i < heads.Length; i++)
        {
            if (row.Highest == 0 || row.Values[i] != row.Highest) continue;
            var cell = row.Cells[i];
            cell.color = winnerColor;
            cell.fontStyle = FontStyles.Bold;
            if (!animate) continue;
            heads[i].DOKill();
            heads[i].localScale = Vector3.one;
            heads[i].DOPunchScale(Vector3.one * headBounce * (row.Index == 3 ? 1.6f : 1f), 0.32f, 2)
                .SetUpdate(true);
        }
    }

    private void Update()
    {
        foreach (var action in submitActions)
            if (action.WasPressedThisFrame())
            {
                Advance();
                return;
            }
    }

    private void Advance()
    {
        if (!showing || lastPressFrame == Time.frameCount || FadeHandler.IsTransitioning) return;
        lastPressFrame = Time.frameCount;
        if (reveal != null)
        {
            StopCoroutine(reveal);
            foreach (var row in rows) Finish(row, false);
            foreach (var head in heads)
            {
                head.DOKill();
                head.localScale = Vector3.one;
            }
            ShowSummary();
        }
        else if (returnToHub()) advanceButton.interactable = false;
    }

    private void ShowSummary()
    {
        reveal = null;
        summary.SetActive(true);
        footer.text = submitHint + "Continue";
    }

    private TMP_Text Label(RectTransform parent, string objectName, float left, float bottom, float right, float top, float size)
    {
        var label = Rect(parent, objectName, left, bottom, right, top).gameObject.AddComponent<TextMeshProUGUI>();
        label.font = title.font;
        label.fontSizeMax = size;
        label.fontSizeMin = 12;
        label.enableAutoSizing = true;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        return label;
    }

    private static RectTransform Rect(RectTransform parent, string objectName, float left, float bottom, float right, float top)
    {
        var rect = new GameObject(objectName, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(left, bottom);
        rect.anchorMax = new Vector2(right, top);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect;
    }

    private void OnDisable()
    {
        if (!showing) return;
        Time.timeScale = previousScale;
        if (joinManager != null && joinManager.isActiveAndEnabled) joinManager.EnableJoining();
        foreach (var action in enabledHere) action.Disable();
        foreach (var head in heads) if (head != null) head.DOKill();
        foreach (var palette in portraitMaterials) Destroy(palette);
        advanceButton.onClick.RemoveListener(Advance);
        showing = false;
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Random = UnityEngine.Random;

public sealed class RunResultsPanel : MonoBehaviour
{
    private enum Category { Detections, Common, Uncommon, Rare, Legendary, Earnings, Tackles }

    [Serializable]
    private sealed class Row
    {
        public Category category;
        public RectTransform root;
        public TMP_Text[] values;

        private readonly long[] totals = new long[4];
        private readonly long[] displayed = new long[4];
        private int count;
        public long Maximum { get; private set; }
        public bool IsEarnings => category == Category.Earnings;

        public void Prepare(IReadOnlyList<PlayerRunStats> players, int playerCount)
        {
            root.gameObject.SetActive(true);
            count = playerCount;
            Maximum = 0;
            for (int i = 0; i < values.Length; i++)
            {
                var value = values[i];
                value.transform.parent.gameObject.SetActive(i < count);
                if (i >= count) continue;

                var player = players[i];
                totals[i] = category switch
                {
                    Category.Detections => player.Detections,
                    Category.Tackles => player.Tackles,
                    Category.Common => player.Count(FrogRarity.Common),
                    Category.Uncommon => player.Count(FrogRarity.Uncommon),
                    Category.Rare => player.Count(FrogRarity.Rare),
                    Category.Legendary => player.Count(FrogRarity.Legendary),
                    Category.Earnings => player.Coins,
                    _ => throw new ArgumentOutOfRangeException()
                };
                displayed[i] = -1;
                Maximum = Math.Max(Maximum, totals[i]);
            }
            Display(0);
        }

        public bool Display(float progress)
        {
            bool changed = false;
            for (int i = 0; i < count; i++)
            {
                long amount = progress >= 1f ? totals[i] : (long)(totals[i] * (double)progress);
                if (displayed[i] == amount) continue;
                displayed[i] = amount;
                values[i].text = IsEarnings ? $"${amount}" : amount.ToString();
                changed = true;
            }
            return changed;
        }

        public IEnumerable<int> Winners()
        {
            long best = Maximum;
            if (category == Category.Detections || category == Category.Tackles)
            {
                for (int i = 0; i < count; i++) best = Math.Min(best, totals[i]);
            }
            else if (best == 0) yield break;

            for (int i = 0; i < count; i++)
                if (totals[i] == best) yield return i;
        }
    }

    [Serializable]
    private sealed class AdjustmentRow
    {
        public RunResult.Modifier modifier;
        public RectTransform root;
        public TMP_Text status;
        public TMP_Text amount;
        public bool Applies { get; private set; }
        public bool Bonus { get; private set; }

        public void Prepare(RunResult result)
        {
            root.gameObject.SetActive(false);
            Applies = result.Adjustments.TryGetValue(modifier, out int delta);
            if (!Applies) return;

            Bonus = modifier != RunResult.Modifier.Timeout &&
                (modifier != RunResult.Modifier.Quota || result.QuotaMet);
            status.color = Color.white;
            status.text = modifier switch
            {
                RunResult.Modifier.Quota => Bonus ? "Reached Quota!" : "Missed Quota",
                RunResult.Modifier.Undetected => "Undetected!",
                RunResult.Modifier.NoTackles => "Zero Tackles!",
                RunResult.Modifier.AllFrogs => "All Frogs Rescued!",
                RunResult.Modifier.Timeout => "Out of Time",
                _ => throw new ArgumentOutOfRangeException()
            };
            amount.color = Bonus ? new Color32(251, 185, 84, 255) : new Color32(232, 59, 59, 255);
            amount.text = (Bonus ? "+$" : "-$") + Math.Abs(delta);
        }
    }

    [SerializeField] private ScrollRect scroll;
    [SerializeField] private AdjustmentRow[] adjustments;
    [SerializeField] private RectTransform panel;
    [SerializeField] private Image[] heads;
    [SerializeField] private Row[] rows;
    [SerializeField] private RectTransform teamTotals;
    [SerializeField] private TMP_Text toads, earnings, timeLeft;
    [SerializeField] private Button continueButton;
    [SerializeField] private Image controllerGlyph;
    [SerializeField] private InputAction additionalSkip;

    [Header("Timing (unscaled seconds)")]
    [SerializeField, Min(0f)] private float revealDelay = 0.15f;
    [SerializeField, Min(0f)] private float slideDuration = 0.44f;
    [SerializeField, Min(0f)] private float popDuration = 0.26f;
    [SerializeField, Min(0f)] private float celebrationDuration = 0.32f;
    [SerializeField, Min(0f)] private float continueDelay = 2.5f;

    [Header("Counting")]
    [SerializeField, Min(1f)] private float countsPerSecond = 16f;
    [SerializeField, Min(1f)] private float coinsPerSecond = 90f;
    [SerializeField, Min(0.01f)] private float maxCountDuration = 1.2f;
    [SerializeField, Min(0.01f)] private float tickInterval = 0.075f;

    [Header("Squash and stretch")]
    [SerializeField, Range(0f, 0.35f)] private float squash = 0.16f;
    [SerializeField, Min(0.1f)] private float wobblePeriod = 0.85f;
    [SerializeField, Min(0f)] private float wobbleHeight = 5f;
    [SerializeField, Range(0f, 0.2f)] private float wobbleSquash = 0.055f;

    private readonly List<InputAction> actions = new();
    private readonly List<InputAction> enabledHere = new();
    private readonly List<Material> departedPalettes = new();
    private Vector2 panelPosition;
    private Vector3 buttonScale;
    private Func<bool> continuation;
    private bool ready;
    private int lastInputFrame;

    private void Awake()
    {
        panelPosition = panel.anchoredPosition;
        buttonScale = continueButton.transform.localScale;
        continueButton.onClick.AddListener(Continue);
        // Keep the complete example live in Prefab Mode.
        if (continuation == null) gameObject.SetActive(false);
    }

    internal void Show(RunResult result, Func<bool> onContinue)
    {
        ResetPresentation();
        continuation = onContinue;
        transform.SetAsLastSibling();
        gameObject.SetActive(true);
        lastInputFrame = Time.frameCount;
        BindInput();

        int count = Math.Min(result.Players.Count, heads.Length);
        for (int i = 0; i < heads.Length; i++)
        {
            var head = heads[i];
            head.gameObject.SetActive(i < count);
            if (i >= count) continue;

            var player = result.Players[i];
            head.sprite = player.Head;
            head.material = HeadPalette(player);
            head.enabled = head.sprite != null;
        }

        scroll.enabled = false;
        scroll.content.anchoredPosition = Vector2.zero;
        foreach (var adjustment in adjustments) adjustment.Prepare(result);
        foreach (var row in rows) row.Prepare(result.Players, count);
        toads.text = result.TotalToads == 1 ? "1 Toad Rescued" : $"{result.TotalToads} Toads Rescued";
        earnings.text = $"<color=#FBB954>${result.FinalEarnings}</color> Earned";
        timeLeft.text = $"{result.SecondsLeft / 60}:{result.SecondsLeft % 60:00} Left";

        // Measure all participating cells together. Only whole rows switch visibility after this.
        teamTotals.gameObject.SetActive(true);
        continueButton.gameObject.SetActive(true);
        LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
        foreach (var row in rows) row.root.gameObject.SetActive(false);
        teamTotals.gameObject.SetActive(false);
        continueButton.gameObject.SetActive(false);
        StartCoroutine(Reveal());
    }

    private Material HeadPalette(PlayerRunStats player)
    {
        var input = PlayerInput.GetPlayerByIndex(player.PlayerIndex);
        if (input != null && input.GetInstanceID() == player.OwnerId)
            return input.GetComponent<PlayerCharacter>()?.MapIconMaterial;

        // A player can drop out mid-run and another player can reuse their index.
        var profile = player.Profile;
        var manager = PlayerInputManager.instance;
        if (profile == null || manager == null || manager.playerPrefab == null ||
            !manager.playerPrefab.TryGetComponent<PlayerCharacter>(out var source)) return null;
        var palette = source.CreateUiPalette(profile.characterId, profile.hairColor, profile.skinColor);
        departedPalettes.Add(palette);
        return palette;
    }

    private void BindInput()
    {
        Sprite glyph = null;
        foreach (var input in PlayerInput.all)
        {
            if (input.gameObject.scene != gameObject.scene) continue;
            var jump = input.actions.FindAction("Player/Jump");
            Listen(jump);
            Listen(input.actions.FindAction("UI/Submit"));
            if (glyph == null && input.TryGetComponent<PlayerInteractionPrompts>(out var prompts))
                glyph = prompts.IconFor(jump);
        }
        controllerGlyph.sprite = glyph;
        controllerGlyph.gameObject.SetActive(glyph != null);
        Listen(additionalSkip);
    }

    private void Listen(InputAction action)
    {
        if (action == null) return;
        actions.Add(action);
        if (action.enabled) return;
        action.Enable();
        enabledHere.Add(action);
    }

    private void Update()
    {
        if (DeveloperConsole.BlocksInput || Time.frameCount == lastInputFrame) return;
        foreach (var action in actions)
        {
            if (!action.WasPressedThisFrame()) continue;
            if (ready) Continue();
            else Skip();
            return;
        }
    }

    private void Continue()
    {
        if (!ready || Time.frameCount == lastInputFrame) return;
        lastInputFrame = Time.frameCount;
        UIAudio.PlayBigPress(0.9f, 1.1f);
        if (continuation()) gameObject.SetActive(false);
    }

    private IEnumerator Reveal()
    {
        panel.anchoredPosition = panelPosition + Vector2.up * ((RectTransform)transform).rect.height;
        var entrance = DOTween.Sequence()
            .Append(DOTween.To(() => panel.anchoredPosition, p => panel.anchoredPosition = p,
                panelPosition, slideDuration).SetEase(Ease.OutCubic))
            .Append(Pulse(panel, Vector3.one, popDuration, squash * 0.5f));
        yield return Play(entrance);

        foreach (var row in rows)
        {
            yield return new WaitForSecondsRealtime(revealDelay);
            yield return RevealRow(row.root);
            yield return Count(row);
            yield return Celebrate(row);
        }

        yield return new WaitForSecondsRealtime(revealDelay);
        foreach (var adjustment in adjustments)
        {
            if (!adjustment.Applies) continue;
            yield return RevealRow(adjustment.root);
            if (adjustment.Bonus)
            {
                var celebration = DOTween.Sequence();
                foreach (var head in heads)
                    if (head.gameObject.activeSelf)
                        celebration.Join(Pulse(head.transform, Vector3.one, celebrationDuration, squash));
                UIAudio.PlaySuccess(1.4f);
                yield return Play(celebration);
            }
            yield return new WaitForSecondsRealtime(revealDelay);
        }

        scroll.enabled = true;
        foreach (Transform child in teamTotals) child.localScale = Vector3.zero;
        yield return Pop(teamTotals, Vector3.one);
        foreach (Transform child in teamTotals)
        {
            yield return new WaitForSecondsRealtime(revealDelay);
            yield return Pop(child, Vector3.one);
        }

        yield return new WaitForSecondsRealtime(continueDelay);
        yield return Pop(continueButton.transform, buttonScale);
        ready = true;
    }

    private float ResizeBreakdown()
    {
        var content = scroll.content;
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        float height = LayoutUtility.GetPreferredHeight(content);
        content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        return Mathf.Max(0f, height - scroll.viewport.rect.height);
    }

    private YieldInstruction RevealRow(RectTransform row)
    {
        row.gameObject.SetActive(true);
        float bottom = ResizeBreakdown();
        var content = scroll.content;
        if (bottom > content.anchoredPosition.y)
            DOTween.To(() => content.anchoredPosition, p => content.anchoredPosition = p,
                Vector2.up * bottom, popDuration).SetEase(Ease.OutQuad).SetUpdate(true).SetTarget(this);
        return Pop(row, Vector3.one);
    }

    private IEnumerator Count(Row row)
    {
        if (row.Maximum == 0) yield break;
        float rate = row.IsEarnings ? coinsPerSecond : countsPerSecond;
        float duration = Mathf.Min(maxCountDuration, row.Maximum / rate);
        float elapsed = 0f;
        float nextTick = 0f;
        while (elapsed < duration)
        {
            yield return null;
            elapsed += Time.unscaledDeltaTime;
            if (row.Display(elapsed / duration) && elapsed >= nextTick)
            {
                UIAudio.PlayPress();
                nextTick = elapsed + tickInterval;
            }
        }
    }

    private IEnumerator Celebrate(Row row)
    {
        Sequence celebration = null;
        foreach (int winner in row.Winners())
        {
            celebration ??= DOTween.Sequence();
            var head = heads[winner].transform;
            var value = row.values[winner].rectTransform;
            float intensity = row.IsEarnings ? squash * 1.5f : squash;
            celebration.Join(Pulse(head, Vector3.one, celebrationDuration, intensity));
            celebration.Join(Pulse(value, Vector3.one, celebrationDuration, intensity));
            if (row.IsEarnings)
            {
                celebration.Join(head.DOPunchRotation(Vector3.forward * 14f, celebrationDuration, 3));
                celebration.Join(value.DOPunchPosition(Vector3.up * (wobbleHeight * 3f), celebrationDuration, 2));
            }
        }
        if (celebration == null) yield break;
        if (row.IsEarnings)
        {
            UIAudio.PlaySell(Random.Range(1.3f, 1.5f));
            celebration.SetLoops(2);
        }
        else UIAudio.PlaySuccess(1.4f);

        yield return Play(celebration);
        StartWobbles(row);
    }

    private void StartWobbles(Row row)
    {
        foreach (int winner in row.Winners())
        {
            var value = row.values[winner].rectTransform;
            float emphasis = row.IsEarnings ? 1.5f : 1f;
            DOVirtual.Float(0f, Mathf.PI * 2f, wobblePeriod, phase =>
            {
                float lift = (1f - Mathf.Cos(phase)) * 0.5f;
                float stretch = Mathf.Sin(phase) * wobbleSquash * emphasis;
                value.anchoredPosition = Vector2.up * (lift * wobbleHeight * emphasis);
                value.localScale = new Vector3(1f - stretch, 1f + stretch, 1f);
            }).SetEase(Ease.Linear).SetLoops(-1).SetUpdate(true).SetTarget(this);
        }
    }

    private YieldInstruction Play(Tween animation) =>
        animation.SetUpdate(true).SetTarget(this).WaitForCompletion();

    private YieldInstruction Pop(Transform visual, Vector3 scale)
    {
        visual.gameObject.SetActive(true);
        visual.localScale = Vector3.zero;
        UIAudio.PlayBigPress(0.8f, 1.2f);
        return Play(Pulse(visual, scale, popDuration, squash));
    }

    private static Sequence Pulse(Transform visual, Vector3 scale, float duration, float amount)
    {
        var wide = Vector3.Scale(scale, new Vector3(1f + amount, 1f - amount, 1f));
        var tall = Vector3.Scale(scale, new Vector3(1f - amount * 0.6f, 1f + amount, 1f));
        return DOTween.Sequence()
            .Append(visual.DOScale(wide, duration * 0.35f).SetEase(Ease.OutQuad))
            .Append(visual.DOScale(tall, duration * 0.3f).SetEase(Ease.OutQuad))
            .Append(visual.DOScale(scale, duration * 0.35f).SetEase(Ease.OutCubic));
    }

    private void Skip()
    {
        lastInputFrame = Time.frameCount;
        StopAnimations();
        foreach (var row in rows)
        {
            row.root.gameObject.SetActive(true);
            row.Display(1f);
            StartWobbles(row);
        }
        foreach (var adjustment in adjustments)
            adjustment.root.gameObject.SetActive(adjustment.Applies);
        scroll.content.anchoredPosition = Vector2.up * ResizeBreakdown();
        scroll.enabled = true;
        teamTotals.gameObject.SetActive(true);
        continueButton.gameObject.SetActive(true);
        ready = true;
    }

    private void StopAnimations()
    {
        StopAllCoroutines();
        DOTween.Kill(this);
        panel.anchoredPosition = panelPosition;
        panel.localScale = Vector3.one;
        foreach (var head in heads)
        {
            head.transform.localScale = Vector3.one;
            head.transform.localRotation = Quaternion.identity;
        }
        foreach (var row in rows)
        {
            row.root.localScale = Vector3.one;
            foreach (var value in row.values)
            {
                value.transform.localScale = Vector3.one;
                value.rectTransform.anchoredPosition = Vector2.zero;
            }
        }
        foreach (var adjustment in adjustments) adjustment.root.localScale = Vector3.one;
        scroll.StopMovement();
        scroll.content.anchoredPosition = Vector2.zero;
        teamTotals.localScale = Vector3.one;
        foreach (Transform child in teamTotals) child.localScale = Vector3.one;
        continueButton.transform.localScale = buttonScale;
    }

    private void ResetPresentation()
    {
        if (continuation == null) return;
        StopAnimations();
        foreach (var palette in departedPalettes) Destroy(palette);
        departedPalettes.Clear();
        foreach (var action in enabledHere) action.Disable();
        actions.Clear();
        enabledHere.Clear();
        continuation = null;
        ready = false;
    }

    private void OnDisable() => ResetPresentation();

    private void OnDestroy() => additionalSkip.Dispose();
}

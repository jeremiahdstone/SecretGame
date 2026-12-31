using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.Audio;

[DisallowMultipleComponent]
public sealed class RunUIManager : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI timerText;
    [SerializeField] private TextMeshProUGUI moneyText;
    [SerializeField] private TextMeshProUGUI timeBonusText;
    [SerializeField] private CanvasGroup timeBonusGroup;
    [Header("Money feedback")]
    [SerializeField] private AudioClip sellSound;
    [SerializeField] private AudioMixerGroup sellOutput;
    [SerializeField, Range(0f, 1f)] private float sellVolume = 0.12f;

    private static readonly Color32 TacklePenaltyColor = new Color32(232, 59, 59, 255);
    private static readonly Color32 MinuteColor = new Color32(247, 150, 23, 255);
    private static readonly Color32 HalfMinuteColor = new Color32(251, 107, 29, 255);
    private static readonly Color32 TenSecondsColor = new Color32(232, 59, 59, 255);
    private Color timerRestColor;
    private PixelTextOutline timerOutline;
    private Tween timerPulse;
    private Color timeBonusColor;
    private TextMeshProUGUI roundAnnouncement;
    private PixelTextOutline announcementOutline;
    private Tween announcementPulse;

    private RunData displayedRun;
    private int? displayedSeconds;
    private int? displayedMoney;
    private int? displayedQuota;
    private int? moneyTarget;
    private int moneyCountFrom;
    private double moneyCountStartedAt;
    private float moneyCountDuration;
    private AudioSource sellSource;
    private long displayedDepositTime;
    private long displayedTackleTime;
    private long popupSeconds;
    private Vector2 timerRestPosition;
    private Vector2 moneyRestPosition;
    private Vector2 popupRestPosition;
    private Tween timerBounce;
    private Tween moneyBounce;
    private Tween popupTween;

    private void Awake()
    {
        if (timerText != null)
        {
            timerRestPosition = timerText.rectTransform.anchoredPosition;
            timerRestColor = timerText.color;
            timerOutline = timerText.GetComponent<PixelTextOutline>();
            if (timerOutline == null) timerOutline = timerText.gameObject.AddComponent<PixelTextOutline>();
            timerOutline.UseScreenPixelGrid();
        }
        if (moneyText != null) moneyRestPosition = moneyText.rectTransform.anchoredPosition;
        if (timeBonusText != null)
        {
            popupRestPosition = timeBonusText.rectTransform.anchoredPosition;
            timeBonusColor = timeBonusText.color;
        }
    }

    private void OnEnable()
    {
        displayedRun = null;
        displayedSeconds = null;
        displayedMoney = null;
        displayedQuota = null;
        moneyTarget = null;
    }

    private void OnDisable() => StopFeedback();

    private void LateUpdate()
    {
        var session = GameSession.instance;
        var run = session != null ? session.CurrentRun : null;
        bool timedOut = session != null && session.HasTimedOut;
        int seconds = timedOut ? 0 : Mathf.CeilToInt(Mathf.Max(0f, run?.remainingTime ?? 0f));
        int money = run?.MoneyEarned ?? GameSession.BankedMoney;
        int? quota = run?.HasQuota == true ? run.Quota : (int?)null;
        long depositTime = run?.DepositTimeEarned ?? 0;
        long tackleTime = run?.TackleTimeLost ?? 0;
        bool runChanged = displayedRun != run;
        if (runChanged)
            StopFeedback();
        int? beat = session?.RoundStartBeat;
        UpdateRoundAnnouncement(run?.Result != null ? null :
            timedOut ? "TIMES UP!" : beat == 0 ? "GO!" : beat?.ToString());

        bool secondsChanged = displayedSeconds != seconds;
        if (!runChanged && run != null && seconds > 0 && seconds < 10 &&
            displayedSeconds.HasValue && seconds < displayedSeconds.Value &&
            Time.timeScale > 0f && !ManholeExit.IsExtracting && !FadeHandler.IsTransitioning)
            UIAudio.PlayClockTick();
        if (timerText != null && secondsChanged)
        {
            timerText.text = $"{seconds / 60}:{seconds % 60:00}";
            displayedSeconds = seconds;
        }
        if (timerText != null)
        {
            bool urgent = run != null && seconds <= 60;
            timerText.color = !urgent ? timerRestColor : seconds <= 10 ? (Color)TenSecondsColor :
                seconds <= 30 ? (Color)HalfMinuteColor : MinuteColor;
            if (urgent && seconds > 0 && (secondsChanged || runChanged)) PulseTimer();
            else if (!urgent || seconds == 0) StopTimerPulse();
        }

        UpdateMoney(money, quota, run != null, runChanged);

        if (!timedOut && !runChanged && (depositTime != displayedDepositTime || tackleTime != displayedTackleTime))
        {
            BounceLabel(timerText, timerRestPosition, ref timerBounce);
            ShowTimeBonus((depositTime - displayedDepositTime) - (tackleTime - displayedTackleTime));
        }

        displayedRun = run;
        displayedDepositTime = depositTime;
        displayedTackleTime = tackleTime;
    }

    private void UpdateRoundAnnouncement(string message)
    {
        if (message == null)
        {
            announcementPulse?.Kill();
            announcementPulse = null;
            if (roundAnnouncement != null && roundAnnouncement.gameObject.activeSelf)
                roundAnnouncement.gameObject.SetActive(false);
            return;
        }
        if (timerText == null) return;

        if (roundAnnouncement == null)
        {
            var label = new GameObject("Round Announcement", typeof(RectTransform), typeof(TextMeshProUGUI));
            label.transform.SetParent(transform, false);
            roundAnnouncement = label.GetComponent<TextMeshProUGUI>();
            roundAnnouncement.font = timerText.font;
            roundAnnouncement.fontSharedMaterial = timerText.fontSharedMaterial;
            roundAnnouncement.fontSize = timerText.fontSize;
            roundAnnouncement.isOrthographic = timerText.isOrthographic;
            roundAnnouncement.alignment = TextAlignmentOptions.Center;
            roundAnnouncement.color = timerRestColor;
            roundAnnouncement.raycastTarget = false;
            roundAnnouncement.textWrappingMode = TextWrappingModes.NoWrap;
            announcementOutline = label.AddComponent<PixelTextOutline>();
            announcementOutline.UseScreenPixelGrid(timerOutline);

            var bounds = roundAnnouncement.rectTransform;
            bounds.anchorMin = Vector2.zero;
            bounds.anchorMax = Vector2.one;
            bounds.offsetMin = bounds.offsetMax = Vector2.zero;
        }
        else if (roundAnnouncement.gameObject.activeSelf && roundAnnouncement.text == message)
            return;

        announcementPulse?.Kill();
        roundAnnouncement.text = message;
        roundAnnouncement.gameObject.SetActive(true);
        var squash = new Vector2(1.24f, 0.72f);
        var stretch = new Vector2(0.9f, 1.18f);
        announcementOutline.SetGlyphStretch(squash);
        announcementPulse = DOTween.Sequence().SetUpdate(true).SetRecyclable(false)
            .Append(TweenGlyphStretch(announcementOutline, squash, stretch, 0.12f, Ease.OutQuad))
            .Append(TweenGlyphStretch(announcementOutline, stretch, Vector2.one, 0.23f, Ease.OutCubic));
    }

    private void UpdateMoney(int money, int? quota, bool inRun, bool runChanged)
    {
        if (moneyText == null)
            return;

        double now = Time.unscaledTimeAsDouble;
        if (moneyTarget != money || runChanged)
        {
            bool increased = !runChanged && moneyTarget.HasValue && money > moneyTarget.Value;
            if (increased)
                BounceLabel(moneyText, moneyRestPosition, ref moneyBounce);

            // A new deposit can arrive while the previous amount is still counting up.
            moneyCountFrom = displayedMoney ?? money;
            moneyCountStartedAt = now;
            moneyCountDuration = increased && inRun ? PlaySellSound() : 0f;
            moneyTarget = money;
        }

        int shown = money;
        if (moneyCountDuration > 0f)
        {
            double progress = (now - moneyCountStartedAt) / moneyCountDuration;
            if (progress < 1d)
                shown = moneyCountFrom + (int)((money - (long)moneyCountFrom) * progress);
        }
        if (displayedMoney == shown && displayedQuota == quota)
            return;

        displayedMoney = shown;
        displayedQuota = quota;
        string amount = quota.HasValue && shown < quota.Value ? $"<color=#625565>${shown}</color>" : "$" + shown;
        moneyText.text = quota.HasValue ? $"{amount} / ${quota.Value}" : amount;
    }

    private float PlaySellSound()
    {
        if (sellSound == null)
            return 0.35f;
        if (sellSource == null)
        {
            sellSource = gameObject.AddComponent<AudioSource>();
            sellSource.playOnAwake = false;
            sellSource.outputAudioMixerGroup = sellOutput;
        }

        sellSource.Stop();
        sellSource.clip = sellSound;
        sellSource.pitch = Random.Range(0.8f, 1.1f);
        sellSource.volume = sellVolume;
        sellSource.Play();
        return sellSound.length / sellSource.pitch;
    }

    private void PulseTimer()
    {
        StopTimerPulse();
        var squash = new Vector2(1.14f, 0.86f);
        var stretch = new Vector2(0.92f, 1.12f);
        // Scaled time keeps the pulse frozen along with the run when a menu pauses play.
        timerPulse = DOTween.Sequence().SetRecyclable(false)
            .Append(TweenGlyphStretch(timerOutline, Vector2.one, squash, 0.08f, Ease.OutQuad))
            .Append(TweenGlyphStretch(timerOutline, squash, stretch, 0.1f, Ease.OutQuad))
            .Append(TweenGlyphStretch(timerOutline, stretch, Vector2.one, 0.18f, Ease.OutCubic));
    }

    private static Tween TweenGlyphStretch(PixelTextOutline outline, Vector2 from, Vector2 to, float duration, Ease ease) =>
        DOVirtual.Float(0f, 1f, duration, progress => outline.SetGlyphStretch(Vector2.Lerp(from, to, progress)))
            .SetEase(ease);

    private void StopTimerPulse()
    {
        timerPulse?.Kill();
        timerPulse = null;
        if (timerOutline != null) timerOutline.SetGlyphStretch(Vector2.one);
    }

    private static void BounceLabel(TextMeshProUGUI label, Vector2 restPosition, ref Tween bounce)
    {
        if (label == null) return;

        bounce?.Kill();
        var rect = label.rectTransform;
        var outline = label.GetComponent<PixelTextOutline>();
        rect.anchoredPosition = restPosition;
        bounce = DOTween.Sequence()
            .SetRecyclable(false)
            .Append(DOVirtual.Float(0f, 2f, 0.075f, rise => PositionLabel(rect, outline, restPosition, rise))
                .SetEase(Ease.OutQuad))
            .Append(DOVirtual.Float(2f, 0f, 0.27f, rise => PositionLabel(rect, outline, restPosition, rise))
                .SetEase(Ease.OutBack));
    }

    private void ShowTimeBonus(long seconds)
    {
        if (timeBonusText == null || timeBonusGroup == null) return;

        popupTween?.Kill();
        // Opposite changes get a fresh sign instead of displaying a stale bonus.
        if ((seconds < 0) != (popupSeconds < 0)) popupSeconds = 0;
        popupSeconds += seconds;
        timeBonusText.text = $"({(popupSeconds >= 0 ? "+" : "")}{popupSeconds})";
        timeBonusText.color = popupSeconds < 0 ? (Color)TacklePenaltyColor : timeBonusColor;
        timeBonusGroup.alpha = 1f;

        var rect = timeBonusText.rectTransform;
        var outline = timeBonusText.GetComponent<PixelTextOutline>();
        rect.anchoredPosition = popupRestPosition;
        popupTween = DOTween.Sequence()
            .SetRecyclable(false)
            .Append(DOVirtual.Float(0f, 5f, 0.65f, rise => PositionLabel(rect, outline, popupRestPosition, rise))
                .SetEase(Ease.OutCubic))
            .Insert(0.35f, DOTween.To(() => timeBonusGroup.alpha, alpha => timeBonusGroup.alpha = alpha, 0f, 0.3f))
            .OnComplete(() =>
            {
                popupSeconds = 0;
                popupTween = null;
            });
    }

    private static void PositionLabel(RectTransform rect, PixelTextOutline outline, Vector2 restPosition, float rise)
    {
        float step = outline != null ? outline.VerticalPixelStep() : 1f;
        rect.anchoredPosition = restPosition + Vector2.up * (Mathf.Round(rise) * step);
    }

    private void StopFeedback()
    {
        UpdateRoundAnnouncement(null);
        moneyCountDuration = 0f;
        if (sellSource != null) sellSource.Stop();
        StopTimerPulse();
        timerBounce?.Kill();
        moneyBounce?.Kill();
        popupTween?.Kill();
        timerBounce = moneyBounce = popupTween = null;
        popupSeconds = 0;
        if (timerText != null)
        {
            timerText.rectTransform.anchoredPosition = timerRestPosition;
            timerText.color = timerRestColor;
        }
        if (moneyText != null) moneyText.rectTransform.anchoredPosition = moneyRestPosition;
        if (timeBonusGroup != null) timeBonusGroup.alpha = 0f;
    }
}

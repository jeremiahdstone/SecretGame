using DG.Tweening;
using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class RunUIManager : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI timerText;
    [SerializeField] private TextMeshProUGUI moneyText;
    [SerializeField] private TextMeshProUGUI timeBonusText;
    [SerializeField] private CanvasGroup timeBonusGroup;

    private static readonly Color32 TacklePenaltyColor = new Color32(232, 59, 59, 255);
    private static readonly Color32 MinuteColor = new Color32(247, 150, 23, 255);
    private static readonly Color32 HalfMinuteColor = new Color32(251, 107, 29, 255);
    private static readonly Color32 TenSecondsColor = new Color32(232, 59, 59, 255);
    private Color timerRestColor;
    private Vector3 timerRestScale;
    private Tween timerPulse;
    private Color timeBonusColor;

    private RunData displayedRun;
    private int? displayedSeconds;
    private int? displayedMoney;
    private int? displayedQuota;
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
            timerRestScale = timerText.rectTransform.localScale;
            timerRestColor = timerText.color;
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
    }

    private void OnDisable() => StopFeedback();

    private void LateUpdate()
    {
        var session = GameSession.instance;
        var run = session != null ? session.CurrentRun : null;
        int seconds = Mathf.CeilToInt(Mathf.Max(0f, run?.remainingTime ?? 0f));
        int money = run?.MoneyEarned ?? GameSession.BankedMoney;
        int? quota = run?.HasQuota == true ? run.Quota : (int?)null;
        long depositTime = run?.DepositTimeEarned ?? 0;
        long tackleTime = run?.TackleTimeLost ?? 0;
        bool runChanged = displayedRun != run;
        if (runChanged)
            StopFeedback();

        bool secondsChanged = displayedSeconds != seconds;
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

        if (moneyText != null && (displayedMoney != money || displayedQuota != quota))
        {
            string amount = quota.HasValue && money < quota.Value
                ? $"<color=#625565>${money}</color>"
                : "$" + money;
            moneyText.text = quota.HasValue ? $"{amount} / ${quota.Value}" : amount;
        }

        if (!runChanged && (depositTime != displayedDepositTime || tackleTime != displayedTackleTime))
        {
            BounceLabel(timerText, timerRestPosition, ref timerBounce);
            ShowTimeBonus((depositTime - displayedDepositTime) - (tackleTime - displayedTackleTime));
        }

        if (!runChanged && displayedMoney.HasValue && money > displayedMoney.Value)
            BounceLabel(moneyText, moneyRestPosition, ref moneyBounce);

        displayedRun = run;
        displayedMoney = money;
        displayedQuota = quota;
        displayedDepositTime = depositTime;
        displayedTackleTime = tackleTime;
    }

    private void PulseTimer()
    {
        StopTimerPulse();
        var rect = timerText.rectTransform;
        // Scaled time keeps the pulse frozen along with the run when a menu pauses play.
        timerPulse = DOTween.Sequence().SetRecyclable(false)
            .Append(rect.DOScale(Vector3.Scale(timerRestScale, new Vector3(1.14f, .86f, 1f)), .08f).SetEase(Ease.OutQuad))
            .Append(rect.DOScale(Vector3.Scale(timerRestScale, new Vector3(.92f, 1.12f, 1f)), .1f).SetEase(Ease.OutQuad))
            .Append(rect.DOScale(timerRestScale, .18f).SetEase(Ease.OutCubic));
    }

    private void StopTimerPulse()
    {
        timerPulse?.Kill();
        timerPulse = null;
        if (timerText != null) timerText.rectTransform.localScale = timerRestScale;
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

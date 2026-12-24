using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent, RequireComponent(typeof(Collider2D))]
public sealed class HubPlaySign : MonoBehaviour
{
    [SerializeField, Tooltip("Project path of a level enabled in the build scene list.")]
    private string levelScene = ProceduralLevel.ScenePath;
    [SerializeField] private LevelPreset preset;
    [SerializeField] private LevelSize mapSize = LevelSize.Medium;
    public LevelPreset Preset { get => preset; set => preset = value; }
    public LevelSize MapSize { get => mapSize; set => mapSize = value; }
    [SerializeField, Min(0.1f)] private float interactionRange = 0.9f;

    private static HubPlaySign activeSign;
    private Collider2D interactionCollider;
    private Vector3 restScale;
    private Sequence bounce;

    private void Awake()
    {
        interactionCollider = GetComponent<Collider2D>();
        restScale = transform.localScale;
    }
    private void OnEnable() => activeSign = this;

    private void OnDisable()
    {
        if (activeSign == this) activeSign = null;
        bounce?.Kill();
        transform.localScale = restScale;
    }

    internal static HubPlaySign FindTarget(PlayerInput player, Vector2 origin)
    {
        var sign = activeSign;
        if (sign == null || sign.bounce != null || sign.gameObject.scene != player.gameObject.scene ||
            FadeHandler.IsTransitioning || LocalMultiplayer.IsChoosingCharacter)
            return null;

        Vector2 target = sign.interactionCollider.ClosestPoint(origin);
        return (target - origin).sqrMagnitude <= sign.interactionRange * sign.interactionRange &&
            FrogPlacement.CanReach(origin, target, Physics2D.DefaultRaycastLayers, sign.interactionCollider)
            ? sign : null;
    }

    internal void StartLevel()
    {
        if (bounce != null || FadeHandler.IsTransitioning || LocalMultiplayer.IsChoosingCharacter) return;
        bounce = DOTween.Sequence()
            .Append(transform.DOScale(Vector3.Scale(restScale, new Vector3(1.12f, 0.87f, 1f)), 0.06f))
            .Append(transform.DOScale(Vector3.Scale(restScale, new Vector3(0.96f, 1.08f, 1f)), 0.08f))
            .Append(transform.DOScale(restScale, 0.09f).SetEase(Ease.OutCubic))
            .OnComplete(() =>
            {
                if (LocalMultiplayer.IsChoosingCharacter) return;
                bool loading = LocalMultiplayer.TryLoadWithPlayers(levelScene, gameObject.scene, () =>
                {
                    if (GameSession.instance != null)
                        GameSession.instance.BeginLevelRun();
                });
                if (loading && levelScene == ProceduralLevel.ScenePath)
                    ProceduralLevel.SelectNextPreset(preset, mapSize);
            })
            .OnKill(() => bounce = null);
    }
}

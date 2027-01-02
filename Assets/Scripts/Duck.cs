using UnityEngine;

public enum DuckAppearance { Normal, Tophat, Fez, Shades, Cap }

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(FrogWander))]
public sealed class Duck : MonoBehaviour
{
    [SerializeField] private string id;
    [SerializeField] private string displayName;
    [SerializeField, TextArea] private string description;
    [SerializeField, Min(0)] private int price;
    [SerializeField] private DuckAppearance appearance;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private DuckAbility ability;
    [SerializeField] private DuckPalette palette;
    [SerializeField, Range(0.2f, 2.9f), Tooltip("Base quack pitch. Each quack varies by up to 0.1.")]
    private float quackPitch = 1f;

    public string Id => id;
    public string DisplayName => displayName;
    public string Description => description;
    public int Price => price;
    public DuckAppearance Appearance => appearance;
    public Sprite Icon => Visual.Icon;
    internal DuckVisual Visual => DuckCatalog.Load().VisualFor(appearance);
    internal SpriteRenderer VisualRenderer => spriteRenderer;
    public DuckAbility Ability => ability;
    internal DuckPalette Palette => palette;
    internal float QuackPitch => quackPitch;
    public bool Discovered => SaveSlots.Ducks.Find(id)?.discovered == true;
    internal bool DiscoveryUnviewed => Discovered && SaveSlots.Ducks.Find(id)?.discoveryUnviewed == true;
    internal bool IsHubResident { get; set; }
    public bool Purchased => SaveSlots.Ducks.Find(id)?.purchased == true;
    public bool Enabled => Purchased && SaveSlots.Ducks.Find(id)?.enabled == true;

    private MaterialPropertyBlock properties;

    private void OnEnable() => ApplyPalette();

    internal void ApplyAppearance()
    {
        if (spriteRenderer == null) return;
        var visual = Visual;
        spriteRenderer.sprite = visual.Icon;
        if (spriteRenderer.TryGetComponent<Animator>(out var animator))
            animator.runtimeAnimatorController = visual.Controller;
    }

#if UNITY_EDITOR
    private bool refreshQueued;
    private void OnValidate() => refreshQueued = true;
    private void Update()
    {
        if (!refreshQueued) return;
        refreshQueued = false;
        if (!Application.isPlaying && gameObject.scene.IsValid()) ApplyAppearance();
        ApplyPalette();
    }
#endif

    private void ApplyPalette()
    {
        if (spriteRenderer == null || palette == null) return;
        properties ??= new MaterialPropertyBlock();
        spriteRenderer.GetPropertyBlock(properties);
        palette.Apply(properties.SetColor);
        spriteRenderer.SetPropertyBlock(properties);
    }

    // The popup owns its material instance. Future menus can use the same icon palette.
    public void ApplyIconPalette(Material material) => palette?.Apply(material.SetColor);
}

[System.Serializable]
public sealed class DuckPalette
{
    [SerializeField] private Color billAndFeet;
    [SerializeField] private Color head;
    [SerializeField] private Color darkHead;
    [SerializeField] private Color body;
    [SerializeField] private Color darkBody;
    [SerializeField] private Color wingsAndTail;
    [SerializeField] private Color darkWingsAndTail;
    [SerializeField] private Color outlineColor = new Color32(15, 11, 23, 255);

    internal void Apply(System.Action<int, Color> set)
    {
        set(Shader.PropertyToID("_YellowReplacement"), billAndFeet);
        set(Shader.PropertyToID("_GreenReplacement"), head);
        set(Shader.PropertyToID("_BlueReplacement"), darkHead);
        set(Shader.PropertyToID("_PurpleReplacement"), body);
        set(Shader.PropertyToID("_RedReplacement"), darkBody);
        set(Shader.PropertyToID("_WhiteReplacement"), wingsAndTail);
        set(Shader.PropertyToID("_BlackReplacement"), darkWingsAndTail);
        set(Shader.PropertyToID("outlineColor"), outlineColor);
    }
}

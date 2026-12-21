using UnityEngine;

public class GameSession : MonoBehaviour
{
    [Header("Forest Materials")]
    [SerializeField] private Material DarkForestMaterial;
    [SerializeField] private Material LightForestMaterial;

    public static GameSession instance { get; private set; }
    public RunData CurrentRun { get; private set; }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        BeginRun(0f);
    }

    public void BeginRun(float duration)
    {
        CurrentRun = new RunData(duration, LightForestMaterial, DarkForestMaterial);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }
}

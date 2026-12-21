using UnityEngine;

public class GameSession : MonoBehaviour
{
    [Header("Forest Materials")]
    [SerializeField] private Material DarkForestMaterial;
    [SerializeField] private Material LightForestMaterial;

    public static GameSession instance { get; private set; }
    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(this.gameObject);
    }
}
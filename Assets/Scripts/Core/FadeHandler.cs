using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Fades the whole screen across single-scene loads.</summary>
[DisallowMultipleComponent]
public sealed class FadeHandler : MonoBehaviour
{
    private const float FadeDuration = 0.35f;
    private const float MaxFadeStep = 1f / 30f;
    private static FadeHandler instance;
    private Canvas screen;
    private CanvasGroup overlay;
    private bool transitioning;

    public static FadeHandler Instance
    {
        get
        {
            if (instance == null)
                new GameObject("Fade Handler", typeof(RectTransform), typeof(FadeHandler));
            return instance;
        }
    }

    public static bool IsTransitioning => instance != null && instance.transitioning;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);

        screen = gameObject.AddComponent<Canvas>();
        screen.renderMode = RenderMode.ScreenSpaceOverlay;
        screen.sortingOrder = short.MaxValue;
        overlay = gameObject.AddComponent<CanvasGroup>();
        gameObject.AddComponent<GraphicRaycaster>();

        var image = new GameObject("Black", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        var rect = image.rectTransform;
        rect.SetParent(transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        image.color = Color.black;
        overlay.blocksRaycasts = false;
        screen.enabled = false;
    }

    public bool TryLoadScene(string scene, Action<Scene> onLoaded = null)
    {
        if (transitioning) return false;
        int buildIndex = string.IsNullOrWhiteSpace(scene) ? -1 : SceneUtility.GetBuildIndexByScenePath(scene);
        if (buildIndex < 0 || !Application.CanStreamedLevelBeLoaded(buildIndex))
        {
            Debug.LogError($"Cannot load scene '{scene}'. Add and enable it in the build scene list.", this);
            return false;
        }

        // Acquire the transition immediately, even if two players press Interact in the same frame.
        transitioning = true;
        StartCoroutine(LoadScene(buildIndex, onLoaded));
        return true;
    }

    internal void RevealOnStart()
    {
        if (transitioning) return;
        transitioning = true;
        CoverScreen(1f);
        StartCoroutine(RevealScene());
    }

    private IEnumerator LoadScene(int buildIndex, Action<Scene> onLoaded)
    {
        CoverScreen(0f);
        yield return FadeTo(1f);
        yield return null; // Present a fully black frame before switching scenes.

        AsyncOperation operation = null;
        try
        {
            operation = SceneManager.LoadSceneAsync(buildIndex, LoadSceneMode.Single);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception, this);
        }

        if (operation != null)
        {
            yield return operation;
            try
            {
                onLoaded?.Invoke(SceneManager.GetActiveScene());
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        yield return RevealScene();
    }

    private void CoverScreen(float alpha)
    {
        overlay.alpha = alpha;
        overlay.blocksRaycasts = true;
        screen.enabled = true;
    }

    private IEnumerator RevealScene()
    {
        // Let the scene finish Start and render its first frame under the black overlay.
        yield return null;
        yield return FadeTo(0f);
        screen.enabled = false;
        overlay.blocksRaycasts = false;
        transitioning = false;
    }

    private IEnumerator FadeTo(float target)
    {
        float start = overlay.alpha;
        float elapsed = 0f;
        while (elapsed < FadeDuration)
        {
            yield return null;
            // Scene loading and first-frame shader work can report a delta longer than the fade.
            elapsed += Mathf.Min(Time.unscaledDeltaTime, MaxFadeStep);
            overlay.alpha = Mathf.SmoothStep(start, target, elapsed / FadeDuration);
        }
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }
}

using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-20), DisallowMultipleComponent, RequireComponent(typeof(Camera))]
public sealed class MainMenuBackdrop : MonoBehaviour
{
    [SerializeField] private LevelLayout layout;
    [SerializeField] private Material shadowPalette;
    [SerializeField, Min(1f)] private float orthographicSize = 6.5f;
    [SerializeField, Min(0.1f)] private float panSpeed = 1.7f;
    [SerializeField, Min(0.01f)] private float turnSmoothTime = 0.65f;

    private readonly List<Vector2> tour = new();
    private Camera output;
    private Bounds bounds;
    private Vector2 targetPosition, cameraPosition, velocity;
    private int nextStop;

    private void OnEnable() => ForestPaletteShadow.BackdropPalette = shadowPalette;

    private void OnDisable()
    {
        if (ForestPaletteShadow.BackdropPalette == shadowPalette)
            ForestPaletteShadow.BackdropPalette = null;
    }

    private void Start()
    {
        if (layout == null) return;
        layout.PrepareBackdropNavigation();
        output = GetComponent<Camera>();
        bounds = layout.WorldBounds;

        // Start with a populated habitat in view, then circle the clearings.
        foreach (var area in layout.GetComponentsInChildren<FrogWanderArea>())
            tour.Add(area.Bounds.center);
        Vector2 start = tour.Count > 0 ? tour[0] : (Vector2)bounds.center;
        if (layout.PlayerSpawns.Count > 0) tour.Add(layout.PlayerSpawns[0]);
        if (tour.Count == 0) tour.Add(start);
        tour.Sort((a, b) => AngleFromCenter(a).CompareTo(AngleFromCenter(b)));
        nextStop = (tour.IndexOf(start) + 1) % tour.Count;
        cameraPosition = targetPosition = start;
        FrameCamera();
    }

    private float AngleFromCenter(Vector2 point)
    {
        Vector2 offset = point - (Vector2)bounds.center;
        return Mathf.Atan2(offset.y, offset.x);
    }

    private void LateUpdate()
    {
        if (output == null) return;
        float delta = Time.unscaledDeltaTime;
        var destination = tour[nextStop];
        targetPosition = Vector2.MoveTowards(targetPosition, destination, panSpeed * delta);
        if (targetPosition == destination) nextStop = (nextStop + 1) % tour.Count;
        if (delta > 0f)
            cameraPosition = Vector2.SmoothDamp(cameraPosition, targetPosition, ref velocity,
                turnSmoothTime, Mathf.Infinity, delta);
        FrameCamera();
    }

    private void FrameCamera()
    {
        if (output.pixelWidth <= 0 || output.pixelHeight <= 0) return;
        float aspect = (float)output.pixelWidth / output.pixelHeight;
        float halfHeight = Mathf.Min(orthographicSize, Mathf.Min(bounds.extents.y, bounds.extents.x / aspect));
        output.orthographicSize = halfHeight;
        float halfWidth = halfHeight * aspect;
        float pixel = 2f * halfHeight / output.pixelHeight;

        var position = transform.position;
        position.x = Mathf.Clamp(LevelCameraFraming.Snap(cameraPosition.x, pixel, output.pixelWidth),
            bounds.min.x + halfWidth, bounds.max.x - halfWidth);
        position.y = Mathf.Clamp(LevelCameraFraming.Snap(cameraPosition.y, pixel, output.pixelHeight),
            bounds.min.y + halfHeight, bounds.max.y - halfHeight);
        transform.position = position;
    }
}

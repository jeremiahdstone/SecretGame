using Unity.Cinemachine;
using UnityEngine;

/// <summary>Applies bounds and pixel alignment against the view's own viewport.</summary>
[AddComponentMenu("")]
public sealed class LevelCameraFraming : CinemachineExtension
{
    private Camera output;
    private LevelLayout levelLayout;
    private bool snapToPixels;

    internal void Configure(Camera camera, LevelLayout boundsSource, bool snap)
    {
        output = camera;
        levelLayout = boundsSource;
        snapToPixels = snap;
    }

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize || output == null || output.pixelHeight <= 0 ||
            !state.Lens.Orthographic) return;

        Vector3 position = state.GetCorrectedPosition();
        Vector3 framed = position;
        float halfHeight = state.Lens.OrthographicSize;
        if (snapToPixels)
        {
            float pixelSize = 2f * halfHeight / output.pixelHeight;
            framed.x = Snap(position.x, pixelSize, output.pixelWidth);
            framed.y = Snap(position.y, pixelSize, output.pixelHeight);
        }

        if (levelLayout != null)
        {
            Bounds bounds = levelLayout.WorldBounds;
            float halfWidth = halfHeight * output.pixelWidth / output.pixelHeight;
            float xRange = Mathf.Max(0f, bounds.extents.x - halfWidth);
            float yRange = Mathf.Max(0f, bounds.extents.y - halfHeight);
            framed.x = Mathf.Clamp(framed.x, bounds.center.x - xRange, bounds.center.x + xRange);
            framed.y = Mathf.Clamp(framed.y, bounds.center.y - yRange, bounds.center.y + yRange);
        }
        state.PositionCorrection += framed - position;
    }

    private static float Snap(float value, float pixelSize, int viewportSize)
    {
        float phase = (viewportSize % 2) * 0.5f;
        return (Mathf.Round(value / pixelSize - phase) + phase) * pixelSize;
    }
}

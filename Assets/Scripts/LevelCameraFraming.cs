using Unity.Cinemachine;
using UnityEngine;

/// <summary>Applies bounds and pixel alignment against the view's own viewport.</summary>
[AddComponentMenu("")]
public sealed class LevelCameraFraming : CinemachineExtension
{
    private Camera output;
    private LevelLayout levelLayout;
    private bool snapToPixels;
    private bool changingFocus;
    private Vector3 focusPosition;
    private Vector3 focusVelocity;
    private float focusSmoothTime;
    private int focusUpdatedFrame = -1;

    internal void Configure(Camera camera, LevelLayout boundsSource, bool snap)
    {
        output = camera;
        levelLayout = boundsSource;
        snapToPixels = snap;
    }

    internal void BeginFocusTransition(float smoothTime)
    {
        if (output == null) return;
        // Start from the rendered position, including any level-bound correction.
        focusPosition = output.transform.position;
        focusVelocity = Vector3.zero;
        focusSmoothTime = Mathf.Max(0.01f, smoothTime);
        focusUpdatedFrame = -1;
        changingFocus = smoothTime > 0f;
    }

    internal void ClearFocusTransition() => changingFocus = false;

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize || output == null || output.pixelHeight <= 0 ||
            !state.Lens.Orthographic) return;

        Vector3 position = state.GetCorrectedPosition();
        Vector3 framed = position;
        float halfHeight = state.Lens.OrthographicSize;
        if (levelLayout != null)
        {
            Bounds bounds = levelLayout.WorldBounds;
            float halfWidth = halfHeight * output.pixelWidth / output.pixelHeight;
            float xRange = Mathf.Max(0f, bounds.extents.x - halfWidth);
            float yRange = Mathf.Max(0f, bounds.extents.y - halfHeight);
            framed.x = Mathf.Clamp(framed.x, bounds.center.x - xRange, bounds.center.x + xRange);
            framed.y = Mathf.Clamp(framed.y, bounds.center.y - yRange, bounds.center.y + yRange);
        }

        if (changingFocus)
        {
            // Smooth the final camera position so target changes, pipeline resets, and
            // re-enabling level bounds cannot bypass the pan. Advance once per rendered frame.
            if (focusUpdatedFrame != Time.frameCount && Time.deltaTime > 0f)
            {
                focusUpdatedFrame = Time.frameCount;
                focusPosition = Vector3.SmoothDamp(focusPosition, framed, ref focusVelocity,
                    focusSmoothTime, Mathf.Infinity, Time.deltaTime);
                if ((focusPosition - framed).sqrMagnitude < 0.000001f && focusVelocity.sqrMagnitude < 0.0001f)
                {
                    focusPosition = framed;
                    changingFocus = false;
                }
            }
            framed = focusPosition;
        }

        if (snapToPixels)
        {
            float pixelSize = 2f * halfHeight / output.pixelHeight;
            framed.x = Snap(framed.x, pixelSize, output.pixelWidth);
            framed.y = Snap(framed.y, pixelSize, output.pixelHeight);
        }
        state.PositionCorrection += framed - position;
    }

    internal static float Snap(float value, float pixelSize, int viewportSize)
    {
        float phase = (viewportSize % 2) * 0.5f;
        return (Mathf.Round(value / pixelSize - phase) + phase) * pixelSize;
    }
}

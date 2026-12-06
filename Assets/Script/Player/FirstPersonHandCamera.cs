using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Draws the local player's hand of cards on top of the world, so they
/// never poke into walls or buildings when you crouch or stand close to
/// something.
///
/// How it works: the cards are put on their own "FirstPersonHand" layer.
/// The player's normal camera stops drawing that layer, and a small extra
/// URP "Overlay" camera, stacked on top of it, draws only that layer after
/// the world is finished. Only the owning player has a hand or this camera,
/// so other players don't see anything different.
///
/// Added automatically by PlayerHand for the local player - no setup needed.
/// </summary>
public class FirstPersonHandCamera : MonoBehaviour
{
    public const string LayerName = "FirstPersonHand";
    const int FallbackLayer = 30;   // used if the layer hasn't been named yet

    public static int HandLayer
    {
        get
        {
            int l = LayerMask.NameToLayer(LayerName);
            return l >= 0 ? l : FallbackLayer;
        }
    }

    Camera baseCam;
    Camera overlayCam;

    public static FirstPersonHandCamera Attach(Camera playerCamera)
    {
        if (playerCamera == null) return null;
        var existing = playerCamera.GetComponentInChildren<FirstPersonHandCamera>(true);
        if (existing != null) return existing;

        var go = new GameObject("Hand Overlay Camera");
        go.transform.SetParent(playerCamera.transform, false);
        var fp = go.AddComponent<FirstPersonHandCamera>();
        fp.Setup(playerCamera);
        return fp;
    }

    void Setup(Camera playerCamera)
    {
        baseCam = playerCamera;
        int mask = 1 << HandLayer;

        // The world camera no longer draws the hand...
        baseCam.cullingMask &= ~mask;

        // ...this one draws only the hand, on top of everything.
        overlayCam = gameObject.AddComponent<Camera>();
        overlayCam.cullingMask = mask;
        overlayCam.nearClipPlane = 0.01f;
        overlayCam.farClipPlane = 20f;
        overlayCam.fieldOfView = baseCam.fieldOfView;

        var overlayData = overlayCam.GetUniversalAdditionalCameraData();
        overlayData.renderType = CameraRenderType.Overlay;
        overlayData.renderShadows = false;
        // Overlay cameras clear the depth buffer by default, so walls can't hide the cards.

        var baseData = baseCam.GetUniversalAdditionalCameraData();
        if (!baseData.cameraStack.Contains(overlayCam))
            baseData.cameraStack.Add(overlayCam);
    }

    void LateUpdate()
    {
        if (baseCam == null || overlayCam == null) return;
        // Follow FOV changes from the settings menu.
        overlayCam.fieldOfView = baseCam.fieldOfView;

        // While the pause menu is open, hand the cards back to the world
        // camera so the menu's background blur covers them too (the overlay
        // camera draws after the blur, which left them sharp on top of the
        // menu). Clipping into walls doesn't matter while paused.
        bool paused = PauseMenu.paused;
        int mask = 1 << HandLayer;
        if (paused) baseCam.cullingMask |= mask;
        else baseCam.cullingMask &= ~mask;
        overlayCam.enabled = baseCam.enabled && !paused;
    }

    void OnDestroy()
    {
        if (baseCam == null || overlayCam == null) return;
        var baseData = baseCam.GetUniversalAdditionalCameraData();
        if (baseData != null) baseData.cameraStack.Remove(overlayCam);
    }

    public static void SetLayerRecursively(GameObject go, int layer)
    {
        go.layer = layer;
        foreach (Transform child in go.transform)
            SetLayerRecursively(child.gameObject, layer);
    }
}

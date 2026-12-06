using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Smoothly fades a post-process Volume's weight in/out based on whether
/// any of the assigned menu panels are currently open - used to blur the
/// background while a menu is showing. The same script works in both the
/// main menu and game scenes; menusToWatch is configured per-scene in the
/// Inspector.
/// </summary>
public class MenuBlur : MonoBehaviour
{
    public Volume blurVolume;
    public float fadeSpeed = 5f;
    public GameObject[] menusToWatch;

    void Update()
    {
        if (blurVolume == null) return;

        bool anyMenuOpen = false;
        foreach (var menu in menusToWatch)
            if (menu != null && menu.activeInHierarchy) { anyMenuOpen = true; break; }

        // Blur appears instantly when a menu opens, and fades out when it closes.
        // (Unscaled time, so the fade still runs while the game is paused.)
        if (anyMenuOpen) blurVolume.weight = 1f;
        else blurVolume.weight = Mathf.MoveTowards(blurVolume.weight, 0f, fadeSpeed * Time.unscaledDeltaTime);
    }
}
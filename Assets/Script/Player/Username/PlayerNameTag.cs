using UnityEngine;
using TMPro;

/// <summary>
/// The floating name above a player's head, turned to face the local
/// camera. PlayerName hides it on that player's own screen, and
/// PlayerInvisibility hides it along with the body while they're invisible.
/// Height, size and color are set on the NameTag object in the Player 1
/// prefab.
/// </summary>
public class PlayerNameTag : MonoBehaviour
{
    [Tooltip("The player this tag belongs to (found automatically if left empty).")]
    public PlayerName playerName;

    [Tooltip("The text that shows the name (found automatically if left empty).")]
    public TMP_Text text;

    [Tooltip("Dark outline around the letters so the name stays readable against any background. 0 turns it off.")]
    [Range(0f, 1f)] public float outlineWidth = 0.2f;
    public Color outlineColor = Color.black;

    void Awake()
    {
        if (playerName == null) playerName = GetComponentInParent<PlayerName>();
        if (text == null) text = GetComponent<TMP_Text>();
    }

    void Start()
    {
        // Set here rather than in the prefab so the shared font material
        // (used by every other text in the game) isn't changed.
        if (text != null && outlineWidth > 0f)
        {
            text.outlineWidth = outlineWidth;
            text.outlineColor = outlineColor;
        }
    }

    void LateUpdate()
    {
        if (text != null && playerName != null && playerName.IsSpawned)
        {
            string name = playerName.DisplayName;
            if (text.text != name) text.text = name;
        }

        // Face the same way as the camera, so the name is never mirrored.
        Camera cam = Camera.main;
        if (cam != null) transform.rotation = cam.transform.rotation;
    }
}

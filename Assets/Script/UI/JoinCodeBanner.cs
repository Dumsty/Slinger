using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// After hosting a game, shows the join code at the top of the screen
/// until another player joins, then hides it. If that player leaves, it
/// comes back so someone else can join.
///
/// Builds itself in code and needs no setup in any scene.
/// Never shows in solo (solo has no join code) or for the joining player.
/// </summary>
public class JoinCodeBanner : MonoBehaviour
{
    TMP_Text codeText;
    GameObject panel;

    static readonly Color Gold = new Color(1f, 0.78f, 0.25f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindAnyObjectByType<JoinCodeBanner>() != null) return;
        var root = new GameObject("[JoinCodeBanner]");
        DontDestroyOnLoad(root);
        root.AddComponent<JoinCodeBanner>().Build();
    }

    void Update()
    {
        NetworkManager nm = NetworkManager.Singleton;
        bool show = nm != null
                 && nm.IsListening
                 && nm.IsHost
                 && !string.IsNullOrEmpty(NetworkUI.HostJoinCode)
                 && nm.ConnectedClientsIds.Count < 2;

        if (panel.activeSelf != show) panel.SetActive(show);
        if (show) codeText.text = "JOIN CODE:  <color=#FFFFFF>" + NetworkUI.HostJoinCode + "</color>";
    }

    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 4000;   // above the HUD, below popups
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        // Panel pinned to the top-centre of the screen.
        panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(transform, false);
        var img = panel.GetComponent<Image>();
        img.color = Color.clear;     // no box behind the text, just the text
        img.raycastTarget = false;   // never blocks clicks or aiming
        var prt = (RectTransform)panel.transform;
        prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 1f);
        prt.anchoredPosition = new Vector2(0, -24);
        prt.sizeDelta = new Vector2(620, 110);

        codeText = MakeText("Code", 46, Gold, FontStyles.Bold);
        Place(codeText.rectTransform, new Vector2(0, 16), new Vector2(600, 60));

        TMP_Text sub = MakeText("Waiting", 24, new Color(1, 1, 1, 0.8f), FontStyles.Italic);
        sub.text = "Waiting for another player to join...";
        Place(sub.rectTransform, new Vector2(0, -30), new Vector2(600, 34));

        panel.SetActive(false);
    }

    TMP_Text MakeText(string name, float size, Color color, FontStyles style)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(panel.transform, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        if (TMP_Settings.defaultFontAsset != null) t.font = TMP_Settings.defaultFontAsset;
        t.fontSize = size;
        t.color = color;
        t.fontStyle = style;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.richText = true;
        t.raycastTarget = false;
        // Dark outline so the text reads on any background without a box.
        t.outlineWidth = 0.2f;
        t.outlineColor = new Color32(0, 0, 0, 220);
        return t;
    }

    static void Place(RectTransform rt, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }
}

using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Unity.Netcode;

/// <summary>
/// End-of-match banner, shown during the MatchOver pause before everyone
/// returns to the lobby. You see "VICTORY" (gold) or "DEFEAT" (red) with
/// "[winner's username] WINS" under it; anyone not in the duel just sees
/// who won.
/// Slams in with a shockwave over a dark banner, in the same style as the
/// countdown and scoreboard.
///
/// Builds its own overlay canvas in code, drawn above the hand cards.
/// The old prefab label is kept (and still toggled as before) but hidden.
/// Important: must live on an always-active object, not on the label.
/// </summary>
public class WinnerDisplay : MonoBehaviour
{
    public TMP_Text label;

    RectTransform root, titleRt, bandRt, ringRt, glowRt;
    CanvasGroup group;
    TextMeshProUGUI title, sub;
    Image band, lineTop, lineBottom, ring, glow, shade;
    float t = 99f;
    bool wasShowing;
    float alpha;

    void Update()
    {
        MatchManager mm = MatchManager.Singleton;
        bool showing = mm != null && mm.phase.Value == MatchPhase.MatchOver && mm.winner.Value != 0;

        if (label != null && mm != null)
        {
            label.gameObject.SetActive(mm.phase.Value == MatchPhase.MatchOver);
            label.enabled = false;
        }

        if (mm == null) { if (root != null) root.gameObject.SetActive(false); return; }
        if (root == null) Build();

        float dt = Time.unscaledDeltaTime;
        if (showing && !wasShowing) { t = 0f; SetTexts(mm); }
        wasShowing = showing;

        alpha = Mathf.MoveTowards(alpha, showing ? 1f : 0f, dt * (showing ? 10f : 3f));
        root.gameObject.SetActive(alpha > 0.001f);
        if (alpha <= 0.001f) return;
        group.alpha = alpha;

        t += dt;
        Animate();
    }

    bool victory, defeat;

    void SetTexts(MatchManager mm)
    {
        int w = mm.winner.Value;
        ulong me = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;
        bool meA = me == mm.clientAId.Value, meB = me == mm.clientBId.Value;
        victory = (w == 1 && meA) || (w == 2 && meB);
        defeat = (meA || meB) && !victory;

        // The winner's username (PlayerName), or "PLAYER 1/2" if they've
        // already left and their slot is empty.
        ulong winnerId = w == 1 ? mm.clientAId.Value : mm.clientBId.Value;
        string winnerName = winnerId != ulong.MaxValue ? PlayerName.NameFor(winnerId) : (w == 1 ? "PLAYER 1" : "PLAYER 2");
        title.text = victory ? "VICTORY" : defeat ? "DEFEAT" : winnerName + " WINS";
        sub.text = victory || defeat ? winnerName + " WINS" : "";

        Color main = victory ? MatchHudStyle.Gold : defeat ? new Color(0.95f, 0.3f, 0.25f) : MatchHudStyle.Gold;
        title.color = victory ? new Color(1f, 0.92f, 0.6f) : defeat ? new Color(1f, 0.75f, 0.7f) : new Color(1f, 0.92f, 0.6f);
        MatchHudStyle.SetGlowColor(title, new Color(main.r, main.g * 0.7f, main.b * 0.4f, 0.85f));
        lineTop.color = lineBottom.color = main;
        ring.color = main;
        glow.color = main;
    }

    void Animate()
    {
        Color main = lineTop.color;

        // Band opens up from a thin line.
        float b = Mathf.Clamp01(t / 0.3f);
        float bh = Mathf.Lerp(4f, 250f, 1f - (1f - b) * (1f - b));
        bandRt.sizeDelta = new Vector2(bandRt.sizeDelta.x, bh);
        lineTop.rectTransform.anchoredPosition = new Vector2(0f, bh * 0.5f);
        lineBottom.rectTransform.anchoredPosition = new Vector2(0f, -bh * 0.5f);

        // Title slams in from huge, with a shake, then breathes gently.
        float s = Mathf.Clamp01((t - 0.1f) / 0.22f);
        float scale = t < 0.1f ? 0f : Mathf.Lerp(3f, 1f, 1f - (1f - s) * (1f - s));
        if (t > 0.6f) scale *= 1f + 0.025f * Mathf.Sin((t - 0.6f) * 3f);
        titleRt.localScale = Vector3.one * scale;
        title.alpha = Mathf.Clamp01((t - 0.1f) / 0.08f);

        float shake = t > 0.3f && t < 0.75f ? 14f * (1f - (t - 0.3f) / 0.45f) : 0f;
        titleRt.anchoredPosition = new Vector2(Random.Range(-shake, shake), 18f + Random.Range(-shake, shake));

        // Subtitle fades and rises in after the slam.
        float u = Mathf.Clamp01((t - 0.45f) / 0.35f);
        sub.alpha = u;
        sub.rectTransform.anchoredPosition = new Vector2(0f, Mathf.Lerp(-90f, -72f, u));
        sub.characterSpacing = Mathf.Lerp(30f, 14f, u);

        // Shockwave + glow at the moment of impact.
        float r = Mathf.Clamp01((t - 0.3f) / 0.8f);
        ringRt.localScale = Vector3.one * Mathf.Lerp(0.5f, 5f, 1f - (1f - r) * (1f - r));
        ring.color = new Color(main.r, main.g, main.b, t < 0.3f ? 0f : (1f - r) * 0.8f);
        float g = Mathf.Clamp01((t - 0.3f) / 0.6f);
        glow.color = new Color(main.r, main.g, main.b, t < 0.3f ? 0f : Mathf.Lerp(0.6f, 0.18f, g));
        glowRt.localScale = Vector3.one * Mathf.Lerp(3.5f, 2.6f, g);

        shade.color = new Color(0f, 0f, 0f, Mathf.Clamp01(t / 0.3f) * 0.35f);
    }

    void Build()
    {
        Canvas canvas = MatchHudStyle.NewCanvas("[Match Winner]", 65);
        root = (RectTransform)canvas.transform;
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        Vector2 mid = new Vector2(0.5f, 0.5f);

        shade = MatchHudStyle.Img("Shade", root, mid, Vector2.zero, Vector2.zero, Color.clear);
        shade.rectTransform.anchorMin = Vector2.zero; shade.rectTransform.anchorMax = Vector2.one;

        RectTransform center = MatchHudStyle.Rect("Center", root, new Vector2(0.5f, 0.58f), Vector2.zero, new Vector2(1200f, 300f));

        glow = MatchHudStyle.Img("Glow", center, mid, Vector2.zero, new Vector2(300f, 300f), Color.clear, MatchHudStyle.SoftGlow());
        glowRt = glow.rectTransform;

        band = MatchHudStyle.Img("Band", center, mid, Vector2.zero, new Vector2(4000f, 250f), new Color(0.05f, 0.05f, 0.08f, 0.82f));
        bandRt = band.rectTransform;
        lineTop = MatchHudStyle.Img("LineTop", bandRt, mid, Vector2.zero, new Vector2(4000f, 3f), MatchHudStyle.Gold);
        lineBottom = MatchHudStyle.Img("LineBottom", bandRt, mid, Vector2.zero, new Vector2(4000f, 3f), MatchHudStyle.Gold);

        ring = MatchHudStyle.Img("Shockwave", center, mid, Vector2.zero, new Vector2(300f, 300f), Color.clear, MatchHudStyle.Ring());
        ringRt = ring.rectTransform;

        title = MatchHudStyle.Text("Title", center, mid, new Vector2(0f, 18f), new Vector2(1400f, 200f), 150f, Color.white);
        title.characterSpacing = 10f;
        MatchHudStyle.Glow(title, new Color(1f, 0.5f, 0.1f, 0.85f), 0.14f);
        titleRt = title.rectTransform;

        sub = MatchHudStyle.Text("Sub", center, mid, new Vector2(0f, -72f), new Vector2(900f, 50f), 34f, Color.white);
        MatchHudStyle.Glow(sub, new Color(0f, 0f, 0f, 0.8f), 0.12f);

        root.gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        if (root != null) Destroy(root.gameObject);
    }
}

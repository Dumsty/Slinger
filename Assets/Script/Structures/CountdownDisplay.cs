using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Big dramatic countdown in the middle of the screen, used for:
///  - the pre-match countdown after both players ready up, and
///  - the short freeze at the start of every round.
/// Each number slams in with a punch, a shockwave ring and a glow, and the
/// numbers get bigger (and redder, with more shake) as time runs out.
/// When it reaches zero "FIGHT!" slams onto the screen.
///
/// Builds its own overlay canvas in code. The old prefab label is kept
/// (and still toggled as before) but its text is hidden.
/// Important: must live on an always-active object, not on the label.
/// </summary>
public class CountdownDisplay : MonoBehaviour
{
    public TMP_Text label;

    const float MinSize = 120f;    // size of the first number
    const float MaxSize = 300f;    // size of the last number
    const float PunchTime = 0.38f;
    const float FightTime = 1.25f;

    RectTransform root, numberRt, ringRt, flashRt;
    TextMeshProUGUI number, header;
    Image vignette, ring, flash;
    CanvasGroup group;

    int lastShown = -1;
    float punchT = 99f;
    float fightT = 99f;
    bool wasCounting, wasFreeze;
    float seqDuration = 1f;
    float shownAlpha;

    void Update()
    {
        MatchManager mm = MatchManager.Singleton;

        // Old label: same show/hide as before, but its text is not drawn.
        if (label != null && mm != null)
        {
            label.gameObject.SetActive(mm.phase.Value == MatchPhase.Countdown);
            label.enabled = false;
        }

        if (mm == null) { Hide(); return; }
        if (root == null) Build();

        // Which countdown (if any) is running?
        bool preMatch = mm.phase.Value == MatchPhase.Countdown;
        bool roundFreeze = mm.IsRoundFrozen();
        bool counting = preMatch || roundFreeze;
        // The pre-match countdown flows straight into the first round's
        // freeze, so it's shown as one long countdown (e.g. 13 ... 1).
        float remaining = preMatch
            ? mm.countdownRemaining.Value + Mathf.Max(0f, mm.roundStartFreeze)
            : mm.roundFreezeRemaining.Value;
        if (counting && !wasCounting) seqDuration = Mathf.Max(0.01f, remaining);
        float duration = seqDuration;

        float dt = Time.unscaledDeltaTime;

        // Countdown just finished and the round is on: FIGHT!
        if (wasCounting && !counting && wasFreeze && mm.phase.Value == MatchPhase.InProgress)
        {
            // Only shout FIGHT once the round freeze ends and players can move.
            fightT = 0f;
            number.text = "FIGHT!";
            lastShown = -1;
        }
        else if (wasCounting && !counting)
        {
            lastShown = -1; // cancelled (someone un-readied)
        }

        bool fighting = fightT < FightTime;

        if (counting)
        {
            fightT = 99f;
            fighting = false;
            int n = Mathf.Max(1, Mathf.CeilToInt(remaining));
            if (n != lastShown)
            {
                lastShown = n;
                punchT = 0f;
                number.text = n.ToString();
            }

            header.text = preMatch
                ? "MATCH STARTING"
                : "ROUND " + (mm.scoreA.Value + mm.scoreB.Value + 1);

            ShowCount(remaining, duration, n, dt);
        }
        else if (fighting)
        {
            ShowFight(dt);
        }

        wasCounting = counting;
        wasFreeze = roundFreeze;

        // Fade the whole thing in and out.
        float targetAlpha = counting || fighting ? 1f : 0f;
        shownAlpha = Mathf.MoveTowards(shownAlpha, targetAlpha, dt * (targetAlpha > shownAlpha ? 8f : 3f));
        group.alpha = shownAlpha;
        root.gameObject.SetActive(shownAlpha > 0.001f);
    }

    void ShowCount(float remaining, float duration, int n, float dt)
    {
        punchT += dt;

        // 0 at the start of the countdown, 1 at the end.
        float progress = 1f - Mathf.Clamp01(remaining / duration);
        // The last three numbers are the "danger" numbers.
        float danger = n <= 3 ? Mathf.InverseLerp(4f, 1f, n) : 0f;

        // Size grows the whole way through, with an extra jump for 3-2-1.
        float size = Mathf.Lerp(MinSize, MaxSize, progress) * (1f + danger * 0.15f);
        number.fontSize = size;

        // Punch: slams in big, settles with a little overshoot.
        float p = Mathf.Clamp01(punchT / PunchTime);
        float punch = Mathf.LerpUnclamped(1.9f, 1f, MatchHudStyle.BackOut(p));
        // Squash a touch just before the next number lands.
        float frac = remaining - Mathf.Floor(remaining);
        if (remaining > 0.05f && frac < 0.12f && frac > 0f) punch *= Mathf.Lerp(0.85f, 1f, frac / 0.12f);
        numberRt.localScale = Vector3.one * punch;

        // Colour: warm white-gold, turning orange then red on 3-2-1.
        Color c = Color.Lerp(new Color(1f, 0.93f, 0.7f), new Color(1f, 0.55f, 0.15f), progress * 0.6f);
        c = Color.Lerp(c, new Color(1f, 0.22f, 0.15f), danger);
        number.color = new Color(c.r, c.g, c.b, Mathf.Clamp01(p * 4f));
        MatchHudStyle.SetGlowColor(number, new Color(c.r, c.g * 0.6f, c.b * 0.3f, 0.75f));

        // Shake: tiny at first, stronger for 3-2-1, strongest right as it lands.
        float shake = (2f + danger * 10f) * (1.4f - p);
        numberRt.anchoredPosition = new Vector2(Random.Range(-shake, shake), Random.Range(-shake, shake));
        numberRt.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(punchT * 40f) * (1f - p) * (4f + danger * 6f));

        // Shockwave ring from each new number.
        float r = Mathf.Clamp01(punchT / 0.6f);
        ringRt.localScale = Vector3.one * Mathf.Lerp(0.4f, 2.4f + danger, 1f - (1f - r) * (1f - r));
        ring.color = new Color(c.r, c.g, c.b, (1f - r) * 0.7f);

        // Glow burst behind the number.
        flash.color = new Color(c.r, c.g * 0.7f, c.b * 0.4f, (1f - p) * (0.35f + danger * 0.3f) + 0.12f);
        flashRt.localScale = Vector3.one * (size / 150f) * Mathf.Lerp(1.6f, 1f, p);

        // Edges of the screen darken as the countdown runs out.
        vignette.color = new Color(0.08f, 0f, 0f, Mathf.Lerp(0.15f, 0.65f, progress) + danger * 0.1f);

        header.color = new Color(MatchHudStyle.Gold.r, MatchHudStyle.Gold.g, MatchHudStyle.Gold.b, 0.95f);
        header.rectTransform.anchoredPosition = new Vector2(0f, size * 0.62f + 60f);
    }

    void ShowFight(float dt)
    {
        fightT += dt;
        float t = fightT;

        // Slam in from huge, hold, then blow outwards and fade.
        float slam = Mathf.Clamp01(t / 0.2f);
        float scale = Mathf.Lerp(3.2f, 1f, 1f - (1f - slam) * (1f - slam));
        float alpha = Mathf.Clamp01(t / 0.08f);
        if (t > FightTime - 0.4f)
        {
            float o = Mathf.InverseLerp(FightTime - 0.4f, FightTime, t);
            scale *= Mathf.Lerp(1f, 1.5f, o);
            alpha *= 1f - o;
        }

        number.fontSize = 280f;
        numberRt.localScale = Vector3.one * scale;
        Color red = new Color(1f, 0.3f, 0.18f);
        number.color = new Color(1f, 0.85f, 0.45f, alpha);
        MatchHudStyle.SetGlowColor(number, new Color(red.r, red.g, red.b, 0.85f * alpha));

        float shake = t < 0.45f ? 16f * (1f - t / 0.45f) : 0f;
        numberRt.anchoredPosition = new Vector2(Random.Range(-shake, shake), Random.Range(-shake, shake));
        numberRt.localRotation = Quaternion.identity;

        float r = Mathf.Clamp01(t / 0.7f);
        ringRt.localScale = Vector3.one * Mathf.Lerp(0.6f, 4.5f, 1f - (1f - r) * (1f - r));
        ring.color = new Color(1f, 0.75f, 0.3f, (1f - r) * 0.9f);

        flash.color = new Color(1f, 0.5f, 0.2f, Mathf.Clamp01(1f - t / 0.5f) * 0.6f);
        flashRt.localScale = Vector3.one * 3.5f;

        vignette.color = new Color(0.08f, 0f, 0f, Mathf.Lerp(0.65f, 0f, Mathf.Clamp01(t / FightTime)));
        header.color = new Color(1f, 1f, 1f, 0f);
    }

    void Build()
    {
        Canvas canvas = MatchHudStyle.NewCanvas("[Match Countdown]", 60);
        root = (RectTransform)canvas.transform;
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        group.alpha = 0f;

        Vector2 mid = new Vector2(0.5f, 0.5f);

        vignette = MatchHudStyle.Img("Vignette", root, mid, Vector2.zero, Vector2.zero, Color.clear, MatchHudStyle.Vignette());
        RectTransform vr = vignette.rectTransform;
        vr.anchorMin = Vector2.zero; vr.anchorMax = Vector2.one; vr.sizeDelta = new Vector2(400f, 400f);

        flash = MatchHudStyle.Img("Glow", root, mid, new Vector2(0f, 20f), new Vector2(420f, 420f), Color.clear, MatchHudStyle.SoftGlow());
        flashRt = flash.rectTransform;

        ring = MatchHudStyle.Img("Shockwave", root, mid, new Vector2(0f, 20f), new Vector2(360f, 360f), Color.clear, MatchHudStyle.Ring());
        ringRt = ring.rectTransform;

        RectTransform holder = MatchHudStyle.Rect("NumberHolder", root, mid, new Vector2(0f, 20f), new Vector2(900f, 400f));
        number = MatchHudStyle.Text("Number", holder, mid, Vector2.zero, new Vector2(900f, 400f), MinSize, Color.white);
        number.characterSpacing = 4f;
        MatchHudStyle.Glow(number, new Color(1f, 0.4f, 0.1f, 0.75f), 0.16f);
        numberRt = number.rectTransform;

        header = MatchHudStyle.Text("Header", holder, mid, new Vector2(0f, 160f), new Vector2(900f, 60f), 34f, MatchHudStyle.Gold);
        header.characterSpacing = 18f;
        MatchHudStyle.Glow(header, new Color(0f, 0f, 0f, 0.8f), 0.12f);

        root.gameObject.SetActive(false);
    }

    void Hide()
    {
        if (root != null) root.gameObject.SetActive(false);
        shownAlpha = 0f;
        wasCounting = false;
    }

    void OnDestroy()
    {
        if (root != null) Destroy(root.gameObject);
    }
}

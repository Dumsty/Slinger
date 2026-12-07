using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Unity.Netcode;

/// <summary>
/// Compact scoreboard at the top of the screen during a match and while the
/// final score is shown after it ends: a rounded dark panel with a gold
/// rim, each player's username (from PlayerName) with gold diamond pips as
/// their score ("first to N"), and a "YOU" tag on your side. A newly won
/// diamond pops in.
///
/// Builds its own overlay canvas in code. The old prefab label is kept
/// (and still toggled as before) but its text is hidden.
/// Important: must live on an always-active object, not on the label.
/// </summary>
public class ScoreDisplay : MonoBehaviour
{
    public TMP_Text label;

    RectTransform root, panelRt;
    CanvasGroup group;
    Side a, b;
    TextMeshProUGUI firstTo;
    float shown;
    int builtPips = -1;

    class Side
    {
        public TextMeshProUGUI name, you;
        public string title; // shown if this slot has no player
        public RectTransform pipRow;
        public Image[] pips = new Image[0];
        public int last = -1;
        public float popT = 99f;
        public Color team;
    }

    void Update()
    {
        MatchManager mm = MatchManager.Singleton;

        bool showing = mm != null &&
            (mm.phase.Value == MatchPhase.InProgress || mm.phase.Value == MatchPhase.MatchOver);

        // Old label: same show/hide as before, but its text is not drawn.
        if (label != null && mm != null)
        {
            label.gameObject.SetActive(showing);
            label.enabled = false;
        }

        if (mm == null) { if (root != null) root.gameObject.SetActive(false); return; }
        if (root == null) Build();

        float dt = Time.unscaledDeltaTime;
        shown = Mathf.MoveTowards(shown, showing ? 1f : 0f, dt * 4f);
        root.gameObject.SetActive(shown > 0.001f);
        if (shown <= 0.001f) { a.last = b.last = -1; return; }

        // Slide down from the top with a little bounce.
        float e = showing ? MatchHudStyle.BackOut(shown, 1.6f) : shown;
        panelRt.anchoredPosition = new Vector2(0f, Mathf.Lerp(160f, PanelTop, e));
        group.alpha = Mathf.Clamp01(shown * 1.5f);

        int win = Mathf.Max(1, mm.winScore);
        if (win != builtPips) BuildPips(win);
        firstTo.text = "FIRST TO " + win;

        ulong me = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;
        UpdateSide(a, mm.clientAId.Value, mm.scoreA.Value, win, me == mm.clientAId.Value, mm.winner.Value == 1, dt);
        UpdateSide(b, mm.clientBId.Value, mm.scoreB.Value, win, me == mm.clientBId.Value, mm.winner.Value == 2, dt);
    }

    void UpdateSide(Side s, ulong clientId, int score, int win, bool isMe, bool isWinner, float dt)
    {
        string playerName = clientId != ulong.MaxValue ? PlayerName.NameFor(clientId) : s.title;
        if (s.name.text != playerName) s.name.text = playerName;

        if (s.last >= 0 && score > s.last) s.popT = 0f;
        s.last = score;
        s.popT += dt;

        s.you.gameObject.SetActive(isMe);
        s.name.color = isMe ? Color.white : new Color(1f, 1f, 1f, 0.8f);

        float pulse = isWinner ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f) : 0f;
        for (int i = 0; i < s.pips.Length; i++)
        {
            bool filled = i < score;
            Color c = filled ? Color.Lerp(MatchHudStyle.Gold, Color.white, pulse * 0.6f) : new Color(1f, 1f, 1f, 0.18f);
            float scale = 1f;

            // The pip that was just won pops in big and bright.
            if (filled && i == score - 1 && s.popT < 0.55f)
            {
                float p = Mathf.Clamp01(s.popT / 0.55f);
                scale = Mathf.LerpUnclamped(2.4f, 1f, MatchHudStyle.BackOut(p));
                c = Color.Lerp(Color.white, c, p);
            }
            s.pips[i].color = c;
            s.pips[i].rectTransform.localScale = Vector3.one * scale;
        }
    }

    const float PanelW = 350f, PanelH = 84f;
    const float PanelTop = -44f; // leaves room for "FIRST TO 3" above the panel

    void Build()
    {
        Canvas canvas = MatchHudStyle.NewCanvas("[Match Score]", 55);
        root = (RectTransform)canvas.transform;

        // Gold rim (slightly bigger rounded panel) with a solid dark panel on top.
        Image rim = MatchHudStyle.Img("ScorePanel", root, new Vector2(0.5f, 1f), new Vector2(0f, PanelTop), new Vector2(PanelW + 6f, PanelH + 6f), new Color(MatchHudStyle.Gold.r, MatchHudStyle.Gold.g, MatchHudStyle.Gold.b, 0.9f));
        RoundedUISprite.Apply(rim, 22);
        panelRt = rim.rectTransform;
        panelRt.pivot = new Vector2(0.5f, 1f);
        group = rim.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;

        Image panel = MatchHudStyle.Img("Inner", panelRt, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(PanelW, PanelH), new Color(0.07f, 0.08f, 0.11f, 1f));
        RoundedUISprite.Apply(panel, 19);

        a = BuildSide(panel.transform, -1f, "PLAYER 1", MatchHudStyle.TeamA);
        b = BuildSide(panel.transform, 1f, "PLAYER 2", MatchHudStyle.TeamB);

        TextMeshProUGUI vs = MatchHudStyle.Text("VS", panel.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0f), new Vector2(50f, 36f), 22f, MatchHudStyle.Gold);
        MatchHudStyle.Glow(vs, new Color(0f, 0f, 0f, 0.6f), 0.1f);
        // Sits just above the panel (child of it, so it slides in with it).
        firstTo = MatchHudStyle.Text("FirstTo", panelRt, new Vector2(0.5f, 1f), new Vector2(0f, 14f), new Vector2(200f, 22f), 15f, MatchHudStyle.Gold);
        firstTo.characterSpacing = 8f;
        MatchHudStyle.Glow(firstTo, new Color(0f, 0f, 0f, 0.8f), 0.15f);

        root.gameObject.SetActive(false);
    }

    Side BuildSide(Transform parent, float dir, string title, Color team)
    {
        var s = new Side { team = team, title = title };
        Vector2 mid = new Vector2(0.5f, 0.5f);
        float x = dir * 95f;

        s.you = MatchHudStyle.Text("You", parent, mid, new Vector2(x, 30f), new Vector2(160f, 16f), 12f, MatchHudStyle.Gold);
        s.you.text = "YOU";
        s.you.characterSpacing = 8f;
        s.you.gameObject.SetActive(false);

        s.name = MatchHudStyle.Text("Name", parent, mid, new Vector2(x, 10f), new Vector2(160f, 30f), 23f, Color.white);
        s.name.text = title;
        // Usernames can be up to 16 characters: long ones shrink to fit.
        s.name.enableAutoSizing = true;
        s.name.fontSizeMin = 12f;
        s.name.fontSizeMax = 23f;
        MatchHudStyle.Glow(s.name, new Color(0f, 0f, 0f, 0.6f), 0.1f);

        s.pipRow = MatchHudStyle.Rect("Pips", parent, mid, new Vector2(x, -20f), new Vector2(160f, 20f));
        return s;
    }

    void BuildPips(int win)
    {
        builtPips = win;
        foreach (Side s in new[] { a, b })
        {
            for (int i = s.pipRow.childCount - 1; i >= 0; i--) Destroy(s.pipRow.GetChild(i).gameObject);
            int n = Mathf.Min(win, 10);
            s.pips = new Image[n];
            float gap = 26f;
            for (int i = 0; i < n; i++)
            {
                float x = (i - (n - 1) * 0.5f) * gap;
                Image pip = MatchHudStyle.Img("Pip", s.pipRow, new Vector2(0.5f, 0.5f), new Vector2(x, 0f), new Vector2(14f, 14f), Color.white);
                pip.rectTransform.localRotation = Quaternion.Euler(0, 0, 45f); // little diamonds
                s.pips[i] = pip;
            }
        }
    }

    void OnDestroy()
    {
        if (root != null) Destroy(root.gameObject);
    }
}

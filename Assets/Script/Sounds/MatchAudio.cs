using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Goes on the MatchManager object in the game scene (or any object in that scene).
/// Listens to MatchManager's synced values for music, countdown beeps, score stingers
/// and the win/lose jingle. Doesn't change MatchManager itself.
/// </summary>
public class MatchAudio : MonoBehaviour
{
    [Header("Music (set these clips to loop-friendly tracks)")]
    [Tooltip("Plays in the lobby and in solo practice.")]
    [SerializeField] private AudioClip lobbyMusic;
    [Tooltip("Plays during a match.")]
    [SerializeField] private AudioClip battleMusic;
    [SerializeField, Range(0f, 1f)] private float musicVolume = 0.35f;
    [SerializeField] private float musicFadeTime = 0.75f;

    [Header("Countdown")]
    [Tooltip("Plays each second of the pre-match countdown and the round-start countdown.")]
    [SerializeField] private AudioClip countdownTick;
    [Tooltip("Plays when a round starts and players can move (when FIGHT! appears).")]
    [SerializeField] private AudioClip goClip;

    [Header("Score and result")]
    [SerializeField] private AudioClip youScoredClip;
    [SerializeField] private AudioClip opponentScoredClip;
    [SerializeField] private AudioClip winJingle;
    [SerializeField] private AudioClip loseJingle;
    [SerializeField, Range(0f, 1f)] private float stingerVolume = 0.9f;

    private AudioSource musicSource;
    private AudioClip targetMusic;
    private MatchManager match;
    private bool subscribed;
    private int lastTickSecond = -1;
    private int lastFreezeTick = -1;

    private void Awake()
    {
        musicSource = gameObject.AddComponent<AudioSource>();
        musicSource.playOnAwake = false;
        musicSource.loop = true;
        musicSource.spatialBlend = 0f;
        musicSource.volume = 0f;
    }

    private void Start()
    {
        targetMusic = lobbyMusic;
    }

    private void Update()
    {
        if (subscribed && (match == null || !match.IsSpawned))
        {
            Unsubscribe();
        }
        if (!subscribed)
        {
            TrySubscribe();
        }
        UpdateMusicFade();
    }

    private void OnDestroy()
    {
        Unsubscribe();
    }

    private void TrySubscribe()
    {
        match = MatchManager.Singleton;
        if (match == null || !match.IsSpawned) return;

        match.phase.OnValueChanged += OnPhaseChanged;
        match.countdownRemaining.OnValueChanged += OnCountdownChanged;
        match.roundFreezeRemaining.OnValueChanged += OnFreezeChanged;
        match.scoreA.OnValueChanged += OnScoreAChanged;
        match.scoreB.OnValueChanged += OnScoreBChanged;
        subscribed = true;

        // Pick the right music if we joined mid-phase (no stingers).
        targetMusic = MusicFor(match.phase.Value);
    }

    private void Unsubscribe()
    {
        if (subscribed && match != null)
        {
            match.phase.OnValueChanged -= OnPhaseChanged;
            match.countdownRemaining.OnValueChanged -= OnCountdownChanged;
            match.roundFreezeRemaining.OnValueChanged -= OnFreezeChanged;
            match.scoreA.OnValueChanged -= OnScoreAChanged;
            match.scoreB.OnValueChanged -= OnScoreBChanged;
        }
        subscribed = false;
    }

    private AudioClip MusicFor(MatchPhase phase)
    {
        switch (phase)
        {
            case MatchPhase.InProgress: return battleMusic;
            case MatchPhase.Countdown:
            case MatchPhase.MatchOver: return null; // quiet so the beeps and jingle stand out
            default: return lobbyMusic;             // Lobby and Solo
        }
    }

    private void OnPhaseChanged(MatchPhase previous, MatchPhase current)
    {
        targetMusic = MusicFor(current);

        if (current == MatchPhase.Countdown)
        {
            lastTickSecond = -1;
        }
        else if (current == MatchPhase.InProgress && previous == MatchPhase.Countdown && match.roundStartFreeze <= 0f)
        {
            // No round-start freeze configured: the match starts right now.
            SfxPlayer.Play2D(goClip, stingerVolume, 0f);
        }
        else if (current == MatchPhase.MatchOver)
        {
            PlayResult();
        }
    }

    private void OnCountdownChanged(float previous, float current)
    {
        if (match == null || match.phase.Value != MatchPhase.Countdown) return;

        int second = Mathf.CeilToInt(current);
        if (second > 0 && second != lastTickSecond)
        {
            lastTickSecond = second;
            SfxPlayer.Play2D(countdownTick, stingerVolume, 0f);
        }
    }

    // Round-start freeze (3, 2, 1): a tick each second, then "go" the moment
    // players can move - the same moment the countdown shows FIGHT!
    private void OnFreezeChanged(float previous, float current)
    {
        if (match == null || match.phase.Value != MatchPhase.InProgress) { lastFreezeTick = -1; return; }

        if (current > 0f)
        {
            int second = Mathf.CeilToInt(current);
            if (current > previous) lastFreezeTick = -1; // a new round's freeze just started
            if (second != lastFreezeTick)
            {
                lastFreezeTick = second;
                SfxPlayer.Play2D(countdownTick, stingerVolume, 0f);
            }
        }
        else if (previous > 0f)
        {
            lastFreezeTick = -1;
            SfxPlayer.Play2D(goClip, stingerVolume, 0f);
        }
    }

    private void OnScoreAChanged(int previous, int current)
    {
        if (current > previous) PlayScore(scoredByA: true);
    }

    private void OnScoreBChanged(int previous, int current)
    {
        if (current > previous) PlayScore(scoredByA: false);
    }

    private bool LocalIsPlayerA()
    {
        return NetworkManager.Singleton != null && match != null
               && NetworkManager.Singleton.LocalClientId == match.clientAId.Value;
    }

    private void PlayScore(bool scoredByA)
    {
        bool iScored = scoredByA == LocalIsPlayerA();
        SfxPlayer.Play2D(iScored ? youScoredClip : opponentScoredClip, stingerVolume, 0f);
    }

    private void PlayResult()
    {
        bool localIsA = LocalIsPlayerA();
        int mine = localIsA ? match.scoreA.Value : match.scoreB.Value;
        int theirs = localIsA ? match.scoreB.Value : match.scoreA.Value;
        SfxPlayer.Play2D(mine > theirs ? winJingle : loseJingle, stingerVolume, 0f);
    }

    private void UpdateMusicFade()
    {
        float step = musicVolume / Mathf.Max(0.01f, musicFadeTime) * Time.unscaledDeltaTime;

        if (musicSource.clip != targetMusic)
        {
            musicSource.volume = Mathf.MoveTowards(musicSource.volume, 0f, step);
            if (musicSource.volume <= 0.001f)
            {
                musicSource.clip = targetMusic;
                if (targetMusic != null) musicSource.Play();
                else musicSource.Stop();
            }
        }
        else if (targetMusic != null)
        {
            musicSource.volume = Mathf.MoveTowards(musicSource.volume, musicVolume, step);
        }
    }
}

using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Goes on the Player 1 prefab (same object as Health, PlayerMana, PlayerMovement).
/// Listens to values the game already syncs over the network, so it doesn't change
/// any existing script and needs no RPCs:
///   Health.currentHealth goes down -> hurt / hit-confirm / thwack
///   PlayerMana.currentMana goes down -> card cast sound
///   PlayerMovement.IsGrounded and Rigidbody velocity -> jump / land (your own player only)
/// </summary>
[RequireComponent(typeof(Health))]
public class PlayerCombatAudio : NetworkBehaviour
{
    [Header("Damage")]
    [Tooltip("You got hit. Only you hear it (2D).")]
    [SerializeField] private AudioClip[] hurtClips;
    [Tooltip("You hit the opponent. Only you hear it (2D). Make it crisp and satisfying.")]
    [SerializeField] private AudioClip[] hitConfirmClips;
    [Tooltip("Cartoon thwack at the player who got hit. Everyone nearby hears it (3D).")]
    [SerializeField] private AudioClip[] thwackClips;
    [SerializeField, Range(0f, 1f)] private float damageVolume = 0.9f;

    [Header("Card cast (plays whenever mana is spent)")]
    [SerializeField] private AudioClip[] castClips;
    [SerializeField, Range(0f, 1f)] private float castVolume = 0.6f;

    [Header("Movement (your own player only)")]
    [SerializeField] private AudioClip[] jumpClips;
    [SerializeField] private AudioClip[] landClips;
    [SerializeField, Range(0f, 1f)] private float movementVolume = 0.5f;
    [Tooltip("How much upward speed must be added in one physics step to count as a jump.")]
    [SerializeField] private float jumpVelocityKick = 2.5f;
    [Tooltip("Minimum time in the air before a landing sound plays.")]
    [SerializeField] private float minAirTimeForLand = 0.3f;

    [Header("Round resets")]
    [Tooltip("Ignore mana changes for this long after the match phase changes (mana resets at match start).")]
    [SerializeField] private float ignoreAfterPhaseChange = 0.75f;

    private Health health;
    private PlayerMana mana;
    private PlayerMovement movement;
    private Rigidbody rb;

    private float lastVerticalVelocity;
    private bool wasGrounded = true;
    private float airTime;

    private bool havePhase;
    private MatchPhase lastPhase;
    private float lastPhaseChangeTime = -10f;

    private void Awake()
    {
        health = GetComponent<Health>();
        mana = GetComponent<PlayerMana>();
        movement = GetComponent<PlayerMovement>();
        rb = GetComponent<Rigidbody>();
    }

    public override void OnNetworkSpawn()
    {
        health.currentHealth.OnValueChanged += OnHealthChanged;
        if (mana != null) mana.currentMana.OnValueChanged += OnManaChanged;
    }

    public override void OnNetworkDespawn()
    {
        if (health != null) health.currentHealth.OnValueChanged -= OnHealthChanged;
        if (mana != null) mana.currentMana.OnValueChanged -= OnManaChanged;
    }

    private void Update()
    {
        // Track when the match phase changes, so mana resets aren't mistaken for casts.
        MatchManager match = MatchManager.Singleton;
        if (match == null || !match.IsSpawned) return;

        MatchPhase phase = match.phase.Value;
        if (!havePhase || phase != lastPhase)
        {
            havePhase = true;
            lastPhase = phase;
            lastPhaseChangeTime = Time.time;
        }
    }

    private void OnHealthChanged(float previous, float current)
    {
        // Ignore healing and round resets (health going up).
        if (current >= previous - 0.01f) return;

        SfxPlayer.Play3D(SfxPlayer.Pick(thwackClips), transform.position, damageVolume);

        if (IsOwner)
        {
            SfxPlayer.Play2D(SfxPlayer.Pick(hurtClips), damageVolume);
        }
        else if (current > 0f)
        {
            // It's a 1v1, so if the OTHER player's health drops, you hit them.
            // Kills are handled by the score sound in MatchAudio instead.
            SfxPlayer.Play2D(SfxPlayer.Pick(hitConfirmClips), damageVolume);
        }
    }

    private void OnManaChanged(int previous, int current)
    {
        if (current >= previous) return;
        if (Time.time - lastPhaseChangeTime < ignoreAfterPhaseChange) return;
        if (havePhase && (lastPhase == MatchPhase.Countdown || lastPhase == MatchPhase.MatchOver)) return;

        AudioClip clip = SfxPlayer.Pick(castClips);
        if (IsOwner)
            SfxPlayer.Play2D(clip, castVolume);
        else
            SfxPlayer.Play3D(clip, transform.position, castVolume);
    }

    private void FixedUpdate()
    {
        if (!IsSpawned || !IsOwner || rb == null || movement == null) return;

        float vy = rb.linearVelocity.y;

        // Jump and double jump: a sudden upward kick in velocity.
        if (vy - lastVerticalVelocity > jumpVelocityKick && vy > 1f)
        {
            SfxPlayer.Play2D(SfxPlayer.Pick(jumpClips), movementVolume);
        }

        bool grounded = movement.IsGrounded;
        if (!grounded)
        {
            airTime += Time.fixedDeltaTime;
        }
        else
        {
            if (!wasGrounded && airTime >= minAirTimeForLand)
            {
                SfxPlayer.Play2D(SfxPlayer.Pick(landClips), movementVolume);
            }
            airTime = 0f;
        }

        wasGrounded = grounded;
        lastVerticalVelocity = vy;
    }
}

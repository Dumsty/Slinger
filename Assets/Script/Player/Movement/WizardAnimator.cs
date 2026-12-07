using UnityEngine;
using Unity.Netcode;

/// <summary>
/// Drives the Wizard Animator from horizontal velocity relative to the player's
/// facing direction, grounded state, and jump events, syncing them across the network.
///
/// Outputs MoveX (-1..1), MoveZ (-1..1), Speed (0..1), IsGrounded, and Jump (Trigger)
/// so the Animator drives Idle, a 2D directional Locomotion Blend Tree, Jump, and Fall
/// (including mid-air double-jumps via ExtraJumps).
/// </summary>
public class WizardAnimator : NetworkBehaviour
{
    [Tooltip("Optional explicit Animator on the Wizard visual; auto-detected in children if left empty.")]
    public Animator wizardAnimator;

    [Tooltip("Horizontal speed (units/sec) that maps to 1.0 in MoveX/MoveZ/Speed.")]
    public float referenceSpeed = 10f;

    [Tooltip("Normalized speeds below this snap to zero so micro-jitter stays in Idle.")]
    public float moveThreshold = 0.05f;

    [Tooltip("Smoothing speed for remote players' locomotion parameters.")]
    public float smoothing = 12f;

    [Tooltip("Seconds of ungrounded contact before entering Fall (filters single-frame floor seam gaps).")]
    public float airborneGrace = 0.12f;

    [Tooltip("Seconds immediately after a jump where IsGrounded stays false so Jump never aborts on takeoff.")]
    public float jumpUngroundGrace = 0.12f;

    private static readonly int MoveXHash = Animator.StringToHash("MoveX");
    private static readonly int MoveZHash = Animator.StringToHash("MoveZ");
    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
    private static readonly int JumpHash = Animator.StringToHash("Jump");

    private Rigidbody rb;
    private PlayerMovement movement;
    private PlayerCameraSetup cameraSetup;

    // Owner writes movement intent/state; every client reads it to animate the Wizard.
    private readonly NetworkVariable<Vector2> syncedMove =
        new NetworkVariable<Vector2>(
            Vector2.zero,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

    private readonly NetworkVariable<bool> syncedGrounded =
        new NetworkVariable<bool>(
            true,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

    private readonly NetworkVariable<int> syncedJumpCount =
        new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

    private Vector2 displayedMove;
    private Vector3 lastValidForward = Vector3.forward;
    private int lastObservedJumpCount;

    // Owner-side jump & grounded-debounce tracking.
    private float ungroundedTimer;
    private float jumpUngroundTimer;
    private float launchDetectCooldown;
    private float prevFixedVy;
    private int airJumpsUsed;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        movement = GetComponent<PlayerMovement>();
        cameraSetup = GetComponent<PlayerCameraSetup>();

        if (wizardAnimator == null)
            wizardAnimator = GetComponentInChildren<Animator>(true);
    }

    public override void OnNetworkSpawn()
    {
        if (wizardAnimator == null)
            wizardAnimator = GetComponentInChildren<Animator>(true);

        displayedMove = syncedMove.Value;
        lastObservedJumpCount = syncedJumpCount.Value;
        prevFixedVy = rb != null ? rb.linearVelocity.y : 0f;
        airJumpsUsed = 0;

        if (wizardAnimator != null)
            ApplyParameters(displayedMove, syncedGrounded.Value);
    }

    private void FixedUpdate()
    {
        if (!IsSpawned || !IsOwner)
            return;

        if (jumpUngroundTimer > 0f)
            jumpUngroundTimer = Mathf.Max(0f, jumpUngroundTimer - Time.fixedDeltaTime);

        if (launchDetectCooldown > 0f)
            launchDetectCooldown = Mathf.Max(0f, launchDetectCooldown - Time.fixedDeltaTime);

        if (movement == null || movement.IsGrounded)
            airJumpsUsed = 0;

        if (rb != null)
        {
            float vy = rb.linearVelocity.y;

            // Catch external vertical launches (e.g. jump pads / knockups) without
            // false-triggering on steep slopes (PlayerMovement clamps climb speed to 1.5f).
            if (launchDetectCooldown <= 0f && vy > 2.5f && (vy - prevFixedVy) > 1.8f)
                TriggerOwnerJump();

            prevFixedVy = vy;
        }
    }

    private void Update()
    {
        if (!IsSpawned || wizardAnimator == null)
            return;

        if (IsOwner)
        {
            HandleOwnerJumpInput();

            Vector2 move = ComputeLocalMove();
            if ((syncedMove.Value - move).sqrMagnitude > 0.0004f ||
                (move == Vector2.zero && syncedMove.Value != Vector2.zero))
            {
                syncedMove.Value = move;
            }

            bool grounded = ComputeDebouncedGrounded();
            if (syncedGrounded.Value != grounded)
                syncedGrounded.Value = grounded;

            displayedMove = move;
        }
        else
        {
            displayedMove = Vector2.Lerp(
                displayedMove,
                syncedMove.Value,
                1f - Mathf.Exp(-smoothing * Time.deltaTime));

            if (displayedMove.sqrMagnitude < 0.0001f)
                displayedMove = Vector2.zero;
        }

        ApplyParameters(displayedMove, syncedGrounded.Value);

        int currentJumpCount = syncedJumpCount.Value;
        if (currentJumpCount != lastObservedJumpCount)
        {
            lastObservedJumpCount = currentJumpCount;
            wizardAnimator.ResetTrigger(JumpHash);
            wizardAnimator.SetTrigger(JumpHash);
        }
    }

    private void HandleOwnerJumpInput()
    {
        if (PauseMenu.paused || UITyping.IsTyping)
            return;

        if (!KeyBindings.Pressed(GameAction.Jump))
            return;

        bool rawGrounded = movement == null || movement.IsGrounded;
        if (rawGrounded)
        {
            TriggerOwnerJump();
        }
        else if (movement != null && airJumpsUsed < movement.ExtraJumps)
        {
            airJumpsUsed++;
            TriggerOwnerJump();
        }
    }

    private void TriggerOwnerJump()
    {
        jumpUngroundTimer = jumpUngroundGrace;
        launchDetectCooldown = 0.12f;
        ungroundedTimer = airborneGrace;
        syncedGrounded.Value = false;
        syncedJumpCount.Value++;
    }

    private bool ComputeDebouncedGrounded()
    {
        bool rawGrounded = movement == null || movement.IsGrounded;

        if (jumpUngroundTimer > 0f)
            return false;

        if (rawGrounded)
        {
            ungroundedTimer = 0f;
            return true;
        }

        ungroundedTimer += Time.deltaTime;
        return ungroundedTimer < airborneGrace;
    }

    private Vector2 ComputeLocalMove()
    {
        if (rb == null)
            return Vector2.zero;

        Vector3 vel = rb.linearVelocity;
        vel.y = 0f;

        Vector3 forward = Vector3.zero;
        if (cameraSetup != null && cameraSetup.playerCamera != null)
            forward = cameraSetup.playerCamera.transform.forward;
        else
            forward = transform.forward;

        forward.y = 0f;
        if (forward.sqrMagnitude >= 0.0001f)
            lastValidForward = forward.normalized;

        Vector3 right = Vector3.Cross(Vector3.up, lastValidForward);

        float denom = Mathf.Max(0.1f, referenceSpeed);
        float localX = Vector3.Dot(vel, right) / denom;
        float localZ = Vector3.Dot(vel, lastValidForward) / denom;

        Vector2 move = Vector2.ClampMagnitude(new Vector2(localX, localZ), 1f);
        return move.magnitude < moveThreshold ? Vector2.zero : move;
    }

    private void ApplyParameters(Vector2 move, bool grounded)
    {
        wizardAnimator.SetFloat(MoveXHash, move.x);
        wizardAnimator.SetFloat(MoveZHash, move.y);
        wizardAnimator.SetFloat(SpeedHash, move.magnitude);
        wizardAnimator.SetBool(IsGroundedHash, grounded);
    }
}

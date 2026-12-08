using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Streamlined locomotion controller that only drives animator parameters.
/// </summary>
public class RobotLocomotionController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private RobotStateController robotBehaviour;
    [SerializeField] private EnergyBot energyBot;
    [SerializeField] private PlayerBrain playerBrain;
    [SerializeField] private Animator animator;
    [Tooltip("Optional wheels: when set, the input turns the wheels and the legs stay in the idle pose. "
        + "Found on this object when empty.")]
    [SerializeField] private RobotWheelDrive wheelDrive;

    [Header("Animator Parameters")]
    [SerializeField] private string directionParameter = "Direction";
    [SerializeField] private string verticalDirectionParameter = "VerticalDirection";
    [SerializeField] private string speedParameter = "Speed";
    [SerializeField] private string walkBoolParameter = "IsWalking";
    [SerializeField] private string walkBlendParameter = "WalkBlend";
    [SerializeField] private string jumpBoolParameter = "IsJumping";
    [SerializeField] private string crouchBoolParameter = "IsCrouching";

    [Header("Movement Settings")]
    [SerializeField, Min(0f)] private float jumpAnimationDuration = 0.4f;
    [SerializeField] public bool isPlayerControlled = false;

    [Header("Walk Speed Ramp")]
    [Tooltip("Walk animation speed multiplier when the robot starts walking.")]
    [SerializeField, Min(0f)] private float walkStartSpeed = 1f;
    [Tooltip("Walk animation speed multiplier reached after the ramp.")]
    [SerializeField, Min(0f)] private float walkMaxSpeed = 1.5f;
    [Tooltip("Seconds to go from the start speed to the max speed while walking.")]
    [SerializeField, Min(0f)] private float walkSpeedRampDuration = 1.5f;
    [Tooltip("Walk animation speed once the last step is finished: the cycle almost freezes so the raised foot "
        + "simply settles into the idle pose instead of taking another shrinking step.")]
    [SerializeField, Min(0f)] private float walkStopSpeed = 0.15f;
    [Tooltip("Seconds to slow the walk cycle down to the stop speed after the last step.")]
    [SerializeField, Min(0f)] private float walkStopSpeedDuration = 0.1f;

    [Header("Idle/Walk Blend")]
    [Tooltip("Seconds for the walk to fade in from the idle pose (small steps growing).")]
    [SerializeField, Min(0f)] private float walkBlendInDuration = 0.35f;
    [Tooltip("Seconds for the walk to fade out to the idle pose (steps shrinking) when stopping.")]
    [SerializeField, Min(0f)] private float walkBlendOutDuration = 0.3f;
    [Tooltip("Below this blend value the animator is allowed to leave the walk state for idle.")]
    [SerializeField, Range(0f, 0.5f)] private float walkBlendExitThreshold = 0.05f;

    [Header("First Steps")]
    [Tooltip("Shorter first steps: the first step uses a share of the full stride, then the steps grow back to the full stride.")]
    [SerializeField] private WalkStepRamp firstStepsRamp = new WalkStepRamp();

    [Header("Soft Turn")]
    [Tooltip("On a direction change, shrink the steps before switching the walk animation, instead of cross-fading two full strides.")]
    [SerializeField] private bool softTurn = true;
    [Tooltip("Walk blend reached before the walk animation switches direction (0 = full idle pose, 1 = no dip).")]
    [SerializeField, Range(0f, 1f)] private float turnBlendThreshold = 0.25f;
    [Tooltip("Seconds to shrink the steps from a full walk down to the turn threshold. "
        + "During this time the walk cycle slows down like a stop, then restarts at the start speed.")]
    [SerializeField, Min(0f)] private float turnDipDuration = 0.2f;

    [Header("Walk Grounding")]
    [Tooltip("While walking (not jumping), limits how fast the body can rise so the steps do not launch it into hops.")]
    [SerializeField] private bool walkGrounding = true;
    [Tooltip("Body rigidbody to keep grounded. Empty = the PlayerMovementController body reference.")]
    [SerializeField] private Rigidbody2D groundingBody;
    [Tooltip("Upward body speed allowed while walking. Slow steps stay under about 2.")]
    [SerializeField, Min(0f)] private float maxWalkUpVelocity = 2.5f;
    [Tooltip("Share of the extra upward speed removed each physics step (1 = hard limit).")]
    [SerializeField, Range(0f, 1f)] private float walkGroundingStrength = 0.8f;
    [Tooltip("Seconds after a jump during which the grounding stays off.")]
    [SerializeField, Min(0f)] private float jumpGroundingGrace = 0.3f;

    [Header("Finish Step On Release")]
    [Tooltip("When the input is released, keep walking until the next foot plant so a short tap makes a full step.")]
    [SerializeField] private bool finishStepOnRelease = true;
    [Tooltip("Walk cycle phases (0-1, normalized time of the walk clip) where a foot is planted on the ground.")]
    [SerializeField] private float[] footPlantPhases = { 0f, 0.5f };
    [Tooltip("Safety limit: never hold a released step longer than this (seconds).")]
    [SerializeField, Min(0f)] private float maxStepHoldTime = 0.5f;
    [Tooltip("Animator state names that play the walk cycle.")]
    [SerializeField] private string[] walkStateNames = { "WalkRight_Master", "WalkLeft_Master" };

    [Header("Debug")]
    [Tooltip("Logs [WalkAnim] lines on every walk/idle state change and step hold, to tune the transitions.")]
    [SerializeField] private bool logWalkTransitions = false;

    public event Action OnJumpStarted;
    public event Action OnJumpEnded;
    public event Action OnCrouchStarted;
    public event Action OnCrouchEnded;

    private bool isJumping;
    private bool isCrouching;
    private bool facingRight = true;
    private Coroutine jumpRoutine;
    private float currentWalkSpeed = -1f;
    private float currentWalkBlend;

    private bool groundWhileWalking;
    private float lastMovementTime = -1f;
    private float lastJumpEndTime = -10f;
    private float animatedDirection;
    private bool turning;
    private bool wasWalking;
    private bool holdingStep;
    private float holdStartTime;
    private float holdPhaseRemaining;
    private float holdPhaseTravelled;
    private float lastWalkPhase = -1f;
    private int[] walkStateHashes;
    private int lastLoggedStateHash;
    private bool lastLoggedWalkBool;

    private void Awake()
    {
        if (robotBehaviour == null)
        {
            robotBehaviour = GetComponent<RobotStateController>();
        }

        if (energyBot == null)
        {
            energyBot = GetComponent<EnergyBot>();
        }

        if (playerBrain == null)
        {
            playerBrain = GetComponent<PlayerBrain>();
        }

        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }

        if (wheelDrive == null)
        {
            wheelDrive = GetComponent<RobotWheelDrive>();
        }

        if (groundingBody == null && TryGetComponent(out PlayerMovementController movement))
        {
            groundingBody = movement.BodyReference;
        }

        walkStateHashes = new int[walkStateNames != null ? walkStateNames.Length : 0];
        for (int i = 0; i < walkStateHashes.Length; i++)
        {
            walkStateHashes[i] = Animator.StringToHash(walkStateNames[i]);
        }
    }

    /// <summary>
    /// Updates the animator with the current horizontal input.
    /// </summary>
    public void HandleMovement(float horizontalInput, bool flipped)
    {
        facingRight = !flipped;

        if (wheelDrive != null && wheelDrive.isActiveAndEnabled && wheelDrive.WheelsOn)
        {
            HandleWheelMovement(horizontalInput);
            return;
        }

        float magnitude = Mathf.Abs(horizontalInput);
        bool walking = magnitude > 0f;
        float directionValue = 0f;

        if (walking)
        {
            directionValue = UpdateTurn(horizontalInput >= 0f ? 1f : -1f);
            SpendEnergy(EnergyAction.Walk, Time.deltaTime);
        }
        else if (turning)
        {
            turning = false;
            Log("turn cancelled (input released)");
        }

        // Always run the hold update (not short-circuited) so a new press clears a pending hold.
        bool holdStep = UpdateStepHold(walking);
        bool animatedWalking = walking || holdStep;
        UpdateFirstStepsRamp(animatedWalking);
        wasWalking = animatedWalking;
        groundWhileWalking = animatedWalking;
        lastMovementTime = Time.time;
        ApplyAnimatorMovement(directionValue, animatedWalking);
        LogWalkTransitions(walking);
    }

    /// <summary>
    /// Rolling robot: the wheels move the body, the walk energy is spent while rolling and the animator
    /// stays in the idle pose (no steps, no walk grounding).
    /// </summary>
    private void HandleWheelMovement(float horizontalInput)
    {
        if (Mathf.Abs(horizontalInput) > 0f && !SpendEnergy(EnergyAction.Walk, Time.deltaTime))
        {
            horizontalInput = 0f;
        }

        wheelDrive.Drive(horizontalInput);
        turning = false;
        holdingStep = false;
        wasWalking = false;
        groundWhileWalking = false;
        lastMovementTime = Time.time;
        ApplyAnimatorMovement(0f, false);
    }

    /// <summary>
    /// Keeps the body from being launched by the steps: while walking, removes part of the upward
    /// speed above <see cref="maxWalkUpVelocity"/>. Off while jumping, shortly after a jump, and when
    /// movement is not driven (faint, dead), and while a lift current carries the body up.
    /// </summary>
    private void FixedUpdate()
    {
        if (!walkGrounding || groundingBody == null || !groundWhileWalking || isJumping)
        {
            return;
        }

        // A lift current is carrying the body up: do not cut its rise speed.
        if (LiftUpdraft2D.IsLifting(groundingBody))
        {
            return;
        }

        bool driven = Time.time - lastMovementTime < 0.1f;
        if (!driven || Time.time - lastJumpEndTime < jumpGroundingGrace)
        {
            return;
        }

        Vector2 velocity = groundingBody.linearVelocity;
        if (velocity.y > maxWalkUpVelocity)
        {
            velocity.y -= (velocity.y - maxWalkUpVelocity) * walkGroundingStrength;
            groundingBody.linearVelocity = velocity;
        }
    }

    /// <summary>
    /// Returns the direction the walk animation should play. On a reversal at a large walk blend,
    /// keeps the old direction while the steps shrink (see <see cref="UpdateWalkBlend"/>), then
    /// switches once the pose is close to idle so the animator cross-fades two small strides.
    /// </summary>
    private float UpdateTurn(float inputDirection)
    {
        bool reversal = animatedDirection != 0f && inputDirection != animatedDirection;
        if (!softTurn || !reversal || currentWalkBlend <= turnBlendThreshold)
        {
            if (turning)
            {
                Log($"turn switch to {(inputDirection > 0f ? "RIGHT" : "LEFT")} blend={currentWalkBlend:F2} speed={currentWalkSpeed:F2}");
            }

            turning = false;
            animatedDirection = inputDirection;
            return inputDirection;
        }

        if (!turning)
        {
            turning = true;
            Log($"turn start blend={currentWalkBlend:F2}");
        }

        return animatedDirection;
    }

    /// <summary>
    /// After the input is released, keeps the walk going until the walk cycle reaches the next
    /// foot plant phase, so the robot never drops to idle with a foot in the air.
    /// </summary>
    private bool UpdateStepHold(bool inputWalking)
    {
        float phase = GetWalkPhase();

        if (inputWalking || !finishStepOnRelease || animator == null)
        {
            holdingStep = false;
            lastWalkPhase = phase;
            return false;
        }

        if (!holdingStep)
        {
            // Only start a hold at the moment the input is released while the walk cycle plays.
            if (!wasWalking || phase < 0f)
            {
                lastWalkPhase = phase;
                return false;
            }

            holdingStep = true;
            holdStartTime = Time.time;
            holdPhaseRemaining = PhaseUntilNextFootPlant(phase);
            holdPhaseTravelled = 0f;
            lastWalkPhase = phase;
            Log($"hold start phase={phase:F2} remaining={holdPhaseRemaining:F2}");
        }

        if (phase >= 0f && lastWalkPhase >= 0f)
        {
            holdPhaseTravelled += Mathf.Repeat(phase - lastWalkPhase, 1f);
        }

        lastWalkPhase = phase;

        bool reached = holdPhaseTravelled >= holdPhaseRemaining;
        bool timedOut = Time.time - holdStartTime >= maxStepHoldTime;
        if (reached || timedOut || phase < 0f)
        {
            holdingStep = false;
            Log($"hold end ({(reached ? "foot planted" : timedOut ? "timeout" : "left walk state")}) phase={phase:F2} blend={currentWalkBlend:F2}");
            return false;
        }

        return true;
    }

    /// <summary>
    /// Normalized phase (0-1) of the walk cycle, or -1 when the walk state is not playing.
    /// </summary>
    private float GetWalkPhase()
    {
        if (animator == null || walkStateHashes == null)
        {
            return -1f;
        }

        float phase = WalkPhaseOf(animator.GetCurrentAnimatorStateInfo(0));
        if (phase < 0f && animator.IsInTransition(0))
        {
            // A very short tap can be released while Idle is still blending into the walk.
            phase = WalkPhaseOf(animator.GetNextAnimatorStateInfo(0));
        }

        return phase;
    }

    private float WalkPhaseOf(AnimatorStateInfo state)
    {
        for (int i = 0; i < walkStateHashes.Length; i++)
        {
            if (state.shortNameHash == walkStateHashes[i])
            {
                return Mathf.Repeat(state.normalizedTime, 1f);
            }
        }

        return -1f;
    }

    private float PhaseUntilNextFootPlant(float phase)
    {
        if (footPlantPhases == null || footPlantPhases.Length == 0)
        {
            return 0f;
        }

        float best = 1f;
        foreach (float plant in footPlantPhases)
        {
            float distance = Mathf.Repeat(plant - phase, 1f);
            if (distance < best)
            {
                best = distance;
            }
        }

        return best;
    }

    private void LogWalkTransitions(bool inputWalking)
    {
        if (!logWalkTransitions || animator == null)
        {
            return;
        }

        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        bool walkBool = !string.IsNullOrEmpty(walkBoolParameter) && animator.GetBool(walkBoolParameter);
        if (state.shortNameHash == lastLoggedStateHash && walkBool == lastLoggedWalkBool)
        {
            return;
        }

        lastLoggedStateHash = state.shortNameHash;
        lastLoggedWalkBool = walkBool;
        string speed = string.IsNullOrEmpty(speedParameter) ? "-" : animator.GetFloat(speedParameter).ToString("F2");
        Log($"state={StateName(state.shortNameHash)} t={Mathf.Repeat(state.normalizedTime, 1f):F2} "
            + $"inTransition={animator.IsInTransition(0)} IsWalking={walkBool} input={inputWalking} "
            + $"blend={currentWalkBlend:F2} speed={speed} holding={holdingStep}");
    }

    private string StateName(int hash)
    {
        if (hash == Animator.StringToHash("Idle_Master"))
        {
            return "Idle_Master";
        }

        for (int i = 0; i < walkStateHashes.Length; i++)
        {
            if (walkStateHashes[i] == hash)
            {
                return walkStateNames[i];
            }
        }

        return hash.ToString();
    }

    private void Log(string message)
    {
        if (logWalkTransitions)
        {
            Debug.Log($"[WalkAnim] {Time.time:F2}s {message}", this);
        }
    }

    private void ApplyAnimatorMovement(float directionValue, bool walking)
    {
        if (animator == null)
        {
            return;
        }

        if (!string.IsNullOrEmpty(directionParameter))
        {
            animator.SetFloat(directionParameter, directionValue);
        }

        if (!string.IsNullOrEmpty(speedParameter))
        {
            animator.SetFloat(speedParameter, UpdateWalkSpeed(walking));
        }

        float walkBlend = UpdateWalkBlend(walking);
        if (!string.IsNullOrEmpty(walkBlendParameter))
        {
            animator.SetFloat(walkBlendParameter, walkBlend);
        }

        if (!string.IsNullOrEmpty(walkBoolParameter))
        {
            // Stay in the walk state while the steps shrink, so the switch to idle happens
            // once the pose is already (almost) the idle one.
            animator.SetBool(walkBoolParameter, walking || walkBlend > walkBlendExitThreshold);
        }

        if (!string.IsNullOrEmpty(crouchBoolParameter) && !walking && !isCrouching)
        {
            animator.SetBool(crouchBoolParameter, false);
        }

        UpdateVerticalDirectionFromState();
    }

    /// <summary>
    /// Ramps the walk animation speed from the start speed to the max speed while walking.
    /// Once the last step is finished, slows the cycle down to the stop speed so the walk pose
    /// almost freezes while it blends out to idle.
    /// </summary>
    private float UpdateWalkSpeed(bool walking)
    {
        if (currentWalkSpeed < 0f)
        {
            currentWalkSpeed = walkStartSpeed;
        }

        if (walking && !turning)
        {
            // Restarting from a frozen stop or a turn: begin the cycle at the normal start speed.
            currentWalkSpeed = Mathf.Max(currentWalkSpeed, walkStartSpeed);
            float range = Mathf.Abs(walkMaxSpeed - walkStartSpeed);
            currentWalkSpeed = Mathf.MoveTowards(currentWalkSpeed, walkMaxSpeed, Step(range, walkSpeedRampDuration));
        }
        else
        {
            // Stopping or turning: the cycle almost freezes so the raised foot settles instead of kicking.
            float range = Mathf.Abs(walkMaxSpeed - walkStopSpeed);
            currentWalkSpeed = Mathf.MoveTowards(currentWalkSpeed, walkStopSpeed, Step(range, walkStopSpeedDuration));
        }

        return currentWalkSpeed;
    }

    /// <summary>
    /// Counts the steps of the current walk for the first steps ramp. Once the last step is
    /// finished (no input, no held step), the next press starts again with a short first step.
    /// </summary>
    private void UpdateFirstStepsRamp(bool animatedWalking)
    {
        if (!animatedWalking)
        {
            if (firstStepsRamp.StepsTaken > 0)
            {
                Log($"first steps ramp reset after {firstStepsRamp.StepsTaken} steps");
            }

            firstStepsRamp.Reset();
            return;
        }

        int before = firstStepsRamp.StepsTaken;
        firstStepsRamp.Advance(GetWalkPhase(), footPlantPhases);
        if (firstStepsRamp.StepsTaken != before && firstStepsRamp.StepsTaken <= firstStepsRamp.RampSteps)
        {
            Log($"step {firstStepsRamp.StepsTaken} done, next stride x{firstStepsRamp.CurrentScale:F2}");
        }
    }

    /// <summary>
    /// Fades the walk in and out of the idle pose (0 = idle, 1 = full walk). While walking, the
    /// target is capped by the first steps ramp so the first steps are shorter.
    /// </summary>
    private float UpdateWalkBlend(bool walking)
    {
        if (walking && turning)
        {
            currentWalkBlend = Mathf.MoveTowards(currentWalkBlend, turnBlendThreshold, Step(1f, turnDipDuration));
            return currentWalkBlend;
        }

        float duration = walking ? walkBlendInDuration : walkBlendOutDuration;
        currentWalkBlend = Mathf.MoveTowards(currentWalkBlend, walking ? firstStepsRamp.CurrentScale : 0f, Step(1f, duration));
        return currentWalkBlend;
    }

    private static float Step(float range, float duration)
    {
        return duration > 0f ? range / duration * Time.deltaTime : range;
    }

    /// <summary>
    /// Triggers a jump state on the animator.
    /// </summary>
    public void Jump()
    {
        if (isJumping || !HasEnergyFor(EnergyAction.Jump))
        {
            return;
        }

        if (!SpendEnergy(EnergyAction.Jump))
        {
            return;
        }

        isJumping = true;
        SetAnimatorBool(jumpBoolParameter, true);
        UpdateVerticalDirectionFromState();
        OnJumpStarted?.Invoke();

        if (jumpRoutine != null)
        {
            StopCoroutine(jumpRoutine);
        }

        if (jumpAnimationDuration > 0f)
        {
            jumpRoutine = StartCoroutine(ResetJumpAfterDelay(jumpAnimationDuration));
        }
    }

    private IEnumerator ResetJumpAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);
        CompleteJump();
    }

    /// <summary>
    /// Resets the jump state, typically invoked by an animation event.
    /// </summary>
    public void CompleteJump()
    {
        if (!isJumping)
        {
            return;
        }

        isJumping = false;
        lastJumpEndTime = Time.time;
        SetAnimatorBool(jumpBoolParameter, false);
        UpdateVerticalDirectionFromState();
        OnJumpEnded?.Invoke();
    }

    /// <summary>
    /// Starts a crouch pose.
    /// </summary>
    public void Crouch()
    {
        if (isCrouching || !HasEnergyFor(EnergyAction.Crouch))
        {
            return;
        }

        if (!SpendEnergy(EnergyAction.Crouch))
        {
            return;
        }

        isCrouching = true;
        SetAnimatorBool(crouchBoolParameter, true);
        UpdateVerticalDirectionFromState();
        OnCrouchStarted?.Invoke();
    }

    /// <summary>
    /// Stops crouching.
    /// </summary>
    public void Uncrouch()
    {
        if (!isCrouching)
        {
            return;
        }

        isCrouching = false;
        SetAnimatorBool(crouchBoolParameter, false);
        UpdateVerticalDirectionFromState();
        OnCrouchEnded?.Invoke();
    }

    /// <summary>
    /// Stores the desired facing direction. Actual sprite flipping is handled elsewhere.
    /// </summary>
    public void SetFacingDirection(bool isRight)
    {
        facingRight = isRight;
    }

    private void SetAnimatorBool(string parameter, bool value)
    {
        if (animator == null || string.IsNullOrEmpty(parameter))
        {
            return;
        }

        animator.SetBool(parameter, value);
    }

    private void UpdateVerticalDirectionFromState()
    {
        if (animator == null || string.IsNullOrEmpty(verticalDirectionParameter))
        {
            return;
        }

        int verticalValue = 0;

        if (isJumping)
        {
            verticalValue = 1;
        }
        else if (isCrouching)
        {
            verticalValue = -1;
        }

        animator.SetFloat(verticalDirectionParameter, verticalValue);
    }

    private bool HasEnergyFor(EnergyAction action)
    {
        if (energyBot != null)
            return energyBot.HasEnergyForAction(action);

        if (robotBehaviour != null)
            return robotBehaviour.CanPerformEnergy(action);

        return true;
    }

    private bool SpendEnergy(EnergyAction action, float deltaTime = 0f)
    {
        if (playerBrain != null)
            return playerBrain.TrySpendEnergy(action, deltaTime);

        if (energyBot != null)
            return energyBot.TryConsume(action, deltaTime);

        return true;
    }

}

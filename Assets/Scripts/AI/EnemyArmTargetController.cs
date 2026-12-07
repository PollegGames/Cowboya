using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

/// <summary>
/// Enemy arm driver that mirrors ArmTargetController movement using AI-driven attack input.
/// targetTransform should already track the player (e.g., FollowPlayer).
/// </summary>
[DisallowMultipleComponent]
public class EnemyArmTargetController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform bodyReference;
    [SerializeField] private Transform targetTransform;
    [SerializeField] private Transform leftArmSolverTarget;
    [SerializeField] private Transform rightArmSolverTarget;
    [SerializeField] private Behaviour leftArmIkSolver;
    [SerializeField] private Behaviour rightArmIkSolver;
    [SerializeField] private SimpleAttackController attackController;

    [Header("Motion")]
    [SerializeField] private float followSpeed = 15f;
    [SerializeField] private float returnSpeed = 10f;
    [SerializeField] private float rotationReturnSpeed = 720f;
    [SerializeField] private float sideSwitchThreshold = 0.1f;

    [Header("Attack")]
    [SerializeField] private float attackPulseDuration = 0.2f;

    [Header("Weapon Arm (optional)")]
    [Tooltip("Always attack with the same arm (the one holding a weapon), whatever side the target is on.")]
    [SerializeField] private bool useWeaponArm;
    [SerializeField] private CowboyArmSide weaponArm = CowboyArmSide.Left;

    [Header("Weapon Swing (optional)")]
    [Tooltip("An attack pulse becomes a swing: the hand is raised over the head, then sweeps over the top through the target (and back).")]
    [SerializeField] private bool swingAttack;
    [Tooltip("Center of the swing arc (the shoulder). Falls back to the body plus the offset below.")]
    [SerializeField] private Transform swingOrigin;
    [SerializeField] private Vector2 swingOriginOffset = new Vector2(0f, 0.6f);
    [Tooltip("Distance from the origin to the hand during the swing (about the arm length).")]
    [SerializeField, Min(0.1f)] private float swingRadius = 1.5f;
    [Tooltip("Seconds to lift the weapon to the start of the swing (no damage yet: the telegraph).")]
    [SerializeField, Min(0f)] private float swingRaiseDuration = 0.3f;
    [Tooltip("Seconds the raised weapon stays still before the swing.")]
    [SerializeField, Min(0f)] private float swingHoldDuration = 0.12f;
    [Tooltip("Seconds of one sweep.")]
    [SerializeField, Min(0.05f)] private float swingDuration = 0.28f;
    [Tooltip("Degrees above the target direction where the swing starts (90 = straight above the target direction).")]
    [SerializeField, Range(30f, 160f)] private float swingStartAngle = 110f;
    [Tooltip("Degrees the sweep goes on past the target.")]
    [SerializeField, Range(0f, 90f)] private float swingFollowThrough = 50f;
    [Tooltip("After the first sweep, sweep back the other way if nothing was hit.")]
    [SerializeField] private bool swingBackAndForth = true;

    /// <summary>Steps of a weapon swing.</summary>
    public enum SwingPhase
    {
        None,
        Raise,
        Hold,
        Sweep,
        BackSweep
    }

    public event Action AttackFinished;

    private SwingPhase swingPhase = SwingPhase.None;
    private float swingPhaseStartTime;
    private float swingFacing = 1f;
    private float swingTargetAngle;
    private bool attackFinishReported;

    /// <summary>Current step of the weapon swing (None when not swinging).</summary>
    public SwingPhase CurrentSwingPhase => swingPhase;

    private bool attackInputHeld;
    private bool attackSuppressedUntilRelease;
    private bool preferRightArm = true;
    private CowboyArmSide? attackActiveArm;
    private Coroutine attackPulseRoutine;

    private Vector3 leftRestLocalPosition;
    private Vector3 rightRestLocalPosition;
    private Quaternion leftRestLocalRotation;
    private Quaternion rightRestLocalRotation;
    private bool leftRestCaptured;
    private bool rightRestCaptured;
    private bool leftSolverDefaultEnabled = true;
    private bool rightSolverDefaultEnabled = true;
    private bool solverDefaultsCaptured;
    private readonly Dictionary<Behaviour, Action<bool>> solverFlipSetters = new Dictionary<Behaviour, Action<bool>>();

    private void Awake()
    {
        CacheRestPose();
        CacheSolverDefaults();
        SubscribeToAttackEvents();
    }

    private void OnEnable()
    {
        CacheRestPose();
        CacheSolverDefaults();
        SubscribeToAttackEvents();
    }

    private void OnDisable()
    {
        ResetState();
        UnsubscribeFromAttackEvents();
    }

    private void Update()
    {
        UpdateSwing();
        HandleAttackInput();
    }

    private void LateUpdate()
    {
        bool hasTargets = bodyReference != null && targetTransform != null;
        bool canDrive = hasTargets && attackInputHeld && !attackSuppressedUntilRelease;

        if (hasTargets)
        {
            UpdatePreferredSide();
            ApplySolverFlip(preferRightArm);
        }

        ApplySolverStates(canDrive);

        if (!hasTargets)
        {
            return;
        }

        if (!canDrive)
        {
            ReturnToRest(leftArmSolverTarget, leftRestLocalPosition, leftRestLocalRotation, leftRestCaptured);
            ReturnToRest(rightArmSolverTarget, rightRestLocalPosition, rightRestLocalRotation, rightRestCaptured);
            return;
        }

        Vector3 destination = targetTransform.position;
        bool useRightArm = ShouldUseRightArm();
        Transform activeArm = useRightArm ? rightArmSolverTarget : leftArmSolverTarget;
        Transform inactiveArm = useRightArm ? leftArmSolverTarget : rightArmSolverTarget;

        if (activeArm == null && inactiveArm != null)
        {
            activeArm = inactiveArm;
            inactiveArm = null;
        }

        if (activeArm != null)
        {
            if (swingPhase != SwingPhase.None)
            {
                DriveSwing(activeArm);
            }
            else
            {
                FollowTarget(activeArm, destination);
            }
        }

        if (inactiveArm != null)
        {
            ReturnToRest(
                inactiveArm,
                inactiveArm == leftArmSolverTarget ? leftRestLocalPosition : rightRestLocalPosition,
                inactiveArm == leftArmSolverTarget ? leftRestLocalRotation : rightRestLocalRotation,
                inactiveArm == leftArmSolverTarget ? leftRestCaptured : rightRestCaptured);
        }
    }

    /// <summary>
    /// Directly set attack input from the brain (use for hold-style requests).
    /// </summary>
    public void SetAttackRequested(bool active)
    {
        attackInputHeld = active;
        if (active)
        {
            attackFinishReported = false;
        }

        if (!active)
        {
            attackSuppressedUntilRelease = false;
            bool wasSwinging = swingPhase != SwingPhase.None;
            swingPhase = SwingPhase.None;
            StopAttackIfActive();
            if (wasSwinging)
            {
                ReportAttackFinished();
            }
        }
    }

    /// <summary>
    /// Trigger a short attack request pulse (use for 1-shot attacks).
    /// </summary>
    public void TriggerAttackPulse(float durationSeconds = -1f)
    {
        if (durationSeconds <= 0f)
        {
            durationSeconds = attackPulseDuration;
        }

        if (attackPulseRoutine != null)
            StopCoroutine(attackPulseRoutine);

        if (swingAttack)
        {
            attackPulseRoutine = null;
            StartSwing();
            return;
        }

        attackPulseRoutine = StartCoroutine(AttackPulse(durationSeconds));
    }

    private void StartSwing()
    {
        if (bodyReference == null || targetTransform == null)
        {
            // Nothing to swing at: report the attack as done so the attack loop does not wait forever.
            attackFinishReported = false;
            ReportAttackFinished();
            return;
        }

        SetAttackRequested(true);
        Vector2 origin = GetSwingOrigin();
        Vector2 toTarget = (Vector2)targetTransform.position - origin;
        swingFacing = toTarget.x >= 0f ? 1f : -1f;
        swingTargetAngle = FacingAngle.FromDirection(toTarget, swingFacing);
        SetSwingPhase(SwingPhase.Raise);
    }

    private void UpdateSwing()
    {
        if (swingPhase == SwingPhase.None)
        {
            return;
        }

        if (attackSuppressedUntilRelease || !attackInputHeld)
        {
            // The weapon hit something (or the attack was cancelled): the swing is over.
            SetAttackRequested(false);
            return;
        }

        float elapsed = Time.time - swingPhaseStartTime;
        switch (swingPhase)
        {
            case SwingPhase.Raise:
                if (elapsed >= swingRaiseDuration)
                    SetSwingPhase(SwingPhase.Hold);
                break;
            case SwingPhase.Hold:
                if (elapsed >= swingHoldDuration)
                    SetSwingPhase(SwingPhase.Sweep);
                break;
            case SwingPhase.Sweep:
                if (elapsed >= swingDuration)
                {
                    if (swingBackAndForth)
                        SetSwingPhase(SwingPhase.BackSweep);
                    else
                        SetAttackRequested(false);
                }
                break;
            case SwingPhase.BackSweep:
                if (elapsed >= swingDuration)
                    SetAttackRequested(false);
                break;
        }
    }

    private void SetSwingPhase(SwingPhase phase)
    {
        swingPhase = phase;
        swingPhaseStartTime = Time.time;
    }

    private void DriveSwing(Transform arm)
    {
        Vector2 origin = GetSwingOrigin();
        float elapsed = Time.time - swingPhaseStartTime;
        float startAngle = SwingStartAngle(swingTargetAngle, swingStartAngle);
        float endAngle = SwingEndAngle(swingTargetAngle, swingFollowThrough);
        Vector2 point;
        switch (swingPhase)
        {
            case SwingPhase.Raise:
            case SwingPhase.Hold:
                // Lift the weapon to the start of the arc; the arm's own follow speed smooths it.
                point = SwingPoint(origin, swingFacing, startAngle, swingRadius);
                arm.position = Vector3.MoveTowards(
                    arm.position,
                    new Vector3(point.x, point.y, arm.position.z),
                    Mathf.Max(followSpeed, swingRadius * 4f) * Time.deltaTime);
                return;
            case SwingPhase.Sweep:
                point = SwingPoint(origin, swingFacing, SweepAngle(startAngle, endAngle, elapsed / swingDuration), swingRadius);
                break;
            default:
                point = SwingPoint(origin, swingFacing, SweepAngle(endAngle, startAngle, elapsed / swingDuration), swingRadius);
                break;
        }

        arm.position = new Vector3(point.x, point.y, arm.position.z);
    }

    private Vector2 GetSwingOrigin()
    {
        if (swingOrigin != null)
            return swingOrigin.position;

        return bodyReference != null ? (Vector2)bodyReference.position + swingOriginOffset : Vector2.zero;
    }

    /// <summary>Facing-space angle where a swing toward <paramref name="targetAngle"/> starts (over the top, never below).</summary>
    public static float SwingStartAngle(float targetAngle, float startOffset)
    {
        return Mathf.Min(Mathf.Clamp(targetAngle, -80f, 80f) + startOffset, 170f);
    }

    /// <summary>Facing-space angle where a swing toward <paramref name="targetAngle"/> ends, past the target.</summary>
    public static float SwingEndAngle(float targetAngle, float followThrough)
    {
        return Mathf.Max(Mathf.Clamp(targetAngle, -80f, 80f) - followThrough, -110f);
    }

    /// <summary>Angle along a sweep from <paramref name="from"/> to <paramref name="to"/> at progress t, eased in and out.</summary>
    public static float SweepAngle(float from, float to, float t)
    {
        return Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t)));
    }

    /// <summary>World point of the hand on the swing arc for a facing-space angle.</summary>
    public static Vector2 SwingPoint(Vector2 origin, float facing, float angle, float radius)
    {
        return origin + FacingAngle.ToDirection(angle, facing) * radius;
    }

    private void ReportAttackFinished()
    {
        if (attackFinishReported)
            return;

        attackFinishReported = true;
        AttackFinished?.Invoke();
    }

    private IEnumerator AttackPulse(float durationSeconds)
    {
        SetAttackRequested(true);
        float elapsed = 0f;
        while (elapsed < durationSeconds)
        {
            elapsed += Time.deltaTime;
            yield return null;
        }

        SetAttackRequested(false);
        attackPulseRoutine = null;
    }

    private void HandleAttackInput()
    {
        if (attackController == null)
        {
            return;
        }

        if (attackSuppressedUntilRelease)
        {
            StopAttackIfActive();
            return;
        }

        if (!attackInputHeld)
        {
            StopAttackIfActive();
            return;
        }

        if (swingPhase == SwingPhase.Raise || swingPhase == SwingPhase.Hold)
        {
            // Lifting the weapon deals no damage: the hitbox goes live with the sweep.
            return;
        }

        CowboyArmSide desiredArm = GetCurrentActiveArmSide();

        if (!attackActiveArm.HasValue)
        {
            attackController.SetArmAttackActive(desiredArm, true);
            attackActiveArm = desiredArm;
            return;
        }

        if (attackActiveArm.Value == desiredArm)
        {
            return;
        }

        attackController.SetArmAttackActive(attackActiveArm.Value, false);
        attackController.SetArmAttackActive(desiredArm, true);
        attackActiveArm = desiredArm;
    }

    private void OnAttackHit(CowboyArmSide arm)
    {
        attackSuppressedUntilRelease = true;
        if (attackController != null)
        {
            attackController.SetArmAttackActive(arm, false);
        }

        StopAttackIfActive();
    }

    private void StopAttackIfActive()
    {
        if (attackActiveArm.HasValue && attackController != null)
        {
            attackController.SetArmAttackActive(attackActiveArm.Value, false);
            attackActiveArm = null;
            attackFinishReported = true;
            AttackFinished?.Invoke();
        }
    }

    private void ResetState()
    {
        if (attackPulseRoutine != null)
            StopCoroutine(attackPulseRoutine);
        attackPulseRoutine = null;
        swingPhase = SwingPhase.None;

        attackInputHeld = false;
        attackSuppressedUntilRelease = false;
        StopAttackIfActive();
    }

    private void CacheRestPose()
    {
        if (leftArmSolverTarget != null && !leftRestCaptured)
        {
            leftRestLocalPosition = leftArmSolverTarget.localPosition;
            leftRestLocalRotation = leftArmSolverTarget.localRotation;
            leftRestCaptured = true;
        }

        if (rightArmSolverTarget != null && !rightRestCaptured)
        {
            rightRestLocalPosition = rightArmSolverTarget.localPosition;
            rightRestLocalRotation = rightArmSolverTarget.localRotation;
            rightRestCaptured = true;
        }
    }

    private void CacheSolverDefaults()
    {
        if (solverDefaultsCaptured)
        {
            return;
        }

        if (leftArmIkSolver != null)
        {
            leftSolverDefaultEnabled = leftArmIkSolver.enabled;
        }

        if (rightArmIkSolver != null)
        {
            rightSolverDefaultEnabled = rightArmIkSolver.enabled;
        }

        solverDefaultsCaptured = true;
    }

    private void ApplySolverStates(bool allowActiveSolver)
    {
        if (leftArmIkSolver == null && rightArmIkSolver == null)
        {
            return;
        }

        if (!allowActiveSolver)
        {
            SetSolverEnabled(leftArmIkSolver, leftSolverDefaultEnabled);
            SetSolverEnabled(rightArmIkSolver, rightSolverDefaultEnabled);
            return;
        }

        bool useRightArm = ShouldUseRightArm();

        if (useRightArm)
        {
            SetSolverEnabled(rightArmIkSolver, rightSolverDefaultEnabled);
            SetSolverEnabled(leftArmIkSolver, false);
        }
        else
        {
            SetSolverEnabled(leftArmIkSolver, leftSolverDefaultEnabled);
            SetSolverEnabled(rightArmIkSolver, false);
        }
    }

    private void ApplySolverFlip(bool targetIsRightSide)
    {
        SetSolverFlip(leftArmIkSolver, targetIsRightSide);
        SetSolverFlip(rightArmIkSolver, false);
    }

    private void SetSolverFlip(Behaviour solver, bool flipValue)
    {
        if (solver == null)
        {
            return;
        }

        if (!solverFlipSetters.TryGetValue(solver, out var setter) || setter == null)
        {
            setter = CreateFlipSetter(solver);
            solverFlipSetters[solver] = setter;
        }

        setter?.Invoke(flipValue);
    }

    private Action<bool> CreateFlipSetter(Behaviour solver)
    {
        if (solver == null)
        {
            return null;
        }

        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        PropertyInfo property = solver.GetType().GetProperty("flip", Flags);
        if (property != null && property.PropertyType == typeof(bool) && property.GetSetMethod(true) != null)
        {
            return value => property.SetValue(solver, value);
        }

        FieldInfo field = solver.GetType().GetField("m_Flip", Flags);
        if (field != null && field.FieldType == typeof(bool))
        {
            return value => field.SetValue(solver, value);
        }

        return null;
    }

    private void FollowTarget(Transform arm, Vector3 destination)
    {
        arm.position = Vector3.MoveTowards(arm.position, destination, followSpeed * Time.deltaTime);
    }

    private void ReturnToRest(Transform arm, Vector3 restLocalPosition, Quaternion restLocalRotation, bool hasRest)
    {
        if (arm == null || !hasRest)
        {
            return;
        }

        arm.localPosition = Vector3.MoveTowards(arm.localPosition, restLocalPosition, returnSpeed * Time.deltaTime);
        arm.localRotation = Quaternion.RotateTowards(arm.localRotation, restLocalRotation, rotationReturnSpeed * Time.deltaTime);
    }

    private void UpdatePreferredSide()
    {
        float delta = targetTransform.position.x - bodyReference.position.x;
        if (delta > sideSwitchThreshold)
        {
            preferRightArm = true;
        }
        else if (delta < -sideSwitchThreshold)
        {
            preferRightArm = false;
        }
    }

    private CowboyArmSide GetCurrentActiveArmSide()
    {
        if (bodyReference != null && targetTransform != null)
        {
            UpdatePreferredSide();
        }

        return ShouldUseRightArm() ? CowboyArmSide.Right : CowboyArmSide.Left;
    }

    private bool ShouldUseRightArm()
    {
        if (useWeaponArm)
            return weaponArm == CowboyArmSide.Right;

        return preferRightArm;
    }

    private void SubscribeToAttackEvents()
    {
        if (attackController != null)
        {
            attackController.AttackHit += OnAttackHit;
        }
    }

    private void UnsubscribeFromAttackEvents()
    {
        if (attackController != null)
        {
            attackController.AttackHit -= OnAttackHit;
        }
    }

    private static void SetSolverEnabled(Behaviour solver, bool enabled)
    {
        if (solver == null)
        {
            return;
        }

        solver.enabled = enabled;
    }
}

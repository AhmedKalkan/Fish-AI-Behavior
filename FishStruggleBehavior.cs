using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(CarpBaitHunter))]
[RequireComponent(typeof(CarpController))]
public class FishStruggleBehavior : MonoBehaviour
{
    public enum FishArchetype { BottomDweller, SurfaceAcrobat }
    public enum StrugglePhase { Idle, InitialShockRun, BurstRun, ZigZag, Exhausted }

    [Header("Archetype & State")]
    public FishArchetype archetype = FishArchetype.BottomDweller;
    public StrugglePhase currentPhase = StrugglePhase.Idle;

    [Header("Scale, Weight & Drag Power")]
    [Tooltip("Standard model scale (Carp: 0.23, Barbel: 0.10, Nase/Prussian Carp: 0.12)")]
    public float referenceScale = 0.23f;

    [Tooltip("Standard weight at reference scale in kg (Carp: 3.5, Barbel: 1.5, Bleak: 0.15)")]
    public float referenceWeight = 3.5f;

    [Tooltip("Base drag-pulling strength (Carp: 10, Barbel: 12, Prussian Carp: 2.5, Bleak: 0)")]
    public float dragPower = 10f;

    [Header("AI & Distance Thresholds")]
    public float shorePanicDistance = 8f;
    public float deepWaterDistance = 8f;

    [Header("Water Physics & Boundaries")]
    public float waterLevel = 9.83f;
    public float minGroundClearance = 0.5f;

    [Header("Stamina System")]
    public float maxStamina = 100f;
    public float currentStamina;
    public float fatigueRate = 5f;
    public float recoveryRate = 5f;

    [Header("Action Forces")]
    public float burstForce = 60f;
    public float lateralDartForce = 40f;
    public float exhaustedSwimForce = 6f;

    [Header("Head Shake Mechanics")]
    public float headShakeSpeed = 15f;
    public float headShakeIntensity = 15f;

    private const float MAX_LINE_STRETCH_MARGIN = 0.08f;
    private const float DRAG_PAYOUT_MULTIPLIER = 0.45f;
    private const float IDLE_SWIM_DRAG_RATIO = 0.45f;
    private const float IDLE_SWIM_FORCE = 18f;
    private const float SAFE_WATER_DEPTH = 0.75f;

    [HideInInspector] public float actualWeight = 3.5f;
    [HideInInspector] public float currentDragPullForce = 10f;
    [HideInInspector] public float currentRodBendLoad = 1.0f;
    [HideInInspector] public bool isPullingDrag = false;
    [HideInInspector] public float currentEffectivePullRatio = 1f;

    private Rigidbody rb;
    private CarpBaitHunter baitHunter;
    private CarpController carpController;
    private CarpFeedingBehavior feedingBehavior;
    private FishingLine fishingLine;
    private Transform rodTip;
    private Transform mouthPoint;

    private float actionTimer;
    private bool isHooked = false;
    private RigidbodyConstraints initialConstraints;
    private Vector3 activeEscapeDirection;

    private float activeHeadShakeTimer = 0f;
    private float headShakeCooldown = 0f;
    private float currentHeadShakeAngle = 0f;

    private float smoothedDiveIntensity = -0.2f;
    private float smoothedPitchAngle = 0f;

    // True when the fish body is submerged, but its head (mouthPoint) breaks the surface
    private bool isHeadSurfaced = false;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        initialConstraints = rb.constraints;

        baitHunter = GetComponent<CarpBaitHunter>();
        carpController = GetComponent<CarpController>();
        feedingBehavior = GetComponent<CarpFeedingBehavior>();

        mouthPoint = FindChildRecursive(transform, "MouthPoint");
        if (mouthPoint == null) mouthPoint = transform;

        currentStamina = maxStamina;
        activeEscapeDirection = transform.forward;

        CalculateSizeAndPower();
    }

    public void CalculateSizeAndPower()
    {
        float safeRef = Mathf.Max(0.001f, referenceScale);
        float scaleMultiplier = transform.localScale.x / safeRef;

        float sizeFactor = Mathf.Pow(Mathf.Clamp(scaleMultiplier, 0.15f, 3.5f), 1.4f);
        actualWeight = referenceWeight * sizeFactor;

        float weightFactor = Mathf.Pow(Mathf.Max(0.01f, actualWeight) / 3.5f, 0.5f);
        currentDragPullForce = dragPower * weightFactor;

        float combinedLoad = (weightFactor * 0.5f) + ((currentDragPullForce / 10f) * 0.5f);
        currentRodBendLoad = Mathf.Max(0.05f, combinedLoad);

        if (carpController != null) carpController.actualWeight = actualWeight;
    }

    Transform FindChildRecursive(Transform parent, string targetName)
    {
        if (parent.name == targetName) return parent;
        foreach (Transform child in parent)
        {
            Transform found = FindChildRecursive(child, targetName);
            if (found != null) return found;
        }
        return null;
    }

    void Update()
    {
        CalculateSizeAndPower();

        if (baitHunter == null || baitHunter.currentState != CarpBaitHunter.HuntState.Hooked)
        {
            if (isHooked) ReleaseFish();
            return;
        }

        if (!isHooked)
        {
            isHooked = true;
            currentStamina = maxStamina;
            currentPhase = StrugglePhase.InitialShockRun;
            actionTimer = 2f;

            activeHeadShakeTimer = 1.5f;
            headShakeCooldown = 0f;
            smoothedDiveIntensity = -0.2f;
            smoothedPitchAngle = 0f;
            isHeadSurfaced = false;

            if (carpController != null) carpController.enabled = false;
            if (feedingBehavior != null) feedingBehavior.enabled = false;
        }

        if (rodTip == null)
        {
            fishingLine = Object.FindFirstObjectByType<FishingLine>();
            if (fishingLine != null) rodTip = fishingLine.rodTip;
        }

        bool isActivelySwimming = (currentPhase == StrugglePhase.BurstRun ||
                                   currentPhase == StrugglePhase.InitialShockRun ||
                                   currentPhase == StrugglePhase.ZigZag);

        if (isActivelySwimming || isHeadSurfaced)
        {
            if (activeHeadShakeTimer > 0f)
            {
                activeHeadShakeTimer -= Time.deltaTime;
                if (activeHeadShakeTimer <= 0f) headShakeCooldown = Random.Range(2f, 5f);
            }
            else
            {
                headShakeCooldown -= Time.deltaTime;
                if (headShakeCooldown <= 0f) activeHeadShakeTimer = Random.Range(0.5f, 1.2f);
            }
        }
        else
        {
            activeHeadShakeTimer = 0f;
        }

        if (currentPhase == StrugglePhase.Exhausted || currentPhase == StrugglePhase.Idle)
        {
            currentStamina += recoveryRate * Time.deltaTime;
            if (currentPhase == StrugglePhase.Exhausted && currentStamina > maxStamina * 0.75f)
                ChooseNextAction();
        }
        else
        {
            currentStamina -= fatigueRate * Time.deltaTime;
            if (currentStamina <= 0f) currentPhase = StrugglePhase.Exhausted;
        }

        actionTimer -= Time.deltaTime;
        if (actionTimer <= 0f && currentPhase != StrugglePhase.Exhausted)
            ChooseNextAction();
    }

    void FixedUpdate()
    {
        isPullingDrag = false;
        if (!isHooked || rodTip == null || fishingLine == null) return;

        float actualDistance = Vector3.Distance(mouthPoint.position, rodTip.position);
        bool isLineTaut = actualDistance >= (fishingLine.lineLength - 0.02f);
        Vector3 dirToRod = (rodTip.position - mouthPoint.position).normalized;

        bool isPlayerLifting = (fishingLine.lineLength <= 2.3f) ||
                               (isLineTaut && dirToRod.y > 0.38f && currentEffectivePullRatio > 0.35f);

        if (!isPlayerLifting && transform.position.y > waterLevel - 0.12f)
        {
            if (rb.linearVelocity.y > 0f)
                rb.linearVelocity = new Vector3(
                    rb.linearVelocity.x,
                    Mathf.Lerp(rb.linearVelocity.y, -0.5f, 10f * Time.fixedDeltaTime),
                    rb.linearVelocity.z
                );
        }

        bool isUnderwater = transform.position.y < waterLevel;
        float depth = waterLevel - transform.position.y;
        isHeadSurfaced = isUnderwater && (mouthPoint.position.y > waterLevel);

        SpringJoint hookJoint = GetComponent<SpringJoint>();

        float dragTightness = fishingLine.DragTightnessRatio;
        float reelDragForce = fishingLine.CurrentReelDragForce;

        float totalFishResistance = Mathf.Max(0.25f, (actualWeight * 0.8f) + (currentDragPullForce * 0.5f));
        float holdRatio = Mathf.Clamp01(reelDragForce / totalFishResistance);
        float clutchGrip = Mathf.Lerp(0.03f, 1.0f, Mathf.Pow(dragTightness, 1.1f));

        currentEffectivePullRatio = clutchGrip * holdRatio;

        // 1. Out-of-water pendulum physics
        if (!isUnderwater)
        {
            rb.useGravity = true;
            rb.linearDamping = Mathf.Lerp(rb.linearDamping, 0.5f, 3f * Time.fixedDeltaTime);
            rb.angularDamping = 2f;
            rb.constraints = RigidbodyConstraints.None;

            if (hookJoint != null) { hookJoint.spring = 0f; hookJoint.damper = 0f; }

            float headDistance = Vector3.Distance(mouthPoint.position, rodTip.position);
            if (headDistance > fishingLine.lineLength)
            {
                float stretchMargin = headDistance - fishingLine.lineLength;
                float heightRatio = Mathf.Clamp01(Mathf.Abs(depth) / 1.5f);
                float dynamicSpring = Mathf.Lerp(150f, 600f, heightRatio);

                float pullForce = (dynamicSpring * stretchMargin) - (100f * Vector3.Dot(rb.linearVelocity, dirToRod));
                pullForce = Mathf.Max(0f, pullForce);

                rb.AddForceAtPosition(dirToRod * pullForce, mouthPoint.position, ForceMode.Force);
            }

            float maxUpwardSpeed = Mathf.Max(3.5f, fishingLine.reelSpeed + 1.5f);
            rb.linearVelocity = new Vector3(
                rb.linearVelocity.x,
                Mathf.Clamp(rb.linearVelocity.y, -15f, maxUpwardSpeed),
                rb.linearVelocity.z
            );
            return;
        }

        // 2. Underwater struggle & surface-break control
        rb.useGravity = false;
        rb.linearDamping = isHeadSurfaced ? 3.5f : ((actualDistance < 1.5f) ? 2.2f : 1.2f);
        rb.angularDamping = 2.5f;
        rb.constraints = initialConstraints;

        ApplyUnderwaterDrag();

        if (hookJoint != null)
        {
            hookJoint.anchor = transform.InverseTransformPoint(mouthPoint.position);
            hookJoint.maxDistance = fishingLine.lineLength;

            float baseSpring = (currentPhase == StrugglePhase.Exhausted) ? 2f : 5f;
            hookJoint.spring = baseSpring * currentEffectivePullRatio;
            hookJoint.damper = 8f * currentEffectivePullRatio;
        }

        // Disable autonomous steering while the head is out of water; yield control to the angler
        if (isHeadSurfaced)
        {
            rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, Vector3.zero, 6f * Time.fixedDeltaTime);
        }
        else
        {
            switch (currentPhase)
            {
                case StrugglePhase.InitialShockRun: ExecuteInitialShockRun(); break;
                case StrugglePhase.BurstRun: ExecuteBurstRun(); break;
                case StrugglePhase.ZigZag: ExecuteZigZag(); break;
                case StrugglePhase.Exhausted: ExecuteExhaustedDrift(); break;
                case StrugglePhase.Idle: ExecuteRecoverySwim(); break;
            }
        }

        rb.linearVelocity = Vector3.ClampMagnitude(rb.linearVelocity, burstForce * 0.8f);

        if (isLineTaut)
        {
            if (!isHeadSurfaced)
            {
                float phasePowerMultiplier = 1.0f;
                if (currentPhase == StrugglePhase.InitialShockRun) phasePowerMultiplier = 1.15f;
                else if (currentPhase == StrugglePhase.BurstRun) phasePowerMultiplier = 1.0f;
                else if (currentPhase == StrugglePhase.ZigZag) phasePowerMultiplier = 0.85f;
                else if (currentPhase == StrugglePhase.Idle) phasePowerMultiplier = IDLE_SWIM_DRAG_RATIO;
                else if (currentPhase == StrugglePhase.Exhausted) phasePowerMultiplier = 0.15f;

                float instantPullForce = currentDragPullForce * phasePowerMultiplier;
                float excessDragForce = instantPullForce - reelDragForce;

                if (excessDragForce > 0.01f && rb.linearVelocity.magnitude > 0.35f)
                {
                    isPullingDrag = true;
                    float dragPayoutSpeed = excessDragForce * DRAG_PAYOUT_MULTIPLIER;
                    float payoutAmount = Mathf.Clamp(dragPayoutSpeed, 0.15f, 8.0f);

                    fishingLine.lineLength += payoutAmount * Time.fixedDeltaTime;
                    if (fishingLine.lineLength > fishingLine.maxLineLength)
                        fishingLine.lineLength = fishingLine.maxLineLength;
                }
            }

            float excessDistance = Mathf.Max(0f, actualDistance - fishingLine.lineLength);
            float softTension = Mathf.Clamp(excessDistance, 0f, 1.5f);
            float baseReelForce = (currentPhase == StrugglePhase.Exhausted || isHeadSurfaced) ? 15f : 8f;
            float appliedReelForce = baseReelForce * currentEffectivePullRatio;

            float surfaceDamping = 1f;
            if (!isHeadSurfaced && depth < 0.5f && depth > 0f && dirToRod.y < 0.65f)
                surfaceDamping = Mathf.Lerp(0.2f, 1f, depth / 0.5f);

            rb.AddForce(dirToRod * (softTension * appliedReelForce * surfaceDamping), ForceMode.Acceleration);
        }

        ApplySmoothLineConstraint(MAX_LINE_STRETCH_MARGIN);
        UpdateRotationAndBalance(isLineTaut);
    }

    void ApplySmoothLineConstraint(float allowedStretch)
    {
        Vector3 mouthToRod = rodTip.position - mouthPoint.position;
        float currentDist = mouthToRod.magnitude;
        float maxDistLimit = fishingLine.lineLength + allowedStretch;

        if (currentDist > maxDistLimit && currentDist > 0.001f)
        {
            Vector3 dirToRod = mouthToRod / currentDist;
            Vector3 dirAway = -dirToRod;

            float outwardSpeed = Vector3.Dot(rb.linearVelocity, dirAway);
            if (outwardSpeed > 0f)
            {
                rb.linearVelocity -= dirAway * outwardSpeed;
            }

            float overshoot = currentDist - maxDistLimit;
            float targetPullSpeed = Mathf.Clamp(overshoot * 14f, 0f, 12f);
            float currentPullSpeed = Vector3.Dot(rb.linearVelocity, dirToRod);

            if (currentPullSpeed < targetPullSpeed)
            {
                rb.linearVelocity += dirToRod * (targetPullSpeed - currentPullSpeed);
            }
        }
    }

    void ApplyUnderwaterDrag()
    {
        if (rb.linearVelocity.sqrMagnitude > 0.1f)
        {
            Vector3 lateralVelocity = transform.right * Vector3.Dot(rb.linearVelocity, transform.right);
            rb.linearVelocity -= lateralVelocity * 5f * Time.fixedDeltaTime;
        }
    }

    void ChooseNextAction()
    {
        float roll = Random.value;
        if (roll < 0.4f) { currentPhase = StrugglePhase.BurstRun; actionTimer = Random.Range(2f, 4f); }
        else if (roll < 0.8f) { currentPhase = StrugglePhase.ZigZag; actionTimer = Random.Range(2f, 4f); }
        else { currentPhase = StrugglePhase.Idle; actionTimer = Random.Range(1.2f, 2.2f); }
    }

    float SampleWaterDepth(Vector3 worldPos, out float groundY, out Vector3 groundNormal)
    {
        int mask = (carpController != null && carpController.groundLayer.value != 0)
                   ? carpController.groundLayer.value
                   : ~(LayerMask.GetMask("Player", "Water", "Ignore Raycast"));

        Vector3 rayOrigin = new Vector3(worldPos.x, waterLevel + 3f, worldPos.z);
        if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 35f, mask, QueryTriggerInteraction.Ignore))
        {
            groundY = hit.point.y;
            groundNormal = hit.normal;
            return waterLevel - groundY;
        }

        groundY = waterLevel - 4f;
        groundNormal = Vector3.up;
        return 4f;
    }

    Vector3 FindDeepestWaterDirection(Vector3 currentHorizontalDir, Vector3 groundNormal)
    {
        Vector3 awayFromRod = transform.position - rodTip.position;
        awayFromRod.y = 0f;
        if (awayFromRod.sqrMagnitude < 0.01f) awayFromRod = transform.forward;
        awayFromRod.Normalize();

        Vector3 downSlope = new Vector3(groundNormal.x, 0f, groundNormal.z);

        Vector3 lakeCenterDir = awayFromRod;
        if (carpController != null && carpController.schoolManager != null)
        {
            Vector3 toCenter = carpController.schoolManager.schoolCenter - transform.position;
            toCenter.y = 0f;
            if (toCenter.sqrMagnitude > 0.1f) lakeCenterDir = toCenter.normalized;
        }

        Vector3[] candidateDirs = new Vector3[5]
        {
            awayFromRod,
            lakeCenterDir,
            Quaternion.Euler(0f, 55f, 0f) * awayFromRod,
            Quaternion.Euler(0f, -55f, 0f) * awayFromRod,
            (downSlope.sqrMagnitude > 0.005f) ? downSlope.normalized : -currentHorizontalDir
        };

        Vector3 bestDir = awayFromRod;
        float maxDepth = -99f;

        for (int i = 0; i < candidateDirs.Length; i++)
        {
            Vector3 probePos = transform.position + candidateDirs[i] * 3.5f;
            float depth = SampleWaterDepth(probePos, out _, out _);
            if (depth > maxDepth)
            {
                maxDepth = depth;
                bestDir = candidateDirs[i];
            }
        }

        return bestDir.normalized;
    }

    void ApplyDepthAndGroundAvoidance(ref Vector3 moveDir)
    {
        Vector3 horizontalDir = new Vector3(moveDir.x, 0f, moveDir.z);
        if (horizontalDir.sqrMagnitude < 0.001f) horizontalDir = transform.forward;
        horizontalDir.Normalize();

        float currentDepth = SampleWaterDepth(transform.position, out float currentGroundY, out Vector3 currentNormal);
        float aheadDepth = SampleWaterDepth(transform.position + horizontalDir * 2.8f, out _, out Vector3 aheadNormal);

        if (fishingLine != null && fishingLine.lineLength > 2.0f)
        {
            if (aheadDepth < SAFE_WATER_DEPTH || currentDepth < SAFE_WATER_DEPTH)
            {
                Vector3 activeNormal = (aheadDepth < currentDepth) ? aheadNormal : currentNormal;
                Vector3 deepEscapeDir = FindDeepestWaterDirection(horizontalDir, activeNormal);

                float shallowestDepth = Mathf.Min(currentDepth, aheadDepth);
                float panicRatio = Mathf.InverseLerp(SAFE_WATER_DEPTH + 0.25f, 0.25f, shallowestDepth);

                horizontalDir = Vector3.Slerp(
                    horizontalDir,
                    deepEscapeDir,
                    Mathf.Clamp01(panicRatio + 0.25f) * 6f * Time.fixedDeltaTime
                ).normalized;
            }
        }

        float ceilingLimit = waterLevel - 0.22f;
        float targetY = Mathf.Min(currentGroundY + 0.30f, ceilingLimit);

        float verticalDiff = targetY - transform.position.y;
        float targetDiveIntensity = Mathf.Clamp(verticalDiff * 0.8f, -0.45f, 0.10f);

        float distToSurface = waterLevel - transform.position.y;
        if (distToSurface < 0.25f)
        {
            targetDiveIntensity = -0.35f;
        }

        smoothedDiveIntensity = Mathf.Lerp(smoothedDiveIntensity, targetDiveIntensity, 3.5f * Time.fixedDeltaTime);
        moveDir = new Vector3(horizontalDir.x, smoothedDiveIntensity, horizontalDir.z).normalized;
    }

    void ExecuteInitialShockRun()
    {
        Vector3 escapeDir = transform.position - rodTip.position;
        escapeDir.y = 0f;
        escapeDir.Normalize();

        ApplyDepthAndGroundAvoidance(ref escapeDir);
        rb.AddForce(escapeDir * (burstForce * 1.5f), ForceMode.Acceleration);
        activeEscapeDirection = escapeDir;
    }

    void ExecuteBurstRun()
    {
        Vector3 dirToRod = rodTip.position - transform.position;
        dirToRod.y = 0f;
        dirToRod.Normalize();

        float distToAngler = Vector3.Distance(transform.position, rodTip.position);
        Vector3 escapeDir;

        if (distToAngler < shorePanicDistance)
        {
            escapeDir = -dirToRod;
        }
        else
        {
            Vector3 rightRun = Vector3.Cross(Vector3.up, dirToRod).normalized;
            Vector3 leftRun = -rightRun;

            float rightDepth = SampleWaterDepth(transform.position + rightRun * 3f, out _, out _);
            float leftDepth = SampleWaterDepth(transform.position + leftRun * 3f, out _, out _);

            if (rightDepth < SAFE_WATER_DEPTH && leftDepth >= SAFE_WATER_DEPTH)
                escapeDir = leftRun;
            else if (leftDepth < SAFE_WATER_DEPTH && rightDepth >= SAFE_WATER_DEPTH)
                escapeDir = rightRun;
            else
                escapeDir = Vector3.Dot(transform.forward, rightRun) > 0f ? rightRun : leftRun;
        }

        ApplyDepthAndGroundAvoidance(ref escapeDir);
        rb.AddForce(escapeDir * burstForce, ForceMode.Acceleration);
        activeEscapeDirection = escapeDir;
    }

    void ExecuteZigZag()
    {
        if (rodTip == null) return;

        Vector3 dirToRod = rodTip.position - transform.position;
        dirToRod.y = 0f;
        dirToRod.Normalize();

        Vector3 tangentDir = Vector3.Cross(Vector3.up, dirToRod).normalized;
        Vector3 lateralDir = (Vector3.Dot(transform.forward, tangentDir) > 0f) ? tangentDir : -tangentDir;

        float distToAngler = Vector3.Distance(transform.position, rodTip.position);
        float oscillation = Mathf.Sin(Time.time * 4f) * (lateralDartForce * 0.5f);
        if (distToAngler < shorePanicDistance && oscillation > 0f) oscillation = -oscillation * 0.5f;

        Vector3 finalForce = (lateralDir * (burstForce * 0.5f)) + (dirToRod * oscillation);

        ApplyDepthAndGroundAvoidance(ref finalForce);
        rb.AddForce(finalForce, ForceMode.Acceleration);
        activeEscapeDirection = finalForce;
    }

    void ExecuteRecoverySwim()
    {
        Vector3 swimDir = activeEscapeDirection.sqrMagnitude > 0.01f
            ? activeEscapeDirection
            : (transform.position - rodTip.position).normalized;
        swimDir.y = 0f;
        if (swimDir.sqrMagnitude < 0.01f) swimDir = transform.forward;
        swimDir.Normalize();

        ApplyDepthAndGroundAvoidance(ref swimDir);
        rb.AddForce(swimDir * IDLE_SWIM_FORCE, ForceMode.Acceleration);
        activeEscapeDirection = swimDir;
    }

    void ExecuteExhaustedDrift()
    {
        Vector3 driftDir = transform.forward;
        ApplyDepthAndGroundAvoidance(ref driftDir);
        rb.AddForce(driftDir * exhaustedSwimForce, ForceMode.Acceleration);
        activeEscapeDirection = driftDir;
    }

    void UpdateRotationAndBalance(bool isLineTaut)
    {
        bool isActivelySwimming = (currentPhase == StrugglePhase.BurstRun ||
                                   currentPhase == StrugglePhase.InitialShockRun ||
                                   currentPhase == StrugglePhase.ZigZag);

        if (!isActivelySwimming && !isHeadSurfaced && rb.linearVelocity.sqrMagnitude < 0.01f) return;

        Vector3 forwardDir;

        if (isHeadSurfaced && rodTip != null)
        {
            forwardDir = (rodTip.position - transform.position).normalized;
        }
        else if (currentPhase == StrugglePhase.Exhausted && isLineTaut && rodTip != null && currentEffectivePullRatio > 0.35f)
        {
            Vector3 dirToRod = (rodTip.position - transform.position).normalized;
            forwardDir = Vector3.Lerp(rb.linearVelocity.normalized, dirToRod, 0.7f * currentEffectivePullRatio).normalized;
        }
        else
        {
            forwardDir = isActivelySwimming ? activeEscapeDirection : rb.linearVelocity.normalized;
        }

        if (forwardDir.sqrMagnitude < 0.001f) forwardDir = transform.forward;

        Quaternion targetRot = Quaternion.LookRotation(forwardDir, Vector3.up);
        Vector3 euler = targetRot.eulerAngles;

        float targetPitch = euler.x > 180f ? euler.x - 360f : euler.x;
        float yawAngle = euler.y;
        float rollAngle = transform.eulerAngles.z > 180f ? transform.eulerAngles.z - 360f : transform.eulerAngles.z;

        if (isHeadSurfaced)
        {
            rollAngle = Mathf.Lerp(rollAngle, 0f, 6f * Time.fixedDeltaTime);
            rb.angularVelocity = Vector3.Lerp(rb.angularVelocity, Vector3.zero, 15f * Time.fixedDeltaTime);
            targetPitch = Mathf.Clamp(targetPitch, -85f, 25f);
        }
        else
        {
            float depth = waterLevel - transform.position.y;
            float surfaceFactor = 0f;

            if (depth < 0.15f && depth > -1f) surfaceFactor = Mathf.InverseLerp(0.15f, 0f, depth);

            if (surfaceFactor > 0f)
            {
                float rollSide = rollAngle >= 0f ? 1f : -1f;
                float targetRoll = 90f * rollSide;
                rollAngle = Mathf.Lerp(rollAngle, targetRoll, surfaceFactor * 4f * Time.fixedDeltaTime);

                float maxDiveAngle = Mathf.Lerp(25f, 15f, surfaceFactor);
                targetPitch = Mathf.Clamp(targetPitch, -25f, maxDiveAngle);
            }
            else
            {
                if (isActivelySwimming)
                {
                    rollAngle = Mathf.Lerp(rollAngle, 0f, 6f * Time.fixedDeltaTime);
                    rb.angularVelocity = Vector3.Lerp(rb.angularVelocity, Vector3.zero, 15f * Time.fixedDeltaTime);
                }

                rollAngle = Mathf.Clamp(rollAngle, -60f, 60f);
                targetPitch = Mathf.Clamp(targetPitch, -20f, 25f);
            }
        }

        smoothedPitchAngle = Mathf.LerpAngle(smoothedPitchAngle, targetPitch, (isHeadSurfaced ? 6.0f : 3.0f) * Time.fixedDeltaTime);

        Quaternion baseTargetRot = Quaternion.Euler(smoothedPitchAngle, yawAngle, rollAngle);
        float turnRate = (isActivelySwimming || isHeadSurfaced) ? 7f : 3f;
        Quaternion smoothRot = Quaternion.Slerp(rb.rotation, baseTargetRot, turnRate * Time.fixedDeltaTime);

        float targetHeadShake = 0f;
        if ((isActivelySwimming || isHeadSurfaced) && activeHeadShakeTimer > 0f)
        {
            targetHeadShake = Mathf.Sin(Time.time * headShakeSpeed) * headShakeIntensity;
        }

        currentHeadShakeAngle = Mathf.Lerp(currentHeadShakeAngle, targetHeadShake, 10f * Time.fixedDeltaTime);
        smoothRot *= Quaternion.Euler(0f, currentHeadShakeAngle, 0f);

        rb.MoveRotation(smoothRot);
    }

    public void ReleaseFish()
    {
        isHooked = false;
        isPullingDrag = false;
        isHeadSurfaced = false;
        currentPhase = StrugglePhase.Idle;

        rb.constraints = initialConstraints;

        SpringJoint hookJoint = GetComponent<SpringJoint>();
        if (hookJoint != null) Destroy(hookJoint);

        if (carpController != null) carpController.enabled = true;
        if (feedingBehavior != null) feedingBehavior.enabled = true;
    }
}

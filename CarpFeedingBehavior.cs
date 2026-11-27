using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(CarpController))]
public class CarpFeedingBehavior : MonoBehaviour
{
    public enum FeedingState { Idle, Diving, Foraging, Recovering }

    [Header("State")]
    public FeedingState currentState = FeedingState.Idle;

    [Header("Physical References")]
    public Transform mouthPoint;

    [Header("Feeding Schedule")]
    public bool feedingEnabled = true;
    public float minFeedingInterval = 10f;
    public float maxFeedingInterval = 30f;
    public float minForagingDuration = 2f;
    public float maxForagingDuration = 5f;

    [Header("Dive & Bottom Approach")]
    public float diveAngle = 40f;
    public float groundApproachDistance = 0.08f;
    public float pitchTurnSpeed = 20f;

    [Header("Foraging Sway")]
    public float swayAngle = 10f;
    public float swaySpeed = 3f;

    private float nextFeedTimer;
    private float foragingEndTime;
    private float lockedYawAngle;
    private float noiseSeed;

    private Rigidbody rb;
    private CarpController carpController;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        carpController = GetComponent<CarpController>();
        nextFeedTimer = Random.Range(minFeedingInterval, maxFeedingInterval);
        noiseSeed = Random.Range(0f, 1000f);
    }

    void FixedUpdate()
    {
        if (!feedingEnabled) return;
        if (transform.position.y > carpController.waterLevel) return;

        switch (currentState)
        {
            case FeedingState.Idle: UpdateIdle(); break;
            case FeedingState.Diving: UpdateDiving(); break;
            case FeedingState.Foraging: UpdateForaging(); break;
            case FeedingState.Recovering: UpdateRecovering(); break;
        }
    }

    void UpdateIdle()
    {
        nextFeedTimer -= Time.fixedDeltaTime;
        if (nextFeedTimer <= 0f)
        {
            if (Physics.Raycast(transform.position, Vector3.down, out _, 4f, carpController.groundLayer))
            {
                carpController.isFeeding = true;
                lockedYawAngle = transform.eulerAngles.y;
                currentState = FeedingState.Diving;
            }
            else
            {
                nextFeedTimer = 2f;
            }
        }
    }

    void UpdateDiving()
    {
        Quaternion targetRot = Quaternion.Euler(diveAngle, lockedYawAngle, 0f);
        rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, targetRot, pitchTurnSpeed * Time.fixedDeltaTime));

        rb.linearVelocity = transform.forward * carpController.swimSpeed;

        Vector3 probeOrigin = mouthPoint != null ? mouthPoint.position : transform.position;
        if (Physics.Raycast(probeOrigin, Vector3.down, out _, groundApproachDistance + 0.15f, carpController.groundLayer))
        {
            currentState = FeedingState.Foraging;
            foragingEndTime = Time.time + Random.Range(minForagingDuration, maxForagingDuration);
        }
    }

    void UpdateForaging()
    {
        float headSway = Mathf.Sin((Time.time + noiseSeed) * swaySpeed) * swayAngle;
        Quaternion targetRot = Quaternion.Euler(diveAngle, lockedYawAngle + headSway, 0f);
        rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, targetRot, pitchTurnSpeed * Time.fixedDeltaTime));

        Vector3 horizontalForward = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
        float foragingSpeed = carpController.swimSpeed * Mathf.Lerp(0.2f, 0.4f, Mathf.PerlinNoise(Time.time * 2f, noiseSeed));
        Vector3 desiredVelocity = horizontalForward * foragingSpeed;

        Vector3 probeOrigin = mouthPoint != null ? mouthPoint.position : transform.position;
        if (Physics.Raycast(probeOrigin + Vector3.up * 0.5f, Vector3.down, out RaycastHit groundHit, 1f, carpController.groundLayer))
        {
            float targetY = groundHit.point.y + groundApproachDistance;
            float deltaY = targetY - probeOrigin.y;
            desiredVelocity.y = deltaY * 3f;
        }

        rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, desiredVelocity, 5f * Time.fixedDeltaTime);

        bool foragingComplete = Time.time > foragingEndTime;
        bool obstacleAhead = Physics.Raycast(transform.position, horizontalForward, 0.6f, carpController.groundLayer);

        if (foragingComplete || obstacleAhead)
        {
            currentState = FeedingState.Recovering;
        }
    }

    void UpdateRecovering()
    {
        Quaternion targetRot = Quaternion.Euler(0f, lockedYawAngle, 0f);
        rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, targetRot, pitchTurnSpeed * Time.fixedDeltaTime));

        Vector3 horizontalForward = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
        Vector3 ascendVelocity = horizontalForward * carpController.swimSpeed;
        ascendVelocity.y = carpController.swimSpeed * 0.3f;

        rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, ascendVelocity, 2f * Time.fixedDeltaTime);

        if (Quaternion.Angle(rb.rotation, targetRot) < 3f)
        {
            carpController.FinishFeeding();
            nextFeedTimer = Random.Range(minFeedingInterval, maxFeedingInterval);
            currentState = FeedingState.Idle;
        }
    }
}

using UnityEngine;
using System.Collections.Generic;

[RequireComponent(typeof(Rigidbody))]
public class CarpController : MonoBehaviour
{
    [HideInInspector] public CarpSchoolManager schoolManager;
    [HideInInspector] public int fishIndex;
    [HideInInspector] public float actualWeight = 1f;

    [Header("Locomotion Settings")]
    public float swimSpeed = 1.5f;
    public float acceleration = 2f;
    [Tooltip("Yaw turn responsiveness (Carp: 3, Slender species: 6-8)")]
    public float turnSpeed = 4f;

    [Header("Environment & Physics")]
    public float waterLevel = 9.83f;

    [Header("Ground Radar & Altitude")]
    public LayerMask groundLayer;
    public float minGroundClearance = 0.15f;
    public float maxGroundClearance = 0.50f;

    private float preferredGroundClearance;
    private float activeGroundClearance;

    [Header("Obstacle Avoidance & Boundaries")]
    public float sensorRange = 3f;
    public float obstacleAvoidanceWeight = 6f;
    [Tooltip("Steering strength back toward the water volume when crossing boundaries")]
    public float boundaryReturnWeight = 8f;

    [Header("3D Collision Repulsion")]
    public float avoidanceRadius = 0.6f;
    public float repulsionForce = 5f;
    public LayerMask fishLayer;

    [HideInInspector] public bool isFeeding = false;

    private Rigidbody rb;
    private Vector3 smoothedTargetDir;
    private float perlinSeedX;
    private float perlinSeedZ;
    private Vector3 smoothedVelocity;
    private float smoothedPitch = 0f;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        if (schoolManager != null) swimSpeed = Random.Range(schoolManager.minSpeed, schoolManager.maxSpeed);
        smoothedTargetDir = transform.forward;

        perlinSeedX = Random.Range(0f, 1000f);
        perlinSeedZ = Random.Range(0f, 1000f);

        preferredGroundClearance = Random.Range(minGroundClearance, maxGroundClearance);
        activeGroundClearance = preferredGroundClearance;
    }

    public void FinishFeeding()
    {
        isFeeding = false;

        Vector3 horizontalForward = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
        smoothedTargetDir = horizontalForward.magnitude > 0.1f ? horizontalForward : transform.forward;

        smoothedVelocity = rb.linearVelocity;
        rb.angularVelocity = Vector3.zero;

        if (Physics.Raycast(transform.position + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 12f, groundLayer))
        {
            float waterDepth = waterLevel - hit.point.y;
            activeGroundClearance = Mathf.Clamp(transform.position.y - hit.point.y, 0.08f, Mathf.Max(0.10f, waterDepth - 0.12f));
        }
        else
        {
            activeGroundClearance = preferredGroundClearance;
        }
    }

    void FixedUpdate()
    {
        if (rb == null) return;

        if (transform.position.y > waterLevel)
        {
            rb.useGravity = true;
            rb.linearDamping = 0.2f;
            smoothedVelocity = rb.linearVelocity;
            return;
        }
        else
        {
            rb.useGravity = false;
            rb.linearDamping = 1f;
        }

        if (isFeeding) return;

        bool groundFound = Physics.Raycast(transform.position + Vector3.up * 5f, Vector3.down, out RaycastHit groundHit, 20f, groundLayer);
        float totalWaterDepth = groundFound ? (waterLevel - groundHit.point.y) : 3f;
        bool isInShallowWater = totalWaterDepth < (preferredGroundClearance + 0.20f);

        Vector3 flockingSteering = CalculateFlockingSteering();
        Vector3 boundarySteering = CalculateBoundarySteering();
        Vector3 obstacleSteering = EvaluateWhiskerSensors();

        perlinSeedX += Time.fixedDeltaTime * 0.2f;
        perlinSeedZ += Time.fixedDeltaTime * 0.2f;
        float noiseX = Mathf.PerlinNoise(perlinSeedX, 0f) - 0.5f;
        float noiseZ = Mathf.PerlinNoise(0f, perlinSeedZ) - 0.5f;
        Vector3 wanderOffset = new Vector3(noiseX, 0f, noiseZ) * 0.4f;

        Vector3 desiredDir = transform.forward + flockingSteering + wanderOffset;

        if (groundFound && totalWaterDepth < 0.65f)
        {
            Vector3 slopeDeepDir = new Vector3(groundHit.normal.x, 0f, groundHit.normal.z);
            if (slopeDeepDir.sqrMagnitude > 0.002f)
            {
                desiredDir = Vector3.Lerp(desiredDir, slopeDeepDir.normalized * boundaryReturnWeight, 0.65f);
            }
        }

        if (boundarySteering.magnitude > 0.1f) desiredDir = boundarySteering * boundaryReturnWeight;
        if (obstacleSteering.magnitude > 0.1f) desiredDir = Vector3.Lerp(desiredDir, obstacleSteering * obstacleAvoidanceWeight, 0.7f);

        desiredDir.y = 0f;
        if (desiredDir.magnitude > 0.01f) desiredDir.Normalize();
        else desiredDir = transform.forward;

        smoothedTargetDir = Vector3.Slerp(smoothedTargetDir, desiredDir, 1.5f * Time.fixedDeltaTime);

        float alignmentDot = Vector3.Dot(transform.forward, smoothedTargetDir);
        float turnSlowdown = Mathf.Lerp(0.4f, 1f, (alignmentDot + 1f) / 2f);
        Vector3 targetVelocity = smoothedTargetDir * (swimSpeed * turnSlowdown);

        activeGroundClearance = Mathf.Lerp(activeGroundClearance, preferredGroundClearance, Time.fixedDeltaTime * 0.3f);

        if (groundFound)
        {
            float organicBob = isInShallowWater ? 0f : (Mathf.Sin(Time.time * 0.5f + perlinSeedX) * 0.03f);
            float maxAllowedHeight = Mathf.Max(0.06f, totalWaterDepth - 0.14f);
            float adjustedClearance = Mathf.Min(activeGroundClearance, maxAllowedHeight);

            float targetY = groundHit.point.y + adjustedClearance + organicBob;
            targetY = Mathf.Min(targetY, waterLevel - 0.12f);

            float deltaY = targetY - transform.position.y;
            float maxUpwardThrust = isInShallowWater ? 0.05f : 0.45f;
            targetVelocity.y = Mathf.Clamp(deltaY * 2.0f, -0.5f, maxUpwardThrust);
        }
        else
        {
            targetVelocity.y = (transform.position.y > waterLevel - 0.2f) ? -0.3f : 0f;
        }

        Collider[] nearbyFish = Physics.OverlapSphere(transform.position, avoidanceRadius, fishLayer);
        Vector3 repulsionVector = Vector3.zero;

        foreach (Collider other in nearbyFish)
        {
            if (other.gameObject != gameObject)
            {
                Vector3 diff = transform.position - other.transform.position;
                float dist = diff.magnitude;
                if (dist > 0f && dist < avoidanceRadius)
                {
                    repulsionVector += diff.normalized * (avoidanceRadius - dist);
                }
            }
        }

        if (isInShallowWater && repulsionVector.y > 0f) repulsionVector.y = 0f;

        targetVelocity += repulsionVector * repulsionForce;

        smoothedVelocity = Vector3.Lerp(smoothedVelocity, targetVelocity, acceleration * 0.8f * Time.fixedDeltaTime);
        rb.linearVelocity = smoothedVelocity;

        ApplyHydrodynamicDamping();

        if (rb.linearVelocity.magnitude > 0.05f)
        {
            Vector3 lookDir = rb.linearVelocity.normalized;
            float maxUpwardPitch = (isInShallowWater || transform.position.y > waterLevel - 0.25f) ? 0f : 0.12f;
            float targetPitchY = Mathf.Clamp(lookDir.y, -0.35f, maxUpwardPitch);

            smoothedPitch = Mathf.Lerp(smoothedPitch, targetPitchY, 3f * Time.fixedDeltaTime);
            lookDir.y = smoothedPitch;

            if (lookDir.sqrMagnitude > 0.001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                rb.angularVelocity = Vector3.zero;
                rb.MoveRotation(Quaternion.Slerp(rb.rotation, targetRot, turnSpeed * Time.fixedDeltaTime));
            }
        }
    }

    void ApplyHydrodynamicDamping()
    {
        Vector3 localVelocity = transform.InverseTransformDirection(rb.linearVelocity);
        localVelocity.x = Mathf.Lerp(localVelocity.x, 0f, 10f * Time.fixedDeltaTime);
        Vector3 correctedVelocity = transform.TransformDirection(localVelocity);
        smoothedVelocity = correctedVelocity;
        rb.linearVelocity = correctedVelocity;
    }

    public Vector3 EvaluateWhiskerSensors()
    {
        Vector3 avoidanceDir = Vector3.zero;
        Vector3 forward = transform.forward;
        Vector3 rightWhisker = Quaternion.Euler(0f, 30f, 0f) * forward;
        Vector3 leftWhisker = Quaternion.Euler(0f, -30f, 0f) * forward;
        RaycastHit hit;

        if (Physics.Raycast(transform.position, forward, out hit, sensorRange, groundLayer) && hit.normal.y < 0.7f)
            avoidanceDir += hit.normal;
        if (Physics.Raycast(transform.position, rightWhisker, out hit, sensorRange * 0.8f, groundLayer) && hit.normal.y < 0.7f)
            avoidanceDir += hit.normal;
        if (Physics.Raycast(transform.position, leftWhisker, out hit, sensorRange * 0.8f, groundLayer) && hit.normal.y < 0.7f)
            avoidanceDir += hit.normal;

        if (avoidanceDir != Vector3.zero) return new Vector3(avoidanceDir.x, 0f, avoidanceDir.z).normalized;
        return Vector3.zero;
    }

    public Vector3 CalculateFlockingSteering()
    {
        if (schoolManager == null) return Vector3.zero;

        List<Transform> neighbors = schoolManager.GetNearbyFish(transform.position, fishIndex);
        if (neighbors.Count == 0) return Vector3.zero;

        Vector3 separation = Vector3.zero;
        Vector3 alignment = Vector3.zero;
        Vector3 cohesion = Vector3.zero;

        foreach (Transform neighbor in neighbors)
        {
            float dist = Vector3.Distance(transform.position, neighbor.position);
            if (dist < schoolManager.separationDistance)
                separation += (transform.position - neighbor.position).normalized / (dist + 0.5f);

            alignment += neighbor.forward;
            cohesion += neighbor.position;
        }

        alignment /= neighbors.Count;
        cohesion = (cohesion / neighbors.Count) - transform.position;

        return (separation.normalized * schoolManager.separationWeight)
             + (alignment.normalized * schoolManager.alignmentWeight)
             + (cohesion.normalized * schoolManager.cohesionWeight);
    }

    public Vector3 CalculateBoundarySteering()
    {
        if (schoolManager == null)
        {
            if (Vector3.Distance(transform.position, Vector3.zero) > 40f)
                return (Vector3.zero - transform.position).normalized;
            return Vector3.zero;
        }

        Vector3 pos = transform.position;
        Vector3 center = schoolManager.schoolCenter;
        Vector3 steer = Vector3.zero;

        if (pos.x > center.x + schoolManager.areaWidthX / 2f) steer.x = -1f;
        else if (pos.x < center.x - schoolManager.areaWidthX / 2f) steer.x = 1f;

        if (pos.z > center.z + schoolManager.areaDepthZ / 2f) steer.z = -1f;
        else if (pos.z < schoolManager.shoreBoundaryZ + 0.5f) steer.z = 1f;

        return steer.normalized;
    }
}

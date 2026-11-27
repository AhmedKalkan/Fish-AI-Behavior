using UnityEngine;

public class ProceduralSwimming : MonoBehaviour
{
    public enum BendAxis { X, Y, Z }

    [Header("Spine Rig (Head to Tail)")]
    public Transform[] spineBones;
    public Transform extraTailBone;

    [Header("Axis Configuration")]
    public BendAxis bendAxis = BendAxis.Z;

    [Header("Out-of-Water Flopping")]
    public float waterLevel = 9.83f;
    [Tooltip("Lateral thrashing amplitude when out of water")]
    public float flopAmplitude = 45f;
    [Tooltip("Spine oscillation speed when out of water")]
    public float flopFrequency = 25f;
    [Tooltip("Wave phase delay along spine while flopping (lower values look stiffer)")]
    public float flopPhaseDelay = 0.2f;

    [Header("Swim Animation")]
    public float waveAmplitude = 20f;
    public float bonePhaseOffset = 1.2f;
    [Range(0f, 1f)] public float tailTipDamping = 0.8f;

    [Tooltip("Minimum tail beat frequency while idling or swimming slowly")]
    public float minTailFrequency = 5f;
    [Tooltip("Maximum tail beat frequency during high-speed bursts")]
    public float maxTailFrequency = 15f;

    public float spineFlexibility = 2.5f;
    public bool invertBendDirection = false;

    private Quaternion[] initialBoneRotations;
    private Quaternion extraTailInitialRotation;

    private Rigidbody bodyRb;
    private float waveTimer = 0f;
    private float previousYawAngle;
    private float smoothedTurnRate = 0f;
    private float flopBlendFactor = 0f;

    void Start()
    {
        bodyRb = GetComponent<Rigidbody>();
        if (bodyRb == null) bodyRb = GetComponentInParent<Rigidbody>();

        initialBoneRotations = new Quaternion[spineBones.Length];
        for (int i = 0; i < spineBones.Length; i++)
        {
            if (spineBones[i] != null)
                initialBoneRotations[i] = spineBones[i].localRotation;
        }

        if (extraTailBone != null)
            extraTailInitialRotation = extraTailBone.localRotation;

        if (bodyRb != null) previousYawAngle = bodyRb.transform.eulerAngles.y;
    }

    void Update()
    {
        if (spineBones == null || spineBones.Length == 0) return;
        if (Time.deltaTime == 0f) return;

        bool isUnderwater = transform.position.y <= waterLevel;
        flopBlendFactor = Mathf.MoveTowards(flopBlendFactor, isUnderwater ? 0f : 1f, 4f * Time.deltaTime);

        float currentYaw = bodyRb.transform.eulerAngles.y;
        float angularSpeed = Mathf.DeltaAngle(previousYawAngle, currentYaw) / Time.deltaTime;
        previousYawAngle = currentYaw;
        smoothedTurnRate = Mathf.Lerp(smoothedTurnRate, angularSpeed, 5f * Time.deltaTime);

        float currentSpeed = bodyRb != null ? bodyRb.linearVelocity.magnitude : 0f;
        float speedFactor = Mathf.Clamp01(currentSpeed / 4f);
        float swimFrequency = Mathf.Lerp(minTailFrequency, maxTailFrequency, speedFactor);

        float activeFrequency = Mathf.Lerp(swimFrequency, flopFrequency, flopBlendFactor);
        waveTimer += Time.deltaTime * activeFrequency;

        float turnBend = (smoothedTurnRate * spineFlexibility * 0.015f) * (1f - flopBlendFactor);
        if (invertBendDirection) turnBend = -turnBend;

        for (int i = 0; i < spineBones.Length; i++)
        {
            if (spineBones[i] == null) continue;

            float tailMultiplier = (i + 1f) / spineBones.Length;
            if (i == spineBones.Length - 1)
                tailMultiplier = Mathf.Lerp(tailMultiplier, tailTipDamping, 0.5f);

            float underwaterWave = Mathf.Sin(waveTimer - (i * bonePhaseOffset)) * waveAmplitude * tailMultiplier;
            float turnOffset = turnBend * (i + 1f);
            float underwaterAngle = underwaterWave - turnOffset;

            float outOfWaterAngle = Mathf.Sin(waveTimer - (i * flopPhaseDelay)) * flopAmplitude * tailMultiplier;
            float finalAngle = Mathf.Lerp(underwaterAngle, outOfWaterAngle, flopBlendFactor);

            ApplyBoneRotation(spineBones[i], initialBoneRotations[i], finalAngle);

            if (i == spineBones.Length - 1 && extraTailBone != null)
            {
                ApplyBoneRotation(extraTailBone, extraTailInitialRotation, finalAngle);
            }
        }
    }

    void ApplyBoneRotation(Transform bone, Quaternion initialRot, float angle)
    {
        Vector3 eulerOffset = Vector3.zero;
        if (bendAxis == BendAxis.X) eulerOffset.x = angle;
        else if (bendAxis == BendAxis.Y) eulerOffset.y = angle;
        else eulerOffset.z = angle;

        bone.localRotation = initialRot * Quaternion.Euler(eulerOffset);
    }
}

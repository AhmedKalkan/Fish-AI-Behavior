using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(CarpController))]
public class CarpBaitHunter : MonoBehaviour
{
    public enum HuntState { Scanning, StrikingBait, Hooked }

    [Header("State")]
    public HuntState currentState = HuntState.Scanning;

    [Header("Physical References")]
    public Transform mouthPoint;

    [Header("Bait Detection & Strike")]
    public float detectionRange = 2f;
    public float strikeSpeed = 3.5f;
    public float swallowDistance = 0.15f;
    public string baitTag = "Bait";

    [Header("Hooked Physics")]
    public float fishMass = 15f;
    public float waterLinearDamping = 3f;
    public float waterAngularDamping = 5f;
    public float airAngularDamping = 1f;

    private Transform targetBait;
    private Rigidbody rb;
    private CarpController carpController;
    private CarpFeedingBehavior feedingBehavior;
    private FishingLine fishingLine;
    private SpringJoint hookJoint;
    private Rigidbody rodTipProxyRb;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        carpController = GetComponent<CarpController>();
        feedingBehavior = GetComponent<CarpFeedingBehavior>();
        fishingLine = Object.FindFirstObjectByType<FishingLine>();
    }

    void Update()
    {
        if (currentState == HuntState.Hooked)
        {
            if (Input.GetKeyDown(KeyCode.R))
            {
                ForceReleaseHook();
                return;
            }

            if (hookJoint != null && fishingLine != null)
            {
                hookJoint.maxDistance = fishingLine.lineLength;
            }

            if (transform.position.y < carpController.waterLevel)
            {
                rb.linearDamping = waterLinearDamping;
                rb.angularDamping = waterAngularDamping;
            }
            else
            {
                rb.linearDamping = 0.1f;
                rb.angularDamping = airAngularDamping;
            }
        }
    }

    void FixedUpdate()
    {
        if (transform.position.y > carpController.waterLevel && currentState != HuntState.Hooked) return;

        switch (currentState)
        {
            case HuntState.Scanning: ScanForBait(); break;
            case HuntState.StrikingBait: ApproachBait(); break;
            case HuntState.Hooked: break;
        }
    }

    void ScanForBait()
    {
        if (fishingLine == null) return;

        Collider[] nearbyColliders = Physics.OverlapSphere(transform.position, detectionRange);
        foreach (Collider col in nearbyColliders)
        {
            if (col.CompareTag(baitTag))
            {
                targetBait = col.transform;
                currentState = HuntState.StrikingBait;
                carpController.isFeeding = true;
                if (feedingBehavior != null) feedingBehavior.enabled = false;
                break;
            }
        }
    }

    void ApproachBait()
    {
        if (targetBait == null || !targetBait.gameObject.activeSelf)
        {
            CancelHunt();
            return;
        }

        Vector3 dirToBait = (targetBait.position - transform.position).normalized;
        Quaternion targetRot = Quaternion.LookRotation(dirToBait);
        rb.MoveRotation(Quaternion.Slerp(rb.rotation, targetRot, 10f * Time.fixedDeltaTime));
        rb.linearVelocity = dirToBait * strikeSpeed;

        Vector3 referencePos = mouthPoint != null ? mouthPoint.position : transform.position;
        if (Vector3.Distance(referencePos, targetBait.position) <= swallowDistance)
        {
            SwallowBaitAndHook();
        }
    }

    void SwallowBaitAndHook()
    {
        currentState = HuntState.Hooked;
        rb.linearVelocity = Vector3.zero;

        // Disable bait visuals/physics and parent it to the mouth so bait-tracking cameras smoothly follow the hooked fish
        if (targetBait != null)
        {
            Collider baitCol = targetBait.GetComponent<Collider>();
            if (baitCol != null) baitCol.enabled = false;

            MeshRenderer baitMesh = targetBait.GetComponent<MeshRenderer>();
            if (baitMesh != null) baitMesh.enabled = false;

            Rigidbody baitRb = targetBait.GetComponent<Rigidbody>();
            if (baitRb != null)
            {
                baitRb.isKinematic = true;
                baitRb.useGravity = false;
            }

            targetBait.SetParent(mouthPoint != null ? mouthPoint : transform);
            targetBait.localPosition = Vector3.zero;
        }

        if (fishingLine != null)
        {
            fishingLine.hasHookedFish = true;
            fishingLine.tautTarget = mouthPoint != null ? mouthPoint : transform;
        }

        rb.useGravity = true;
        rb.isKinematic = false;
        rb.mass = fishMass;

        if (fishingLine != null && fishingLine.rodTip != null)
        {
            if (rodTipProxyRb == null)
            {
                GameObject proxy = new GameObject("RodTipHookProxy");
                proxy.transform.position = fishingLine.rodTip.position;
                proxy.transform.SetParent(fishingLine.rodTip);
                rodTipProxyRb = proxy.AddComponent<Rigidbody>();
                rodTipProxyRb.isKinematic = true;
            }

            hookJoint = gameObject.AddComponent<SpringJoint>();
            hookJoint.connectedBody = rodTipProxyRb;
            hookJoint.autoConfigureConnectedAnchor = false;
            hookJoint.anchor = transform.InverseTransformPoint(mouthPoint != null ? mouthPoint.position : transform.position);
            hookJoint.connectedAnchor = Vector3.zero;
            hookJoint.spring = 500f;
            hookJoint.damper = 30f;
            hookJoint.minDistance = 0f;
            hookJoint.maxDistance = fishingLine.lineLength;
        }
    }

    void ForceReleaseHook()
    {
        CancelHunt();

        if (fishingLine != null)
        {
            fishingLine.hasHookedFish = false;
            fishingLine.showBait = false;
            fishingLine.tautTarget = null;
        }

        if (targetBait != null) Destroy(targetBait.gameObject);

        rb.useGravity = true;
        rb.isKinematic = false;
        rb.linearDamping = 0.5f;
        rb.angularDamping = 0.5f;
    }

    public void CancelHunt()
    {
        currentState = HuntState.Scanning;
        if (hookJoint != null) Destroy(hookJoint);

        carpController.isFeeding = false;
        carpController.FinishFeeding();
        if (feedingBehavior != null) feedingBehavior.enabled = true;
    }
}

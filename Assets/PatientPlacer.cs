using UnityEngine;
using UnityEngine.UI;

public class PatientPlacer : MonoBehaviour
{
    [Header("Meta XR References")]
    public OVRHand rightHand;
    public OVRHand leftHand;
    public OVRSkeleton rightHandSkeleton;

    [Header("Placement")]
    public GameObject previewQuad;
    public GameObject patientPrefab;
    public CompressionTracker compressionTracker;

    [Header("UI")]
    public GameObject instructionCanvas;
    public Text instructionText;

    // state machine
    private enum PlacementState { Aiming, QuadLocked, PatientSpawned, Complete }
    private PlacementState state = PlacementState.Aiming;

    private Vector3 lockedGroundPosition;
    private bool pinchLastFrame = false;
    private bool leftPinchLastFrame = false;
    private Quaternion lockedRotation;

    private float stateSwitchTime = 0f;
    private float pinchCooldown = 0.5f;

    private OVRSkeleton.BoneId tipBone = OVRSkeleton.BoneId.Hand_IndexTip;
    private OVRSkeleton.BoneId knuckleBone = OVRSkeleton.BoneId.Hand_Index1;

    void Start()
    {
        previewQuad.SetActive(false);
        SetInstruction("Point at the ground to place your patient");
    }

    void Update()
    {
        if (state == PlacementState.Complete) return;
        if (!rightHand.IsTracked) return;

        // right hand pinch
        bool isPinching = rightHand.GetFingerIsPinching(OVRHand.HandFinger.Index);
        bool pinchDown = isPinching && !pinchLastFrame;
        pinchLastFrame = isPinching;

        // left hand pinch — only needed for calibration state
        bool leftPinchDown = false;
        if (leftHand != null && leftHand.IsTracked)
        {
            bool leftIsPinching = leftHand.GetFingerIsPinching(OVRHand.HandFinger.Index);
            leftPinchDown = leftIsPinching && !leftPinchLastFrame;
            leftPinchLastFrame = leftIsPinching;
        }

        switch (state)
        {
            case PlacementState.Aiming:
                HandleAiming(pinchDown);
                break;
            case PlacementState.QuadLocked:
                HandleQuadLocked(pinchDown);
                break;
            case PlacementState.PatientSpawned:
                HandlePatientSpawned(leftPinchDown);
                break;
        }
    }

    // --- STATE: AIMING ---
    private void HandleAiming(bool pinchDown)
    {
        Vector3 tipPos, tipDir;
        if (!TryGetIndexTipRay(out tipPos, out tipDir)) return;

        Vector3 groundHit;
        if (!TryHitGround(tipPos, tipDir, out groundHit)) return;

        float headYaw = Camera.main.transform.eulerAngles.y;

        previewQuad.SetActive(true);
        previewQuad.transform.position = groundHit + Vector3.up * 0.01f;
        previewQuad.transform.rotation = Quaternion.Euler(90f, headYaw, 0f);

        if (pinchDown)
        {
            lockedGroundPosition = groundHit;
            lockedRotation = Quaternion.Euler(90f, headYaw, 0f);
            state = PlacementState.QuadLocked;
            stateSwitchTime = Time.time;
            SetInstruction("Place your cushion on the marked spot, then pinch again");
        }
    }

    // --- STATE: QUAD LOCKED ---
    private void HandleQuadLocked(bool pinchDown)
    {
        if (!pinchDown) return;
        if (Time.time - stateSwitchTime < pinchCooldown) return;
        //lockedGroundPosition + Vector3.up * 0.6f + lockedRotation * new Vector3(.3f, -.5f, 0f)
        // spawn patient
        GameObject patient = Instantiate(
            patientPrefab,
            lockedGroundPosition + Vector3.up * -0.05f + lockedRotation * new Vector3(.3f, -.5f, 0f),
            lockedRotation * Quaternion.Euler(-90f, 0f, 0f)
        );

        previewQuad.SetActive(false);

        state = PlacementState.PatientSpawned;
        stateSwitchTime = Time.time;
        SetInstruction("Place cushion on patient's chest, lay right hand flat on it, then pinch with LEFT hand to calibrate");
        Debug.Log("Patient spawned — waiting for left hand calibration pinch");
    }

    // --- STATE: PATIENT SPAWNED ---
    // left hand pinches while right hand is flat on pillow
    private void HandlePatientSpawned(bool leftPinchDown)
    {
        if (!leftPinchDown) return;
        if (Time.time - stateSwitchTime < pinchCooldown) return;

        Vector3 tipPos;
        Vector3 tipDir;
        if (!TryGetIndexTipRay(out tipPos, out tipDir)) return;

        // right hand is flat on pillow — fingertip Y is the real surface height
        compressionTracker.CalibrateFromPosition(tipPos.y);

        state = PlacementState.Complete;
        SetInstruction("Calibrated! Begin compressions");
        Debug.Log($"Chest surface calibrated at Y = {tipPos.y}");

        Invoke(nameof(HideInstruction), 3f);
    }

    // --- HELPERS ---
    private bool TryGetIndexTipRay(out Vector3 position, out Vector3 direction)
    {
        position = Vector3.zero;
        direction = Vector3.down;

        if (rightHandSkeleton == null || rightHandSkeleton.Bones == null) return false;

        Vector3 tipFound = Vector3.zero;
        Vector3 knuckleFound = Vector3.zero;
        bool hasTip = false, hasKnuckle = false;

        foreach (var bone in rightHandSkeleton.Bones)
        {
            if (bone.Id == tipBone) { tipFound = bone.Transform.position; hasTip = true; }
            if (bone.Id == knuckleBone) { knuckleFound = bone.Transform.position; hasKnuckle = true; }
        }

        if (!hasTip) return false;
        position = tipFound;
        if (hasKnuckle)
            direction = (tipFound - knuckleFound).normalized;

        return true;
    }

    private bool TryHitGround(Vector3 origin, Vector3 direction, out Vector3 hitPoint)
    {
        hitPoint = Vector3.zero;
        if (Vector3.Dot(direction, Vector3.down) <= 0) return false;
        float t = -origin.y / direction.y;
        if (t < 0 || t > 3f) return false;
        hitPoint = origin + direction * t;
        return true;
    }

    private void SetInstruction(string message)
    {
        if (instructionCanvas != null) instructionCanvas.SetActive(true);
        if (instructionText != null) instructionText.text = message;
    }

    private void HideInstruction()
    {
        if (instructionCanvas != null) instructionCanvas.SetActive(false);
    }
}
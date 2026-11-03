using UnityEngine;

public class TestManager : MonoBehaviour
{
    [Header("References")]
    public CompressionTracker compressionTracker;
    public OVRHand rightHand;
    public PatientPlacer patientPlacer; // used to recalibrate from the results panel
    public TrainerUI trainerUI;

    [Header("Test")]
    public float testDuration = 60f; // 1 minute
    public float passMark = 80f;

    private enum TestState { WaitingToStart, Running, Complete }
    private TestState state = TestState.WaitingToStart;

    private float timeRemaining;
    private float completedAt;
    private bool readyShown = false;
    private bool pinchLastFrame = false;
    private bool leftPinchLastFrame = false;
    private const float resultsInputDelay = 1f; // ignore pinches while the results appear

    void Start()
    {
        if (trainerUI == null) trainerUI = GetComponent<TrainerUI>();
        if (patientPlacer == null) patientPlacer = FindObjectOfType<PatientPlacer>();
    }

    void Update()
    {
        // track pinch edges every frame so a held pinch never counts twice
        bool pinchDown = PinchDown(rightHand, ref pinchLastFrame);
        bool leftPinchDown = PinchDown(patientPlacer != null ? patientPlacer.leftHand : null, ref leftPinchLastFrame);

        switch (state)
        {
            case TestState.WaitingToStart:
                HandleWaitingToStart(pinchDown);
                break;
            case TestState.Running:
                HandleRunning();
                break;
            case TestState.Complete:
                HandleComplete(pinchDown, leftPinchDown);
                break;
        }
    }

    private static bool PinchDown(OVRHand hand, ref bool lastFrame)
    {
        bool isPinching = hand != null && hand.IsTracked && hand.GetFingerIsPinching(OVRHand.HandFinger.Index);
        bool down = isPinching && !lastFrame;
        lastFrame = isPinching;
        return down;
    }

    private void HandleWaitingToStart(bool pinchDown)
    {
        if (!compressionTracker.isCalibrated) return;

        if (!readyShown)
        {
            trainerUI.ShowReady(testDuration);
            readyShown = true;
            return; // the calibration pinch shouldn't also start the test
        }

        if (pinchDown)
        {
            StartTest();
        }
    }

    private void HandleRunning()
    {
        timeRemaining -= Time.deltaTime;
        trainerUI.SetTimer(timeRemaining, testDuration);

        if (timeRemaining <= 0f)
        {
            EndTest();
        }
    }

    private void HandleComplete(bool pinchDown, bool leftPinchDown)
    {
        if (Time.time - completedAt < resultsInputDelay) return;

        if (pinchDown)
        {
            // try again: back to the ready screen with the same calibration
            state = TestState.WaitingToStart;
            readyShown = false;
        }
        else if (leftPinchDown && patientPlacer != null)
        {
            state = TestState.WaitingToStart;
            readyShown = false;
            patientPlacer.BeginRecalibration();
        }
    }

    private void StartTest()
    {
        state = TestState.Running;
        timeRemaining = testDuration;
        compressionTracker.ResetSession();
        trainerUI.ShowHud();
        trainerUI.SetTimer(timeRemaining, testDuration);
        Debug.Log("Test started");
    }

    private void EndTest()
    {
        state = TestState.Complete;
        completedAt = Time.time;
        trainerUI.ShowResults(BuildResults());
        Debug.Log("Test complete");
    }

    private TrainerUI.Results BuildResults()
    {
        var r = new TrainerUI.Results
        {
            depthScore = compressionTracker.GetDepthAccuracyScore(),
            rateScore = compressionTracker.GetRateAccuracyScore(),
            consistencyScore = compressionTracker.GetConsistencyScore(),
            count = compressionTracker.GetCompressionCount(),
            averageRate = compressionTracker.GetAverageRate(),
            durationSeconds = testDuration,
        };
        r.overall = (r.depthScore + r.rateScore + r.consistencyScore) / 3f;
        foreach (float d in compressionTracker.GetAllDepths()) r.depthsCm.Add(d * 100f);

        string depthRange = $"{compressionTracker.minDepthMeters * 100f:0.#}–{compressionTracker.maxDepthMeters * 100f:0.#} cm";

        if (r.count == 0)
        {
            r.headline = "No compressions detected.";
            r.tips.Add("Keep your right hand in view of the headset while you push.");
            r.tips.Add("If depth never registers, recalibrate with your hand flat on the cushion.");
            return r;
        }

        if (r.depthScore < passMark) r.tips.Add($"Work on depth. Lock your elbows and use your body weight to reach {depthRange}.");
        if (r.rateScore < passMark) r.tips.Add("Work on rate. Follow the on-screen beat to stay between 100 and 120 per minute.");
        if (r.consistencyScore < passMark) r.tips.Add("Work on consistency. Aim for the same depth every push, even as you tire.");

        if (r.tips.Count == 0)
        {
            r.headline = "Passed. Strong, steady compressions.";
            r.tips.Add("Depth, rate and consistency all on target. Keep practising to make it automatic.");
        }
        else
        {
            // name the weakest area
            string weakest = "depth";
            float lowest = r.depthScore;
            if (r.rateScore < lowest) { weakest = "rate"; lowest = r.rateScore; }
            if (r.consistencyScore < lowest) weakest = "consistency";
            r.headline = $"Not yet. Focus on {weakest}.";
        }
        return r;
    }
}

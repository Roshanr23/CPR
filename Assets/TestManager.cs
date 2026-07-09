using UnityEngine;
using TMPro;
using UnityEngine.UI;

public class TestManager : MonoBehaviour
{
    [Header("References")]
    public CompressionTracker compressionTracker;
    public OVRHand rightHand;

    [Header("HUD Elements — hide after test")]
    public TextMeshProUGUI rateText;
    public TextMeshProUGUI feedbackText;
    public Image depthBarFill;

    [Header("Shared")]
    public TextMeshProUGUI timerText; // shows countdown during test, stays on for results

    [Header("Results Elements — show after test")]
    public TextMeshProUGUI resultsText;

    private enum TestState { WaitingToStart, Running, Complete }
    private TestState state = TestState.WaitingToStart;

    private float testDuration = 120f; // 2 minutes
    private float timeRemaining;
    private bool pinchLastFrame = false;

    void Start()
    {
        // hide results at start
        resultsText.gameObject.SetActive(false);
        timerText.text = "Pinch to start test";
    }

    void Update()
    {
        switch (state)
        {
            case TestState.WaitingToStart:
                HandleWaitingToStart();
                break;
            case TestState.Running:
                HandleRunning();
                break;
        }
    }

    private void HandleWaitingToStart()
    {
        if (!compressionTracker.isCalibrated) return;

        bool isPinching = rightHand.GetFingerIsPinching(OVRHand.HandFinger.Index);
        bool pinchDown = isPinching && !pinchLastFrame;
        pinchLastFrame = isPinching;

        if (pinchDown)
        {
            StartTest();
        }
    }

    private void HandleRunning()
    {
        timeRemaining -= Time.deltaTime;
        int minutes = Mathf.FloorToInt(timeRemaining / 60f);
        int seconds = Mathf.FloorToInt(timeRemaining % 60f);
        timerText.text = $"{minutes}:{seconds:00}";

        if (timeRemaining <= 0f)
        {
            EndTest();
        }
    }

    private void StartTest()
    {
        state = TestState.Running;
        timeRemaining = testDuration;
        timerText.text = "2:00";
        Debug.Log("Test started");
    }

    private void EndTest()
    {
        state = TestState.Complete;

        // hide HUD elements
        rateText.gameObject.SetActive(false);
        feedbackText.gameObject.SetActive(false);
        depthBarFill.gameObject.SetActive(false);
        timerText.gameObject.SetActive(false);

        // show results
        resultsText.gameObject.SetActive(true);
        resultsText.text = BuildResultsText();

        Debug.Log("Test complete");
    }

    private string BuildResultsText()
    {
        float depthScore = compressionTracker.GetDepthAccuracyScore();
        float rateScore = compressionTracker.GetRateAccuracyScore();
        float consistencyScore = compressionTracker.GetConsistencyScore();
        float overallScore = (depthScore + rateScore + consistencyScore) / 3f;
        int totalCompressions = compressionTracker.GetCompressionCount();

        string depthGrade = depthScore >= 80f ? "<color=#33CC33>PASS</color>" : "<color=#CC3333>FAIL</color>";
        string rateGrade = rateScore >= 80f ? "<color=#33CC33>PASS</color>" : "<color=#CC3333>FAIL</color>";
        string consistencyGrade = consistencyScore >= 80f ? "<color=#33CC33>PASS</color>" : "<color=#CC3333>FAIL</color>";

        string coaching = "";
        if (depthScore < 80f) coaching += "• Work on compression depth (target 5-6cm)\n";
        if (rateScore < 80f) coaching += "• Work on compression rate (target 100-120 BPM)\n";
        if (consistencyScore < 80f) coaching += "• Work on consistency — keep depth steady\n";
        if (coaching == "") coaching = "Excellent technique!";

        return $"TEST COMPLETE\n\n" +
               $"Total Compressions: {totalCompressions}\n" +
               $"Overall Score: {overallScore:F0}%\n\n" +
               $"Depth Accuracy: {depthScore:F0}% {depthGrade}\n" +
               $"Rate Accuracy: {rateScore:F0}% {rateGrade}\n" +
               $"Consistency: {consistencyScore:F0}% {consistencyGrade}\n\n" +
               $"{coaching}";
    }
}
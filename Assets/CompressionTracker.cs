using UnityEngine;
using System.Collections.Generic;

public class CompressionTracker : MonoBehaviour
{
    [Header("Hand Tracking")]
    public OVRSkeleton rightHandSkeleton;
    private OVRSkeleton.BoneId targetBone = OVRSkeleton.BoneId.Hand_IndexTip;

    [Header("Calibration")]
    public bool isCalibrated = false;
    private float chestSurfaceHeight;

    [Header("Compression Detection")]
    public float minDepthMeters = 0.05f;  // 5cm — keep this
    public float maxDepthMeters = 0.085f; // 8.5cm — raised to match real data
    public float compressionThreshold = 0.015f; // min dip to count as compression

    private bool isDescending = false;
    private float currentPeakDepth = 0f;
    private List<float> compressionDepths = new List<float>();
    private List<float> compressionTimestamps = new List<float>();

    // drift detection
    private int framesSinceLastCompression = 0;
    public int recalibrationPromptThreshold = 300; // ~5 sec at 60fps
    public System.Action onShallowCompression;

    void Update()
{
    if (!isCalibrated) return;

    Vector3 handPos;
    if (!TryGetBonePosition(out handPos))
    {
        Debug.Log($"Tracking lost — isDescending: {isDescending}, peakDepth: {currentPeakDepth * 100f:F1}cm");
        if (isDescending && currentPeakDepth > 0f)
        {
            RegisterCompression(currentPeakDepth);
            isDescending = false;
            currentPeakDepth = 0f;
            framesSinceLastCompression = 0;
        }
        return;
    }

    float depthBelowSurface = chestSurfaceHeight - handPos.y;
    Debug.Log($"Depth: {depthBelowSurface * 100f:F1}cm");
    TrackCompressionCycle(depthBelowSurface);
    CheckForDrift(depthBelowSurface);
}

    // --- BONE LOOKUP ---
    private bool TryGetBonePosition(out Vector3 position)
    {
        position = Vector3.zero;
        if (rightHandSkeleton == null || rightHandSkeleton.Bones == null) return false;

        foreach (var bone in rightHandSkeleton.Bones)
        {
            if (bone.Id == targetBone)
            {
                position = bone.Transform.position;
                return true;
            }
        }
        return false;
    }

    // --- CALIBRATION ---
    public void CalibrateFromPosition(float surfaceY)
    {
        chestSurfaceHeight = surfaceY;
        isCalibrated = true;
        compressionDepths.Clear();
        compressionTimestamps.Clear();
        framesSinceLastCompression = 0;
        Debug.Log($"Chest surface calibrated at Y = {chestSurfaceHeight}");
    }

    // clears recorded compressions but keeps the calibration, e.g. at the start of a test
    public void ResetSession()
    {
        compressionDepths.Clear();
        compressionTimestamps.Clear();
        isDescending = false;
        currentPeakDepth = 0f;
        framesSinceLastCompression = 0;
    }

    // --- COMPRESSION DETECTION ---
    private void TrackCompressionCycle(float depth)
{
    if (depth > compressionThreshold)
    {
        isDescending = true;
        if (depth > currentPeakDepth)
            currentPeakDepth = depth;
    }
    else if (isDescending && depth <= 0.02f)
    {
        Debug.Log($"Completing compression — peak: {currentPeakDepth * 100f:F1}cm");
        RegisterCompression(currentPeakDepth);
        isDescending = false;
        currentPeakDepth = 0f;
        framesSinceLastCompression = 0;
    }
    else
    {
        // catch everything else
        Debug.Log($"Neither condition met — depth: {depth * 100f:F1}cm, isDescending: {isDescending}");
    }
}

    private void RegisterCompression(float peakDepth)
{
    compressionDepths.Add(peakDepth);
    compressionTimestamps.Add(Time.time);
    Debug.Log($"Compression registered — depth: {peakDepth * 100f:F1}cm, rate: {GetCurrentRate():F0} BPM");

    // fire shallow warning if under minimum depth
    if (peakDepth < minDepthMeters)
    {
        onShallowCompression?.Invoke();
    }
}

    // --- METRICS ---
    public float GetLastCompressionDepth()
    {
        return compressionDepths.Count > 0 ? compressionDepths[compressionDepths.Count - 1] : 0f;
    }

    public bool IsLastDepthInRange()
    {
        float d = GetLastCompressionDepth();
        return d >= minDepthMeters && d <= maxDepthMeters;
    }

    public float GetCurrentRate()
    {
        int n = Mathf.Min(10, compressionTimestamps.Count);
        if (n < 2) return 0f;

        float totalTime = compressionTimestamps[compressionTimestamps.Count - 1] -
                          compressionTimestamps[compressionTimestamps.Count - n];
        float avgInterval = totalTime / (n - 1);
        return avgInterval > 0 ? 60f / avgInterval : 0f;
    }

    public float GetAverageDepth()
    {
        if (compressionDepths.Count == 0) return 0f;
        float sum = 0f;
        foreach (float d in compressionDepths) sum += d;
        return sum / compressionDepths.Count;
    }

    // rate across the whole session rather than the last few compressions
    public float GetAverageRate()
    {
        int n = compressionTimestamps.Count;
        if (n < 2) return 0f;
        float totalTime = compressionTimestamps[n - 1] - compressionTimestamps[0];
        return totalTime > 0 ? 60f * (n - 1) / totalTime : 0f;
    }

    public int GetCompressionCount() => compressionDepths.Count;
    public List<float> GetAllDepths() => compressionDepths;
    public List<float> GetAllTimestamps() => compressionTimestamps;

    // --- DRIFT DETECTION ---
    private void CheckForDrift(float depth)
    {
        framesSinceLastCompression++;
        if (framesSinceLastCompression > recalibrationPromptThreshold && isCalibrated)
        {
            OnPossibleDrift();
            framesSinceLastCompression = 0;
        }
    }

    private void OnPossibleDrift()
    {
        Debug.LogWarning("No valid compressions detected — consider recalibrating");
    }

    // --- SCORING ---
    public float GetDepthAccuracyScore()
    {
        if (compressionDepths.Count == 0) return 0f;
        int inRange = 0;
        foreach (float d in compressionDepths)
            if (d >= minDepthMeters && d <= maxDepthMeters) inRange++;
        return (float)inRange / compressionDepths.Count * 100f;
    }

    public float GetRateAccuracyScore(float targetMin = 95f, float targetMax = 125f)
    {
        if (compressionTimestamps.Count < 2) return 0f;
        int validIntervals = 0;
        int totalIntervals = compressionTimestamps.Count - 1;

        for (int i = 1; i < compressionTimestamps.Count; i++)
        {
            float interval = compressionTimestamps[i] - compressionTimestamps[i - 1];
            float instantRate = interval > 0 ? 60f / interval : 0f;
            if (instantRate >= targetMin && instantRate <= targetMax)
                validIntervals++;
        }
        return (float)validIntervals / totalIntervals * 100f;
    }

    public float GetConsistencyScore()
    {
        if (compressionDepths.Count < 2) return 0f;

        float mean = 0f;
        foreach (float d in compressionDepths) mean += d;
        mean /= compressionDepths.Count;

        float variance = 0f;
        foreach (float d in compressionDepths) variance += (d - mean) * (d - mean);
        variance /= compressionDepths.Count;
        float stdDev = Mathf.Sqrt(variance);

        float score = 100f - (stdDev / 0.04f * 100f); // changed 0.02f to 0.04f
        return Mathf.Clamp(score, 0f, 100f);
    }
}
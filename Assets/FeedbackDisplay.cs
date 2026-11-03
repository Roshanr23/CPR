using UnityEngine;
using Tone = UIKit.Tone;
using IconKind = UIKit.IconKind;

// Turns live compression metrics into the coaching state shown on the HUD.
public class FeedbackDisplay : MonoBehaviour
{
    [Header("References")]
    public CompressionTracker compressionTracker;
    public TrainerUI trainerUI;

    [Header("Rate target (per min)")]
    public float minRate = 100f;
    public float maxRate = 120f;

    // depth targets come from the tracker so the HUD matches what gets scored
    private float MinDepth => compressionTracker.minDepthMeters;
    private float MaxDepth => compressionTracker.maxDepthMeters;

    // shallow warning
    private bool isShallowWarningActive = false;
    private float shallowWarningTimer = 0f;
    private float shallowWarningDuration = 1.5f;

    void Start()
    {
        if (trainerUI == null) trainerUI = GetComponent<TrainerUI>();
        trainerUI.SetTargets(MinDepth * 100f, MaxDepth * 100f, minRate, maxRate);
        compressionTracker.onShallowCompression += TriggerShallowWarning;
    }

    void OnDestroy()
    {
        compressionTracker.onShallowCompression -= TriggerShallowWarning;
    }

    private void TriggerShallowWarning()
    {
        isShallowWarningActive = true;
        shallowWarningTimer = shallowWarningDuration;
    }

    void Update()
    {
        if (!compressionTracker.isCalibrated || !trainerUI.IsHudVisible) return;

        if (isShallowWarningActive)
        {
            shallowWarningTimer -= Time.deltaTime;
            if (shallowWarningTimer <= 0f) isShallowWarningActive = false;
        }

        trainerUI.SetHud(BuildHudState());
    }

    private TrainerUI.HudState BuildHudState()
    {
        float depth = compressionTracker.GetLastCompressionDepth();
        float rate = compressionTracker.GetCurrentRate();
        float depthCm = depth * 100f;

        var s = new TrainerUI.HudState
        {
            depthCm = depthCm,
            rate = rate,
            count = compressionTracker.GetCompressionCount(),
            depthOnTargetPct = compressionTracker.GetDepthAccuracyScore(),
            averageDepthCm = compressionTracker.GetAverageDepth() * 100f,
            depthTone = depth <= 0f ? Tone.Neutral : depth < MinDepth ? Tone.Low : depth > MaxDepth ? Tone.High : Tone.Good,
            rateTone = rate <= 0f ? Tone.Neutral : rate < minRate ? Tone.Low : rate > maxRate ? Tone.High : Tone.Good,
        };

        string depthTarget = $"Aim for {MinDepth * 100f:0.#} to {MaxDepth * 100f:0.#} cm.";
        string rateTarget = $"Match the beat at {trainerUI.metronomeBpm:F0}.";

        // shallow warning overrides everything else
        if (isShallowWarningActive || (depth > 0f && depth < MinDepth))
        {
            Set(ref s, "Press deeper", $"Last push {depthCm:F1} cm. {depthTarget}", Tone.Low, IconKind.ArrowDown);
            s.emphasize = isShallowWarningActive;
        }
        else if (depth <= 0f)
            Set(ref s, "Begin compressions", "Heel of hand on the centre of the chest. Push hard and fast.", Tone.Neutral, IconKind.PushDown);
        else if (depth > MaxDepth)
            Set(ref s, "Ease off a little", $"Last push {depthCm:F1} cm. {depthTarget}", Tone.High, IconKind.ArrowUp);
        else if (rate <= 0f)
            Set(ref s, "Good depth", "Keep going to set your rhythm.", Tone.Good, IconKind.Check);
        else if (rate < minRate)
            Set(ref s, "Speed up", $"{rate:F0} per minute. {rateTarget}", Tone.Low, IconKind.Gauge);
        else if (rate > maxRate)
            Set(ref s, "Slow down", $"{rate:F0} per minute. {rateTarget}", Tone.High, IconKind.Gauge);
        else
            Set(ref s, "Great technique", "Depth and rate both on target. Keep this rhythm.", Tone.Good, IconKind.Check);

        return s;
    }

    private static void Set(ref TrainerUI.HudState s, string cue, string detail, Tone tone, IconKind icon)
    {
        s.cue = cue;
        s.detail = detail;
        s.cueTone = tone;
        s.icon = icon;
    }
}

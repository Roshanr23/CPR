using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class FeedbackDisplay : MonoBehaviour
{
    [Header("References")]
    public CompressionTracker compressionTracker;

    [Header("Depth Bar")]
    public Image depthBarFill;
    public float maxDisplayDepth = 0.15f;

    [Header("Text")]
    public TextMeshProUGUI rateText;
    public TextMeshProUGUI depthText;
    public TextMeshProUGUI feedbackText;

    // AHA targets
    private float minDepth = 0.05f;
    private float maxDepth = 0.085f;
    private float minRate = 100f;
    private float maxRate = 120f;

    // colors
    private Color colorGood = new Color(0.2f, 0.8f, 0.2f);
    private Color colorBad = new Color(0.9f, 0.2f, 0.2f);
    private Color colorWarning = new Color(0.9f, 0.7f, 0.1f);

    // shallow warning
    private bool isShallowWarningActive = false;
    private float shallowWarningTimer = 0f;
    private float shallowWarningDuration = 1.5f;

    void Start()
    {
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
        if (!compressionTracker.isCalibrated) return;

        // shallow warning overrides everything else
        if (isShallowWarningActive)
        {
            shallowWarningTimer -= Time.deltaTime;

            // blink at 4hz
            bool blinkOn = Mathf.Sin(Time.time * 25f) > 0;
            feedbackText.text = "Press deeper!";
            feedbackText.color = blinkOn ? colorBad : Color.clear;

            // still update depth bar and rate during warning
            UpdateDepthDisplay();
            UpdateRateDisplay();

            if (shallowWarningTimer <= 0f)
            {
                isShallowWarningActive = false;
                feedbackText.color = Color.white;
            }
            return;
        }

        UpdateDepthDisplay();
        UpdateRateDisplay();
        UpdateFeedbackText();
    }

    private void UpdateDepthDisplay()
    {
        float depth = compressionTracker.GetLastCompressionDepth();

        if (depthBarFill != null)
        {
            depthBarFill.fillAmount = Mathf.Clamp01(depth / maxDisplayDepth);

            if (depth < minDepth)
                depthBarFill.color = colorWarning;
            else if (depth > maxDepth)
                depthBarFill.color = colorBad;
            else
                depthBarFill.color = colorGood;
        }

        if (depthText != null)
        {
            depthText.text = $"Depth: {depth * 100f:F1}cm";
            depthText.color = (depth >= minDepth && depth <= maxDepth) ? colorGood : colorBad;
        }
    }

    private void UpdateRateDisplay()
    {
        float rate = compressionTracker.GetCurrentRate();

        if (rateText != null)
        {
            rateText.text = rate > 0 ? $"Rate: {rate:F0} BPM" : "Rate: --";
            rateText.color = (rate >= minRate && rate <= maxRate) ? colorGood : colorBad;
        }
    }

    private void UpdateFeedbackText()
    {
        if (feedbackText == null) return;

        float depth = compressionTracker.GetLastCompressionDepth();
        float rate = compressionTracker.GetCurrentRate();

        bool depthOk = depth >= minDepth && depth <= maxDepth;
        bool rateOk = rate >= minRate && rate <= maxRate;

        if (depth == 0 && rate == 0)
        {
            feedbackText.text = "Begin compressions";
            feedbackText.color = Color.white;
            return;
        }

        if (depthOk && rateOk)
        {
            feedbackText.text = "Great technique!";
            feedbackText.color = colorGood;
        }
        else if (depth < minDepth)
        {
            feedbackText.text = "Press deeper";
            feedbackText.color = colorWarning;
        }
        else if (depth > maxDepth)
        {
            feedbackText.text = "Too deep";
            feedbackText.color = colorBad;
        }
        else if (rate < minRate)
        {
            feedbackText.text = "Speed up";
            feedbackText.color = colorWarning;
        }
        else if (rate > maxRate)
        {
            feedbackText.text = "Slow down";
            feedbackText.color = colorBad;
        }
    }
}
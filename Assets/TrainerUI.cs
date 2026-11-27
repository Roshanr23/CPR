using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;
using Tone = UIKit.Tone;
using IconKind = UIKit.IconKind;

// Builds and drives the three trainer panels (setup, live HUD, results) on this world-space canvas.
// Game logic lives in PatientPlacer / FeedbackDisplay / TestManager; they push state in here.
[RequireComponent(typeof(Canvas))]
public class TrainerUI : MonoBehaviour
{
    [Header("Placement")]
    public float panelWidthMeters = 0.36f; // physical width of the 1120-unit HUD panel
    public float distanceMeters = 0.55f;   // how far in front of the head the panels float
    public float panelOpacity = 0.94f;     // lets a hint of passthrough show behind the panels

    [Header("Metronome")]
    public float metronomeBpm = 110f;

    public struct HudState
    {
        public float depthCm;
        public Tone depthTone;
        public float rate;
        public Tone rateTone;
        public string cue;
        public string detail;
        public Tone cueTone;
        public IconKind icon;
        public int count;
        public float depthOnTargetPct;
        public float averageDepthCm;
        public bool emphasize; // pulses the cue, e.g. right after a shallow push
    }

    public class Results
    {
        public float overall, depthScore, rateScore, consistencyScore;
        public int count;
        public float averageRate;
        public float durationSeconds;
        public string headline;
        public List<string> tips = new List<string>();
        public List<float> depthsCm = new List<float>();
    }

    public bool IsHudVisible => hudRoot != null && hudRoot.gameObject.activeSelf;

    private const float HudWidth = 1120f;
    private const float DepthScaleCm = 10f;
    private const float RateScaleMin = 60f, RateScaleMax = 160f;
    private const float PassMark = 80f;

    private float minDepthCm = 5f, maxDepthCm = 8.5f;
    private float minRate = 100f, maxRate = 120f;
    private bool built;

    // setup
    private RectTransform setupRoot;
    private readonly List<StepRow> stepRows = new List<StepRow>();
    private TextMeshProUGUI setupStepLabel, setupText, gestureTitle, gestureHint;

    private class StepRow
    {
        public Image rowBg, ring, dot, check;
        public TextMeshProUGUI number, title;
    }

    // hud
    private RectTransform hudRoot;
    private Image timerRing, beatDot, depthBand, depthFill, cueBorder, cueDisc, cueIcon, rateBand, rateMarker;
    private RectTransform depthTrack, rateTrack;
    private TextMeshProUGUI timerText, depthValue, depthMinLabel, depthMaxLabel, cueText, detailText, rateValue;
    private TextMeshProUGUI rateMinLabel, rateMaxLabel, countValue, onTargetValue, avgDepthValue;
    private bool hudEmphasize;

    // results
    private RectTransform resultsRoot, barsRoot;
    private Image scoreRing, chartBand;
    private TextMeshProUGUI scoreText, resultsCaption, headlineText, summaryText, chartAxis, chartAxisEnd, tipsText;
    private readonly List<MetricCard> metricCards = new List<MetricCard>();

    private class MetricCard
    {
        public TextMeshProUGUI score, badge, target;
        public Image badgeBg, fill;
    }

    void Awake()
    {
        Build();
    }

    void Update()
    {
        if (!IsHudVisible) return;

        // metronome: quick swell on each beat, then settle
        float phase = (Time.time * metronomeBpm / 60f) % 1f;
        float swell = Mathf.Exp(-phase * 7f);
        beatDot.rectTransform.localScale = Vector3.one * (1f + 0.6f * swell);

        float pulse = hudEmphasize ? 1f + 0.08f * Mathf.Abs(Mathf.Sin(Time.time * 10f)) : 1f;
        cueDisc.rectTransform.localScale = Vector3.one * pulse;
    }

    // --- PUBLIC API ---
    public void SetTargets(float minDepthCm, float maxDepthCm, float minRate, float maxRate)
    {
        Build();
        this.minDepthCm = minDepthCm;
        this.maxDepthCm = maxDepthCm;
        this.minRate = minRate;
        this.maxRate = maxRate;
        LayoutTargets();
    }

    public void ShowSetupStep(int step)
    {
        Build();
        step = Mathf.Clamp(step, 1, SetupSteps.Length);
        ShowOnly(setupRoot);

        for (int i = 0; i < stepRows.Count; i++)
        {
            var row = stepRows[i];
            int n = i + 1;
            bool done = n < step, active = n == step;

            row.rowBg.enabled = active;
            row.ring.color = done ? UIKit.Good : active ? UIKit.Text : UIKit.LineStrong;
            row.dot.color = done ? UIKit.Good : active ? UIKit.Text : UIKit.Panel;
            row.check.enabled = done;
            row.number.enabled = !done;
            row.number.color = active ? UIKit.Panel : UIKit.Muted;
            row.title.color = active ? UIKit.Text : done ? UIKit.TextSoft : UIKit.Muted;
            row.title.fontStyle = active ? FontStyles.Bold : FontStyles.Normal;
        }

        var s = SetupSteps[step - 1];
        setupStepLabel.text = $"Step {step} of {SetupSteps.Length}";
        setupText.text = $"<size=40><b>{s.heading}</b></size>\n<size=16> </size>\n{s.body}";
        gestureTitle.text = s.gesture;
        gestureHint.text = s.gestureHint;
    }

    // step 4 lives here too, but its copy depends on the test length
    public void ShowReady(float testSeconds)
    {
        ShowSetupStep(4);
        setupText.text = $"<size=40><b>Calibrated. You have {testSeconds:F0} seconds.</b></size>\n<size=16> </size>\n" +
                         "Kneel, lock your elbows and push with the heel of your hand. Coaching appears as you go.";
    }

    public void ShowHud()
    {
        Build();
        ShowOnly(hudRoot);
    }

    public void SetTimer(float remaining, float total)
    {
        remaining = Mathf.Max(0f, remaining);
        timerRing.fillAmount = total > 0f ? remaining / total : 0f;
        int secs = Mathf.CeilToInt(remaining);
        timerText.text = $"{secs / 60}:{secs % 60:00}";
    }

    public void SetHud(HudState s)
    {
        Color depthColor = UIKit.ToneColor(s.depthTone);
        Color rateColor = UIKit.ToneColor(s.rateTone);
        Color cueColor = UIKit.ToneColor(s.cueTone);

        float fillH = depthTrack.rect.height * Mathf.Clamp01(s.depthCm / DepthScaleCm);
        depthFill.rectTransform.sizeDelta = new Vector2(depthFill.rectTransform.sizeDelta.x, fillH);
        depthFill.color = depthColor;
        depthValue.text = s.depthCm > 0f ? $"{s.depthCm:F1}<size=20><color={UIKit.ToHex(UIKit.Muted)}> cm</color></size>" : "--";
        depthValue.color = depthColor;

        cueBorder.color = cueColor;
        cueDisc.color = cueColor;
        cueIcon.sprite = UIKit.IconSprite(s.icon);
        cueText.text = s.cue;
        cueText.color = cueColor;
        detailText.text = s.detail;
        hudEmphasize = s.emphasize;

        bool hasRate = s.rate > 0f;
        rateValue.text = hasRate ? $"{s.rate:F0}<size=18><color={UIKit.ToHex(UIKit.Muted)}> per min</color></size>" : "--";
        rateValue.color = rateColor;
        rateMarker.enabled = hasRate;
        rateMarker.color = rateColor;
        float t = Mathf.InverseLerp(RateScaleMin, RateScaleMax, s.rate);
        rateMarker.rectTransform.anchoredPosition = new Vector2(rateTrack.anchoredPosition.x + rateTrack.rect.width * t - 4f,
            rateMarker.rectTransform.anchoredPosition.y);

        countValue.text = s.count.ToString();
        onTargetValue.text = s.count > 0 ? $"{s.depthOnTargetPct:F0}%" : "--";
        avgDepthValue.text = s.count > 0 ? $"{s.averageDepthCm:F1} cm" : "--";
    }

    public void ShowResults(Results r)
    {
        Build();
        ShowOnly(resultsRoot);

        Color overallColor = r.overall >= PassMark ? UIKit.Good : UIKit.Low;
        scoreRing.fillAmount = Mathf.Clamp01(r.overall / 100f);
        scoreRing.color = overallColor;
        scoreText.text = $"{r.overall:F0}\n<size=15><color={UIKit.ToHex(UIKit.Muted)}>overall</color></size>";

        resultsCaption.text = $"TEST COMPLETE · {r.durationSeconds:F0} S";
        headlineText.text = r.headline;
        summaryText.text = r.averageRate > 0f
            ? $"{r.count} compressions · average {r.averageRate:F0} per min"
            : $"{r.count} compressions";

        SetMetric(metricCards[0], r.depthScore);
        SetMetric(metricCards[1], r.rateScore);
        SetMetric(metricCards[2], r.consistencyScore);
        metricCards[0].target.text = $"Pushes at {minDepthCm:0.#}–{maxDepthCm:0.#} cm";
        metricCards[1].target.text = $"Beats at {minRate:F0}–{maxRate:F0} per min";

        BuildBars(r.depthsCm);
        chartAxis.text = $"Target band {minDepthCm:0.#}–{maxDepthCm:0.#} cm";
        chartAxisEnd.text = $"{r.durationSeconds:F0} s";

        var tips = new System.Text.StringBuilder();
        string bullet = $"<color={UIKit.ToHex(UIKit.Low)}>•</color>  ";
        foreach (var tip in r.tips)
        {
            if (tips.Length > 0) tips.Append("\n<size=10> </size>\n");
            tips.Append(bullet).Append(tip);
        }
        tipsText.text = tips.ToString();
    }

    // --- BUILD ---
    private void Build()
    {
        if (built) return;
        built = true;

        // the scene's original flat panel is replaced by these
        var legacy = transform.Find("Panel");
        if (legacy != null) legacy.gameObject.SetActive(false);

        var canvasRect = (RectTransform)transform;
        canvasRect.sizeDelta = new Vector2(HudWidth, 760f);
        canvasRect.localScale = Vector3.one * (panelWidthMeters / HudWidth);
        var pos = canvasRect.localPosition;
        canvasRect.localPosition = new Vector3(pos.x, pos.y, distanceMeters);
        // face the camera: a canvas is read from its -Z side, so any yaw here shows it mirrored
        canvasRect.localRotation = Quaternion.identity;

        BuildSetup();
        BuildHud();
        BuildResults();
        LayoutTargets();
        ShowOnly(null);
    }

    private RectTransform PanelRoot(string name, float w, float h)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(transform, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(w, h);
        UIKit.FillBox(rt, "Background", UIKit.WithAlpha(UIKit.Panel, panelOpacity), 28);
        return rt;
    }

    private void ShowOnly(RectTransform root)
    {
        setupRoot.gameObject.SetActive(root == setupRoot);
        hudRoot.gameObject.SetActive(root == hudRoot);
        resultsRoot.gameObject.SetActive(root == resultsRoot);
    }

    private struct SetupStep
    {
        public string title, heading, body, gesture, gestureHint;
        public SetupStep(string title, string heading, string body, string gesture, string gestureHint)
        {
            this.title = title; this.heading = heading; this.body = body;
            this.gesture = gesture; this.gestureHint = gestureHint;
        }
    }

    private static readonly SetupStep[] SetupSteps =
    {
        new SetupStep("Place patient", "Point at an open patch of floor",
            "A marker follows your right index finger. Leave room to kneel beside it.",
            "Pinch right hand", "to drop the marker here"),
        new SetupStep("Position cushion", "Put your cushion on the marker",
            "The cushion stands in for the chest. Line it up with the outline on the floor.",
            "Pinch right hand", "when the cushion is in place"),
        new SetupStep("Calibrate", "Rest your right hand flat on the cushion",
            "Keep it still and relaxed. This sets the chest surface, so depth is measured from here.",
            "Pinch LEFT hand", "while your right hand stays flat"),
        new SetupStep("Start test", "Calibrated. Ready when you are.",
            "Kneel, lock your elbows and push with the heel of your hand.",
            "Pinch right hand", "to start the timer"),
    };

    private void BuildSetup()
    {
        setupRoot = PanelRoot("SetupPanel", 960f, 600f);
        var p = setupRoot;

        UIKit.Caption(p, "Caption", 56, 40, 240, "Setup");
        for (int i = 0; i < SetupSteps.Length; i++)
        {
            float y = 86 + i * 68;
            var row = new StepRow();
            row.rowBg = UIKit.Box(p, $"Step{i + 1}", 40, y, 270, 60, UIKit.Surface, 16);
            row.ring = UIKit.Disc(p, "Ring", 76, y + 30, 40, UIKit.LineStrong);
            row.dot = UIKit.Disc(p, "Dot", 76, y + 30, 35, UIKit.Panel);
            row.check = UIKit.Icon(p, "Check", 64, y + 18, 24, UIKit.IconSprite(IconKind.Check), UIKit.Panel);
            row.number = UIKit.Label(p, "Number", 56, y + 10, 40, 40, (i + 1).ToString(), 18, UIKit.Muted,
                FontStyles.Bold, TextAlignmentOptions.Center);
            row.title = UIKit.Label(p, "Title", 112, y + 10, 190, 40, SetupSteps[i].title, 20, UIKit.Muted,
                FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
            stepRows.Add(row);
        }

        var card = UIKit.Box(p, "Card", 350, 40, 570, 520, UIKit.Surface, 24).transform;
        setupStepLabel = UIKit.Label(card, "StepLabel", 36, 36, 498, 24, "", 18, UIKit.Good, FontStyles.Bold);
        setupText = UIKit.Label(card, "Text", 36, 72, 498, 290, "", 22, UIKit.TextSoft, wrap: true);
        setupText.lineSpacing = 8f;

        var gesture = UIKit.Box(card, "Gesture", 36, 380, 498, 104, UIKit.Panel, 18).transform;
        UIKit.Disc(gesture, "GestureDisc", 54, 52, 64, UIKit.Good);
        UIKit.Icon(gesture, "GestureIcon", 37, 35, 34, UIKit.IconSprite(IconKind.Pinch), UIKit.Panel);
        gestureTitle = UIKit.Label(gesture, "GestureTitle", 106, 22, 370, 32, "", 24, UIKit.Text, FontStyles.Bold);
        gestureHint = UIKit.Label(gesture, "GestureHint", 106, 58, 370, 24, "", 18, UIKit.Muted);
    }

    private void BuildHud()
    {
        hudRoot = PanelRoot("HudPanel", HudWidth, 600f);
        var p = hudRoot;

        // header
        UIKit.Disc(p, "LiveDot", 46, 78, 12, UIKit.High);
        UIKit.Label(p, "Title", 66, 62, 600, 32,
            $"<b>Compression test</b>  <color={UIKit.ToHex(UIKit.Muted)}>· Adult, hands only</color>", 22, UIKit.Text);

        var beat = UIKit.Box(p, "Beat", 680, 56, 300, 44, UIKit.Surface, 22).transform;
        beatDot = UIKit.Disc(beat, "BeatDot", 24, 22, 12, UIKit.Good);
        UIKit.Label(beat, "BeatLabel", 42, 0, 250, 44, $"Follow the beat · {metronomeBpm:F0}/min", 18, UIKit.TextSoft,
            align: TextAlignmentOptions.MidlineLeft);

        var track = UIKit.Ring(p, "TimerTrack", 996, 36, 84, 7, UIKit.Line);
        track.type = Image.Type.Simple;
        timerRing = UIKit.Ring(p, "TimerRing", 996, 36, 84, 7, UIKit.Text);
        timerText = UIKit.Label(p, "TimerText", 996, 36, 84, 84, "1:00", 22, UIKit.Text, FontStyles.Bold,
            TextAlignmentOptions.Center);

        // depth column
        UIKit.Caption(p, "DepthCaption", 40, 148, 190, "Depth");
        depthTrack = UIKit.Box(p, "DepthTrack", 40, 184, 84, 300, UIKit.Surface, 16).rectTransform;
        depthBand = UIKit.Box(depthTrack, "DepthBand", 0, 0, 84, 30, UIKit.WithAlpha(UIKit.Good, 0.2f), 0);
        var fillRt = UIKit.Rect(depthTrack, "DepthFill", 0, 0, 0, 0);
        fillRt.anchorMin = new Vector2(0f, 0f);
        fillRt.anchorMax = new Vector2(1f, 0f);
        fillRt.pivot = new Vector2(0.5f, 0f);
        fillRt.anchoredPosition = Vector2.zero;
        fillRt.sizeDelta = new Vector2(-20f, 0f);
        depthFill = fillRt.gameObject.AddComponent<Image>();
        depthFill.raycastTarget = false;
        depthFill.sprite = UIKit.RoundedSprite(10);
        depthFill.type = Image.Type.Sliced;

        UIKit.Label(p, "Depth10", 138, 184, 90, 22, "10 cm", 16, UIKit.Muted);
        UIKit.Label(p, "Depth0", 138, 462, 90, 22, "0", 16, UIKit.Muted);
        depthMaxLabel = UIKit.Label(p, "DepthMax", 138, 0, 90, 22, "", 16, UIKit.Good, FontStyles.Bold);
        depthMinLabel = UIKit.Label(p, "DepthMin", 138, 0, 90, 22, "", 16, UIKit.Good, FontStyles.Bold);
        depthValue = UIKit.Label(p, "DepthValue", 40, 500, 200, 56, "--", 44, UIKit.Text, FontStyles.Bold);

        // cue card
        cueBorder = UIKit.Box(p, "CueBorder", 270, 148, 810, 150, UIKit.Text, 22);
        UIKit.FillBox(cueBorder.transform, "CueCard", UIKit.Surface, 20, 2f);
        cueDisc = UIKit.Disc(p, "CueDisc", 270 + 32 + 38, 148 + 75, 76, UIKit.Text);
        cueIcon = UIKit.Icon(cueDisc.transform, "CueIcon", 18, 18, 40, UIKit.IconSprite(IconKind.PushDown), UIKit.Panel);
        cueText = UIKit.Label(p, "Cue", 402, 176, 650, 58, "", 48, UIKit.Text, FontStyles.Bold);
        detailText = UIKit.Label(p, "Detail", 402, 240, 650, 30, "", 22, UIKit.TextSoft);

        // rate card
        UIKit.Box(p, "RateCard", 270, 322, 810, 128, UIKit.Surface, 22);
        UIKit.Caption(p, "RateCaption", 298, 346, 200, "Rate");
        rateValue = UIKit.Label(p, "RateValue", 652, 336, 400, 44, "--", 36, UIKit.Text, FontStyles.Bold,
            TextAlignmentOptions.TopRight);
        rateTrack = UIKit.Box(p, "RateTrack", 298, 392, 754, 22, UIKit.Panel, 11).rectTransform;
        rateBand = UIKit.Box(rateTrack, "RateBand", 0, 0, 0, 22, UIKit.WithAlpha(UIKit.Good, 0.25f), 0);
        rateMarker = UIKit.Box(p, "RateMarker", 298, 385, 8, 36, UIKit.Text, 4);
        UIKit.Label(p, "Rate60", 298, 420, 60, 20, RateScaleMin.ToString("F0"), 16, UIKit.Muted);
        UIKit.Label(p, "Rate160", 992, 420, 60, 20, RateScaleMax.ToString("F0"), 16, UIKit.Muted,
            align: TextAlignmentOptions.TopRight);
        rateMinLabel = UIKit.Label(p, "RateMin", 0, 420, 60, 20, "", 16, UIKit.Good, FontStyles.Bold, TextAlignmentOptions.Top);
        rateMaxLabel = UIKit.Label(p, "RateMax", 0, 420, 60, 20, "", 16, UIKit.Good, FontStyles.Bold, TextAlignmentOptions.Top);

        // stats
        string[] names = { "Compressions", "Depth on target", "Average depth" };
        var values = new TextMeshProUGUI[3];
        float statW = (810f - 32f) / 3f;
        for (int i = 0; i < 3; i++)
        {
            float x = 270 + i * (statW + 16f);
            var outline = UIKit.Box(p, $"Stat{i}", x, 474, statW, 90, UIKit.Line, 16);
            UIKit.FillBox(outline.transform, "Inner", UIKit.Panel, 15, 1f);
            UIKit.Label(p, "StatLabel", x + 20, 490, statW - 40, 22, names[i], 16, UIKit.Muted);
            values[i] = UIKit.Label(p, "StatValue", x + 20, 514, statW - 40, 40, "--", 30, UIKit.Text, FontStyles.Bold);
        }
        countValue = values[0];
        onTargetValue = values[1];
        avgDepthValue = values[2];
    }

    private void BuildResults()
    {
        resultsRoot = PanelRoot("ResultsPanel", HudWidth, 760f);
        var p = resultsRoot;

        var track = UIKit.Ring(p, "ScoreTrack", 40, 40, 132, 12, UIKit.Line);
        track.type = Image.Type.Simple;
        scoreRing = UIKit.Ring(p, "ScoreRing", 40, 40, 132, 12, UIKit.Good);
        scoreText = UIKit.Label(p, "Score", 40, 40, 132, 132, "", 40, UIKit.Text, FontStyles.Bold,
            TextAlignmentOptions.Center);

        resultsCaption = UIKit.Caption(p, "Caption", 204, 52, 880, "");
        headlineText = UIKit.Label(p, "Headline", 204, 80, 880, 54, "", 44, UIKit.Text, FontStyles.Bold);
        summaryText = UIKit.Label(p, "Summary", 204, 140, 880, 30, "", 22, UIKit.TextSoft);

        string[] names = { "Depth", "Rate", "Consistency" };
        float cardW = (1040f - 32f) / 3f;
        for (int i = 0; i < 3; i++)
        {
            float x = 40 + i * (cardW + 16f);
            var card = UIKit.Box(p, names[i], x, 200, cardW, 168, UIKit.Surface, 20).transform;
            var m = new MetricCard();
            UIKit.Label(card, "Name", 24, 22, 160, 28, names[i], 20, UIKit.Text, FontStyles.Bold);
            m.badgeBg = UIKit.Box(card, "Badge", cardW - 24 - 130, 20, 130, 32, UIKit.Good, 16);
            m.badge = UIKit.Label(m.badgeBg.transform, "BadgeText", 0, 0, 130, 32, "", 16, UIKit.Good, FontStyles.Bold,
                TextAlignmentOptions.Center);
            m.score = UIKit.Label(card, "Score", 24, 58, 200, 52, "", 44, UIKit.Text, FontStyles.Bold);
            var bar = UIKit.Box(card, "Bar", 24, 118, cardW - 48, 10, UIKit.Panel, 5).transform;
            m.fill = UIKit.Box(bar, "Fill", 0, 0, 0, 10, UIKit.Good, 5);
            UIKit.Box(bar, "PassMark", (cardW - 48) * PassMark / 100f - 1f, -4, 2, 18, UIKit.Muted, 0);
            m.target = UIKit.Label(card, "Target", 24, 138, cardW - 48, 22, "", 16, UIKit.Muted);
            metricCards.Add(m);
        }
        metricCards[2].target.text = "How evenly deep each push was";

        // depth chart
        float chartW = 614f;
        var chart = UIKit.Box(p, "Chart", 40, 392, chartW, 328, UIKit.Surface, 20).transform;
        UIKit.Label(chart, "Title", 24, 22, 300, 28, "Depth per compression", 20, UIKit.Text, FontStyles.Bold);
        string legend = $"<color={UIKit.ToHex(UIKit.Good)}>■</color> On target   " +
                        $"<color={UIKit.ToHex(UIKit.Low)}>■</color> Shallow   " +
                        $"<color={UIKit.ToHex(UIKit.High)}>■</color> Deep";
        UIKit.Label(chart, "Legend", 260, 26, chartW - 284, 22, legend, 15, UIKit.Muted, align: TextAlignmentOptions.TopRight);
        var plot = UIKit.Rect(chart, "Plot", 24, 64, chartW - 48, 200);
        chartBand = UIKit.Box(plot, "Band", 0, 0, chartW - 48, 20, UIKit.WithAlpha(UIKit.Good, 0.16f), 0);
        barsRoot = UIKit.Fill(plot, "Bars");
        var layout = barsRoot.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 2f;
        layout.childAlignment = TextAnchor.LowerLeft;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        UIKit.Label(chart, "AxisStart", 24, 278, 100, 22, "0 s", 15, UIKit.Muted);
        chartAxis = UIKit.Label(chart, "Axis", 24, 278, chartW - 48, 22, "", 15, UIKit.Muted, align: TextAlignmentOptions.Top);
        chartAxisEnd = UIKit.Label(chart, "AxisEnd", 24, 278, chartW - 48, 22, "", 15, UIKit.Muted,
            align: TextAlignmentOptions.TopRight);

        // tips and next actions
        float tipsX = 40 + chartW + 16, tipsW = 1040f - chartW - 16;
        var tipsCard = UIKit.Box(p, "Tips", tipsX, 392, tipsW, 328, UIKit.Surface, 20).transform;
        UIKit.Label(tipsCard, "Title", 24, 22, tipsW - 48, 28, "Focus next time", 20, UIKit.Text, FontStyles.Bold);
        tipsText = UIKit.Label(tipsCard, "TipsText", 24, 62, tipsW - 48, 160, "", 19, UIKit.TextSoft, wrap: true);

        float chipW = (tipsW - 48 - 12) / 2f;
        var again = UIKit.Box(tipsCard, "TryAgain", 24, 240, chipW, 64, UIKit.Good, 16).transform;
        UIKit.Label(again, "Text", 0, 0, chipW, 64, "<b>Try again</b>\n<size=14>Pinch right hand</size>", 20,
            UIKit.Panel, align: TextAlignmentOptions.Center);
        var recal = UIKit.Box(tipsCard, "Recalibrate", 24 + chipW + 12, 240, chipW, 64, UIKit.LineStrong, 16).transform;
        UIKit.FillBox(recal, "Inner", UIKit.Surface, 14, 2f);
        UIKit.Label(recal, "Text", 0, 0, chipW, 64,
            $"<b>Recalibrate</b>\n<size=14><color={UIKit.ToHex(UIKit.Muted)}>Pinch left hand</color></size>", 20,
            UIKit.Text, align: TextAlignmentOptions.Center);
    }

    // positions the target bands and their labels from the current thresholds
    private void LayoutTargets()
    {
        if (!built) return;

        const float trackTop = 184f, trackH = 300f;
        float bandTop = trackH * (1f - Mathf.Clamp01(maxDepthCm / DepthScaleCm));
        float bandBottom = trackH * (1f - Mathf.Clamp01(minDepthCm / DepthScaleCm));
        depthBand.rectTransform.anchoredPosition = new Vector2(0f, -bandTop);
        depthBand.rectTransform.sizeDelta = new Vector2(84f, bandBottom - bandTop);
        depthMaxLabel.text = $"{maxDepthCm:0.#}";
        depthMaxLabel.rectTransform.anchoredPosition = new Vector2(138f, -(trackTop + bandTop - 11f));
        depthMinLabel.text = $"{minDepthCm:0.#} target";
        depthMinLabel.rectTransform.anchoredPosition = new Vector2(138f, -(trackTop + bandBottom - 11f));

        float trackW = 754f;
        float t0 = Mathf.InverseLerp(RateScaleMin, RateScaleMax, minRate);
        float t1 = Mathf.InverseLerp(RateScaleMin, RateScaleMax, maxRate);
        rateBand.rectTransform.anchoredPosition = new Vector2(trackW * t0, 0f);
        rateBand.rectTransform.sizeDelta = new Vector2(trackW * (t1 - t0), 22f);
        rateMinLabel.text = minRate.ToString("F0");
        rateMinLabel.rectTransform.anchoredPosition = new Vector2(298f + trackW * t0 - 30f, -420f);
        rateMaxLabel.text = maxRate.ToString("F0");
        rateMaxLabel.rectTransform.anchoredPosition = new Vector2(298f + trackW * t1 - 30f, -420f);

        float plotH = 200f;
        float cTop = plotH * (1f - Mathf.Clamp01(maxDepthCm / DepthScaleCm));
        float cBottom = plotH * (1f - Mathf.Clamp01(minDepthCm / DepthScaleCm));
        chartBand.rectTransform.anchoredPosition = new Vector2(0f, -cTop);
        chartBand.rectTransform.sizeDelta = new Vector2(chartBand.rectTransform.sizeDelta.x, cBottom - cTop);
    }

    private void SetMetric(MetricCard m, float score)
    {
        bool pass = score >= PassMark;
        Color c = pass ? UIKit.Good : UIKit.Low;
        m.score.text = $"{score:F0}%";
        m.score.color = c;
        m.badge.text = pass ? "Pass" : "Needs work";
        m.badge.color = c;
        m.badgeBg.color = UIKit.WithAlpha(c, 0.16f);
        float barW = ((RectTransform)m.fill.transform.parent).sizeDelta.x;
        m.fill.rectTransform.sizeDelta = new Vector2(barW * Mathf.Clamp01(score / 100f), 10f);
        m.fill.color = c;
    }

    private void BuildBars(List<float> depthsCm)
    {
        for (int i = barsRoot.childCount - 1; i >= 0; i--)
            Destroy(barsRoot.GetChild(i).gameObject);

        // average into buckets so long sessions still fit the plot
        const int maxBars = 90;
        int n = depthsCm.Count;
        int bars = Mathf.Min(n, maxBars);
        float plotH = barsRoot.rect.height > 0f ? barsRoot.rect.height : 200f;

        for (int b = 0; b < bars; b++)
        {
            int start = b * n / bars, end = Mathf.Max(start + 1, (b + 1) * n / bars);
            float sum = 0f;
            for (int i = start; i < end; i++) sum += depthsCm[i];
            float d = sum / (end - start);

            Color c = d < minDepthCm ? UIKit.Low : d > maxDepthCm ? UIKit.High : UIKit.Good;
            var bar = UIKit.Box(barsRoot, "Bar", 0, 0, 4, plotH * Mathf.Clamp01(d / DepthScaleCm), c, 2);
            bar.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
        }
    }
}

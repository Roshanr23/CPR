using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;

// Shared colors, procedurally generated sprites and element helpers for the trainer panels.
// Layout uses top-left pixel coordinates inside fixed-size panels, matching the design comps.
public static class UIKit
{
    // --- PALETTE ---
    public static readonly Color Panel = Hex("#12161B");
    public static readonly Color Surface = Hex("#1B2129");
    public static readonly Color Line = Hex("#2A323C");
    public static readonly Color LineStrong = Hex("#3A444F");
    public static readonly Color Text = Hex("#F2F5F7");
    public static readonly Color TextSoft = Hex("#C9D2DA");
    public static readonly Color Muted = Hex("#9AA6B2");
    public static readonly Color Good = Hex("#3DD9C1");
    public static readonly Color Low = Hex("#FFB547");
    public static readonly Color High = Hex("#FF7A66");

    public enum Tone { Neutral, Good, Low, High }

    public static Color ToneColor(Tone t)
    {
        switch (t)
        {
            case Tone.Good: return Good;
            case Tone.Low: return Low;
            case Tone.High: return High;
            default: return Text;
        }
    }

    public static Color WithAlpha(Color c, float a) { c.a = a; return c; }

    public static string ToHex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

    private static Color Hex(string hex)
    {
        ColorUtility.TryParseHtmlString(hex, out Color c);
        return c;
    }

    // --- ELEMENTS ---
    public static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    // stretches to fill the parent, inset by the given amount on every side
    public static RectTransform Fill(Transform parent, string name, float inset = 0f)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(inset, inset);
        rt.offsetMax = new Vector2(-inset, -inset);
        return rt;
    }

    public static Image Box(Transform parent, string name, float x, float y, float w, float h, Color color, float radius)
    {
        var img = Rect(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
        Style(img, color, radius);
        return img;
    }

    public static Image FillBox(Transform parent, string name, Color color, float radius, float inset = 0f)
    {
        var img = Fill(parent, name, inset).gameObject.AddComponent<Image>();
        Style(img, color, radius);
        return img;
    }

    private static void Style(Image img, Color color, float radius)
    {
        img.raycastTarget = false;
        img.color = color;
        if (radius > 0f)
        {
            img.sprite = RoundedSprite(Mathf.RoundToInt(radius));
            img.type = Image.Type.Sliced;
        }
    }

    public static Image Disc(Transform parent, string name, float cx, float cy, float d, Color color)
    {
        var img = Rect(parent, name, cx - d / 2f, cy - d / 2f, d, d).gameObject.AddComponent<Image>();
        img.raycastTarget = false;
        img.sprite = CircleSprite();
        img.color = color;
        return img;
    }

    public static Image Icon(Transform parent, string name, float x, float y, float size, Sprite sprite, Color color)
    {
        var img = Rect(parent, name, x, y, size, size).gameObject.AddComponent<Image>();
        img.raycastTarget = false;
        img.sprite = sprite;
        img.color = color;
        return img;
    }

    // a radial-filled ring; fillAmount drives progress
    public static Image Ring(Transform parent, string name, float x, float y, float d, float thickness, Color color)
    {
        var img = Rect(parent, name, x, y, d, d).gameObject.AddComponent<Image>();
        img.raycastTarget = false;
        img.sprite = RingSprite(thickness / d);
        img.color = color;
        img.type = Image.Type.Filled;
        img.fillMethod = Image.FillMethod.Radial360;
        img.fillOrigin = (int)Image.Origin360.Top;
        img.fillClockwise = true;
        img.fillAmount = 1f;
        return img;
    }

    public static TextMeshProUGUI Label(Transform parent, string name, float x, float y, float w, float h,
        string text, float size, Color color, FontStyles style = FontStyles.Normal,
        TextAlignmentOptions align = TextAlignmentOptions.TopLeft, bool wrap = false)
    {
        var tmp = Rect(parent, name, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
        tmp.raycastTarget = false;
        tmp.text = text;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.fontStyle = style;
        tmp.alignment = align;
        tmp.enableWordWrapping = wrap;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.richText = true;
        return tmp;
    }

    // small uppercase section label, e.g. "DEPTH"
    public static TextMeshProUGUI Caption(Transform parent, string name, float x, float y, float w, string text)
    {
        var tmp = Label(parent, name, x, y, w, 24, text.ToUpperInvariant(), 18, Muted, FontStyles.Bold);
        tmp.characterSpacing = 8f;
        return tmp;
    }

    // --- SPRITES ---
    private static readonly Dictionary<int, Sprite> roundedCache = new Dictionary<int, Sprite>();
    private static readonly Dictionary<int, Sprite> ringCache = new Dictionary<int, Sprite>();
    private static Sprite circle;

    public static Sprite RoundedSprite(int radius)
    {
        if (roundedCache.TryGetValue(radius, out Sprite cached)) return cached;

        int size = radius * 2 + 4;
        var tex = NewTexture(size);
        var px = new Color32[size * size];
        float half = size / 2f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            // signed distance to a rounded box filling the texture
            float qx = Mathf.Abs(x + 0.5f - half) - (half - radius);
            float qy = Mathf.Abs(y + 0.5f - half) - (half - radius);
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            float dist = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
            px[y * size + x] = new Color32(255, 255, 255, Coverage(dist));
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);

        float b = radius + 2;
        var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        roundedCache[radius] = sprite;
        return sprite;
    }

    public static Sprite CircleSprite()
    {
        if (circle != null) return circle;
        const int size = 128;
        var tex = NewTexture(size);
        var px = new Color32[size * size];
        float r = size / 2f - 1f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dist = new Vector2(x + 0.5f - size / 2f, y + 0.5f - size / 2f).magnitude - r;
            px[y * size + x] = new Color32(255, 255, 255, Coverage(dist));
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        circle = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return circle;
    }

    private static Sprite RingSprite(float thicknessRatio)
    {
        const int size = 256;
        int key = Mathf.RoundToInt(thicknessRatio * 1000f);
        if (ringCache.TryGetValue(key, out Sprite cached)) return cached;

        var tex = NewTexture(size);
        var px = new Color32[size * size];
        float outer = size / 2f - 1f;
        float thickness = thicknessRatio * size;
        float mid = outer - thickness / 2f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float r = new Vector2(x + 0.5f - size / 2f, y + 0.5f - size / 2f).magnitude;
            float dist = Mathf.Abs(r - mid) - thickness / 2f;
            px[y * size + x] = new Color32(255, 255, 255, Coverage(dist));
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        ringCache[key] = sprite;
        return sprite;
    }

    // --- ICONS ---
    // stroked line icons on a 24-unit grid (y down), rasterised once with round caps
    public enum IconKind { Check, ArrowDown, ArrowUp, Gauge, PushDown, Pinch }

    private static readonly Dictionary<IconKind, Sprite> iconCache = new Dictionary<IconKind, Sprite>();

    public static Sprite IconSprite(IconKind kind)
    {
        if (iconCache.TryGetValue(kind, out Sprite cached)) return cached;

        var segs = new List<Vector4>(); // x1, y1, x2, y2
        var rings = new List<Vector3>(); // cx, cy, r
        var dots = new List<Vector3>(); // cx, cy, r (filled)
        float stroke = 2.6f;

        switch (kind)
        {
            case IconKind.Check:
                segs.Add(new Vector4(5f, 12.5f, 9.5f, 17f));
                segs.Add(new Vector4(9.5f, 17f, 19f, 7.5f));
                break;
            case IconKind.ArrowDown:
                segs.Add(new Vector4(12f, 4f, 12f, 19f));
                segs.Add(new Vector4(6f, 13f, 12f, 19f));
                segs.Add(new Vector4(18f, 13f, 12f, 19f));
                break;
            case IconKind.ArrowUp:
                segs.Add(new Vector4(12f, 20f, 12f, 5f));
                segs.Add(new Vector4(6f, 11f, 12f, 5f));
                segs.Add(new Vector4(18f, 11f, 12f, 5f));
                break;
            case IconKind.Gauge:
                stroke = 2.4f;
                rings.Add(new Vector3(12f, 13f, 8f));
                segs.Add(new Vector4(12f, 13f, 15.5f, 9.5f));
                segs.Add(new Vector4(12f, 2.5f, 12f, 4.5f));
                break;
            case IconKind.PushDown:
                stroke = 2.4f;
                segs.Add(new Vector4(12f, 3f, 12f, 13f));
                segs.Add(new Vector4(7f, 8f, 12f, 13f));
                segs.Add(new Vector4(17f, 8f, 12f, 13f));
                segs.Add(new Vector4(4f, 20f, 20f, 20f));
                break;
            case IconKind.Pinch:
                // thumb and index closing on a point
                stroke = 2.4f;
                segs.Add(new Vector4(5f, 19f, 9f, 9f));
                segs.Add(new Vector4(9f, 9f, 12f, 6.5f));
                segs.Add(new Vector4(19f, 19f, 15f, 9f));
                segs.Add(new Vector4(15f, 9f, 12f, 6.5f));
                dots.Add(new Vector3(12f, 6.5f, 2.4f));
                break;
        }

        const int size = 96;
        float scale = size / 24f;
        var tex = NewTexture(size);
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            // texture rows run bottom-up; icon grid runs top-down
            var p = new Vector2((x + 0.5f) / scale, (size - y - 0.5f) / scale);
            float d = float.MaxValue;
            foreach (var s in segs)
                d = Mathf.Min(d, SegmentDistance(p, new Vector2(s.x, s.y), new Vector2(s.z, s.w)) - stroke / 2f);
            foreach (var r in rings)
                d = Mathf.Min(d, Mathf.Abs((p - new Vector2(r.x, r.y)).magnitude - r.z) - stroke / 2f);
            foreach (var c in dots)
                d = Mathf.Min(d, (p - new Vector2(c.x, c.y)).magnitude - c.z);
            px[y * size + x] = new Color32(255, 255, 255, Coverage(d * scale));
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        iconCache[kind] = sprite;
        return sprite;
    }

    private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-5f));
        return (p - (a + ab * t)).magnitude;
    }

    private static Texture2D NewTexture(int size)
    {
        return new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
    }

    // one-pixel anti-aliased edge from a signed distance in pixels
    private static byte Coverage(float dist)
    {
        return (byte)Mathf.RoundToInt(Mathf.Clamp01(0.5f - dist) * 255f);
    }
}

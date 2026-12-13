using System;
using System.Collections.Generic;
using UnityEngine;

// Procedurally drawn UI graphics for the garage showroom: glossy menu pills,
// the curved translucent data panel, the name ribbon, wedge bars and small
// line icons. Everything is generated at runtime (white or tinted alpha
// masks), so no external art is required and nothing is copied.
internal static class NeonShowroomArt
{
    private static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();

    internal static Texture2D Get(string name)
    {
        if (Cache.TryGetValue(name, out var t) && t != null) return t;
        t = Create(name);
        if (t != null) Cache[name] = t;
        return t;
    }

    private static Texture2D Create(string name)
    {
        switch (name)
        {
            // Glossy pills: two-tone vertical gradient with a bright upper
            // sheen and a darker lower half, like lacquered plastic.
            case "pill": return Gradient(8, 64, v => Gloss(v, new Color(.42f, .44f, .47f), new Color(.15f, .16f, .18f), .30f));
            case "pill-hover": return Gradient(8, 64, v => Gloss(v, new Color(.58f, .60f, .63f), new Color(.24f, .25f, .27f), .34f));
            case "pill-active": return Gradient(8, 64, v => Gloss(v, new Color(1f, .58f, .22f), new Color(.70f, .20f, .05f), .38f));
            case "pill-disabled": return Gradient(8, 64, v => Gloss(v, new Color(.27f, .28f, .30f), new Color(.12f, .13f, .14f), .18f));
            case "bar-fill": return Horizontal(256, 8, u => Color.Lerp(new Color(.80f, .16f, .05f), new Color(1f, .55f, .16f), Mathf.Pow(u, .8f)));
            case "bar-track": return Gradient(4, 32, v => Color.Lerp(new Color(.05f, .05f, .06f, .85f), new Color(.17f, .17f, .19f, .85f), v));
            case "badge": return Gradient(8, 64, v => Gloss(v, new Color(.95f, .38f, .16f), new Color(.55f, .10f, .04f), .30f));
            case "number": return Gradient(8, 32, v => Gloss(v, new Color(.93f, .40f, .16f), new Color(.52f, .11f, .04f), .30f));
            case "panel": return CurvedPanel(256, 512);
            case "ribbon": return Ribbon(512, 64);
            case "shade": return Gradient(1, 128, v => new Color(0f, 0f, 0f, Mathf.Pow(1f - v, 1.5f)));
            default: return Icon(name, 96);
        }
    }

    private static Color Gloss(float v, Color top, Color bottom, float sheen)
    {
        // v = 0 at the bottom row of the texture (Unity textures grow up).
        Color c = Color.Lerp(bottom, top, Mathf.SmoothStep(0f, 1f, v));
        if (v > .52f) c = Color.Lerp(c, Color.white, sheen * Mathf.InverseLerp(.52f, 1f, v) * .75f + sheen * .25f);
        else c = Color.Lerp(c, Color.black, .10f * (1f - v));
        return c;
    }

    private static Texture2D NewTexture(int w, int h)
    {
        return new Texture2D(w, h, TextureFormat.RGBA32, false)
        { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
    }

    private static Texture2D Gradient(int w, int h, Func<float, Color> color)
    {
        var t = NewTexture(w, h);
        for (int y = 0; y < h; y++) { Color c = color(y / (h - 1f)); for (int x = 0; x < w; x++) t.SetPixel(x, y, c); }
        t.Apply(false, true);
        return t;
    }

    private static Texture2D Horizontal(int w, int h, Func<float, Color> color)
    {
        var t = NewTexture(w, h);
        for (int x = 0; x < w; x++) { Color c = color(x / (w - 1f)); for (int y = 0; y < h; y++) t.SetPixel(x, y, c); }
        t.Apply(false, true);
        return t;
    }

    // Left edge bows outward in the middle; a light rim follows the curve.
    internal const float PanelCurve = .14f;
    internal static float PanelEdge(float yNormalized) { float k = 2f * yNormalized - 1f; return PanelCurve * k * k; }

    private static Texture2D CurvedPanel(int w, int h)
    {
        var t = NewTexture(w, h);
        for (int y = 0; y < h; y++)
        {
            float v = y / (h - 1f);
            float edge = PanelEdge(1f - v) * w;
            Color fill = Color.Lerp(new Color(.08f, .09f, .11f, .92f), new Color(.20f, .22f, .26f, .88f), v);
            for (int x = 0; x < w; x++)
            {
                float d = x - edge;
                float a = Mathf.Clamp01(d + .5f);
                Color c = fill;
                if (d < 3.5f) c = Color.Lerp(new Color(.80f, .84f, .88f, .85f), fill, Mathf.Clamp01((d - 1f) / 2.5f));
                // Soft horizontal sheen across the top third.
                if (v > .70f) c.r = c.g = c.b = c.r + .05f * Mathf.InverseLerp(.70f, 1f, v);
                c.a *= a;
                t.SetPixel(x, y, c);
            }
        }
        t.Apply(false, true);
        return t;
    }

    // Name strip: rounded left end, glossy dark body fading to the right.
    private static Texture2D Ribbon(int w, int h)
    {
        var t = NewTexture(w, h);
        float r = h * .5f;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            float v = y / (h - 1f);
            float dx = Mathf.Max(0f, r - x), dy = y - (h - 1) * .5f;
            float d = x < r ? Mathf.Sqrt(dx * dx + dy * dy) - r : Mathf.Abs(dy) - r;
            float a = Mathf.Clamp01(.5f - d);
            Color c = Gloss(v, new Color(.30f, .32f, .35f), new Color(.08f, .09f, .10f), .22f);
            c.a = .86f * a;
            if (-d < 1.6f) c = Color.Lerp(c, new Color(.85f, .88f, .92f, a), .55f);
            t.SetPixel(x, y, c);
        }
        t.Apply(false, true);
        return t;
    }

    // ---------------- line icons (signed distance, anti-aliased) ----------------
    private delegate float Shape(Vector2 p);

    private static Texture2D Icon(string name, int size)
    {
        Shape s = IconShape(name);
        if (s == null) return null;
        var t = NewTexture(size, size);
        float aa = 1.3f / size;
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            var p = new Vector2((x + .5f) / size, 1f - (y + .5f) / size);
            float d = s(p);
            t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(.5f - d / aa)));
        }
        t.Apply(false, true);
        return t;
    }

    private static float Ring(Vector2 p, Vector2 c, float r, float th) => Mathf.Abs((p - c).magnitude - r) - th * .5f;
    private static float Disc(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;
    private static float Seg(Vector2 p, Vector2 a, Vector2 b, float th)
    {
        Vector2 pa = p - a, ba = b - a;
        float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
        return (pa - ba * h).magnitude - th * .5f;
    }
    private static float Box(Vector2 p, Vector2 c, Vector2 half)
    {
        Vector2 d = new Vector2(Mathf.Abs(p.x - c.x) - half.x, Mathf.Abs(p.y - c.y) - half.y);
        return new Vector2(Mathf.Max(d.x, 0f), Mathf.Max(d.y, 0f)).magnitude + Mathf.Min(Mathf.Max(d.x, d.y), 0f);
    }
    private static float Arc(Vector2 p, Vector2 c, float r, float th, float fromDeg, float toDeg)
    {
        Vector2 q = p - c;
        float ang = Mathf.Atan2(q.y, q.x) * Mathf.Rad2Deg;
        // Inside the angular range: ring distance, else distance to end caps.
        float a0 = Mathf.DeltaAngle(fromDeg, ang), span = Mathf.DeltaAngle(fromDeg, toDeg);
        if (span < 0f) span += 360f;
        if (a0 < 0f) a0 += 360f;
        if (a0 <= span) return Mathf.Abs(q.magnitude - r) - th * .5f;
        Vector2 e0 = c + new Vector2(Mathf.Cos(fromDeg * Mathf.Deg2Rad), Mathf.Sin(fromDeg * Mathf.Deg2Rad)) * r;
        Vector2 e1 = c + new Vector2(Mathf.Cos(toDeg * Mathf.Deg2Rad), Mathf.Sin(toDeg * Mathf.Deg2Rad)) * r;
        return Mathf.Min((p - e0).magnitude, (p - e1).magnitude) - th * .5f;
    }
    private static Vector2 V(float x, float y) => new Vector2(x, y);

    private static Shape IconShape(string name)
    {
        switch (name)
        {
            case "speed": return p => Mathf.Min(Arc(p, V(.5f, .58f), .36f, .085f, -25f, 205f),
                Mathf.Min(Seg(p, V(.5f, .58f), V(.73f, .78f), .07f), Disc(p, V(.5f, .58f), .075f)));
            case "time": return p => Mathf.Min(Ring(p, V(.5f, .55f), .32f, .08f),
                Mathf.Min(Box(p, V(.5f, .14f), V(.07f, .04f)), Mathf.Min(Seg(p, V(.5f, .55f), V(.5f, .34f), .07f), Seg(p, V(.5f, .55f), V(.66f, .62f), .06f))));
            case "power": return p => Mathf.Min(Mathf.Min(Seg(p, V(.62f, .06f), V(.34f, .52f), .11f), Seg(p, V(.34f, .52f), V(.64f, .50f), .11f)), Seg(p, V(.64f, .50f), V(.38f, .94f), .11f));
            case "tyre": return p => Mathf.Min(Ring(p, V(.5f, .5f), .36f, .14f), Mathf.Min(Ring(p, V(.5f, .5f), .14f, .06f), Disc(p, V(.5f, .5f), .04f)));
            case "brake": return p => Mathf.Min(Ring(p, V(.5f, .5f), .38f, .06f), Mathf.Min(Ring(p, V(.5f, .5f), .24f, .05f),
                Mathf.Min(Disc(p, V(.5f, .5f), .08f), Box(p, V(.80f, .30f), V(.08f, .14f)))));
            case "engine": return p => Mathf.Min(Mathf.Min(Mathf.Abs(Box(p, V(.52f, .56f), V(.30f, .20f))) - .035f,
                Box(p, V(.52f, .28f), V(.14f, .06f))), Mathf.Min(Seg(p, V(.12f, .48f), V(.12f, .66f), .07f), Seg(p, V(.88f, .50f), V(.95f, .50f), .07f)));
            case "gearbox": return p => Mathf.Min(Mathf.Min(Mathf.Min(Seg(p, V(.28f, .22f), V(.28f, .78f), .07f), Seg(p, V(.5f, .22f), V(.5f, .78f), .07f)),
                Mathf.Min(Seg(p, V(.72f, .22f), V(.72f, .5f), .07f), Seg(p, V(.28f, .5f), V(.72f, .5f), .07f))),
                Mathf.Min(Mathf.Min(Disc(p, V(.28f, .2f), .075f), Disc(p, V(.5f, .2f), .075f)), Disc(p, V(.72f, .2f), .075f)));
            case "weight": return p => Mathf.Min(Disc(p, V(.5f, .63f), .27f), Ring(p, V(.5f, .30f), .14f, .07f));
            case "ratio": return p => Mathf.Min(Seg(p, V(.25f, .85f), V(.75f, .15f), .07f), Mathf.Min(Disc(p, V(.28f, .28f), .12f), Disc(p, V(.72f, .72f), .12f)));
            case "body": return p => Mathf.Min(Mathf.Min(Mathf.Abs(Box(p, V(.5f, .58f), V(.40f, .10f))) - .03f,
                Mathf.Min(Seg(p, V(.28f, .48f), V(.38f, .32f), .06f), Mathf.Min(Seg(p, V(.38f, .32f), V(.64f, .32f), .06f), Seg(p, V(.64f, .32f), V(.76f, .48f), .06f)))),
                Mathf.Min(Ring(p, V(.30f, .70f), .09f, .06f), Ring(p, V(.70f, .70f), .09f, .06f)));
            case "wrench": return p => Mathf.Min(Seg(p, V(.25f, .78f), V(.60f, .42f), .11f), Arc(p, V(.68f, .32f), .16f, .08f, 100f, 350f));
            case "coin": return p => Ring(p, V(.5f, .5f), .38f, .07f);
            case "check": return p => Mathf.Min(Seg(p, V(.24f, .52f), V(.42f, .70f), .14f), Seg(p, V(.42f, .70f), V(.78f, .30f), .14f));
            case "minus": return p => Seg(p, V(.25f, .5f), V(.75f, .5f), .16f);
            case "dot": return p => Disc(p, V(.5f, .5f), .46f);
            case "back": return p => Mathf.Min(Ring(p, V(.5f, .5f), .40f, .08f), Mathf.Min(Seg(p, V(.34f, .34f), V(.66f, .66f), .09f), Seg(p, V(.66f, .34f), V(.34f, .66f), .09f)));
            case "camera": return p => Mathf.Min(Mathf.Abs(Box(p, V(.5f, .56f), V(.36f, .24f))) - .04f, Ring(p, V(.5f, .56f), .13f, .06f));
            default: return null;
        }
    }
}

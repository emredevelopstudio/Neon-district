using UnityEngine;

// Shared IMGUI presentation only; all actions stay in the existing controllers.
internal static class NeonGarageMenuTheme
{
    internal static readonly Color Accent = new Color(.41f, .93f, .87f);
    internal static readonly Color Ink = new Color(.94f, .98f, .98f);
    internal static readonly Color Muted = new Color(.64f, .74f, .77f);
    internal static readonly Color Paper = new Color(.059f, .102f, .118f);
    internal static readonly Color Line = new Color(.18f, .26f, .29f);
    internal static GUIStyle Small, Body, Heading, Logo, Value, Center;
    static Texture2D background;

    internal static void Initialize()
    {
        if (Body != null) return;
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Body = Style(font, 20, Ink);
        Small = Style(font, 15, Muted);
        Heading = Style(font, 38, Ink, FontStyle.Bold);
        Logo = Style(font, 94, Ink, FontStyle.BoldAndItalic);
        Value = Style(font, 80, Ink, FontStyle.Bold);
        Center = new GUIStyle(Body) { alignment = TextAnchor.MiddleCenter };
        background = Resources.Load<Texture2D>("NeonMenu/GarageBackground");
    }

    static GUIStyle Style(Font font, int size, Color color, FontStyle weight = FontStyle.Normal)
    {
        var result = new GUIStyle { font = font, fontSize = size, fontStyle = weight, alignment = TextAnchor.MiddleLeft,
            clipping = TextClipping.Clip, wordWrap = false };
        result.normal.textColor = color;
        return result;
    }

    internal static void Fill(Rect rect, Color color)
    {
        Color old = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = old;
    }

    internal static void Rule(float x, float y, float width) => Fill(new Rect(x, y, width, 1), Line);
    internal static void ProgressIndicator(float width, string text, float progress, string detail = null)
    {
        float x = width - 398;
        Fill(new Rect(x - 14, 784, 368, 80), new Color(.025f, .055f, .065f, .94f));
        Label(new Rect(x, 791, 340, 24), text, Small, Ink);
        if (!string.IsNullOrEmpty(detail)) Label(new Rect(x, 818, 340, 20), detail, Small);
        Fill(new Rect(x, 847, 340, 4), Line);
        Fill(new Rect(x, 847, 340 * Mathf.Clamp01(progress), 4), Accent);
    }
    internal static void LoadingScreen(float width, float height, string stage, float progress)
    {
        Background(width, height);
        float now = Time.realtimeSinceStartup;
        Fill(new Rect(58, 40, 5, 24), Accent);
        Fill(new Rect(68, 40, 5, 24), new Color(Accent.r, Accent.g, Accent.b, .45f));
        Label(new Rect(87, 34, 400, 36), "N E O N  D I S T R I C T", Small, Ink);
        Label(new Rect(58, 150, 900, 105), "NEON", Logo);
        Label(new Rect(58, 244, 900, 105), "DISTRICT", Logo, Accent);

        // Rotating tips: real key bindings and the story of the city.
        string[] tips = Tips();
        if (tipOffset < 0) tipOffset = (int)(System.DateTime.Now.Ticks / 10000000 % tips.Length);
        float tipTime = now / 7f;
        int tip = (Mathf.FloorToInt(tipTime) + tipOffset) % tips.Length;
        float phase = tipTime - Mathf.Floor(tipTime);
        float tipAlpha = Mathf.Clamp01(Mathf.Min(phase * 7f, (1 - phase) * 7f));
        float cardWidth = Mathf.Min(740, width - 116);
        Rect card = new Rect(58, 392, cardWidth, 132);
        // The card fades out on its right side instead of ending in a hard edge over the car.
        float fade = Mathf.Min(140, card.width * .25f), solid = card.width - fade;
        Fill(new Rect(card.x, card.y, solid, card.height), new Color(.02f, .045f, .055f, .86f));
        for (int i = 0; i < 22; i++)
            Fill(new Rect(card.x + solid + i * fade / 22f, card.y, fade / 22f + 1, card.height), new Color(.02f, .045f, .055f, .86f * (1f - (i + 1) / 23f)));
        Fill(new Rect(card.x, card.y, 3, card.height), Accent);
        Label(new Rect(card.x + 24, card.y + 16, 200, 22), "T I P P", Small, Accent);
        Label(new Rect(card.x + solid - 80, card.y + 16, 80, 22), (tip + 1) + " / " + tips.Length, tipCount ?? (tipCount = new GUIStyle(Small) { alignment = TextAnchor.MiddleRight }));
        if (tipStyle == null) tipStyle = new GUIStyle(Body) { fontSize = 20, wordWrap = true, alignment = TextAnchor.UpperLeft };
        Label(new Rect(card.x + 24, card.y + 48, solid, 76), tips[tip], tipStyle, new Color(Ink.r, Ink.g, Ink.b, tipAlpha));
        Fill(new Rect(card.x + 24, card.yMax - 12, (solid - 24) * phase, 2), new Color(Accent.r, Accent.g, Accent.b, .35f));

        // Stage, segmented progress bar, percent and a turning rim.
        float bottom = height - 64, left = 58, right = width - 58;
        // Soft top edge: the band darkens over 70 units instead of cutting across the car.
        for (int i = 0; i < 14; i++)
            Fill(new Rect(0, bottom - 188 + i * 5, width, 5), new Color(.01f, .025f, .03f, .55f * (i + 1) / 15f));
        Fill(new Rect(0, bottom - 118, width, 182), new Color(.01f, .025f, .03f, .55f));
        Label(new Rect(left, bottom - 96, 200, 24), "V O R B E R E I T U N G", Small, Muted);
        Label(new Rect(left, bottom - 70, right - left - 330, 36), stage, Body);
        if (percentStyle == null) percentStyle = new GUIStyle(Logo) { fontSize = 70, alignment = TextAnchor.MiddleRight };
        float clamped = Mathf.Clamp01(progress);
        string percent = Mathf.FloorToInt(clamped * 100) + "%";
        if (progress > 0)
            Label(new Rect(right - 260, bottom - 112, 260, 86), percent, percentStyle, Ink);
        // The rim sits right before the number, not floating in the gap.
        float wheelX = progress > 0 ? right - percentStyle.CalcSize(new GUIContent(percent)).x - 38 : right - 30;
        Wheel(new Vector2(wheelX, bottom - 69), 24, now * (progress > 0 ? 260 : 200), Accent);
        const int segments = 48;
        float gap = 4, segment = (right - left - gap * (segments - 1)) / segments;
        for (int i = 0; i < segments; i++)
        {
            float x = left + i * (segment + gap), fill;
            if (progress > 0) fill = Mathf.Clamp01(clamped * segments - i);
            else
            {
                float head = (now * 30f) % (segments + 12) - 6;
                fill = Mathf.Clamp01(1 - Mathf.Abs(i - head) / 6f) * .9f;
            }
            Fill(new Rect(x, bottom - 14, segment, 8), Line);
            if (fill > 0) Fill(new Rect(x, bottom - 14, segment, 8), new Color(Accent.r, Accent.g, Accent.b, .25f + .75f * fill));
        }
        if (progress > 0 && clamped < 1)
        {
            // Bright tip on the leading edge.
            float edge = left + (right - left) * clamped;
            float pulse = .5f + .5f * Mathf.Sin(now * 6f);
            Fill(new Rect(edge - 2, bottom - 20, 4, 20), new Color(Ink.r, Ink.g, Ink.b, .5f + .5f * pulse));
        }
    }

    static int tipOffset = -1;
    static GUIStyle tipStyle, tipCount, percentStyle;
    static string[] Tips()
    {
        string K(NeonInputBindings.Action action) => "[" + NeonInputBindings.Label(action) + "]";
        return new[]
        {
            "Nitro " + K(NeonInputBindings.Action.Nitro) + " gedrückt halten. Am meisten bringt es auf langen Geraden.",
            "Handbremse " + K(NeonInputBindings.Action.Handbrake) + " kurz ziehen, dann kommt der Wagen in engen Kurven quer.",
            "Karte " + K(NeonInputBindings.Action.Map) + ": Im stehenden Wagen kannst du zu entdeckten Orten schnellreisen.",
            "Festgefahren? " + K(NeonInputBindings.Action.Reset) + " setzt dein Auto zurück auf die Straße.",
            "Kamera " + K(NeonInputBindings.Action.Camera) + "  ·  Licht " + K(NeonInputBindings.Action.Headlights) + "  ·  Fernlicht " + K(NeonInputBindings.Action.HighBeam),
            "Alle Tasten kannst du in den Einstellungen neu belegen.",
            "Fünf Crews teilen sich die Stadt. Wer die vier Bosse schlägt, darf Rafa auf dem Neon Ridge fordern.",
            "Hauptkommissarin Hana Berg wird mit jedem Viertel, das du gewinnst, härter.",
        };
    }

    // A five-spoke rim that keeps turning on unscaled time.
    internal static void Wheel(Vector2 center, float radius, float degrees, Color color)
    {
        float r = radius;
        Vector2 Point(float angle, float length) => center + new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad)) * length;
        for (int i = 0; i < 24; i++)
            Stroke(Point(i * 15, r), Point((i + 1) * 15, r), color, 2.4f);
        for (int i = 0; i < 24; i++)
            Stroke(Point(i * 15, r * .78f), Point((i + 1) * 15, r * .78f), new Color(color.r, color.g, color.b, .35f), 1.2f);
        for (int i = 0; i < 5; i++)
        {
            float angle = degrees + i * 72;
            Stroke(Point(angle - 7, r * .25f), Point(angle - 3, r * .76f), color, 2f);
            Stroke(Point(angle + 7, r * .25f), Point(angle + 3, r * .76f), color, 2f);
        }
        Fill(new Rect(center.x - 3, center.y - 3, 6, 6), color);
    }

    internal static Texture2D BackgroundTexture => background;

    // Draws the menu photo cropped to fill rect, zoomed around focus (uv, y up).
    internal static void Picture(Rect rect, float zoom, Vector2 focus, Color tint)
    {
        if (background == null || tint.a <= 0) return;
        float textureAspect = background.width / (float)background.height, aspect = rect.width / rect.height;
        float u = aspect > textureAspect ? 1 : aspect / textureAspect, v = aspect > textureAspect ? textureAspect / aspect : 1;
        u /= Mathf.Max(1, zoom); v /= Mathf.Max(1, zoom);
        float x = Mathf.Clamp(focus.x - u * .5f, 0, 1 - u), y = Mathf.Clamp(focus.y - v * .5f, 0, 1 - v);
        Color old = GUI.color; GUI.color = tint;
        GUI.DrawTextureWithTexCoords(rect, background, new Rect(x, y, u, v));
        GUI.color = old;
    }
    internal static void Label(Rect rect, string text, GUIStyle style = null, Color? color = null)
    {
        var used = style ?? Body;
        Color old = used.normal.textColor;
        if (ReferenceEquals(used, Logo) && Event.current.type == EventType.Repaint)
        {
            // Big title words get a drop shadow and a soft neon halo.
            Color ink = color ?? old;
            used.normal.textColor = new Color(0, 0, 0, .55f * ink.a);
            GUI.Label(new Rect(rect.x + 4, rect.y + 5, rect.width, rect.height), text, used);
            used.normal.textColor = new Color(Accent.r, Accent.g, Accent.b, .065f * ink.a);
            for (int i = 0; i < 8; i++)
                GUI.Label(new Rect(rect.x + Mathf.Cos(i * .785f) * 4, rect.y + Mathf.Sin(i * .785f) * 4, rect.width, rect.height), text, used);
        }
        used.normal.textColor = color ?? old;
        GUI.Label(rect, text, used);
        used.normal.textColor = old;
    }

    internal static void Background(float width, float height)
    {
        Fill(new Rect(0, 0, width, height), new Color(.02f, .04f, .05f));
        float now = Time.realtimeSinceStartup;
        // Slow camera drift over the garage photo.
        float drift = .5f + .5f * Mathf.Sin(now * .06f);
        Picture(new Rect(0, 0, width, height), 1.04f + .04f * drift, new Vector2(.56f + .03f * Mathf.Sin(now * .045f), .5f), Color.white);
        Fill(new Rect(0, 0, width, height), new Color(0, .01f, .02f, .18f));
        // A soft left-to-right fade keeps the same contrast at ultrawide ratios.
        for (int i = 0; i < 32; i++)
            Fill(new Rect(i * width / 64f, 0, width / 64f + 1, height), new Color(.015f, .035f, .045f, .62f * (1f - i / 32f)));
        for (int i = 0; i < 12; i++)
            Fill(new Rect(0, height - (i + 1) * 7f, width, 8f), new Color(.01f, .025f, .03f, .65f * (1f - i / 12f)));
        // Occasional light reflection gliding over the wet floor.
        float sweep = (now % 9f) / 9f;
        if (sweep < .45f)
        {
            float x = Mathf.Lerp(width * .25f, width * 1.1f, sweep / .45f), a = Mathf.Sin(sweep / .45f * Mathf.PI);
            for (int i = 0; i < 6; i++)
                Fill(new Rect(x - i * 70, height * .74f + i * 3, 60, 1), new Color(Accent.r, Accent.g, Accent.b, .22f * a * (1 - i / 6f)));
        }
        // Dust in the neon light.
        for (int i = 0; i < 18; i++)
        {
            float seed = Mathf.Abs(Mathf.Sin(i * 91.7f) * 3137.1f) % 1f, seed2 = Mathf.Abs(Mathf.Sin(i * 17.3f) * 7919.3f) % 1f;
            float y = height - ((now * (6 + seed2 * 10) + seed * height) % height);
            float x = width * (.45f + .55f * seed) + Mathf.Sin(now * .3f + i) * 12;
            float a = .08f + .14f * seed2 * (.5f + .5f * Mathf.Sin(now * (1 + seed) + i));
            Fill(new Rect(x, y, 2, 2), new Color(.7f, 1f, .98f, a));
        }
    }

    internal static bool Button(Rect rect, string text, bool primary = false, bool selected = false, string symbol = null, bool danger = false)
    {
        bool hover = GUI.enabled && rect.Contains(Event.current.mousePosition);
        bool pressed = GUI.Button(rect, GUIContent.none, GUIStyle.none);
        Color fill = primary ? (danger ? new Color(.91f, .49f, .48f) : Accent) : hover ? new Color(.12f, .21f, .25f) : Paper;
        if (!GUI.enabled) fill *= .7f;
        Fill(rect, fill);
        if (!primary)
        {
            Fill(new Rect(rect.x, rect.y, rect.width, 1), selected ? Accent : Line);
            Fill(new Rect(rect.x, rect.yMax - 1, rect.width, 1), selected ? Accent : Line);
            Fill(new Rect(rect.x, rect.y, 1, rect.height), selected ? Accent : Line);
            Fill(new Rect(rect.xMax - 1, rect.y, 1, rect.height), selected ? Accent : Line);
        }
        if (primary && GUI.enabled && Event.current.type == EventType.Repaint)
        {
            // Light glint running over the main action.
            float cycle = (Time.realtimeSinceStartup % 3.2f) / 1.1f;
            if (cycle < 1)
            {
                GUI.BeginGroup(rect);
                float gx = Mathf.Lerp(-80, rect.width + 40, cycle);
                Fill(new Rect(gx, 0, 26, rect.height), new Color(1, 1, 1, .22f));
                Fill(new Rect(gx + 30, 0, 8, rect.height), new Color(1, 1, 1, .14f));
                GUI.EndGroup();
            }
        }
        else if (selected && !primary) Fill(new Rect(rect.x, rect.y, 4, rect.height), Accent);
        Color textColor = primary ? new Color(.025f, .11f, .11f) : Ink;
        float inset = symbol == null ? 20 : 60;
        if (symbol != null) Icon(new Vector2(rect.x + 29, rect.center.y), symbol, textColor);
        if (rect.width < 80) Label(rect, text, Center, textColor);
        else Label(new Rect(rect.x + inset, rect.y, rect.width - inset - 15, rect.height), text, Body, textColor);
        return pressed;
    }

    static void Stroke(Vector2 from, Vector2 to, Color color, float thickness = 1.7f)
    {
        Matrix4x4 old = GUI.matrix;
        Vector2 delta = to - from;
        GUI.matrix = old * Matrix4x4.TRS(from, Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg), Vector3.one);
        Fill(new Rect(0, -thickness * .5f, delta.magnitude, thickness), color);
        GUI.matrix = old;
    }

    internal static void Icon(Vector2 p, string icon, Color color)
    {
        if (icon == "play")
        { Stroke(p + new Vector2(-5, -9), p + new Vector2(9, 0), color); Stroke(p + new Vector2(9, 0), p + new Vector2(-5, 9), color); Stroke(p + new Vector2(-5, 9), p + new Vector2(-5, -9), color); return; }
        if (icon == "settings")
        {
            for (int i = 0; i < 3; i++) { float y = p.y - 8 + i * 8; Stroke(new Vector2(p.x - 9, y), new Vector2(p.x + 9, y), color); Fill(new Rect(p.x + (i == 1 ? 2 : -6), y - 3, 4, 6), color); }
            return;
        }
        if (icon == "online")
        {
            Fill(new Rect(p.x - 9, p.y - 8, 7, 7), color);
            Fill(new Rect(p.x + 2, p.y - 8, 7, 7), color);
            Stroke(p + new Vector2(-9, 7), p + new Vector2(-2, 7), color, 4);
            Stroke(p + new Vector2(2, 7), p + new Vector2(9, 7), color, 4);
            return;
        }
        float first = icon == "power" ? 45 : 0, last = icon == "power" ? 315 : 300;
        Vector2 previous = p + new Vector2(Mathf.Sin(first * Mathf.Deg2Rad), -Mathf.Cos(first * Mathf.Deg2Rad)) * 9;
        for (float angle = first + 15; angle <= last; angle += 15)
        { Vector2 next = p + new Vector2(Mathf.Sin(angle * Mathf.Deg2Rad), -Mathf.Cos(angle * Mathf.Deg2Rad)) * 9; Stroke(previous, next, color); previous = next; }
        if (icon == "power") Stroke(p + new Vector2(0, -12), p + new Vector2(0, 0), color);
        else { Stroke(previous, previous + new Vector2(-6, 0), color); Stroke(previous, previous + new Vector2(0, -6), color); }
    }
}

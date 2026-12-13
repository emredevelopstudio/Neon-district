using UnityEngine;

// Original map symbols: one round badge per category in its own colour, with a
// white rim, a dark outline and a soft shadow. Drawn once from distance fields
// (antialiased, mipmapped) and cached for the map, the minimap and the legend.
public sealed class NeonMapIcons
{
    private const int Count = 17, Size = 128;
    private const int Waypoint = 9, Player = 10, Pin = 11, Lock = 12, Ring = 13, Halo = 14, Arrow = 15;
    private const int Police = 16;
    private readonly Texture2D[] icons = new Texture2D[Count];
    private int revision = -1;

    public Texture2D Get(string key)
    {
        int current = NeonWorldMapStyleConfig.Active.revision;
        if (revision != current) { Destroy(); revision = current; }
        int i = key == "H" ? 0 : key == "V" ? 1 : key == "T" ? 2 : key == "R" || key == "N" || key == "S" ? 3 :
            key == "A" ? 4 : key == "E" || key == "M" ? 5 : key == "F" ? 6 : key == "D" ? 7 : key == "P" ? 8 : key == "PLAYER" ? Player :
            key == "PIN" ? Pin : key == "LOCK" ? Lock : key == "RING" ? Ring : key == "HALO" ? Halo : key == "ARROW" ? Arrow :
            key == "POLICE" ? Police : Waypoint;
        return icons[i] != null ? icons[i] : (icons[i] = Create(i));
    }

    private static Color Accent(int type)
    {
        var style = NeonWorldMapStyleConfig.Active;
        switch (type)
        {
            case 0: return style.garageColor;
            case 1: return style.homeColor;
            case 2: return style.tuningColor;
            case 3: return style.raceColor;
            case 4: return style.dealerColor;
            case 5: return style.eventColor;
            case 6: return style.fastTravelColor;
            case 7: return style.harborColor;
            case 8: return style.placeColor;
            case Player: return style.playerColor;
            case Waypoint: case Pin: return style.routeColor;
            default: return Color.white;
        }
    }

    // ---- distance fields, negative inside -----------------------------------
    static float Line(Vector2 p, float ax, float ay, float bx, float by, float width = .062f)
    {
        Vector2 a = new Vector2(ax, ay), d = new Vector2(bx - ax, by - ay);
        return Vector2.Distance(p, a + d * Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(.0001f, d.sqrMagnitude))) - width;
    }
    static float Circle(Vector2 p, float x, float y, float r) => Vector2.Distance(p, new Vector2(x, y)) - r;
    static float Hoop(Vector2 p, float x, float y, float r, float width = .058f) => Mathf.Abs(Circle(p, x, y, r)) - width;
    static float Box(Vector2 p, float x, float y, float halfWidth, float halfHeight)
    {
        float dx = Mathf.Abs(p.x - x) - halfWidth, dy = Mathf.Abs(p.y - y) - halfHeight;
        return new Vector2(Mathf.Max(dx, 0f), Mathf.Max(dy, 0f)).magnitude + Mathf.Min(Mathf.Max(dx, dy), 0f);
    }
    static float Min(float a, float b) => a < b ? a : b;
    static float Min(float a, float b, float c) => Min(Min(a, b), c);
    static float Min(float a, float b, float c, float d) => Min(Min(a, b), Min(c, d));

    static float Symbol(int type, Vector2 p)
    {
        switch (type)
        {
            case 0: // garage: roof over a roller door
                return Min(Min(Line(p, -.46f, .10f, 0f, .42f), Line(p, 0f, .42f, .46f, .10f)),
                    Min(Line(p, -.36f, .08f, -.36f, -.38f), Line(p, .36f, .08f, .36f, -.38f)),
                    Min(Line(p, -.20f, -.02f, .20f, -.02f, .05f), Line(p, -.20f, -.19f, .20f, -.19f, .05f), Line(p, -.20f, -.36f, .20f, -.36f, .05f)));
            case 1: // house with door
                return Min(Min(Line(p, -.48f, .02f, 0f, .42f, .07f), Line(p, 0f, .42f, .48f, .02f, .07f)),
                    Mathf.Max(Box(p, 0f, -.20f, .33f, .22f), -Box(p, 0f, -.30f, .095f, .15f)));
            case 2: // spanner
                return Min(Line(p, -.30f, -.32f, .16f, .14f, .095f),
                    Mathf.Max(Circle(p, .25f, .24f, .24f), -Min(Line(p, .25f, .24f, .52f, .51f, .10f), Circle(p, .27f, .26f, .085f))));
            case 3: // chequered flag
            {
                float cloth = Box(p, .04f, .17f, .34f, .23f);
                float checks = Min(Box(p, -.18f, .285f, .115f, .115f), Box(p, .26f, .285f, .115f, .115f), Box(p, .04f, .055f, .115f, .115f));
                return Min(Line(p, -.33f, -.44f, -.33f, .42f, .058f), Mathf.Max(cloth, -checks));
            }
            case 4: // car, front view
                return Min(Mathf.Max(Min(Box(p, 0f, -.08f, .42f, .16f), Mathf.Max(Box(p, 0f, .17f, .30f, .15f), -Box(p, 0f, .15f, .19f, .075f))),
                        -Min(Circle(p, -.27f, -.08f, .065f), Circle(p, .27f, -.08f, .065f))),
                    Box(p, -.29f, -.28f, .08f, .08f), Box(p, .29f, -.28f, .08f, .08f));
            case 5: // star
            {
                float best = 9f;
                for (int k = 0; k < 5; k++)
                {
                    float a = Mathf.PI * .5f + k * Mathf.PI * .4f, b = a + Mathf.PI * .8f;
                    best = Min(best, Line(p, Mathf.Cos(a) * .43f, Mathf.Sin(a) * .43f, Mathf.Cos(b) * .43f, Mathf.Sin(b) * .43f, .062f));
                }
                return Min(best, Circle(p, 0f, 0f, .16f));
            }
            case 6: // fast travel: double arrow
                return Min(Min(Line(p, -.36f, .30f, -.06f, 0f, .085f), Line(p, -.06f, 0f, -.36f, -.30f, .085f)),
                    Min(Line(p, .04f, .30f, .34f, 0f, .085f), Line(p, .34f, 0f, .04f, -.30f, .085f)));
            case 7: // anchor
                return Min(Min(Hoop(p, 0f, .32f, .10f, .05f), Line(p, 0f, .22f, 0f, -.38f, .058f), Line(p, -.20f, .08f, .20f, .08f, .05f)),
                    Min(Line(p, -.38f, -.10f, -.28f, -.28f, .055f), Line(p, -.28f, -.28f, 0f, -.39f, .055f)),
                    Min(Line(p, 0f, -.39f, .28f, -.28f, .055f), Line(p, .28f, -.28f, .38f, -.10f, .055f)));
            case 8: // viewpoint: camera
                return Min(Mathf.Max(Min(Box(p, 0f, -.04f, .40f, .25f), Box(p, 0f, .22f, .16f, .10f)), -Circle(p, 0f, -.04f, .17f)), Circle(p, 0f, -.04f, .085f));
            case Police:
                return Min(Box(p, 0f, -.12f, .46f, .078f), Box(p, -.20f, .065f, .15f, .12f),
                    Box(p, .20f, .065f, .15f, .12f), Line(p, 0f, .29f, 0f, .36f, .045f));
            default: // target flag
                return Min(Hoop(p, 0f, 0f, .33f, .062f), Circle(p, 0f, 0f, .13f));
        }
    }

    static float ArrowShape(Vector2 p, float scale)
    {
        // Solid direction arrow with a concave tail.
        Vector2 q = new Vector2(Mathf.Abs(p.x), p.y) / scale;
        float side = Vector2.Dot(q - new Vector2(0f, .86f), new Vector2(1.46f, .58f).normalized);
        float tail = Vector2.Dot(q - new Vector2(0f, -.34f), new Vector2(-.26f, -.58f).normalized);
        return Mathf.Max(side, tail) * scale;
    }

    static float PinShape(Vector2 p, float grow)
    {
        // Round head on a straight-sided tip; the tip touches the target point.
        float head = Circle(p, 0f, .32f, .44f + grow);
        float x = Mathf.Abs(p.x);
        Vector2 n = new Vector2(1.16f, -.40f).normalized;
        float tip = Mathf.Max(Vector2.Dot(new Vector2(x, p.y) - new Vector2(0f, -.80f - grow * 1.6f), n), p.y - .32f);
        return Min(head, tip);
    }

    static float Cover(float distance) => Mathf.Clamp01(.5f - distance * Size * .5f);
    static Color Over(Color under, Color over, float alpha)
    {
        alpha *= over.a;
        float a = alpha + under.a * (1f - alpha);
        if (a < .0001f) return Color.clear;
        Color c = (over * alpha + under * (under.a * (1f - alpha))) / a;
        c.a = a; return c;
    }

    static Color Sample(int type, Vector2 p)
    {
        Color dark = new Color(.035f, .055f, .07f, 1f), accent = Accent(type);
        if (type == Ring)
        {
            float r = p.magnitude;
            return new Color(1f, 1f, 1f, Mathf.Max(Cover(Mathf.Abs(r - .84f) - .055f), Mathf.Clamp01(1f - Mathf.Abs(r - .84f) / .16f) * .35f));
        }
        if (type == Halo) { float r = Mathf.Clamp01(1f - p.magnitude); return new Color(1f, 1f, 1f, r * r * (3f - 2f * r)); }
        if (type == Arrow)
        {
            float tip = Min(Line(p, -.52f, -.30f, 0f, .42f, .20f), Line(p, .52f, -.30f, 0f, .42f, .20f));
            return new Color(1f, 1f, 1f, Cover(tip));
        }
        if (type == Player)
        {
            float shape = ArrowShape(p, .98f);
            Color c = new Color(0f, 0f, 0f, Mathf.Clamp01(1f - (shape + .02f) / .17f) * .50f);
            c = Over(c, dark, Cover(shape + .0f));
            c = Over(c, Color.white, Cover(shape + .055f));
            return Over(c, Color.Lerp(accent, Color.black, p.x > 0f ? .22f : 0f), Cover(shape + .145f));
        }
        if (type == Pin)
        {
            float shape = PinShape(p, .07f);
            Color c = new Color(0f, 0f, 0f, Mathf.Clamp01(1f - shape / .13f) * .45f);
            c = Over(c, dark, Cover(shape));
            c = Over(c, Color.white, Cover(PinShape(p, .01f)));
            c = Over(c, accent, Cover(PinShape(p, -.06f)));
            c = Over(c, Color.white, Cover(Circle(p, 0f, .32f, .20f)));
            return Over(c, dark, Cover(Circle(p, 0f, .32f, .085f)));
        }
        if (type == Lock)
        {
            float body = Circle(p, 0f, 0f, .88f);
            Color c = Over(Color.clear, dark, Cover(body));
            c = Over(c, new Color(1f, .80f, .30f), Cover(Mathf.Abs(Circle(p, 0f, 0f, .74f)) - .05f));
            float glyph = Min(Box(p, 0f, -.17f, .36f, .27f), Mathf.Max(Hoop(p, 0f, .12f, .22f, .075f), .10f - p.y));
            return Over(c, new Color(1f, .86f, .48f), Cover(glyph));
        }
        // Category badge: shadow, dark outline, white rim, coloured disc, symbol.
        float radius = p.magnitude;
        Color result = new Color(0f, 0f, 0f, Mathf.Clamp01(1f - (Vector2.Distance(p, new Vector2(0f, -.05f)) - .80f) / .15f) * .50f);
        result = Over(result, dark, Cover(radius - .875f));
        result = Over(result, Color.white, Cover(radius - .815f));
        Color disc = Color.Lerp(Color.Lerp(accent, Color.black, .20f), Color.Lerp(accent, Color.white, .10f), p.y * .5f + .5f);
        result = Over(result, disc, Cover(radius - .735f));
        float luminance = accent.r * .30f + accent.g * .59f + accent.b * .11f;
        return Over(result, luminance > .60f ? dark : Color.white, Cover(Symbol(type, p / 1.10f) * 1.10f));
    }

    static Texture2D Create(int type)
    {
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true) {
            name = "Neon map symbol " + type, hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, mipMapBias = -.35f };
        var pixels = new Color32[Size * Size];
        for (int y = 0; y < Size; y++) for (int x = 0; x < Size; x++)
        {
            Color c = Sample(type, new Vector2((x + .5f) / Size * 2f - 1f, (y + .5f) / Size * 2f - 1f));
            pixels[y * Size + x] = c;
        }
        tex.SetPixels32(pixels); tex.Apply(true, true); return tex;
    }
    public void Destroy() { for (int i = 0; i < icons.Length; i++) { if (icons[i] != null) Object.Destroy(icons[i]); icons[i] = null; } }
}

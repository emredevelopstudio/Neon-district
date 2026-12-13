using UnityEngine;

// IMGUI prefab: reused for every point; no Canvas, extra cameras or per-marker Update.
public sealed class NeonMapMarkerView : MonoBehaviour
{
    public NeonMapMarkerConfig configuration;
    internal void Draw(Vector2 p, NeonMapCategory category, NeonMapIcons icons, float scale,
        bool selected, int count, GUIStyle badge)
    {
        float size = configuration.markerSize * scale;
        if (selected)
        {
            var glow = new Rect(p.x - size * .66f, p.y - size * .66f, size * 1.32f, size * 1.32f);
            Color old = GUI.color; GUI.color = new Color(1, 1, 1, .28f);
            GUI.DrawTexture(glow, icons.Get(configuration.Get(category).icon)); GUI.color = old;
        }
        GUI.DrawTexture(new Rect(p.x - size * .5f, p.y - size * .5f, size, size), icons.Get(configuration.Get(category).icon));
        if (count > 1)
        {
            Rect r = new Rect(p.x + size * .18f, p.y - size * .70f, 25 * scale, 22 * scale);
            NeonGarageMenuTheme.Fill(r, NeonGarageMenuTheme.Accent);
            GUI.Label(r, count.ToString(), badge);
        }
    }
}

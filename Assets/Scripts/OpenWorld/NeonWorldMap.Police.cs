using UnityEngine;

public sealed partial class NeonWorldMap
{
    private NeonCityHeatSystem policeHeat;
    private Material policeOverlayMaterial;
    internal NeonPolicePursuitController CurrentPoliceMap
    {
        get
        {
            if (policeHeat == null && car != null) policeHeat = car.GetComponent<NeonCityHeatSystem>();
            return policeHeat?.MapPursuit;
        }
    }

    private static readonly Vector2[] PoliceCircle = MakePoliceCircle();
    private static Vector2[] MakePoliceCircle()
    {
        var circle = new Vector2[48];
        for (int i = 0; i < circle.Length; i++)
        {
            float angle = i * (Mathf.PI * 2f / circle.Length);
            circle[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
        return circle;
    }

    private void DrawPoliceZones(Rect viewport, Vector2 mapCenter, float span, bool large)
    {
        if (Event.current.type != EventType.Repaint || CurrentPoliceMap is not { ZoneCount: > 0 } chase) return;
        if (policeOverlayMaterial == null)
        {
            var shader = Resources.Load<Shader>("NeonMap/PoliceOverlay");
            if (shader == null || !shader.isSupported) return;
            policeOverlayMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }
        if (!policeOverlayMaterial.SetPass(0)) return;
        float outline = Mathf.Min(chase.Radius * .23f, span / viewport.width * (large ? 1.9f : 1.5f));
        float outer = chase.Radius, inner = outer - outline;
        float pixels = outer * viewport.width / span;
        GL.PushMatrix();
        GL.LoadPixelMatrix(0f, Screen.width, Screen.height, 0f);
        GL.modelview = Matrix4x4.identity;
        GL.Begin(GL.TRIANGLES);
        for (int j = 0; j < chase.ZoneCount; j++)
        {
            Vector2 center = chase.ZoneAt(j);
            var screen = Project(center, viewport, mapCenter, span, large);
            if (!viewport.Overlaps(new Rect(screen.x - pixels, screen.y - pixels, pixels * 2, pixels * 2))) continue;
            GL.Color(new Color(.90f, .19f, .31f, .15f));
            for (int i = 0; i < PoliceCircle.Length; i++)
            {
                Vector2 a = PoliceCircle[i], b = PoliceCircle[(i + 1) % PoliceCircle.Length];
                DrawSurfaceTriangle(center, center + a * inner, center + b * inner, viewport, mapCenter, span, large);
            }
            GL.Color(new Color(1f, .39f, .46f, .72f));
            for (int i = 0; i < PoliceCircle.Length; i++)
            {
                Vector2 a = PoliceCircle[i], b = PoliceCircle[(i + 1) % PoliceCircle.Length];
                DrawSurfaceTriangle(center + a * inner, center + a * outer, center + b * outer, viewport, mapCenter, span, large);
                DrawSurfaceTriangle(center + a * inner, center + b * outer, center + b * inner, viewport, mapCenter, span, large);
            }
        }
        GL.End();
        GL.PopMatrix();
    }

    private void DisposePoliceOverlay()
    {
        if (policeOverlayMaterial != null) Destroy(policeOverlayMaterial);
    }

    private void DrawPoliceIcons(Rect viewport, Vector2 mapCenter, float span, bool large)
    {
        if (Event.current.type != EventType.Repaint || CurrentPoliceMap is not { Count: > 0 } chase) return;
        float size = large ? 24f * MapScale : 22f;
        float phase = NeonPolicePursuitData.Current.mapFlashSeconds;
        Color tint = (Mathf.FloorToInt(Time.unscaledTime / phase) & 1) == 0 ? new Color(.26f, .66f, 1f) : new Color(1f, .30f, .38f);
        for (int i = 0; i < chase.Count; i++)
        {
            Vector2 point = Project(chase.PatrolAt(i), viewport, mapCenter, span, large);
            if (large)
            {
                if (!MarkerInset(viewport).Contains(point)) continue;
            }
            else point = viewport.center + Vector2.ClampMagnitude(point - viewport.center, miniClipRadius - size * .52f);
            DrawIcon(point, size, "POLICE", tint);
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Shared destinations and signed public-road corridor east of the city.</summary>
public static class NeonEastLink
{
    public const string CityCurve = "east-link:city";
    public const string SuzukaCurve = "east-link:suzuka";
    public const string WestExit = "Neon-West";
    public const string CityExit = "Neon-Ost";
    public const string RaceExit = "Rennsport-Ost";
    public const string LinkName = "Ostzubringer";
    public const string SuzukaName = "Suzuka";
    public const string RingName = "Neon Ring";
    // Snap to the inbound public lane at the gate. Its centre is unambiguous
    // where the two-way access survey overlaps the existing straight road.
    public static Vector3 SuzukaArrival => NeonSuzukaCircuit.Entrance + new Vector3(-2f, 0, -3.5f);

    public readonly struct Straight
    {
        public readonly bool Vertical;
        public readonly float Axis, Start, End;
        public Straight(bool vertical, float axis, float start, float end)
        { Vertical = vertical; Axis = axis; Start = start; End = end; }
        public Vector3 Point(float station) => Vertical
            ? new Vector3(Axis, NeonOpenWorldRoads.RoadHeight, station)
            : new Vector3(station, NeonOpenWorldRoads.RoadHeight, Axis);
    }

    public static readonly IReadOnlyList<Straight> Straights = Array.AsReadOnly(new[]
    {
        new Straight(true, 4000, -4650, 2530),
        new Straight(false, 0, 1000, 3500),
        new Straight(false, -2000, 4500, 4900)
    });

    public static string MotorwayBoard(float axis) => axis < 0
        ? $"A 7   {WestExit}\nInnenstadt · Werkstatt\nAusfahrt 200 m  ↗"
        : $"A 7   {CityExit}\nNeon Ridge · Innenstadt-Ost\nAusfahrt 200 m  ↗";

    public static bool IsConnector(string source) => source == CityCurve || source == SuzukaCurve;

    public static float CruiseKmh(NeonEuropeanRoadNetwork.Road road)
    {
        if (road.Kind == NeonEuropeanRoadNetwork.RoadKind.Roundabout) return 25f;
        if (road.SourceId.StartsWith(NeonEuropeanRoadNetwork.MasterPlanRoundaboutPrefix, StringComparison.Ordinal)) return 30f;
        if (road.Kind == NeonEuropeanRoadNetwork.RoadKind.Motorway) return 125f;
        if (road.Kind == NeonEuropeanRoadNetwork.RoadKind.Ramp) return 60f;
        if (road.Kind == NeonEuropeanRoadNetwork.RoadKind.Access || road.Kind == NeonEuropeanRoadNetwork.RoadKind.Pit) return 35f;
        if (IsConnector(road.SourceId)) return 85f;
        foreach (var leg in Straights)
        {
            Vector3 a = road.Points[0], b = road.Points[road.Points.Count - 1];
            float acrossA = leg.Vertical ? a.x : a.z, acrossB = leg.Vertical ? b.x : b.z;
            float along = leg.Vertical ? (a.z + b.z) * .5f : (a.x + b.x) * .5f;
            if (Mathf.Abs(acrossA - leg.Axis) < .05f && Mathf.Abs(acrossB - leg.Axis) < .05f &&
                along >= leg.Start && along <= leg.End) return 95f;
        }
        Vector3 mid = road.Points[road.Points.Count / 2];
        return Mathf.Abs(mid.x) <= 1000f && Mathf.Abs(mid.z) <= 1000f ? 40f : 65f;
    }

    public static string Instruction(NeonEuropeanRoadNetwork.Movement move)
    {
        string source = move.To.Road.SourceId;
        if (source == move.From.Road.SourceId) return null;
        if (source == "autobahn20:terminal:east:exit") return RaceExit + " · " + LinkName;
        if (source == SuzukaCurve) return move.To.Forward ? LinkName : SuzukaName;
        if (source == CityCurve) return move.To.Forward ? LinkName : "Innenstadt";
        if (source == "neon-ring:access") return RingName;
        if (source == "suzuka:access") return SuzukaName;
        if (source.StartsWith("p5a3:motorway:ramp:west:", StringComparison.Ordinal) && source.EndsWith(":exit", StringComparison.Ordinal)) return WestExit;
        if (source.StartsWith("p5a3:motorway:ramp:east:", StringComparison.Ordinal) && source.EndsWith(":exit", StringComparison.Ordinal)) return CityExit;
        return null;
    }

    private readonly struct Sign
    {
        public readonly Vector3 Point, Travel;
        public readonly string Text;
        public readonly bool Motorway;
        public Sign(float x, float z, Vector3 travel, string text, bool motorway = false)
        {
            Point = new Vector3(x, motorway ? NeonPhase5A3Highway.HighwayY(x) : NeonOpenWorldRoads.RoadHeight, z);
            Travel = travel; Text = text; Motorway = motorway;
        }
    }

    private static readonly Sign[] Signs =
    {
        new Sign(3670, NeonPhase5A3Highway.CenterZ(3670) - 14.5f, Vector3.right, $"{RaceExit}\nSuzuka · Neon Ring\n300 m", true),
        new Sign(3989, 2250, Vector3.back, $"{LinkName}\nSuzuka · Neon Ring\n↑"),
        new Sign(3300, -10, Vector3.right, $"{LinkName}\nSuzuka · Neon Ring\n↗  200 m"),
        new Sign(3989, -1270, Vector3.back, $"{SuzukaName}  ↖  230 m\n{RingName}  ↑"),
        new Sign(3989, -1510, Vector3.back, $"{RingName}  ↑"),
        new Sign(3989, -4420, Vector3.back, $"{RingName}\n←  230 m"),
        new Sign(4740, -2010, Vector3.right, $"{SuzukaName}\n↑  160 m"),
        new Sign(4011, -760, Vector3.forward, "Innenstadt  ↖  260 m\nA 7  ↑"),
        new Sign(4700, -1990, Vector3.left, $"{LinkName}\nA 7 · Innenstadt  ↗")
    };

    public static void BuildSigns(Transform parent, int x, int z)
    {
        var blue = Resources.Load<Material>("NeonAutobahn20/SignBlue");
        var steel = Resources.Load<Material>("NeonAutobahn20/Steel");
        if (blue == null || steel == null) return;
        foreach (var sign in Signs)
        {
            if (NeonWorldStreamer.Cell(sign.Point) != new Vector2Int(x, z)) continue;
            var root = new GameObject("Wegweiser " + sign.Text.Replace('\n', ' '));
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(sign.Point, Quaternion.LookRotation(sign.Travel, Vector3.up));
            var owner = root.AddComponent<NeonPhase5A3HighwayOwner>();
            Material board = blue;
            if (!sign.Motorway)
            {
                board = new Material(blue) { color = new Color(1f, .83f, .20f) };
                if (board.HasProperty("_BaseColor")) board.SetColor("_BaseColor", board.color);
                owner.Own(board);
            }
            const float width = 5.9f, height = 2.3f;
            float panelY = 3.65f;
            if (sign.Motorway)
            {
                // Keep the outer lower corner above the rising cut slope.
                Vector3 outerEdge = sign.Point + root.transform.right * (width * .5f);
                float slope = Mathf.Max(OpenWorldLandscape.GroundSurfaceHeight(outerEdge.x, outerEdge.z),
                    OpenWorldLandscape.BaseGroundSurfaceHeight(outerEdge.x, outerEdge.z));
                panelY = Mathf.Max(5.35f, slope - sign.Point.y + height * .5f + .75f);
            }
            Panel("Schildfläche", new Vector3(0, panelY, 0), new Vector3(width, height, .13f), board);
            float ground = OpenWorldLandscape.GroundSurfaceHeight(sign.Point.x, sign.Point.z);
            float postBase = Mathf.Min(0, ground - sign.Point.y) - .16f;
            float postTop = panelY - height * .5f + .16f;
            Panel("Pfosten", new Vector3(0, (postBase + postTop) * .5f, 0),
                new Vector3(.12f, postTop - postBase, .12f), steel);
            var face = new GameObject("Zieltext");
            face.transform.SetParent(root.transform, false);
            face.transform.localPosition = new Vector3(0, panelY, -.075f);
            var label = face.AddComponent<TextMesh>();
            label.text = sign.Text; label.anchor = TextAnchor.MiddleCenter; label.alignment = TextAlignment.Center;
            label.fontSize = 64; label.characterSize = .09f;
            label.color = sign.Motorway ? Color.white : new Color(.035f, .03f, .012f);
            face.AddComponent<NeonAutobahnDepthText>().Configure(label, owner);

            void Panel(string name, Vector3 position, Vector3 size, Material material)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = name; go.transform.SetParent(root.transform, false);
                go.transform.localPosition = position; go.transform.localScale = size;
                go.GetComponent<Renderer>().sharedMaterial = material;
                go.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                var collider = go.GetComponent<Collider>();
                collider.enabled = false;
                if (Application.isPlaying) UnityEngine.Object.Destroy(collider);
                else UnityEngine.Object.DestroyImmediate(collider);
            }
        }
    }
}

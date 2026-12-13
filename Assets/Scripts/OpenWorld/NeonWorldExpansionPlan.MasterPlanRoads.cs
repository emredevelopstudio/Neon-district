using System;
using System.Collections.Generic;
using UnityEngine;

// Builds the roads drawn on the in-game world map (Resources/NeonMap/MasterPlan)
// wherever the 3D world has none yet. Each addition is an ordinary infill road:
// a chunk-owned ribbon with collision, kerbs, footways, paint and street life,
// registered for GPS and AI traffic like every other infill street.
//
// Existing content always wins. A plan road is only built where its corridor
// is free of buildings, parcels, protected sites and other roads, and only if
// both ends meet a real road (a kilometre axis or an earlier plan road), so the
// network stays connected and never ends in a dead end.
// Diagnostic comparison: -neon-masterplan-roads-off.
public static partial class NeonWorldExpansionPlan
{
    static readonly bool masterPlanRoads = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-masterplan-roads-off") < 0;
    public static bool MasterPlanRoadsEnabled => Enabled && masterPlanRoads;
    public static int MasterPlanRoadCount { get; private set; }
    public static int MasterPlanPlotCount { get; private set; }
    public static float MasterPlanMetres { get; private set; }
    public static float MasterPlanCoveredMetres { get; private set; }
    public static float MasterPlanCandidateMetres { get; private set; }
    public static string MasterPlanSummary { get; private set; } = "not planned";

    const float PlanStep = 4f, PlanGrade = .12f, PlanJunctionGrade = .20f, PlanJunctionZone = 15f, PlanMaxFill = 3.5f;
    enum PlanState : byte { Free, Fringe, Axis, Fresh, Blocked }

    sealed class PlanAxis
    {
        public Rect rect; public bool vertical; public float line, half, from, to;
        public readonly List<float> ports = new List<float>();
        public readonly List<int> portLines = new List<int>();
    }
    sealed class PlanJoin { public Vector3 point; }
    enum PlanEndKind { Axis, Fresh, Virtual, Open }
    sealed class PlanLink { public PlanRun source; public Vector3 point; }
    static readonly Vector4 NoClip = new Vector4(0f, 0f, -1e7f, 0f);
    sealed class PlanEnd
    {
        public PlanEndKind kind; public Vector3 point; public Vector4 clip; public Vector2 inward;
        public PlanRun target; public int targetLine = -1;
    }
    // One continuous candidate street between two junctions. Runs are planned
    // first, then kept only if every junction they rely on is really built.
    sealed class PlanRun
    {
        public string id; public int line; public float width; public NeonMasterPlan.RoadClass cls;
        public List<Vector3> path; public Road proxy; public bool alive = true, retained;
        public PlanEnd start, end;
        public readonly List<PlanLink> joinsHere = new List<PlanLink>();
    }
    sealed class LineJunction { public int line; public Vector2 point; }
    static readonly List<PlanRun> planRuns = new List<PlanRun>();
    static readonly Dictionary<Road, PlanRun> runOf = new Dictionary<Road, PlanRun>();
    static LineJunction[,] lineJunctions;

    static List<PlanAxis> planAxes;
    static readonly List<Road> planRoads = new List<Road>();
    static readonly List<PlanJoin> planJoins = new List<PlanJoin>();
    static int splitCounter;
    // Diagnostics: blocked metres per reason and rejected runs per reason.
    public static readonly Dictionary<string, float> PlanBlockedMetres = new Dictionary<string, float>();
    public static readonly Dictionary<string, int> PlanRejectedRuns = new Dictionary<string, int>();
    static string lastBlock, lastReject;
    public static readonly List<string> PlanDebugLines = new List<string>();
    public static readonly List<string> PlanDebugRuns = new List<string>();
    static void Note(Dictionary<string, int> map, string key, int amount = 1) { map.TryGetValue(key, out int v); map[key] = v + amount; }

    static float PlanWidth(NeonMasterPlan.RoadClass cls) => cls switch
    {
        NeonMasterPlan.RoadClass.Main => 11f,
        NeonMasterPlan.RoadClass.Minor => 9f,
        _ => 7f
    };

    static void PlanMasterRoads()
    {
        planRoads.Clear(); planJoins.Clear(); splitCounter = 0; PlanBlockedMetres.Clear(); PlanRejectedRuns.Clear(); PlanDebugLines.Clear(); PlanDebugRuns.Clear();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        MasterPlanRoadCount = 0; MasterPlanPlotCount = 0; MasterPlanMetres = 0f; MasterPlanCoveredMetres = 0f; MasterPlanCandidateMetres = 0f;
        var plan = NeonMasterPlan.Load();
        if (plan == null) { MasterPlanSummary = "master plan unavailable"; return; }
        planKey = BakeKey();
        if (!planDetours && TryLoadBake(planKey, watch)) return;
        planAxes = new List<PlanAxis>();
        foreach (var r in oldSurfaces)
        {
            bool vertical = r.height > r.width;
            float half = (vertical ? r.width : r.height) * .5f, length = vertical ? r.height : r.width;
            float line = vertical ? r.center.x : r.center.y;
            // These rectangles are the actual asphalt source, including the
            // existing 250 m city streets and four short infill streets. Their
            // centre lines are also imported by the shared navigation graph.
            bool kilometreAxis = Mathf.Abs(half - NeonOpenWorldRoads.RoadWidth * .5f) < .05f &&
                Mathf.Abs(line - Mathf.Round(line / 1000f) * 1000f) < .05f;
            bool cityStreet = length >= 240f && Mathf.Abs(line) < 1000f &&
                (Mathf.Abs(half - 5f) < .05f || Mathf.Abs(half - 10f) < .05f) &&
                (vertical ? r.yMin >= -1000f && r.yMax <= 1000f : r.xMin >= -1000f && r.xMax <= 1000f);
            if (length < 60f || (!kilometreAxis && !cityStreet)) continue;
            planAxes.Add(new PlanAxis { rect = r, vertical = vertical, line = line, half = half,
                from = vertical ? r.yMin : r.xMin, to = vertical ? r.yMax : r.xMax });
        }
        var order = new List<NeonMasterPlan.Line>();
        foreach (var line in plan.Lines)
            if (line.cls == NeonMasterPlan.RoadClass.Main || line.cls == NeonMasterPlan.RoadClass.Minor ||
                line.cls == NeonMasterPlan.RoadClass.Residential || line.cls == NeonMasterPlan.RoadClass.Service)
            {
                // Roundabout and cloverleaf symbols are small closed circles;
                // built partially they would leave half-circle stubs.
                bool closed = line.points.Length > 2 && Vector2.Distance(line.points[0], line.points[line.points.Length - 1]) < 1f;
                if (closed && Length(line.points) < 600f) continue;
                order.Add(line);
            }
        // Major roads claim their corridors first; streets then join them.
        order.Sort((a, b) => b.cls != a.cls ? Rank(b.cls).CompareTo(Rank(a.cls)) : Length(b.points).CompareTo(Length(a.points)));
        planRuns.Clear(); runOf.Clear();
        // Existing neighbourhood streets stay in their original cells with
        // their original parcels. Planning proxies let new map roads join
        // them; retained geometry is never emitted a second time or trimmed.
        foreach (var road in roads)
        {
            if (road.masterPlan || road.points == null || road.points.Length < 2) continue;
            var run = new PlanRun { id = road.id, line = -1, width = road.width,
                cls = NeonMasterPlan.RoadClass.Residential, path = new List<Vector3>(road.points),
                proxy = road, retained = true,
                start = new PlanEnd { kind = PlanEndKind.Axis, point = road.points[0], clip = NoClip },
                end = new PlanEnd { kind = PlanEndKind.Axis, point = road.points[road.points.Length - 1], clip = NoClip } };
            planRuns.Add(run); runOf[road] = run; planRoads.Add(road);
        }
        FindLineJunctions(order);
        int lineIndex = 0, rejected = 0;
        foreach (var line in order) rejected += PlanLine(line, lineIndex++);
        var linksBefore = new Dictionary<PlanRun, int>();
        foreach (var run in planRuns) linksBefore[run] = run.joinsHere.Count;
        rejected += ResolveRuns();
        if (planDetours)
            foreach (var run in planRuns)
                if (run.cls == NeonMasterPlan.RoadClass.Main)
                {
                    int linked = 0; foreach (var l in run.joinsHere) if (IsLinked(l)) linked++;
                    PlanDebugRuns.Add($"{run.id} alive={run.alive} len={run.proxy.length:F0} start={run.start.kind} end={run.end.kind} links={run.joinsHere.Count} linked={linked} " +
                        $"from=({run.path[0].x:F0},{run.path[0].z:F0}) to=({run.path[run.path.Count - 1].x:F0},{run.path[run.path.Count - 1].z:F0})");
                }
        // Replace the planning proxies by chunk-owned pieces, then join them.
        planRoads.Clear();
        int alive = 0;
        foreach (var run in planRuns)
        {
            if (!run.alive || run.retained) continue;
            alive++;
            foreach (var e in new[] { run.start, run.end })
                if ((e.kind == PlanEndKind.Fresh || e.kind == PlanEndKind.Virtual) && e.target != null &&
                    (Flat(e.point, e.target.path[0]) < .5f || Flat(e.point, e.target.path[e.target.path.Count - 1]) < .5f)) e.clip = NoClip;
            SplitIntoCells(run.path, run.width, run.cls, run.start.clip, run.end.clip, run.id);
            foreach (var end in new[] { run.start, run.end })
                if (end.kind == PlanEndKind.Fresh || end.kind == PlanEndKind.Virtual) planJoins.Add(new PlanJoin { point = end.point });
        }
        ApplyJoins();
        planningDistrictExtension = true;
        planPlots.Clear();
        foreach (var road in planRoads) AddPlanPlots(road);
        planningDistrictExtension = false;
        foreach (var road in planRoads) MasterPlanMetres += road.length;
        MasterPlanRoadCount = planRoads.Count;
        MasterPlanSummary = $"retained neighbourhood streets={PreservedInfillRoadCount} (parcels {PreservedInfillPlotCount}); plan lines={order.Count}; candidate={MasterPlanCandidateMetres / 1000f:F1} km; already real={MasterPlanCoveredMetres / 1000f:F1} km; " +
            $"built={MasterPlanMetres / 1000f:F1} km in {MasterPlanRoadCount} pieces; rejected runs={rejected}; plots={MasterPlanPlotCount}; planMs={watch.Elapsed.TotalMilliseconds:F0}";
        if (!planDetours) MasterPlanSummary += "; live (no baked layout for this world)";
        Debug.Log("MASTER PLAN ROADS: " + MasterPlanSummary);
    }

    // ------------------------------------------------------------------ bake
    // The editor bake (NeonMasterPlanRoadsReport.Bake) runs the slow detour
    // planner once and stores the result. The game loads it instantly when the
    // plan text and every input it was planned around are unchanged; otherwise
    // it falls back to the quick live planner without detours.
    const string BakeResource = "NeonMap/MasterPlanRoads";
    [Serializable] sealed class PlanBake { public int format = 1; public string key, summary; public Road[] roads; public Plot[] plots; public int[] plotCells; }
    static string planKey;
    static readonly List<KeyValuePair<int, Plot>> planPlots = new List<KeyValuePair<int, Plot>>();
    static string BakeKey()
    {
        ulong hash = 14695981039346656037UL;
        void Add(float v) { unchecked { hash ^= (uint)Mathf.RoundToInt(v); hash *= 1099511628211UL; } } // whole metres: identical in editor and player
        var text = Resources.Load<TextAsset>("NeonMap/MasterPlan");
        if (text != null) foreach (char ch in text.text) Add(ch);
        foreach (var r in oldSurfaces) { Add(r.x); Add(r.y); Add(r.width); Add(r.height); }
        for (int z = 0; z < 10; z++) for (int x = 0; x < 10; x++)
        {
            var c = cells[x, z]; Add(c.existing.Count); Add(c.roads.Count); Add(c.plots.Count);
            foreach (var r in c.existing) { Add(r.x); Add(r.y); Add(r.width); Add(r.height); }
            foreach (var road in c.roads) foreach (var q in road.points) { Add(q.x); Add(q.z); }
            foreach (var plot in c.plots) { Add(plot.bounds.x); Add(plot.bounds.y); }
        }
        return "v3-" + hash.ToString("x16");
    }
    static bool TryLoadBake(string key, System.Diagnostics.Stopwatch watch)
    {
        var asset = Resources.Load<TextAsset>(BakeResource);
        if (asset == null) return false;
        PlanBake bake;
        try { bake = JsonUtility.FromJson<PlanBake>(asset.text); } catch (Exception e) { Debug.LogWarning("Master plan road bake unreadable: " + e.Message); return false; }
        if (bake == null || bake.format != 1 || bake.key != key || bake.roads == null)
        { Debug.LogWarning("MASTER PLAN ROADS: baked layout is stale for this world; planning live without detours."); return false; }
        foreach (var road in bake.roads)
        {
            if (road.cellX < 0 || road.cellX > 9 || road.cellZ < 0 || road.cellZ > 9) continue;
            cells[road.cellX, road.cellZ].roads.Add(road); roads.Add(road); planRoads.Add(road);
            MasterPlanMetres += road.length;
        }
        if (bake.plots != null && bake.plotCells != null)
            for (int i = 0; i < bake.plots.Length && i < bake.plotCells.Length; i++)
            {
                int cell = bake.plotCells[i]; if (cell < 0 || cell >= 100) continue;
                cells[cell % 10, cell / 10].plots.Add(bake.plots[i]); MasterPlanPlotCount++;
            }
        MasterPlanRoadCount = planRoads.Count;
        MasterPlanSummary = bake.summary + $"; loaded from bake in {watch.Elapsed.TotalMilliseconds:F0} ms";
        Debug.Log("MASTER PLAN ROADS: " + MasterPlanSummary);
        return true;
    }
    /// <summary>Editor only: replan with detours and return the bake JSON.</summary>
    public static string BakeMasterPlanRoads()
    {
        planDetours = true;
        try { cells = null; roads = null; mouths = null; Ensure(); }
        finally { planDetours = false; }
        var bake = new PlanBake { key = planKey, summary = MasterPlanSummary, roads = planRoads.ToArray() };
        var plots = new List<Plot>(); var where = new List<int>();
        foreach (var pair in planPlots) { plots.Add(pair.Value); where.Add(pair.Key); }
        bake.plots = plots.ToArray(); bake.plotCells = where.ToArray();
        return JsonUtility.ToJson(bake);
    }
    static int Rank(NeonMasterPlan.RoadClass c) => c == NeonMasterPlan.RoadClass.Main ? 3 : c == NeonMasterPlan.RoadClass.Minor ? 2 : c == NeonMasterPlan.RoadClass.Residential ? 1 : 0;
    static float Length(Vector2[] p) { float l = 0f; for (int i = 1; i < p.Length; i++) l += Vector2.Distance(p[i - 1], p[i]); return l; }

    static List<Vector2> Resample(Vector2[] p)
    {
        var result = new List<Vector2>();
        if (p == null || p.Length < 2) return result;
        result.Add(p[0]); float carry = 0f;
        for (int i = 1; i < p.Length; i++)
        {
            Vector2 a = p[i - 1], b = p[i]; float d = Vector2.Distance(a, b);
            float s = PlanStep - carry;
            while (s <= d) { result.Add(Vector2.Lerp(a, b, s / d)); s += PlanStep; }
            carry = d - (s - PlanStep);
        }
        if (Vector2.Distance(result[result.Count - 1], p[p.Length - 1]) > PlanStep * .5f) result.Add(p[p.Length - 1]);
        return result;
    }

    // Returns the number of rejected candidate runs on this line.
    static int PlanLine(NeonMasterPlan.Line line, int lineIndex)
    {
        float width = PlanWidth(line.cls), half = width * .5f;
        currentLine = lineIndex;
        var samples = Resample(line.points);
        int n = samples.Count; if (n < 3) return 0;
        var state = new PlanState[n]; var axis = new PlanAxis[n]; var fresh = new Road[n]; var reason = new string[n];
        for (int i = 0; i < n; i++) { state[i] = Classify(samples[i], half, out axis[i], out fresh[i]); reason[i] = lastBlock; }
        if (planDetours) Detour(samples, state, axis, fresh, reason, half, line.cls);
        for (int i = 0; i < n; i++)
            if (state[i] == PlanState.Blocked && reason[i] != null && reason[i] != "outside world")
            { PlanBlockedMetres.TryGetValue(reason[i], out float m); PlanBlockedMetres[reason[i]] = m + PlanStep; }
        // Fringe samples (a road edge within reach, but not under the sample)
        // are only acceptable as the short approach to a junction.
        for (int i = 0; i < n; i++)
        {
            if (state[i] != PlanState.Fringe) continue;
            bool near = false;
            for (int k = Mathf.Max(0, i - 6); k <= Mathf.Min(n - 1, i + 6) && !near; k++)
                near = state[k] == PlanState.Axis || state[k] == PlanState.Fresh;
            if (!near) state[i] = PlanState.Blocked;
        }
        for (int i = 1; i < n; i++)
        {
            float d = Vector2.Distance(samples[i - 1], samples[i]);
            bool covered = state[i] == PlanState.Axis || state[i] == PlanState.Fresh;
            if (NeonWorldBounds.World.Contains(samples[i])) { MasterPlanCandidateMetres += d; if (covered) MasterPlanCoveredMetres += d; }
        }
        if (planDetours)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(lineIndex).Append(' ').Append(line.cls).Append(' ');
            for (int i = 0; i < n; i++)
                sb.Append(samples[i].x.ToString("F0")).Append(',').Append(samples[i].y.ToString("F0")).Append(',')
                  .Append("FfAFB"[(int)state[i]]).Append(state[i] == PlanState.Blocked && reason[i] != null ? reason[i].Replace(' ', '_') : "").Append(';');
            PlanDebugLines.Add(sb.ToString());
        }
        int rejected = 0, runIndex = 0;
        bool Open(int k) => state[k] == PlanState.Free || state[k] == PlanState.Fringe;
        bool IsPort(int k) => state[k] == PlanState.Axis || state[k] == PlanState.Fresh;
        var atStart = lineJunctions[lineIndex, 0]; var atEnd = lineJunctions[lineIndex, 1];
        for (int i = 0; i < n; i++)
        {
            if (!Open(i)) continue;
            int j = i; while (j < n && Open(j)) j++;
            lastReject = "unknown";
            if (!BuildRun(samples, i, j - 1, axis, fresh, width, line.cls, lineIndex, runIndex++,
                    i > 0 && IsPort(i - 1), j < n && IsPort(j), i == 0 ? atStart : null, j >= n ? atEnd : null))
            { rejected++; Note(PlanRejectedRuns, lastReject); }
            i = j;
        }
        return rejected;
    }

    // A plan line that ends on another plan line forms a junction with it,
    // even before that other line is built ("virtual" junction).
    static void FindLineJunctions(List<NeonMasterPlan.Line> order)
    {
        lineJunctions = new LineJunction[order.Count, 2];
        for (int a = 0; a < order.Count; a++)
        {
            var pts = order[a].points; if (pts == null || pts.Length < 2) continue;
            if (Vector2.Distance(pts[0], pts[pts.Length - 1]) < 1f) continue; // closed loop
            for (int e = 0; e < 2; e++)
            {
                Vector2 end = e == 0 ? pts[0] : pts[pts.Length - 1];
                float best = 15f;
                for (int b = 0; b < order.Count; b++)
                {
                    if (b == a) continue;
                    var q = order[b].points;
                    for (int i = 1; i < q.Length; i++)
                    {
                        Vector2 c = q[i - 1], d = q[i] - c;
                        float t = Mathf.Clamp01(Vector2.Dot(end - c, d) / Mathf.Max(.0001f, d.sqrMagnitude));
                        Vector2 hit = c + d * t; float dist = Vector2.Distance(hit, end);
                        if (dist < best) { best = dist; lineJunctions[a, e] = new LineJunction { line = b, point = hit }; }
                    }
                }
            }
        }
    }

    // Editor bakes may shift a street up to +-28 m sideways around buildings,
    // parcels and other obstacles. Dynamic programming picks the smallest
    // offsets that keep the street clear, changing at most 2 m per 4 m step.
    static bool planDetours;
    static void Detour(List<Vector2> samples, PlanState[] state, PlanAxis[] axis, Road[] fresh, string[] reason, float half, NeonMasterPlan.RoadClass cls)
    {
        int n = samples.Count, K = cls == NeonMasterPlan.RoadClass.Main || cls == NeonMasterPlan.RoadClass.Minor ? 14 : 10, W = 2 * K + 1;
        const float Lateral = 2f, Window = 16;
        bool Hard(int i) => state[i] == PlanState.Blocked && reason[i] != "outside world" && reason[i] != "city core" && reason[i] != "motorway";
        var near = new bool[n]; bool any = false;
        for (int i = 0; i < n; i++) if (Hard(i)) { any = true; for (int k = Mathf.Max(0, i - (int)Window); k <= Mathf.Min(n - 1, i + (int)Window); k++) near[k] = true; }
        if (!any) return;
        var normals = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            Vector2 t = samples[Mathf.Min(n - 1, i + 1)] - samples[Mathf.Max(0, i - 1)];
            normals[i] = new Vector2(-t.y, t.x).normalized;
        }
        var st = new PlanState[n, W]; var ax = new PlanAxis[n, W]; var fr = new Road[n, W]; var why = new string[n, W];
        var cost = new float[n, W]; var from = new int[n, W];
        float Cost(PlanState s0) => s0 == PlanState.Blocked ? 500f : s0 == PlanState.Fringe ? 8f : 0f;
        for (int i = 0; i < n; i++)
            for (int k = 0; k < W; k++)
            {
                int off = k - K;
                if (off == 0) { st[i, k] = state[i]; ax[i, k] = axis[i]; fr[i, k] = fresh[i]; why[i, k] = reason[i]; }
                else if (!near[i]) { st[i, k] = PlanState.Blocked; why[i, k] = "detour window"; }
                else { st[i, k] = Classify(samples[i] + normals[i] * off * Lateral, half, out ax[i, k], out fr[i, k]); why[i, k] = lastBlock; }
            }
        for (int k = 0; k < W; k++) cost[0, k] = Cost(st[0, k]) + Mathf.Abs(k - K) * (k == K ? 0f : 1000f);
        for (int i = 1; i < n; i++)
            for (int k = 0; k < W; k++)
            {
                float best = float.PositiveInfinity; int arg = k;
                for (int d = -1; d <= 1; d++)
                {
                    int q = k + d; if (q < 0 || q >= W) continue;
                    float c = cost[i - 1, q] + (d != 0 ? .4f : 0f);
                    if (c < best) { best = c; arg = q; }
                }
                cost[i, k] = best + Cost(st[i, k]) + Mathf.Abs(k - K) * .05f;
                from[i, k] = arg;
            }
        // Both line ends stay on the drawn plan position.
        int pick = K;
        for (int i = n - 1; i >= 0; i--)
        {
            int off = pick - K;
            if (off != 0) samples[i] = samples[i] + normals[i] * off * Lateral;
            state[i] = st[i, pick]; axis[i] = ax[i, pick]; fresh[i] = fr[i, pick]; reason[i] = why[i, pick];
            if (i > 0) pick = from[i, pick];
        }
    }

    static PlanState Classify(Vector2 p, float half, out PlanAxis onAxis, out Road onFresh)
    {
        onAxis = null; onFresh = null;
        float x = p.x, z = p.y;
        lastBlock = null;
        if (x < NeonWorldBounds.MinX + 40f || x > NeonWorldBounds.MaxX - 40f || z < NeonWorldBounds.MinZ + 40f || z > NeonWorldBounds.MaxZ - 40f)
        { lastBlock = "outside world"; return PlanState.Blocked; }
        foreach (var a in planAxes) if (a.rect.Contains(p)) { onAxis = a; return PlanState.Axis; }
        // City building footprints, villa grounds and accepted parcels are
        // protected below; free corridors can connect to the real city grid.
        float nearest = float.PositiveInfinity;
        foreach (var r in oldSurfaces)
        {
            float d = Distance(r, x, z);
            if (d <= 0f) { lastBlock = "other old surface"; return PlanState.Blocked; } // apron, city street
            nearest = Mathf.Min(nearest, d);
        }
        foreach (var road in planRoads)
        {
            float d = PathDistance(road, x, z);
            if (d < road.width * .5f - .5f) { onFresh = road; return PlanState.Fresh; }
            nearest = Mathf.Min(nearest, d - road.width * .5f);
        }
        lastBlock = PlanCorridorBlock(x, z, half);
        if (lastBlock != null) return PlanState.Blocked;
        return nearest < half + 3f ? PlanState.Fringe : PlanState.Free;
    }

    static string PlanCorridorBlock(float x, float z, float half)
    {
        float m = half + 8f;
        if (NeonMasterPlanRoundabouts.Reserves(x,z,m)) return "master plan roundabout";
        if (x * x + z * z < (250f + m) * (250f + m)) return "villa reserve";
        if (NeonDestinations.Reserves(x, z, m)) return "destination reserve";
        if (NeonMotorsportTurningHead.Contains(x, z, m + 3f)) return "turning head";
        if (OpenWorldLandscape.RegionalFrontageOccupies(x, z, m)) return "regional frontage";
        if (NeonRingSite.Contains(new Vector3(x, 0f, z), m + 25f)) return "neon ring";
        if (NeonPhase5A3Highway.Clearance(x, z) < m + 10f) return "motorway";
        if (NeonPhase5A3MountainRoad.Distance(x, z) < half + 14f) return "mountain road";
        if (NeonOpenWorldRoads.ConnectorDistance(x, z) < half + 12f) return "connector curve";
        if (NeonPhase5A2RegionalRoads.Distance(x, z) < half + 12f) return "regional curve";
        if (NeonPhase5AIntegration.RoadClearance(x, z) < half + 5f) return "pilot roads";
        if (NeonPhase5A3ResidentialRoads.Clearance(x, z) < half + 5f) return "residential roads";
        if (NeonAutobahnConnections.Clearance(x, z) < half + 5f) return "autobahn connection";
        int cx = Mathf.Clamp(Mathf.FloorToInt((x + 5000f) / 1000f), 0, 9), cz = Mathf.Clamp(Mathf.FloorToInt((z + 5000f) / 1000f), 0, 9);
        for (int zz = Mathf.Max(0, cz - 1); zz <= Mathf.Min(9, cz + 1); zz++)
            for (int xx = Mathf.Max(0, cx - 1); xx <= Mathf.Min(9, cx + 1); xx++)
            {
                var c = cells[xx, zz];
                foreach (var rect in c.existing) if (Distance(rect, x, z) < half + 7f) return "existing building";
                foreach (var plot in c.plots)
                {
                    if (Distance(plot.bounds, x, z) < half + 4f) return "infill parcel";
                    Vector3 drive = DriveEnd(plot) - plot.entry; drive.y = 0f;
                    var from = new Vector3(x - plot.entry.x, 0f, z - plot.entry.z);
                    float t = Mathf.Clamp01(Vector3.Dot(from, drive) / Mathf.Max(.001f, drive.sqrMagnitude));
                    if ((from - drive * t).sqrMagnitude < (half + 4f) * (half + 4f)) return "parcel driveway";
                }
                foreach (var road in c.roads)
                    if (!road.masterPlan && !runOf.ContainsKey(road) && PathDistance(road, x, z) < half + road.width * .5f + 4f) return "infill street";
            }
        return null;
    }

    static bool BuildRun(List<Vector2> samples, int first, int last, PlanAxis[] axis, Road[] fresh, float width,
        NeonMasterPlan.RoadClass cls, int lineIndex, int runIndex, bool portBefore, bool portAfter, LineJunction virtualStart, LineJunction virtualEnd)
    {
        float runLength = 0f;
        for (int i = first + 1; i <= last; i++) runLength += Vector2.Distance(samples[i - 1], samples[i]);
        if (runLength < 30f) { lastReject = "run shorter than 30 m"; return false; }
        PlanEnd start = null, end = null;
        if (portBefore && !Port(samples, first - 1, first, axis[first - 1], fresh[first - 1], width, out start)) start = null;
        if (start == null && virtualStart != null) start = VirtualEnd(virtualStart, samples[first]);
        if (start == null) start = OpenEnd(samples[first]);
        if (portAfter && !Port(samples, last + 1, last, axis[last + 1], fresh[last + 1], width, out end)) end = null;
        if (end == null && virtualEnd != null) end = VirtualEnd(virtualEnd, samples[last]);
        if (end == null) end = OpenEnd(samples[last]);
        var path = new List<Vector3> { start.point };
        for (int i = first; i <= last; i++)
        {
            var q = new Vector3(samples[i].x, 0f, samples[i].y);
            if (Flat(q, start.point) < 3.5f || Flat(q, end.point) < 3.5f) continue;
            path.Add(q);
        }
        path.Add(end.point);
        if (path.Count < 4) { lastReject = "too few points"; return false; }
        // Tentative heights; the strict check runs after trimming.
        PlanProfile(path, width, start.kind == PlanEndKind.Axis || start.kind == PlanEndKind.Fresh, end.kind == PlanEndKind.Axis || end.kind == PlanEndKind.Fresh, false);
        var run = new PlanRun { id = $"plan:{lineIndex}:{runIndex}", line = lineIndex, width = width, cls = cls, path = path, start = start, end = end };
        run.proxy = Proxy(path, width);
        planRuns.Add(run); runOf[run.proxy] = run; planRoads.Add(run.proxy);
        foreach (var e in new[] { start, end })
        {
            if (e.kind == PlanEndKind.Axis) RecordAxisPort(e.point);
            else if (e.kind == PlanEndKind.Fresh) e.target.joinsHere.Add(new PlanLink { source = run, point = e.point });
        }
        return true;
    }
    static PlanEnd OpenEnd(Vector2 at)
    {
        float y = OpenWorldLandscape.BaseGroundSurfaceHeight(at.x, at.y) + .04f;
        return new PlanEnd { kind = PlanEndKind.Open, point = new Vector3(at.x, y, at.y), clip = NoClip };
    }
    static Road Proxy(List<Vector3> path, float width)
    {
        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity, minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity, length = 0f;
        for (int i = 0; i < path.Count; i++)
        {
            minX = Mathf.Min(minX, path[i].x); maxX = Mathf.Max(maxX, path[i].x); minZ = Mathf.Min(minZ, path[i].z); maxZ = Mathf.Max(maxZ, path[i].z);
            if (i > 0) length += Flat(path[i - 1], path[i]);
        }
        return new Road { id = "proxy", points = path.ToArray(), width = width, length = length, masterPlan = true,
            bounds = Rect.MinMaxRect(minX - width, minZ - width, maxX + width, maxZ + width) };
    }
    static PlanEnd VirtualEnd(LineJunction j, Vector2 inside)
    {
        float y = OpenWorldLandscape.BaseGroundSurfaceHeight(j.point.x, j.point.y) + .04f;
        return new PlanEnd { kind = PlanEndKind.Virtual, targetLine = j.line, point = new Vector3(j.point.x, y, j.point.y),
            inward = (inside - j.point).normalized };
    }

    // Turns the tentative runs into a connected network: unresolved junctions
    // become open ends, every run is trimmed to the span between its first and
    // last real connection, runs with fewer than two connections and islands
    // without a link to the existing roads are dropped, until stable.
    static int ResolveRuns()
    {
        int killed = 0;
        foreach (var run in planRuns)
            foreach (var e in new[] { run.start, run.end })
                if (e.kind == PlanEndKind.Virtual && !ResolveVirtual(run, e)) { e.kind = PlanEndKind.Open; e.target = null; e.clip = NoClip; }
        for (int round = 0; round < 6; round++)
        {
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (var run in planRuns)
                {
                    if (!run.alive || run.retained) continue;
                    foreach (var e in new[] { run.start, run.end })
                        if (e.kind != PlanEndKind.Axis && e.kind != PlanEndKind.Open && (e.target == null || !e.target.alive))
                        { e.kind = PlanEndKind.Open; e.target = null; e.clip = NoClip; changed = true; }
                    if (Connections(run) < 2) { Kill(run, "fewer than two junctions"); killed++; changed = true; }
                }
            }
            // Reachability from the existing road network.
            var reached = new HashSet<PlanRun>(); var queue = new Queue<PlanRun>();
            foreach (var run in planRuns)
                if (run.alive && (run.start.kind == PlanEndKind.Axis || run.end.kind == PlanEndKind.Axis)) { reached.Add(run); queue.Enqueue(run); }
            while (queue.Count > 0)
            {
                var run = queue.Dequeue();
                void Visit(PlanRun other) { if (other != null && other.alive && reached.Add(other)) queue.Enqueue(other); }
                foreach (var e in new[] { run.start, run.end }) if (e.kind == PlanEndKind.Fresh || e.kind == PlanEndKind.Virtual) Visit(e.target);
                foreach (var link in run.joinsHere) if (IsLinked(link)) Visit(link.source);
            }
            bool removed = false;
            foreach (var run in planRuns) if (run.alive && !reached.Contains(run)) { Kill(run, "not connected to existing roads"); killed++; removed = true; }
            if (removed) continue;
            // Trim, then check the final heights between the real junctions.
            bool failed = false;
            foreach (var run in planRuns) if (run.alive && !run.retained) Trim(run);
            foreach (var run in planRuns)
            {
                if (!run.alive || run.retained) continue;
                foreach (var e in new[] { run.start, run.end }) if (e.kind == PlanEndKind.Fresh || e.kind == PlanEndKind.Virtual) e.point = OnPath(e.target.path, e.point);
                run.path[0] = run.start.point; run.path[run.path.Count - 1] = run.end.point;
                bool fixedStart = run.start.kind != PlanEndKind.Open, fixedEnd = run.end.kind != PlanEndKind.Open;
                if (!PlanProfile(run.path, run.width, fixedStart, fixedEnd, true)) { Kill(run, lastReject ?? "profile"); killed++; failed = true; }
                run.start.point = run.path[0]; run.end.point = run.path[run.path.Count - 1];
            }
            if (!failed) break;
        }
        // Final exact match of junction heights after every target settled.
        foreach (var run in planRuns)
        {
            if (!run.alive || run.retained) continue;
            foreach (var e in new[] { run.start, run.end }) if (e.kind == PlanEndKind.Fresh || e.kind == PlanEndKind.Virtual) e.point = OnPath(e.target.path, e.point);
            run.path[0] = run.start.point; run.path[run.path.Count - 1] = run.end.point;
            run.proxy = Proxy(run.path, run.width);
        }
        return killed;
    }
    static int currentLine = -1;
    static bool SnapToCrossing(PlanRun target, ref Vector3 at, int line)
    {
        foreach (var other in target.joinsHere)
            if (other.source != null && other.source.line == line && Flat(other.point, at) < 14f) { at = other.point; return true; }
        return false;
    }
    static bool IsLinked(PlanLink link)
    {
        if (link.source == null || !link.source.alive) return false;
        foreach (var e in new[] { link.source.start, link.source.end })
            if ((e.kind == PlanEndKind.Fresh || e.kind == PlanEndKind.Virtual) && Flat(e.point, link.point) < .5f) return true;
        return false;
    }
    static int Connections(PlanRun run)
    {
        int count = 0;
        foreach (var e in new[] { run.start, run.end }) if (e.kind != PlanEndKind.Open && (e.kind == PlanEndKind.Axis || (e.target != null && e.target.alive))) count++;
        foreach (var link in run.joinsHere) if (IsLinked(link)) count++;
        return count;
    }
    static float StationOf(List<Vector3> path, Vector3 p)
    {
        float best = float.PositiveInfinity, run = 0f, station = 0f;
        for (int i = 1; i < path.Count; i++)
        {
            Vector3 a = path[i - 1], d = path[i] - a; d.y = 0f; float len = d.magnitude;
            float t = Mathf.Clamp01(((p.x - a.x) * d.x + (p.z - a.z) * d.z) / Mathf.Max(.0001f, d.sqrMagnitude));
            float e = Flat(a + d * t, p);
            if (e < best) { best = e; station = run + len * t; }
            run += len;
        }
        return station;
    }
    // Cuts open (dangling) ends back to the outermost junction on the run.
    static void Trim(PlanRun run)
    {
        float total = 0f; for (int i = 1; i < run.path.Count; i++) total += Flat(run.path[i - 1], run.path[i]);
        float from = run.start.kind == PlanEndKind.Open ? float.PositiveInfinity : 0f;
        float to = run.end.kind == PlanEndKind.Open ? float.NegativeInfinity : total;
        Vector3 fromPoint = run.path[0], toPoint = run.path[run.path.Count - 1];
        foreach (var link in run.joinsHere)
        {
            if (!IsLinked(link)) continue;
            float st = StationOf(run.path, link.point);
            if (st < from) { from = st; fromPoint = link.point; }
            if (st > to) { to = st; toPoint = link.point; }
        }
        if (from >= to) return;
        bool cutStart = run.start.kind == PlanEndKind.Open && from > .5f, cutEnd = run.end.kind == PlanEndKind.Open && to < total - .5f;
        if (!cutStart && !cutEnd) return;
        var result = new List<Vector3>(); float acc = 0f;
        Vector3 startPoint = cutStart ? OnPath(run.path, fromPoint) : run.path[0];
        Vector3 endPoint = cutEnd ? OnPath(run.path, toPoint) : run.path[run.path.Count - 1];
        float a = cutStart ? from : 0f, b = cutEnd ? to : total;
        result.Add(startPoint);
        for (int i = 1; i < run.path.Count - 1; i++)
        {
            acc += Flat(run.path[i - 1], run.path[i]);
            if (acc > a + 2f && acc < b - 2f) result.Add(run.path[i]);
        }
        result.Add(endPoint);
        if (result.Count < 2) { run.alive = false; return; }
        run.path = result;
        if (cutStart) { run.start.point = startPoint; run.start.clip = NoClip; }
        if (cutEnd) { run.end.point = endPoint; run.end.clip = NoClip; }
        run.proxy = Proxy(run.path, run.width);
    }
    static void Kill(PlanRun run, string why) { if (!run.alive) return; run.alive = false; planRoads.Remove(run.proxy); Note(PlanRejectedRuns, "resolve: " + why + " [" + run.cls + "]"); Note(PlanRejectedRuns, "  metres x100 [" + run.cls + "] " + why, Mathf.RoundToInt(run.proxy.length / 100f)); }
    static bool ResolveVirtual(PlanRun run, PlanEnd e)
    {
        PlanRun best = null; Vector3 at = default; float bestDistance = float.PositiveInfinity;
        foreach (var other in planRuns)
        {
            if (!other.alive || other == run) continue;
            if (other.line != e.targetLine && PathDistance(other.proxy, e.point.x, e.point.z) > other.width * .5f) continue;
            float d = PathDistance(other.proxy, e.point.x, e.point.z);
            float reach = other.line == e.targetLine ? 32f : other.width * .5f + 6f; // detours move the target road
            if (d < reach && d < bestDistance) { bestDistance = d; best = other; at = OnPath(other.path, e.point); }
        }
        if (best == null) return false;
        bool crossing = SnapToCrossing(best, ref at, run.line);
        if (!JoinGeometry(best, at, e.inward, out var clip, out var station)) return false;
        if (station < 16f || station > best.proxy.length - 16f) return false;
        if (!crossing) foreach (var other in best.joinsHere) if (Flat(other.point, at) < 30f) return false;
        e.kind = PlanEndKind.Virtual; e.target = best; e.point = at; e.clip = clip; best.joinsHere.Add(new PlanLink { source = run, point = at });
        return true;
    }
    // Nearest point (with interpolated height) on a polyline.
    static Vector3 OnPath(List<Vector3> path, Vector3 p)
    {
        float best = float.PositiveInfinity; Vector3 result = p;
        for (int i = 1; i < path.Count; i++)
        {
            Vector3 a = path[i - 1], b = path[i], d = b - a; d.y = 0f;
            float t = Mathf.Clamp01(((p.x - a.x) * d.x + (p.z - a.z) * d.z) / Mathf.Max(.0001f, d.sqrMagnitude));
            Vector3 q = Vector3.Lerp(a, b, t); float e = Flat(q, p);
            if (e < best) { best = e; result = q; }
        }
        return result;
    }
    static bool JoinGeometry(PlanRun target, Vector3 at, Vector2 inward, out Vector4 clip, out float station)
    {
        clip = default; station = 0f; float best = float.PositiveInfinity, run = 0f; Vector3 tangent = Vector3.forward;
        for (int i = 1; i < target.path.Count; i++)
        {
            Vector3 a = target.path[i - 1], d = target.path[i] - a; d.y = 0f;
            float t = Mathf.Clamp01(((at.x - a.x) * d.x + (at.z - a.z) * d.z) / Mathf.Max(.0001f, d.sqrMagnitude));
            float e = Flat(a + d * t, at);
            if (e < best) { best = e; tangent = d.normalized; station = run + d.magnitude * t; }
            run += d.magnitude;
        }
        Vector2 dir = new Vector2(tangent.x, tangent.z);
        if (Mathf.Abs(Vector2.Dot(inward, dir)) > .82f) { lastReject = "join angle too flat"; return false; }
        Vector2 n = new Vector2(-dir.y, dir.x); if (Vector2.Dot(n, inward) < 0f) n = -n;
        clip = new Vector4(n.x, n.y, Vector2.Dot(n, new Vector2(at.x, at.z)) + target.width * .5f, 0f);
        return true;
    }

    static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

    static void RecordAxisPort(Vector3 p)
    {
        foreach (var a in planAxes)
            if (Mathf.Abs((a.vertical ? p.x : p.z) - a.line) < .01f && (a.vertical ? p.z : p.x) >= a.from && (a.vertical ? p.z : p.x) <= a.to)
            { a.ports.Add(a.vertical ? p.z : p.x); a.portLines.Add(currentLine); }
    }

    // The junction point lies exactly on the target road's centreline, so the
    // GPS joins both roads; the new ribbon is clipped at the target's edge.
    static bool Port(List<Vector2> samples, int coveredIndex, int openIndex, PlanAxis a, Road road, float width,
        out PlanEnd port)
    {
        port = new PlanEnd();
        Vector2 inside = samples[coveredIndex], outside = samples[openIndex];
        if (a != null)
        {
            // Intersect the plan direction with the centreline.
            Vector2 d = outside - inside;
            float along;
            if (a.vertical) { float t = Mathf.Abs(d.x) > .001f ? (a.line - inside.x) / d.x : 0f; along = inside.y + d.y * Mathf.Clamp(t, -3f, 1f); }
            else { float t = Mathf.Abs(d.y) > .001f ? (a.line - inside.y) / d.y : 0f; along = inside.x + d.x * Mathf.Clamp(t, -3f, 1f); }
            if (along < a.from + 22f || along > a.to - 22f) { lastReject = "port at axis end"; return false; }
            // Second half of a crossing over the axis meets the first half.
            bool axisCrossing = false;
            for (int k = 0; k < a.ports.Count; k++)
                if (a.portLines[k] == currentLine && Mathf.Abs(a.ports[k] - along) < 14f) { along = a.ports[k]; axisCrossing = true; break; }
            if (!axisCrossing) foreach (float other in a.ports) if (Mathf.Abs(other - along) < 30f) { lastReject = "port near other port"; return false; }
            Vector3 p = a.vertical ? new Vector3(a.line, NeonOpenWorldRoads.RoadHeight, along) : new Vector3(along, NeonOpenWorldRoads.RoadHeight, a.line);
            // Keep clear of crossings and of other old surfaces near the mouth.
            foreach (var r in oldSurfaces)
                if (r != a.rect && !r.Overlaps(a.rect) && Distance(r, p.x, p.z) < 25f) { lastReject = "port near other surface"; return false; }
            foreach (var other in planAxes)
                if (other != a && other.vertical != a.vertical && Mathf.Abs((a.vertical ? p.z : p.x) - other.line) < 30f &&
                    other.rect.Overlaps(new Rect(p.x - 20f, p.z - 20f, 40f, 40f))) { lastReject = "port near crossing"; return false; }
            Vector2 axisDir = a.vertical ? Vector2.up : Vector2.right;
            Vector2 approach = (outside - new Vector2(p.x, p.z)).normalized;
            if (Mathf.Abs(Vector2.Dot(approach, axisDir)) > .82f) { lastReject = "port angle too flat"; return false; }
            Vector2 normal = a.vertical ? new Vector2(Mathf.Sign(outside.x - a.line), 0f) : new Vector2(0f, Mathf.Sign(outside.y - a.line));
            port.kind = PlanEndKind.Axis; port.point = p;
            port.clip = new Vector4(normal.x, normal.y, Vector2.Dot(normal, new Vector2(p.x, p.z)) + a.half, 0f);
            return true;
        }
        if (road == null || !runOf.TryGetValue(road, out var target) || !target.alive) { lastReject = "port without target"; return false; }
        Vector3 at = OnPath(target.path, new Vector3(inside.x, 0f, inside.y));
        // Second half of a crossing: meet the first half at the same point.
        bool crossing = SnapToCrossing(target, ref at, currentLine);
        Vector2 inward = (outside - new Vector2(at.x, at.z)).normalized;
        if (!JoinGeometry(target, at, inward, out var clip, out float station)) return false;
        if (station < 16f || station > target.proxy.length - 16f) { lastReject = "join near road end"; return false; }
        if (!crossing) foreach (var other in target.joinsHere) if (Flat(other.point, at) < 30f) { lastReject = "join near other join"; return false; }
        port.kind = PlanEndKind.Fresh; port.point = at; port.clip = clip; port.target = target; port.inward = inward;
        return true;
    }

    // Grade-limited surface that never dips below the ground across its width.
    static bool PlanProfile(List<Vector3> p, float width) => PlanProfile(p, width, true, true, true);
    static bool PlanProfile(List<Vector3> p, float width, bool fixedStart, bool fixedEnd, bool check)
    {
        int n = p.Count; var lower = new float[n]; var ground = new float[n]; var dist = new float[n];
        for (int i = 0; i < n; i++)
        {
            Vector3 d = p[Mathf.Min(i + 1, n - 1)] - p[Mathf.Max(0, i - 1)]; d.y = 0f;
            var right = new Vector3(d.z, 0f, -d.x).normalized;
            float top = float.NegativeInfinity;
            for (int s = -5; s <= 5; s++) { var q = p[i] + right * (width * .5f * s / 5f); top = Mathf.Max(top, OpenWorldLandscape.BaseGroundSurfaceHeight(q.x, q.z)); }
            ground[i] = OpenWorldLandscape.BaseGroundSurfaceHeight(p[i].x, p[i].z);
            lower[i] = top + .04f;
            if (i > 0) dist[i] = dist[i - 1] + Flat(p[i], p[i - 1]);
        }
        float y0 = fixedStart ? p[0].y : lower[0], y1 = fixedEnd ? p[n - 1].y : lower[n - 1];
        lower[0] = Mathf.Min(lower[0], y0); lower[n - 1] = Mathf.Min(lower[n - 1], y1);
        var y = new float[n];
        for (int i = 0; i < n; i++) y[i] = lower[i];
        y[0] = Mathf.Max(y[0], y0); y[n - 1] = Mathf.Max(y[n - 1], y1);
        // Short, steeper approaches are allowed right at junctions on slopes.
        float total = dist[n - 1];
        float Grade(int i) => (fixedStart && dist[i] < PlanJunctionZone) || (fixedEnd && total - dist[i - 1] < PlanJunctionZone) ? PlanJunctionGrade : PlanGrade;
        for (int i = 1; i < n; i++) y[i] = Mathf.Max(y[i], y[i - 1] - Grade(i) * (dist[i] - dist[i - 1]));
        for (int i = n - 2; i >= 0; i--) y[i] = Mathf.Max(y[i], y[i + 1] - Grade(i + 1) * (dist[i + 1] - dist[i]));
        if (check && ((fixedStart && y[0] > y0 + .03f) || (fixedEnd && y[n - 1] > y1 + .03f))) { lastReject = "profile: steep junction climb"; return false; }
        if (fixedStart) y[0] = y0;
        if (fixedEnd) y[n - 1] = y1;
        for (int i = 1; i < n && check; i++)
        {
            if (Mathf.Abs(y[i] - y[i - 1]) > Grade(i) * (dist[i] - dist[i - 1]) + .03f) { lastReject = "profile: grade"; return false; }
            if (i < n - 1 && y[i] - ground[i] > PlanMaxFill) { lastReject = "profile: fill too high"; return false; }
        }
        for (int i = 0; i < n; i++) { var q = p[i]; q.y = y[i]; p[i] = q; }
        return true;
    }

    // Chunks own their infill roads; split each run at kilometre seams.
    static void SplitIntoCells(List<Vector3> path, float width, NeonMasterPlan.RoadClass cls, Vector4 startClip, Vector4 endClip, string id)
    {
        var points = new List<Vector3> { path[0] };
        for (int i = 1; i < path.Count; i++)
        {
            Vector3 a = path[i - 1], b = path[i];
            var cuts = new List<float>();
            for (int axisIndex = 0; axisIndex < 2; axisIndex++)
            {
                float va = axisIndex == 0 ? a.x : a.z, vb = axisIndex == 0 ? b.x : b.z;
                float lo = Mathf.Min(va, vb), hi = Mathf.Max(va, vb);
                for (float seam = Mathf.Ceil((lo + 5000f) / 1000f) * 1000f - 5000f; seam < hi; seam += 1000f)
                    if (seam > lo && Mathf.Abs(vb - va) > .0001f) cuts.Add((seam - va) / (vb - va));
            }
            cuts.Sort();
            foreach (float t in cuts) points.Add(Vector3.Lerp(a, b, t));
            points.Add(b);
        }
        int pieceStart = 0, piece = 0;
        Vector2Int CellOf(int i) => new Vector2Int(Mathf.FloorToInt(((points[i].x + points[i + 1].x) * .5f + 5000f) / 1000f),
                                                   Mathf.FloorToInt(((points[i].z + points[i + 1].z) * .5f + 5000f) / 1000f));
        for (int i = 0; i < points.Count - 1; i++)
        {
            Vector2Int cell = CellOf(i);
            bool last = i == points.Count - 2;
            if (!last && CellOf(i + 1) == cell) continue;
            var segment = points.GetRange(pieceStart, i + 2 - pieceStart).ToArray();
            if (segment.Length >= 2 && cell.x >= 0 && cell.x < 10 && cell.y >= 0 && cell.y < 10)
            {
                var c = cells[cell.x, cell.y];
                var road = MakeRoad(c, segment, width, false);
                road.id = id + ":" + piece; road.masterPlan = true; road.planClass = cls.ToString();
                road.portStart = pieceStart == 0; road.portEnd = last;
                var clips = new List<Vector4>();
                if (road.portStart) clips.Add(startClip);
                if (road.portEnd) clips.Add(endClip);
                road.clips = clips.ToArray();
                c.roads.Add(road); roads.Add(road); planRoads.Add(road);
            }
            piece++; pieceStart = i + 1;
        }
    }

    // Plan roads joining an earlier plan road split it exactly at the junction,
    // so the GPS sees a shared node instead of a road ending mid-street.
    static void ApplyJoins()
    {
        foreach (var join in planJoins)
        {
            Road target = null; int segment = -1; float best = .05f;
            foreach (var road in planRoads)
            {
                // The joining road ends exactly here and would otherwise win
                // the nearest-point search over the through road to split.
                if (Vector3.Distance(road.points[0], join.point) < .05f ||
                    Vector3.Distance(road.points[road.points.Length - 1], join.point) < .05f) continue;
                for (int i = 1; i < road.points.Length; i++)
                {
                    Vector3 a = road.points[i - 1], d = road.points[i] - a; d.y = 0f;
                    float t = Mathf.Clamp01(((join.point.x - a.x) * d.x + (join.point.z - a.z) * d.z) / Mathf.Max(.0001f, d.sqrMagnitude));
                    var q = Vector3.Lerp(a, road.points[i], t);
                    float e = Vector3.Distance(q, join.point);
                    if (e < best) { best = e; target = road; segment = i; }
                }
            }
            if (target == null) continue;
            if (Flat(target.points[0], join.point) < .05f || Flat(target.points[target.points.Length - 1], join.point) < .05f) continue;
            var first = new List<Vector3>(); var second = new List<Vector3>();
            for (int i = 0; i < segment; i++) first.Add(target.points[i]);
            Vector3 cut = OnPath(new List<Vector3>(target.points), join.point);
            first.Add(cut); second.Add(cut);
            for (int i = segment; i < target.points.Length; i++) if (Flat(target.points[i], join.point) > .05f) second.Add(target.points[i]);
            if (first.Count < 2 || second.Count < 2) continue;
            var c = cells[target.cellX, target.cellZ];
            var tail = MakeRoad(c, second.ToArray(), target.width, false);
            tail.id = target.id + ":j" + (splitCounter++); tail.masterPlan = true; tail.planClass = target.planClass;
            tail.portStart = true; tail.portEnd = target.portEnd;
            tail.clips = target.portEnd && target.clips.Length > 0 ? new[] { target.clips[target.clips.Length - 1] } : new Vector4[0];
            var head = MakeRoad(c, first.ToArray(), target.width, false);
            target.points = head.points; target.bounds = head.bounds; target.length = head.length;
            bool hadStart = target.portStart;
            target.portEnd = true;
            target.clips = hadStart && target.clips.Length > 0 ? new[] { target.clips[0] } : new Vector4[0];
            int index = c.roads.IndexOf(target);
            c.roads.Insert(index + 1, tail); roads.Insert(roads.IndexOf(target) + 1, tail); planRoads.Add(tail);
        }
    }

    // Detached houses, workshops and service sheds face the new streets.
    static void AddPlanPlots(Road road)
    {
        var c = cells[road.cellX, road.cellZ];
        if (c.character == Character.Urban || c.character == Character.Mountain) return;
        if (road.planClass == nameof(NeonMasterPlan.RoadClass.Main)) return; // keep arterials free-flowing
        int before = c.plots.Count, added = 0;
        // String.GetHashCode differs across editor/player runtimes. Keep
        // parcel placement reproducible when a stale bake is replanned live.
        int seed = 17;
        unchecked { foreach (char ch in road.id) seed = seed * 31 + ch; }
        seed &= int.MaxValue;
        float spacing = c.woodland ? 64f : 44f;
        int stride = Mathf.Max(3, Mathf.RoundToInt(spacing / PlanStep));
        for (int i = 6; i < road.points.Length - 6 && added < 8; i += stride)
        {
            Vector3 p = road.points[i];
            Vector3 tangent = road.points[i + 1] - road.points[i - 1]; tangent.y = 0f; tangent.Normalize();
            Vector3 right = new Vector3(tangent.z, 0f, -tangent.x);
            float side = ((i / stride + seed) & 1) == 0 ? 1f : -1f;
            bool industrial = c.character == Character.Industrial;
            float w = industrial ? 22f : c.woodland ? 10f : 13f, depth = industrial ? 16f : c.woodland ? 9f : 12f;
            Vector3 center = p + right * side * (road.width * .5f + 20f + depth * .3f);
            if (!PlotClearOfPlanRoads(center, Mathf.Max(w, depth) * .7f + 4f, road)) continue;
            Vector3 facing = p - center; facing.y = 0f;
            float yaw = Quaternion.LookRotation(facing).eulerAngles.y;
            int count = c.plots.Count;
            AddPlot(c, center, yaw, w, depth, industrial ? 8f : c.woodland ? 4.4f : 6.6f, p, seed + i, road);
            if (c.plots.Count > count) added++;
        }
        MarkNewPlots(c, before);
        for (int i = before; i < c.plots.Count; i++) planPlots.Add(new KeyValuePair<int, Plot>(c.x + c.z * 10, c.plots[i]));
        MasterPlanPlotCount += c.plots.Count - before;
    }
    static bool PlotClearOfPlanRoads(Vector3 center, float radius, Road own)
    {
        foreach (var road in planRoads)
            if (PathDistance(road, center.x, center.z) < radius + road.width * .5f + (road == own ? 0f : 4f)) return false;
        return true;
    }

    // Retain the accepted neighbourhoods and use them as real connection
    // targets. The former blanket removal discarded 147 existing roads and
    // their dependent parcels before attempting the map network.
    public static int RemovedHalfLoops { get; private set; }
    public static int RemovedHalfLoopPlots { get; private set; }
    public static int PreservedInfillRoadCount { get; private set; }
    public static int PreservedInfillPlotCount { get; private set; }
    static void RetainInfillRoads()
    {
        RemovedHalfLoops = 0; RemovedHalfLoopPlots = 0;
        PreservedInfillRoadCount = 0; PreservedInfillPlotCount = 0;
        foreach (var c in cells)
        {
            PreservedInfillRoadCount += c.roads.Count;
            PreservedInfillPlotCount += c.plots.Count;
        }
    }

    /// <summary>Distance to the nearest built plan road's edge (negative on it).</summary>
    public static float PlanRoadClearance(float x, float z)
    {
        if(NeonExactRoadWorld.Enabled&&!NeonExactBuildingLayout.IsLegacyReplay)
        {
            var layout=NeonExactRoadLayout.Shared;
            return layout.Distance(new Vector2(x,z),out var foot)-foot.Segment.AsphaltHalfWidth;
        }
        if (!MasterPlanRoadsEnabled) return float.PositiveInfinity;
        Ensure(); float best = float.PositiveInfinity;
        foreach (var road in planRoads) best = Mathf.Min(best, PathDistance(road, x, z) - road.width * .5f);
        return best;
    }

    /// <summary>
    /// True near a physical master-plan junction. Chunk seam endpoints are
    /// excluded. Used by existing roads to open their kerbs and markings where
    /// an added road joins them, including retained neighbourhood streets.
    /// </summary>
    public static bool IsPlanJunction(Vector3 point, float radius)
    {
        if (!MasterPlanRoadsEnabled || radius <= 0f) return false;
        Ensure();
        int minX = Mathf.Clamp(Mathf.FloorToInt((point.x - radius + 5000f) / 1000f), 0, 9);
        int maxX = Mathf.Clamp(Mathf.FloorToInt((point.x + radius + 5000f) / 1000f), 0, 9);
        int minZ = Mathf.Clamp(Mathf.FloorToInt((point.z - radius + 5000f) / 1000f), 0, 9);
        int maxZ = Mathf.Clamp(Mathf.FloorToInt((point.z + radius + 5000f) / 1000f), 0, 9);
        float squaredRadius = radius * radius;
        // A connection on the same slope is allowed; unrelated elevated road
        // decks remain separate even if they project onto the same X/Z point.
        float heightReach = Mathf.Max(.5f, radius * .22f);
        for (int z = minZ; z <= maxZ; z++)
            for (int x = minX; x <= maxX; x++)
                foreach (var road in cells[x, z].roads)
                {
                    if (!road.masterPlan || road.points == null || road.points.Length < 2 ||
                        Distance(road.bounds, point.x, point.z) > radius) continue;
                    bool Near(Vector3 end) => Mathf.Abs(end.y - point.y) <= heightReach &&
                        (end - point).sqrMagnitude <= squaredRadius;
                    if (road.portStart && Near(road.points[0])) return true;
                    if (road.portEnd && Near(road.points[road.points.Length - 1])) return true;
                }
        return false;
    }
}

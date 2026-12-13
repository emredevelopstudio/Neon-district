using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Keeps the player's start spot free of roadside props (owner 01.12.2026: "das Auto springt, rollt nicht mehr - direkt
// nach dem Start"). Start probe (Tools/Fahrzeuginnenraum/startprobe): the owner's save parks the R34 on a grass verge;
// the roadside dressing (NeonRoadsideDressing, another session's code) planted a tree 4.6 m ahead-right with a solid
// trunk; turning towards the road the car hit it (jolt) and stuck at the rev limiter.
// The dressing already keeps the start lines and gates of the city sprints free (its own list `eventPoints`, radius
// EventClear = 16 m, checked for every prop, visual and solid alike). This adds the car's position after every world
// load to that list and drops the dressing cells round it, which then rebuild without props there. Done by reflection
// from this assembly: the dressing file is live work of another session. Off switch -neon-startclear-off.
[DefaultExecutionOrder(-50)]
public sealed class NeonStartClearing : MonoBehaviour
{
    static readonly bool Off = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-startclear-off") >= 0;
    public static string Status = "";
    const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static, I = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    PrototypeCarController car; bool wasLoading; Vector2 lastSpot = new Vector2(float.NaN, float.NaN); float settleUntil;
    Type dressing; FieldInfo fEvents, fCells, fLampSets, fBuilding, fBuildingKey; float cellSize = 96f, clear = 16f; bool broken;

    void Update()
    {
        if (Off || broken) return;
        bool loading = NeonWorldLoading.IsLoading;
        if (car == null) car = FindAnyObjectByType<PrototypeCarController>();
        if (car == null) { wasLoading = loading; return; }
        Vector3 p = car.transform.position;
        // during the load the car is placed at its saved spot; after the load it settles for a moment
        if (loading || wasLoading) settleUntil = Time.unscaledTime + 3f;
        wasLoading = loading;
        if (Time.unscaledTime > settleUntil || new Vector2(p.x, p.z).magnitude < 50f) return;   // menu car at the origin
        var spot = new Vector2(p.x, p.z);
        if (!float.IsNaN(lastSpot.x) && (spot - lastSpot).sqrMagnitude < 1f) return;
        try { Clear(spot); lastSpot = spot; }
        catch (Exception e) { broken = true; Status = "Fehler: " + e.Message; Debug.LogWarning("Start clearing failed: " + e); }
    }

    void Clear(Vector2 spot)
    {
        if (dressing == null)
        {
            dressing = typeof(PrototypeCarController).Assembly.GetType("NeonRoadsideDressing");
            if (dressing == null) { broken = true; Status = "keine Randbebauung"; return; }
            fEvents = dressing.GetField("eventPoints", S); fCells = dressing.GetField("cells", S); fLampSets = dressing.GetField("lampSets", S);
            fBuilding = dressing.GetField("building", S); fBuildingKey = dressing.GetField("buildingKey", S);
            var fc = dressing.GetField("CellSize", S); if (fc != null && fc.IsLiteral) cellSize = Convert.ToSingle(fc.GetRawConstantValue());
            var fe = dressing.GetField("EventClear", S); if (fe != null && fe.IsLiteral) clear = Convert.ToSingle(fe.GetRawConstantValue());
            if (fEvents == null || fCells == null) { broken = true; Status = "Felder fehlen"; Debug.LogWarning("Start clearing: dressing fields not found"); return; }
        }
        var events = fEvents.GetValue(null) as List<Vector2>; var cells = fCells.GetValue(null) as IDictionary;
        if (events == null || cells == null) return;
        bool known = false; foreach (var e in events) if ((e - spot).sqrMagnitude < 1f) { known = true; break; }
        if (!known) events.Add(spot);
        // drop the cells touching the free circle; the dressing rebuilds them next frames (with the new free point)
        float reach = clear + 2f; var drop = new List<object>();
        foreach (var key in cells.Keys)
        {
            var k = (Vector2Int)key; var rect = new Rect(k.x * cellSize, k.y * cellSize, cellSize, cellSize);
            var nearest = new Vector2(Mathf.Clamp(spot.x, rect.xMin, rect.xMax), Mathf.Clamp(spot.y, rect.yMin, rect.yMax));
            if ((nearest - spot).sqrMagnitude <= reach * reach) drop.Add(key);
        }
        var lamps = fLampSets?.GetValue(null) as IDictionary; int items = 0, cars = 0;
        foreach (var key in drop)
        {
            var cell = cells[key];
            if (cell != null)
            {
                var ct = cell.GetType();
                if (ct.GetField("items", I)?.GetValue(cell) is IList list) { items += list.Count; Adjust("PlacedItems", -list.Count); }
                if (ct.GetField("carRoot", I)?.GetValue(cell) is GameObject root && root != null) { Destroy(root); cars++; }
            }
            if (lamps != null && lamps.Contains(key))
            {
                var set = lamps[key]; if (set != null && set.GetType().GetField("bulbs", I)?.GetValue(set) is IList bulbs) Adjust("GapLamps", -bulbs.Count);
                lamps.Remove(key);
            }
            cells.Remove(key);
        }
        // a cell under construction round the spot would be finished without the free point: start it again
        if (fBuilding != null && fBuildingKey != null && fBuilding.GetValue(null) != null)
        {
            var bk = (Vector2Int)fBuildingKey.GetValue(null); var rect = new Rect(bk.x * cellSize, bk.y * cellSize, cellSize, cellSize);
            var nearest = new Vector2(Mathf.Clamp(spot.x, rect.xMin, rect.xMax), Mathf.Clamp(spot.y, rect.yMin, rect.yMax));
            if ((nearest - spot).sqrMagnitude <= reach * reach) fBuilding.SetValue(null, null);
        }
        Status = string.Format(System.Globalization.CultureInfo.InvariantCulture, "Startplatz ({0:F1}, {1:F1}) frei, {2} m: {3} Zellen neu, {4} Teile, {5} Parkautos", spot.x, spot.y, clear, drop.Count, items, cars);
        Debug.Log("Start clearing: " + Status);
    }

    void Adjust(string name, int delta)
    {
        var pr = dressing.GetProperty(name, S);
        if (pr != null && pr.CanWrite) { pr.SetValue(null, (int)pr.GetValue(null) + delta); return; }
        var f = dressing.GetField(name, S) ?? dressing.GetField("<" + name + ">k__BackingField", S);
        if (f != null) f.SetValue(null, (int)f.GetValue(null) + delta);
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

// Distance from a light-guide point to the nearest outline segment (NeonLampLensDetail.BuildModelGuide).
// The former loop tested every point (up to 120000) against every segment (up to 8000): ~8 s per
// SVJ setup, twice per game start. A box tree skips far segments; near ones use the same formula,
// and pruning keeps a 10 um margin over float error, so the minimum stays exactly the same.
internal static class NeonLensOutlineTree
{
    const int LeafSize = 8;
    static List<(Vector3 p, Vector3 q)> built;
    static int builtCount;
    static Vector3[] segP = new Vector3[0], segD = new Vector3[0], boxMin = new Vector3[0], boxMax = new Vector3[0];
    static int[] order = new int[0], first = new int[0], count = new int[0], left = new int[0];
    static float[] keys = new float[0];
    static readonly int[] stack = new int[128];
    static int nodes, lastSegment;

    internal static float Distance(List<(Vector3 p, Vector3 q)> outline, Vector3 x)
    {
        if (!ReferenceEquals(outline, built) || outline.Count != builtCount) Build(outline);
        float best = float.MaxValue;
        if (outline.Count == 0) return Mathf.Sqrt(best);
        // Warm start (13.12.2026): consecutive points lie on one triangle, so the previous nearest segment is
        // usually nearest again; starting from its exact distance prunes most boxes. It is one of the values
        // the minimum is taken over, so the result does not change.
        int nearest = lastSegment;
        best = Mathf.Min(best, SegmentSqr(nearest, x));
        int top = 0; stack[top++] = 0;
        while (top > 0)
        {
            int node = stack[--top];
            if (Pruned(node, x, best)) continue;
            if (left[node] < 0)
            {
                for (int k = first[node], end = first[node] + count[node]; k < end; k++)
                {
                    int i = order[k];
                    float distance = SegmentSqr(i, x);
                    if (distance < best) nearest = i;
                    best = Mathf.Min(best, distance);
                }
                continue;
            }
            int a = left[node], b = a + 1;
            // Visit the nearer child first: it lowers best before the other box is tested.
            if (BoxSqr(a, x) <= BoxSqr(b, x)) { stack[top++] = b; stack[top++] = a; }
            else { stack[top++] = a; stack[top++] = b; }
        }
        lastSegment = nearest;
        return Mathf.Sqrt(best);
    }

    // Same expression as the former brute-force loop.
    static float SegmentSqr(int i, Vector3 x)
    {
        Vector3 p = segP[i], d = segD[i];
        float t = Mathf.Clamp01(Vector3.Dot(x - p, d) / Mathf.Max(1e-12f, d.sqrMagnitude));
        return (p + d * t - x).sqrMagnitude;
    }

    static bool Pruned(int node, Vector3 x, float best)
    {
        float lower = Mathf.Sqrt(BoxSqr(node, x)) - 1e-5f;
        return lower > 0f && lower * lower > best;
    }

    static float BoxSqr(int node, Vector3 x)
    {
        Vector3 lo = boxMin[node], hi = boxMax[node];
        float dx = Mathf.Max(0f, Mathf.Max(lo.x - x.x, x.x - hi.x));
        float dy = Mathf.Max(0f, Mathf.Max(lo.y - x.y, x.y - hi.y));
        float dz = Mathf.Max(0f, Mathf.Max(lo.z - x.z, x.z - hi.z));
        return dx * dx + dy * dy + dz * dz;
    }

    static void Build(List<(Vector3 p, Vector3 q)> outline)
    {
        built = outline; builtCount = outline.Count; lastSegment = 0;
        int n = outline.Count, capacity = Math.Max(1, 2 * n);
        if (segP.Length < n) { segP = new Vector3[n]; segD = new Vector3[n]; order = new int[n]; keys = new float[n]; }
        if (boxMin.Length < capacity)
        {
            boxMin = new Vector3[capacity]; boxMax = new Vector3[capacity];
            first = new int[capacity]; count = new int[capacity]; left = new int[capacity];
        }
        for (int i = 0; i < n; i++) { var (p, q) = outline[i]; segP[i] = p; segD[i] = q - p; order[i] = i; }
        nodes = 1; first[0] = 0; count[0] = n;
        int pending = 0; stack[pending++] = 0;
        while (pending > 0)
        {
            int node = stack[--pending];
            int start = first[node], size = count[node];
            Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
            for (int k = start; k < start + size; k++)
            {
                Vector3 p = segP[order[k]], q = p + segD[order[k]];
                lo = Vector3.Min(lo, Vector3.Min(p, q)); hi = Vector3.Max(hi, Vector3.Max(p, q));
            }
            boxMin[node] = lo; boxMax[node] = hi; left[node] = -1;
            if (size <= LeafSize) continue;
            Vector3 extent = hi - lo;
            int axis = extent.x >= extent.y && extent.x >= extent.z ? 0 : extent.y >= extent.z ? 1 : 2;
            for (int k = start; k < start + size; k++) { int i = order[k]; keys[k] = segP[i][axis] + segD[i][axis] * .5f; }
            Array.Sort(keys, order, start, size);
            int half = size / 2, child = nodes; nodes += 2;
            left[node] = child;
            first[child] = start; count[child] = half;
            first[child + 1] = start + half; count[child + 1] = size - half;
            stack[pending++] = child; stack[pending++] = child + 1;
        }
    }
}

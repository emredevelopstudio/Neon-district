using System;
using System.Collections.Generic;
using UnityEngine;

// Broad phase only: candidates retain their original triangle order and all
// original coordinates. The existing screen/circular clipper is authoritative.
public sealed class NeonMapDrawSpatialIndex
{
    private const float CellSize = 128f;
    private const int MaximumCellsPerTriangle = 256;
    private readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>();
    private readonly List<int> wide = new List<int>();
    private readonly Rect[] bounds;
    private readonly int[] marks;
    private int generation;

    public NeonMapDrawSpatialIndex(IReadOnlyList<Vector2> triangles)
    {
        int count = triangles.Count / 3;
        bounds = new Rect[count]; marks = new int[count];
        for (int triangle = 0; triangle < count; triangle++)
        {
            int i = triangle * 3;
            Vector2 a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
            Rect box = Rect.MinMaxRect(Math.Min(a.x, Math.Min(b.x, c.x)), Math.Min(a.y, Math.Min(b.y, c.y)),
                Math.Max(a.x, Math.Max(b.x, c.x)), Math.Max(a.y, Math.Max(b.y, c.y)));
            bounds[triangle] = box;
            int x0 = Cell(box.xMin), x1 = Cell(box.xMax), y0 = Cell(box.yMin), y1 = Cell(box.yMax);
            if ((long)(x1 - x0 + 1) * (y1 - y0 + 1) > MaximumCellsPerTriangle)
            { wide.Add(triangle); continue; }
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
            {
                long key = Key(x, y);
                if (!cells.TryGetValue(key, out var list)) cells.Add(key, list = new List<int>());
                list.Add(triangle);
            }
        }
    }

    public void Query(Rect area, List<int> triangleOffsets)
    {
        triangleOffsets.Clear();
        if (generation == int.MaxValue) { Array.Clear(marks, 0, marks.Length); generation = 0; }
        generation++;
        int x0 = Cell(area.xMin), x1 = Cell(area.xMax), y0 = Cell(area.yMin), y1 = Cell(area.yMax);
        // A whole-world map can be cheaper as a linear bounds query than by
        // revisiting every covered cell. Both paths return identical offsets.
        if ((long)(x1 - x0 + 1) * (y1 - y0 + 1) > 4096)
            for (int i = 0; i < bounds.Length; i++) Add(i, area, triangleOffsets);
        else
        {
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                if (cells.TryGetValue(Key(x, y), out var list))
                    for (int i = 0; i < list.Count; i++) Add(list[i], area, triangleOffsets);
            for (int i = 0; i < wide.Count; i++) Add(wide[i], area, triangleOffsets);
        }
        triangleOffsets.Sort();
    }

    private void Add(int triangle, Rect area, List<int> output)
    {
        if (marks[triangle] == generation) return;
        marks[triangle] = generation;
        Rect box = bounds[triangle];
        if (box.xMax < area.xMin || box.xMin > area.xMax || box.yMax < area.yMin || box.yMin > area.yMax) return;
        output.Add(triangle * 3);
    }

    public static bool StrokeOverlaps(Vector2 a, Vector2 b, float halfWidth, Rect area) =>
        Math.Max(a.x, b.x) + halfWidth >= area.xMin && Math.Min(a.x, b.x) - halfWidth <= area.xMax &&
        Math.Max(a.y, b.y) + halfWidth >= area.yMin && Math.Min(a.y, b.y) - halfWidth <= area.yMax;

    public static bool JoinOverlaps(Vector2 p, float halfWidth, Rect area) =>
        p.x + halfWidth >= area.xMin && p.x - halfWidth <= area.xMax &&
        p.y + halfWidth >= area.yMin && p.y - halfWidth <= area.yMax;

    private static int Cell(float value) => (int)Math.Floor(value / CellSize);
    private static long Key(int x, int y) => ((long)x << 32) | (uint)y;
}

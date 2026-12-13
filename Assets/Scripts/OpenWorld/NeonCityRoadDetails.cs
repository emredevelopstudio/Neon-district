using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Chunk-owned, deterministic surface details for the phase-one city. All
// generated meshes are merged per material; paint and lights have no collider.
public static partial class NeonCityRoadDetails
{
    private static readonly int[] Axes = { -750, -500, -250, 250, 500, 750 };
    private static readonly int[] CrossAxes = { -1000, -750, -500, -250, 0, 250, 500, 750, 1000 };
    private static float Half(float axis) => Mathf.Abs(axis) == 500f ? 10f : 5f;
    private const float PaintY = NeonOpenWorldRoads.RoadHeight + .003f;

    public static void Generate(Transform roadRoot, float minX, float minZ, Material paintMaterial)
    {
        if(NeonMapRebuildMode.Enabled)return;
        float maxX = minX + 1000f, maxZ = minZ + 1000f;
        var markings = new QuadMesh(minX, minZ);
        var yellow = new QuadMesh(minX, minZ);
        var pavement = new QuadMesh(minX, minZ);
        var poles = new QuadMesh(minX, minZ);
        var lamps = new QuadMesh(minX, minZ);
        // Intermediate avenues all lie strictly within one owner chunk in their
        // perpendicular direction. Geometry is clipped to each kilometre tile.
        foreach (int axis in Axes)
        {
            if (axis > minX && axis < maxX)
                AddAxis(markings, yellow, pavement, poles, lamps, true, axis, minZ, maxZ);
            if (axis > minZ && axis < maxZ)
                AddAxis(markings, yellow, pavement, poles, lamps, false, axis, minX, maxX);
        }
        AddCrosswalks(markings, minX, minZ);
        var sidewalkRenderer = GameObject.Find("Right sidewalk")?.GetComponent<Renderer>();
        var poleRenderer = GameObject.Find("Streetlight pole")?.GetComponent<Renderer>();
        Material concrete = sidewalkRenderer != null ? sidewalkRenderer.sharedMaterial : null;
        Material steel = poleRenderer != null ? poleRenderer.sharedMaterial : null;
        var arterial = new QuadMesh(minX, minZ);
        var curbs = new QuadMesh(minX, minZ);
        var trees = new List<Matrix4x4>(36);
        AddCentralAvenue(arterial, curbs, poles, lamps, trees, true, minZ, minX < 0 ? -1f : 1f);
        AddCentralAvenue(arterial, curbs, poles, lamps, trees, false, minX, minZ < 0 ? -1f : 1f);
        Create(roadRoot, "Central avenue footways", arterial.Build("Central avenue footways"), NeonLandscapeSurface.Paving ?? concrete, true);
        Create(roadRoot, "Central avenue curb stones", curbs.Build("Central avenue curb stones"), NeonCity50Materials.Get("Granite") ?? concrete, true);
        if (Application.isPlaying)
        {
            NeonNaturePresentation.RegisterCityTreeInstances(roadRoot, trees, shortLods: true);
            var neighbourhood=NeonCityStreetGreen.Plan(minX,minZ);
            if(neighbourhood.Count>0)NeonCityVegetation.TryRegisterTrees(roadRoot,neighbourhood,streetRows:true);
        }
        // All materials are shared with the existing workshop, not duplicated.
        if (paintMaterial != null)
        {
            Create(roadRoot, "City markings and crosswalks", markings.Build("City road paint"), NeonRoadSurface.WhitePaint, false);
            Create(roadRoot, "City arterial double yellow", yellow.Build("City arterial double yellow"), NeonRoadSurface.YellowPaint, false);
        }
        if (concrete != null) Create(roadRoot, "City sidewalks and curbs", pavement.Build("City sidewalk"), concrete, true);
        if (steel != null)
        {
            Create(roadRoot, "City streetlights", poles.Build("City streetlights"), steel, false);
            var lenses = Create(roadRoot, "City streetlight lenses", lamps.Build("City streetlight lenses"), steel, false);
            if (lenses != null) NeonCityLighting.RegisterEmissive(lenses, new Color(.40f,.42f,.42f), new Color(1.05f,.79f,.49f));
        }
        if (Mathf.Approximately(minX, 0f) && Mathf.Approximately(minZ, 0f))
        {
            var roadRenderer = roadRoot.GetComponent<MeshRenderer>();
            NeonShowcaseStreetDetails.Generate(roadRoot, roadRenderer != null ? roadRenderer.sharedMaterial : null, concrete, steel);
        }
    }

    private static void AddCentralAvenue(QuadMesh paving, QuadMesh curb, QuadMesh poles, QuadMesh lamps,
        List<Matrix4x4> trees, bool vertical, float min, float side)
    {
        const float inner = 7.015f, outer = 10.75f, height = .133f;
        Vector3 Point(float cross, float along, float y) => vertical
            ? new Vector3(side * cross, y, along)
            : new Vector3(along, y, side * cross);
        for (int block = 0; block < 4; block++)
        {
            float blockStart = min + block * 250f;
            CentralBlockLimits(blockStart, vertical, out float a, out float b);
            Vector3 first = Point(inner + .22f, a, height), last = Point(outer, b, height);
            AddExpansionFootpath(paving,Rect.MinMaxRect(Mathf.Min(first.x,last.x),Mathf.Min(first.z,last.z),Mathf.Max(first.x,last.x),Mathf.Max(first.z,last.z)),height);
            first = Point(inner, a, height);
            last = Point(inner + .22f, b, height);
            AddExpansionFootpath(curb,Rect.MinMaxRect(Mathf.Min(first.x,last.x),Mathf.Min(first.z,last.z),Mathf.Max(first.x,last.x),Mathf.Max(first.z,last.z)),height);
            Vector3 start = Point(inner, a, NeonOpenWorldRoads.RoadHeight);
            Vector3 end = Point(inner, b, NeonOpenWorldRoads.RoadHeight);
            Vector3 away = Point(0, a, 0) - Point(1, a, 0);
            if (Vector3.Dot(Vector3.Cross(Vector3.up, end - start), away) > 0) AddExpansionCurbWall(curb,start,end,height);
            else AddExpansionCurbWall(curb,end,start,height);

            // Plant between the block's building approaches, in the grass
            // beyond the footway. The setback also gives the crowns room.
            for (float t = blockStart + 45f; t < b - 8f; t += 84f)
            {
                if (t < a + 8f) continue;
                Vector3 tree = Point(outer + 3.5f, t, 0);
                tree.y = OpenWorldLandscape.GroundSurfaceHeight(tree.x, tree.z);
                float size = Mathf.Lerp(.62f, .76f, Mathf.PerlinNoise(tree.x * .083f + 73, tree.z * .074f + 181));
                trees.Add(Matrix4x4.TRS(tree, Quaternion.Euler(0, Mathf.Repeat(t * 13f, 360f), 0), Vector3.one * size));
            }
            for (float t = a + 29f; t < b - 4f; t += 51f)
            {
                Vector3 pole = Point(9.8f, t, 0), head = Point(9.27f, t, 0);
                poles.AddPillar(pole.x, pole.z, .077f, 5f);
                poles.AddHousing(head.x, head.z, vertical ? .68f : .18f, vertical ? .18f : .68f);
                lamps.Add(head.x - (vertical ? .44f : .13f), head.z - (vertical ? .13f : .44f),
                    head.x + (vertical ? .44f : .13f), head.z + (vertical ? .13f : .44f), 4.965f, underside: true);
            }
        }
    }

    private static void CentralBlockLimits(float blockStart, bool vertical, out float start, out float end)
    {
        start = blockStart + 13f;
        end = blockStart + 237f;
        // The workshop and the authored park/crossing own the central stretch.
        if (blockStart == -250f) end = -168f;
        if (blockStart == 0f) start = vertical ? 177f : 157f;
    }

    internal static bool TryCentralLampPair(Vector3 player, out Vector3 first, out Vector3 second)
    {
        first = second = default;
        bool vertical = Mathf.Abs(player.x) < Mathf.Abs(player.z);
        float along = vertical ? player.z : player.x;
        float lateral = vertical ? player.x : player.z;
        if (Mathf.Abs(lateral) > 25f || Mathf.Abs(along) >= 1000f || player.y > 9f) return false;
        CentralBlockLimits(Mathf.Floor(along / 250f) * 250f, vertical, out float start, out float end);
        float firstLamp = start + 29f;
        float lastLamp = firstLamp + Mathf.Floor((end - 4.01f - firstLamp) / 51f) * 51f;
        if (lastLamp < firstLamp) return false;
        float t = Mathf.Clamp(firstLamp + 51f * Mathf.Round((along - firstLamp) / 51f), firstLamp, lastLamp);
        if (Mathf.Abs(t - along) > 29f) return false;
        first = vertical ? new Vector3(-9.27f, 4.95f, t) : new Vector3(t, 4.95f, -9.27f);
        second = vertical ? new Vector3(9.27f, 4.95f, t) : new Vector3(t, 4.95f, 9.27f);
        return true;
    }

    private static void AddAxis(QuadMesh paint, QuadMesh yellow, QuadMesh pavement, QuadMesh poles, QuadMesh lamps, bool vertical, float axis, float min, float max)
    {
        float h = Half(axis);
        // Only the 20 m avenues receive the reference-style yellow separator.
        // White same-direction lane dividers and local-street centres stay white.
        float[] offsets = h > 5f ? new[] { -5f, 5f } : new[] { 0f };
        if (h > 5f) AddYellowAxis(yellow, vertical, axis, min, max);
        for (float t = Mathf.Ceil(min / 12f) * 12f; t + 4f < max; t += 12f)
        {
            if (NearJunction(vertical, axis, t + 2f, 18f)) continue;
            foreach (float offset in offsets)
            {
                if (vertical) paint.Add(axis + offset - .09f, t, axis + offset + .09f, t + 4f, PaintY);
                else paint.Add(t, axis + offset - .09f, t + 4f, axis + offset + .09f, PaintY);
            }
        }
        // Sidewalks are split well before every crossing; this leaves all
        // intersections and T roads clear. They have colliders for the curbs.
        const float step = 5f;
        for (float a = min; a < max; a += step)
        {
            float b = Mathf.Min(max, a + step);
            if (NearJunction(vertical, axis, (a + b) * .5f, 18f)) continue;
            foreach (float side in new[] { -1f, 1f })
            {
                float lo = axis + side * (h + 1.05f) - .95f;
                float hi = axis + side * (h + 1.05f) + .95f;
                if (vertical) AddPropertyFootpath(pavement, Rect.MinMaxRect(lo, a, hi, b));
                else AddPropertyFootpath(pavement, Rect.MinMaxRect(a, lo, b, hi));
            }
        }
        // Streetlights sit beyond the pavement, without colliders on the route.
        for (float t = Mathf.Ceil(min / 80f) * 80f + 40f; t < max; t += 80f)
        {
            if (NearJunction(vertical, axis, t, 24f)) continue;
            foreach (float side in new[] { -1f, 1f })
            {
                float p = axis + side * (h + 3f);
                float x = vertical ? p : t, z = vertical ? t : p;
                poles.AddPillar(x, z, .12f, 5f);
                float headX = vertical ? x - side * .55f : x;
                float headZ = vertical ? z : z - side * .55f;
                poles.AddHousing(headX, headZ, vertical ? .68f : .18f, vertical ? .18f : .68f);
                lamps.Add(headX - (vertical ? .45f : .13f), headZ - (vertical ? .13f : .45f),
                          headX + (vertical ? .45f : .13f), headZ + (vertical ? .13f : .45f), 4.965f, underside: true);
            }
        }
    }

    // Driveway cuts belong to property data, so future houses can reuse the
    // same pavement generator without adding overlapping curb colliders.
    private static void AddPropertyFootpath(QuadMesh pavement, Rect rect, int firstProperty = 0)
    {
        if (rect.width <= .0001f || rect.height <= .0001f) return;
        var properties = NeonPlayerPropertyCatalog.All;
        for (int i = firstProperty; i < properties.Count; i++)
        {
            if (!properties[i].DrivewayMouth.HasValue) continue;
            Rect mouth = properties[i].DrivewayMouth.Value;
            if (!rect.Overlaps(mouth)) continue;
            float x0 = Mathf.Max(rect.xMin, mouth.xMin), x1 = Mathf.Min(rect.xMax, mouth.xMax);
            float z0 = Mathf.Max(rect.yMin, mouth.yMin), z1 = Mathf.Min(rect.yMax, mouth.yMax);
            AddPropertyFootpath(pavement, Rect.MinMaxRect(rect.xMin, rect.yMin, x0, rect.yMax), i + 1);
            AddPropertyFootpath(pavement, Rect.MinMaxRect(x1, rect.yMin, rect.xMax, rect.yMax), i + 1);
            AddPropertyFootpath(pavement, Rect.MinMaxRect(x0, rect.yMin, x1, z0), i + 1);
            AddPropertyFootpath(pavement, Rect.MinMaxRect(x0, z1, x1, rect.yMax), i + 1);
            return;
        }
        AddExpansionFootpath(pavement,rect,.09f);
    }

    private static void AddYellowAxis(QuadMesh paint, bool vertical, float axis, float min, float max)
    {
        var cuts = new List<float> { min, max };
        foreach (int cross in CrossAxes) { cuts.Add(Mathf.Clamp(cross - 18f,min,max)); cuts.Add(Mathf.Clamp(cross + 18f,min,max)); }
        if (!vertical)
        {
            float infill = axis > 0f ? 375f : 625f;
            foreach (float cross in new[] { -infill, infill }) { cuts.Add(Mathf.Clamp(cross - 18f,min,max)); cuts.Add(Mathf.Clamp(cross + 18f,min,max)); }
        }
        cuts.Sort();
        for (int i=1;i<cuts.Count;i++)
        {
            float a=cuts[i-1],b=cuts[i];
            if(b-a<.001f || NearJunction(vertical,axis,(a+b)*.5f,18f)) continue;
            foreach(float offset in new[]{-.12f,.12f})
                if(vertical)paint.Add(axis+offset-.06f,a,axis+offset+.06f,b,PaintY);
                else paint.Add(a,axis+offset-.06f,b,axis+offset+.06f,PaintY);
        }
    }

    private static bool NearJunction(bool vertical, float axis, float along, float distance)
    {
        foreach (int cross in CrossAxes) if (Mathf.Abs(along - cross) < distance) return true;
        // Additional short infill streets meet the horizontal axes at their ends.
        if (!vertical && (Mathf.Abs(axis - 250f) < .1f || Mathf.Abs(axis - 500f) < .1f))
            if (Mathf.Abs(Mathf.Abs(along) - 375f) < distance) return true;
        if (!vertical && (Mathf.Abs(axis + 250f) < .1f || Mathf.Abs(axis + 500f) < .1f))
            if (Mathf.Abs(Mathf.Abs(along) - 625f) < distance) return true;
        return false;
    }

    private static float CrossHalf(int axis) => axis == 0 || Mathf.Abs(axis) == 1000 ? 7f : Half(axis);
    private static void AddCrosswalks(QuadMesh paint, float minX, float minZ)
    {
        float maxX = minX + 1000f, maxZ = minZ + 1000f;
        // Restrict to central non-boundary junctions; avoid the preserved home.
        foreach (int x in CrossAxes) foreach (int z in CrossAxes)
        {
            if (x <= -1000 || x >= 1000 || z <= -1000 || z >= 1000 || (x == 0 && z == 0)) continue;
            float hx = CrossHalf(x), hz = CrossHalf(z);
            for (float stripe = -hx + 1.0f; stripe <= hx - 1.0f; stripe += 1.6f)
                foreach (float side in new[] { -1f, 1f })
                    paint.Add(x + stripe - .35f, z + side * (hz + 3.2f) - 1.1f,
                        x + stripe + .35f, z + side * (hz + 3.2f) + 1.1f, PaintY);
            for (float stripe = -hz + 1.0f; stripe <= hz - 1.0f; stripe += 1.6f)
                foreach (float side in new[] { -1f, 1f })
                    paint.Add(x + side * (hx + 3.2f) - 1.1f, z + stripe - .35f,
                        x + side * (hx + 3.2f) + 1.1f, z + stripe + .35f, PaintY);
        }
    }

    private static MeshRenderer Create(Transform parent, string name, Mesh mesh, Material material, bool collider)
    {
        if (mesh.vertexCount == 0) { if (Application.isPlaying) UnityEngine.Object.Destroy(mesh); else UnityEngine.Object.DestroyImmediate(mesh); return null; }
        var obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = obj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        if (collider) obj.AddComponent<MeshCollider>().sharedMesh = mesh;
        obj.AddComponent<NeonRoadMeshLifetime>().surface = mesh;
        return renderer;
    }

    private sealed class QuadMesh
    {
        private readonly float minX, minZ, maxX, maxZ;
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly List<int> triangles = new List<int>();
        public QuadMesh(float minX, float minZ) { this.minX = minX; this.minZ = minZ; maxX = minX + 1000f; maxZ = minZ + 1000f; }
        public void Add(float x0, float z0, float x1, float z1, float y, bool underside = false)
        {
            x0 = Mathf.Max(x0, minX); x1 = Mathf.Min(x1, maxX);
            z0 = Mathf.Max(z0, minZ); z1 = Mathf.Min(z1, maxZ);
            if (x1 <= x0 || z1 <= z0) return;
            int i = vertices.Count;
            vertices.Add(new Vector3(x0-minX,y,z0-minZ)); vertices.Add(new Vector3(x0-minX,y,z1-minZ));
            vertices.Add(new Vector3(x1-minX,y,z1-minZ)); vertices.Add(new Vector3(x1-minX,y,z0-minZ));
            uv.Add(new Vector2(x0/2f,z0/2f)); uv.Add(new Vector2(x0/2f,z1/2f));
            uv.Add(new Vector2(x1/2f,z1/2f)); uv.Add(new Vector2(x1/2f,z0/2f));
            triangles.Add(i); triangles.Add(underside ? i+2 : i+1); triangles.Add(underside ? i+1 : i+2);
            triangles.Add(i); triangles.Add(underside ? i+3 : i+2); triangles.Add(underside ? i+2 : i+3);
        }
        public void AddHousing(float x, float z, float halfX, float halfZ)
        {
            const float bottom = 4.97f, top = 5.13f;
            Vector3 a = new Vector3(x-halfX,bottom,z-halfZ), b = new Vector3(x+halfX,bottom,z-halfZ);
            Vector3 c = new Vector3(x+halfX,bottom,z+halfZ), d = new Vector3(x-halfX,bottom,z+halfZ);
            AddWall(a,b,top); AddWall(b,c,top); AddWall(c,d,top); AddWall(d,a,top);
            Add(a.x,a.z,c.x,c.z,top);
        }
        public void AddPillar(float x, float z, float halfWidth, float height)
        {
            if (x-halfWidth < minX || x+halfWidth > maxX || z-halfWidth < minZ || z+halfWidth > maxZ) return;
            // Four upright faces in the same combined mesh. UVs are provided for
            // the steel material, no collision object is added.
            AddWall(new Vector3(x-halfWidth,0,z-halfWidth), new Vector3(x+halfWidth,0,z-halfWidth), height);
            AddWall(new Vector3(x+halfWidth,0,z-halfWidth), new Vector3(x+halfWidth,0,z+halfWidth), height);
            AddWall(new Vector3(x+halfWidth,0,z+halfWidth), new Vector3(x-halfWidth,0,z+halfWidth), height);
            AddWall(new Vector3(x-halfWidth,0,z+halfWidth), new Vector3(x-halfWidth,0,z-halfWidth), height);
        }
        public void AddWall(Vector3 a, Vector3 b, float height)
        {
            int i = vertices.Count;
            vertices.Add(new Vector3(a.x-minX,a.y,a.z-minZ)); vertices.Add(new Vector3(a.x-minX,height,a.z-minZ));
            vertices.Add(new Vector3(b.x-minX,height,b.z-minZ)); vertices.Add(new Vector3(b.x-minX,b.y,b.z-minZ));
            uv.Add(Vector2.zero); uv.Add(Vector2.up); uv.Add(Vector2.one); uv.Add(Vector2.right);
            triangles.Add(i); triangles.Add(i+1); triangles.Add(i+2); triangles.Add(i); triangles.Add(i+2); triangles.Add(i+3);
        }
        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name, indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(vertices); mesh.SetUVs(0,uv); mesh.SetTriangles(triangles,0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }
    }
}

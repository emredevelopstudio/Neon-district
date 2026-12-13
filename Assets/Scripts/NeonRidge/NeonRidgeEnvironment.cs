using System.Collections.Generic;
using UnityEngine;

/// <summary>Lightweight procedural surroundings for the isolated circuit.</summary>
public sealed class NeonRidgeEnvironment : MonoBehaviour
{
    private readonly List<Mesh> meshes = new List<Mesh>();
    private readonly List<Material> ownedMaterials = new List<Material>();
    public void Build(NeonRidgeCircuit circuit, Material grass, Material barkAsset = null, Material foliageAsset = null, Material concreteAsset = null)
    {
        // The same source-textured meadow covers the circuit's hills and banks.
        // Keep the shared material intact; only a legacy fallback is track-owned.
        Material ground = NeonLandscapeSurface.Ground;
        bool sharedMeadow=ground!=null;
        if(!sharedMeadow)ground=grass != null ? new Material(grass) { name = "Ridge meadow (local)" } : MakeMaterial(new Color(.25f, .36f, .19f));
        if (!sharedMeadow && grass != null)
        {
            ownedMaterials.Add(ground);
            if (ground.HasProperty("_BaseColor")) ground.SetColor("_BaseColor", ground.GetColor("_BaseColor") * new Color(.64f, .72f, .53f, 1f));
            if (ground.HasProperty("_Color")) ground.SetColor("_Color", ground.GetColor("_Color") * new Color(.64f, .72f, .53f, 1f));
        }
        Material bark = barkAsset != null ? barkAsset : MakeMaterial(new Color(.22f, .16f, .10f));
        Material leaves = foliageAsset != null ? foliageAsset : MakeMaterial(new Color(.12f, .27f, .13f));
        BuildTerrain(circuit, ground);
        BuildGround(circuit, ground, -1);
        BuildGround(circuit, ground, 1);
        if(!sharedMeadow)NeonRidgeGroundVariation.TryApply(transform, circuit, ground, meshes, ownedMaterials);
        // The reference forest uses actual terrain collider hits for its roots.
        // If the optional models cannot be loaded, the original forest remains.
        Physics.SyncTransforms();
        var referenceForest = NeonRidgeReferenceForest.Create(transform, circuit);
        var trunkVertices = new List<Vector3>(); var trunkTriangles = new List<int>();
        var leafVertices = new List<Vector3>(); var leafTriangles = new List<int>();
        // Deterministic positions avoid Unity's shared random state. Reject any
        // tree close to another section of road, particularly at the hairpin.
        for (int i = 0; i < NeonRidgeCircuit.Samples; i += 6)
        {
            // Small, independently culled sections avoid drawing the entire
            // forest whenever only one part of the track is visible.
            if (i > 0 && i % 72 == 0)
            {
                CreateMesh("Forest trunks " + (i / 72), trunkVertices, trunkTriangles, bark);
                CreateMesh("Forest foliage " + (i / 72), leafVertices, leafTriangles, leaves);
                trunkVertices.Clear(); trunkTriangles.Clear(); leafVertices.Clear(); leafTriangles.Clear();
            }
            Vector3 f = circuit.Forward(i); f.y = 0; f.Normalize(); Vector3 side = new Vector3(-f.z, 0, f.x);
            for (int sign = -1; sign <= 1; sign += 2) for (int row = 0; row < 5; row++)
            {
                // Leave the pit and paddock side clear of decorative trees.
                if (sign < 0 && (i >= 645 || i <= 65) && row < 2) continue;
                float offset = 17f + row*22f + ((i*19 + row*13 + (sign+1)*7) % 10);
                Vector3 world = circuit.Point(i) + side * (offset * sign);
                bool clear = true;
                for (int j = 0; j < NeonRidgeCircuit.Samples; j += 3)
                {
                    Vector3 d = world - circuit.Point(j); d.y = 0;
                    if (d.sqrMagnitude < 15f * 15f) { clear = false; break; }
                }
                if (!clear) continue;
                if (referenceForest != null && referenceForest.TryPlace(i, sign, row, world, f, side)
                    != NeonRidgeReferenceForest.PlacementResult.Fallback) continue;
                if(offset<=30f) world.y -= Mathf.Lerp(.05f, 1.4f, Mathf.InverseLerp(8.35f,30f,offset));
                else world.y = transform.position.y + TerrainHeight(circuit, world.x-transform.position.x, world.z-transform.position.z) - .5f;
                Vector3 p = transform.InverseTransformPoint(world); float height = 8f + ((i * 7 + row*5 + sign + 1) % 7);
                AddTrunk(trunkVertices, trunkTriangles, p, height * .44f);
                if ((i / 6 + row + sign + 1) % 3 == 0)
                    AddBroadCrown(leafVertices, leafTriangles, p + Vector3.up * (height * .66f), height * .30f);
                else
                {
                    AddCone(leafVertices, leafTriangles, p + Vector3.up * (height * .27f), height * .45f, height * .20f);
                    AddCone(leafVertices, leafTriangles, p + Vector3.up * (height * .48f), height * .43f, height * .16f);
                    AddCone(leafVertices, leafTriangles, p + Vector3.up * (height * .68f), height * .32f, height * .12f);
                }
            }
        }
        CreateMesh("Forest trunks 10", trunkVertices, trunkTriangles, bark);
        CreateMesh("Forest foliage 10", leafVertices, leafTriangles, leaves);
        // Add a bounded second set between the existing sample rows only in
        // the 400 m model reference zone. Failed optional placements do not
        // create new primitive fallbacks; the original forest is unchanged.
        if (referenceForest != null)
        {
            for (int i = 3; i < NeonRidgeCircuit.Samples; i += 6)
            {
                Vector3 f = circuit.Forward(i); f.y = 0; f.Normalize();
                Vector3 side = new Vector3(-f.z, 0, f.x);
                for (int sign = -1; sign <= 1; sign += 2) for (int row = 0; row < 4; row++)
                {
                    // Preserve the entire pit and paddock approach; on this
                    // side the extra trees begin beyond the existing apron.
                    if (sign < 0 && (i >= 645 || i <= 65) && row < 3) continue;
                    if ((i / 6 + row * 3 + sign + 1) % 7 == 0) continue;
                    float offset = 22f + row * 16f + ((i * 11 + row * 7 + sign + 1) % 7);
                    Vector3 world = circuit.Point(i) + side * (offset * sign);
                    referenceForest.TryPlace(i, sign, row + 7, world, f, side, true);
                }
            }
        }
        if (referenceForest != null) referenceForest.Report();
        BuildExistingShrubs(circuit);
        BuildWarningSigns(circuit);
        BuildGarageDoors(circuit);
        BuildGarageArchitecture(circuit, concreteAsset);
        gameObject.AddComponent<NeonRidgePitDecor>().Build(circuit);
        var safety = new GameObject("Ridge safety visuals");
        safety.transform.SetParent(transform, false);
        safety.AddComponent<NeonRidgeSafetyVisual>().Build(circuit);
    }

    // Replace only the visible, untextured grey shell. The original 7 x 4 x
    // 17 m garage GameObject and its collision shape are deliberately kept.
    // Building meshes are track-owned and use the existing CC0 PBR concrete.
    private void BuildGarageArchitecture(NeonRidgeCircuit circuit, Material concreteAsset)
    {
        Material concrete = concreteAsset != null ? new Material(concreteAsset) { name = "Ridge garage concrete (local)" } : MakeMaterial(new Color(.50f, .50f, .47f));
        if (concreteAsset != null) ownedMaterials.Add(concrete);
        Material trim = MakeMaterial(new Color(.18f, .21f, .22f));
        Material signFace = MakeMaterial(new Color(.78f, .80f, .77f));
        Material glazing = MakeMaterial(new Color(.15f, .21f, .23f));
        if (glazing.HasProperty("_Smoothness")) glazing.SetFloat("_Smoothness", .76f);
        for (int garage = -1; garage <= 1; garage++)
        {
            int number = garage + 2;
            Transform shell = transform.Find("Pit garage " + number);
            if (shell == null) continue;
            MeshRenderer oldRenderer = shell.GetComponent<MeshRenderer>();
            if (oldRenderer == null) continue;
            int n = (garage * 4 + NeonRidgeCircuit.Samples) % NeonRidgeCircuit.Samples;
            Vector3 forward = circuit.Forward(n); forward.y = 0; forward.Normalize();
            Vector3 side = new Vector3(-forward.z, 0, forward.x);
            Vector3 bay = circuit.Point(n) + side * -34f;
            Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up);
            GameObject newShell = ArchitectureBox("Ridge PBR garage " + number, shell.position, rotation, new Vector3(7f, 4f, 17f), concrete);
            if (newShell == null) continue;
            oldRenderer.enabled = false;
            // A light overhang and fascia give each box a roof edge; they are
            // render-only and high enough not to block vehicles on the apron.
            ArchitectureBox("Ridge garage canopy " + number, bay + side*4.03f + Vector3.up*3.34f, rotation,
                new Vector3(1.0f, .16f, 15.2f), trim);
            ArchitectureBox("Ridge roof fascia " + number, bay + side*3.55f + Vector3.up*3.97f, rotation,
                new Vector3(.16f, .20f, 17.15f), trim);
            for (int door = 0; door < 4; door++)
            {
                ArchitectureBox("Ridge garage window " + number + "-" + (door+1),
                    bay + side*3.68f + forward*((door-1.5f)*2.7f) + Vector3.up*3.63f, rotation,
                    new Vector3(.05f, .32f, 2.18f), glazing);
                Vector3 place = bay + side*4.57f + forward*((door-1.5f)*2.7f) + Vector3.up*3.18f;
                ArchitectureBox("Ridge bay number plate " + number + "-" + (door+1), place, rotation,
                    new Vector3(.04f, .30f, .58f), signFace);
                var label = new GameObject("Ridge bay number " + number + "-" + (door+1));
                label.transform.SetParent(transform, false);
                label.transform.SetPositionAndRotation(place + side*.035f, Quaternion.LookRotation(-side, Vector3.up));
                var text = label.AddComponent<TextMesh>(); text.text = ((number-1)*4+door+1).ToString("00");
                text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center;
                text.characterSize = .055f; text.fontSize = 42; text.color = new Color(.06f, .07f, .07f);
            }
        }
    }

    // A UV-mapped architectural volume with separate vertices per face, so
    // each face receives correct normals and roughly two-metre PBR tiling.
    private GameObject ArchitectureBox(string name, Vector3 position, Quaternion rotation, Vector3 size, Material material)
    {
        var vertices = new List<Vector3>(24); var uv = new List<Vector2>(24); var triangles = new List<int>(36);
        float x=size.x*.5f, y=size.y*.5f, z=size.z*.5f;
        AddArchitectureFace(vertices, uv, triangles, new Vector3(-x,-y,-z), new Vector3(-x,-y,z), new Vector3(-x,y,-z), new Vector3(-x,y,z), size.z, size.y);
        AddArchitectureFace(vertices, uv, triangles, new Vector3(x,-y,z), new Vector3(x,-y,-z), new Vector3(x,y,z), new Vector3(x,y,-z), size.z, size.y);
        AddArchitectureFace(vertices, uv, triangles, new Vector3(x,-y,-z), new Vector3(-x,-y,-z), new Vector3(x,y,-z), new Vector3(-x,y,-z), size.x, size.y);
        AddArchitectureFace(vertices, uv, triangles, new Vector3(-x,-y,z), new Vector3(x,-y,z), new Vector3(-x,y,z), new Vector3(x,y,z), size.x, size.y);
        AddArchitectureFace(vertices, uv, triangles, new Vector3(-x,y,-z), new Vector3(-x,y,z), new Vector3(x,y,-z), new Vector3(x,y,z), size.z, size.x);
        AddArchitectureFace(vertices, uv, triangles, new Vector3(-x,-y,z), new Vector3(-x,-y,-z), new Vector3(x,-y,z), new Vector3(x,-y,-z), size.z, size.x);
        var mesh = new Mesh { name = name }; meshes.Add(mesh);
        mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals();
        RecalculateNormalMapTangents(mesh, material);
        mesh.RecalculateBounds();
        var obj = new GameObject(name); obj.transform.SetParent(transform, false); obj.transform.SetPositionAndRotation(position, rotation);
        obj.AddComponent<MeshFilter>().sharedMesh = mesh; obj.AddComponent<MeshRenderer>().sharedMaterial = material;
        return obj;
    }
    private static void AddArchitectureFace(List<Vector3> vertices, List<Vector2> uv, List<int> triangles,
        Vector3 a, Vector3 b, Vector3 c, Vector3 d, float width, float height)
    {
        int index=vertices.Count; vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
        uv.Add(Vector2.zero); uv.Add(new Vector2(width*.5f,0)); uv.Add(new Vector2(0,height*.5f)); uv.Add(new Vector2(width*.5f,height*.5f));
        triangles.Add(index); triangles.Add(index+1); triangles.Add(index+2);
        triangles.Add(index+1); triangles.Add(index+3); triangles.Add(index+2);
    }

    // Reuse only the plain CC0 roller shutter from the existing Phase 4
    // resource. These are visual overlays on the existing closed garage wall;
    // the wall's collider and the drivable paddock are left unchanged.
    private void BuildGarageDoors(NeonRidgeCircuit circuit)
    {
        var created = new List<GameObject>();
        try
        {
            var asset = Resources.Load<GameObject>("Phase4GarageDoor/rollershutter_door_1k");
            if (asset == null) { Debug.LogWarning("Neon Ridge: roller shutter resource unavailable"); return; }
            Transform source = null;
            foreach (Transform node in asset.GetComponentsInChildren<Transform>(true))
                if (node.name == "rollershutter_door") { source = node; break; }
            if (source == null || source.GetComponentInChildren<MeshRenderer>(true) == null ||
                source.GetComponentInChildren<MeshFilter>(true) == null)
            { Debug.LogWarning("Neon Ridge: plain roller shutter mesh unavailable"); return; }
            for (int garage = -1; garage <= 1; garage++)
            {
                int n = (garage * 4 + NeonRidgeCircuit.Samples) % NeonRidgeCircuit.Samples;
                Vector3 forward = circuit.Forward(n); forward.y = 0; forward.Normalize();
                Vector3 side = new Vector3(-forward.z, 0, forward.x);
                Vector3 bay = circuit.Point(n) + side * -34f;
                for (int door = 0; door < 4; door++)
                {
                    GameObject instance = Instantiate(source.gameObject, transform, false);
                    created.Add(instance); instance.name = "Ridge garage shutter " + (garage + 2) + "-" + (door + 1);
                    instance.transform.SetPositionAndRotation(bay + side * 3.64f + forward * ((door - 1.5f) * 2.7f) + Vector3.up * .01f,
                        Quaternion.LookRotation(side, Vector3.up));
                    // Original single door: 1.08 x 2.40 m; fit a 2.55 x 3 m bay.
                    instance.transform.localScale = new Vector3(2.36f, 1.25f, 1f);
                    foreach (Collider c in instance.GetComponentsInChildren<Collider>(true))
                    { c.enabled = false; if (Application.isPlaying) Destroy(c); else DestroyImmediate(c); }
                    instance.SetActive(true);
                }
            }
            Debug.Log("Neon Ridge existing roller shutters: " + created.Count);
        }
        catch (System.Exception e)
        {
            foreach (GameObject item in created)
                if (item != null) { if (Application.isPlaying) Destroy(item); else DestroyImmediate(item); }
            Debug.LogWarning("Neon Ridge: roller shutters skipped: " + e.Message);
        }
    }

    // The world already contains the four attributed Poly Haven shrub variants.
    // Reuse their imported meshes and cutout material, batching a small number
    // into track sections. If the source scene is absent, vegetation is simply
    // omitted; the circuit and its colliders must not depend on decoration.
    private void BuildExistingShrubs(NeonRidgeCircuit circuit)
    {
        var sources = new MeshFilter[4];
        var sourceRenderers = new MeshRenderer[4];
        for (int i = 0; i < 4; i++)
        {
            GameObject source = GameObject.Find("Realistic planter shrub " + (i + 1));
            if (source == null) continue;
            sources[i] = source.GetComponent<MeshFilter>();
            sourceRenderers[i] = source.GetComponent<MeshRenderer>();
            if (sources[i] == null || sources[i].sharedMesh == null || !sources[i].sharedMesh.isReadable || sourceRenderers[i] == null ||
                sourceRenderers[i].sharedMaterial == null || sources[i].sharedMesh.subMeshCount != 1)
            { sources[i] = null; sourceRenderers[i] = null; }
        }
        int placed = 0, supplemental = 0;
        bool[] referenceSamples = ReferenceShrubSamples(circuit, 200f);
        for (int section = 0; section < 10; section++)
        {
            // Each source may have its own material, so preserve its material
            // and combine only meshes known to share it.
            var batches = new Dictionary<Material, List<CombineInstance>>();
            for (int i = section * 72; i < (section + 1) * 72; i += 24)
            for (int sign = -1; sign <= 1; sign += 2)
            {
                if (sign < 0 && (i >= 645 || i <= 65)) continue;
                int variant = (i / 24 + (sign + 1) / 2) % sources.Length;
                MeshFilter source = sources[variant]; MeshRenderer renderer = sourceRenderers[variant];
                if (source == null || renderer == null) continue;
                Vector3 forward = circuit.Forward(i); forward.y = 0; forward.Normalize();
                Vector3 side = new Vector3(-forward.z, 0, forward.x);
                float offset = 19f + ((i * 7 + (sign + 1) * 3) % 7);
                Vector3 target = circuit.Point(i) + side * (offset * sign);
                bool clear = true;
                for (int j = 0; j < NeonRidgeCircuit.Samples; j += 3)
                {
                    Vector3 delta = target - circuit.Point(j); delta.y = 0;
                    if (delta.sqrMagnitude < 15f * 15f) { clear = false; break; }
                }
                if (!clear) continue;
                if (QueueExistingShrub(batches, source, renderer, target,
                    1.4f + .25f * ((i / 24 + variant) % 4), (i * 37 + variant * 71) % 360)) placed++;
            }
            // Small, deterministic groups only around start/finish. Each end
            // section is capped independently, preventing one side from using
            // the whole budget and keeping the existing batched draw calls.
            int sectionAdded = 0;
            for (int i = section * 72; i < (section + 1) * 72 && sectionAdded < 12; i += 6)
            {
                if (!referenceSamples[i]) continue;
                Vector3 forward = circuit.Forward(i); forward.y = 0; forward.Normalize();
                Vector3 side = new Vector3(-forward.z, 0, forward.x);
                for (int sign = -1; sign <= 1 && sectionAdded < 12; sign += 2)
                {
                    int seed = i * 31 + (sign + 1) * 97 + 19;
                    float offset = 30f + seed % 24;
                    if (sign < 0 && (i >= 645 || i <= 65) && offset < 45f) continue;
                    for (int member = 0; member < 2 && sectionAdded < 12; member++)
                    {
                        int variant = (i / 6 + member + (sign + 1) / 2) % sources.Length;
                        MeshFilter source = sources[variant]; MeshRenderer renderer = sourceRenderers[variant];
                        if (source == null || renderer == null) continue;
                        Vector3 target = circuit.Point(i) + side * (sign * (offset + member * 1.3f)) +
                            forward * (member * 2.5f - 1.25f + (seed % 7) * .35f);
                        if (!ShrubClearOfRoadAndPit(circuit, target)) continue;
                        float width = 1.25f + ((seed + member * 3) % 5) * .18f;
                        if (!QueueExistingShrub(batches, source, renderer, target, width, (seed * 17 + member * 103) % 360)) continue;
                        supplemental++; sectionAdded++;
                    }
                }
            }
            foreach (var batch in batches)
            {
                var mesh = new Mesh { name = "Ridge existing shrub section " + (section + 1),
                    indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.CombineMeshes(batch.Value.ToArray(), true, true, false);
                meshes.Add(mesh);
                var go = new GameObject(mesh.name); go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = batch.Key;
            }
        }
        Debug.Log("Neon Ridge existing shrub instances: " + placed + "; reference groups added=" + supplemental +
            " (maximum 12 per section; 18m road and 12m pit clearance; combined by section and material)");
    }

    private bool QueueExistingShrub(Dictionary<Material, List<CombineInstance>> batches,
        MeshFilter source, MeshRenderer renderer, Vector3 target, float desiredWidth, float yaw)
    {
        // Both embankments and the coarse landscape can overlap. Use the
        // highest actual track-owned support and omit unsupported decoration.
        if (!TryShrubGroundHeight(target, out float groundY)) return false;
        target.y = groundY - .02f;
        Bounds bounds = renderer.bounds;
        float width = Mathf.Max(bounds.size.x, bounds.size.z);
        if (width < .01f) return false;
        float scale = desiredWidth / width;
        Matrix4x4 matrix = Matrix4x4.Translate(transform.InverseTransformPoint(target)) *
            Matrix4x4.Rotate(Quaternion.Euler(0, yaw, 0)) * Matrix4x4.Scale(Vector3.one * scale) *
            Matrix4x4.Translate(new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z)) * source.transform.localToWorldMatrix;
        Material material = renderer.sharedMaterial;
        if (!batches.TryGetValue(material, out List<CombineInstance> instances))
        { instances = new List<CombineInstance>(); batches.Add(material, instances); }
        instances.Add(new CombineInstance { mesh = source.sharedMesh, subMeshIndex = 0, transform = matrix });
        return true;
    }

    private static bool[] ReferenceShrubSamples(NeonRidgeCircuit circuit, float eachSideMetres)
    {
        var included = new bool[NeonRidgeCircuit.Samples]; included[0] = true;
        for (int direction = -1; direction <= 1; direction += 2)
        {
            float distance = 0f; int previous = 0;
            for (int step = 1; step < NeonRidgeCircuit.Samples; step++)
            {
                int next = (direction * step + NeonRidgeCircuit.Samples) % NeonRidgeCircuit.Samples;
                distance += Vector3.Distance(circuit.Point(previous), circuit.Point(next));
                if (distance > eachSideMetres) break;
                included[next] = true; previous = next;
            }
        }
        return included;
    }

    private static bool ShrubClearOfRoadAndPit(NeonRidgeCircuit circuit, Vector3 point)
    {
        for (int i = 0; i < NeonRidgeCircuit.Samples; i++)
            if (ShrubDistanceSquared(point, circuit.Point(i), circuit.Point(i + 1)) < 18f * 18f) return false;
        for (int i = 655; i < 775; i++)
            if (ShrubDistanceSquared(point, circuit.PitPoint(i), circuit.PitPoint(i + 1)) < 12f * 12f) return false;
        return true;
    }

    private static float ShrubDistanceSquared(Vector3 point, Vector3 start, Vector3 end)
    {
        Vector2 p = new Vector2(point.x, point.z), a = new Vector2(start.x, start.z);
        Vector2 delta = new Vector2(end.x - start.x, end.z - start.z);
        float t = Mathf.Clamp01(Vector2.Dot(p - a, delta) / Mathf.Max(.0001f, delta.sqrMagnitude));
        return (p - a - delta * t).sqrMagnitude;
    }

    private bool TryShrubGroundHeight(Vector3 position, out float height)
    {
        height = float.NegativeInfinity;
        foreach (var hit in Physics.RaycastAll(position + Vector3.up * 100f, Vector3.down, 250f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider == null || !hit.collider.transform.IsChildOf(transform)) continue;
            string name = hit.collider.name;
            if ((name == "Ridge hills" || name.EndsWith("grassy embankment", System.StringComparison.Ordinal)) && hit.point.y > height)
                height = hit.point.y;
        }
        return !float.IsNaN(height) && !float.IsInfinity(height);
    }

    // Warning boards are visual aids only. They do not make the downhill
    // section safe at any particular speed or change the collision geometry.
    private void BuildWarningSigns(NeonRidgeCircuit circuit)
    {
        Material red = MakeMaterial(new Color(.68f, .035f, .025f));
        Material white = MakeMaterial(new Color(.92f, .91f, .84f));
        Material post = MakeMaterial(new Color(.38f, .40f, .40f));
        BuildWarningSign(circuit, 385, "KURVE\nBREMSEN", red, white, post);
        BuildWarningSign(circuit, 405, "STARKES\nGEFAELLE", red, white, post);
    }
    private void BuildWarningSign(NeonRidgeCircuit circuit, int index, string message,
        Material border, Material face, Material post)
    {
        Vector3 forward = circuit.Forward(index); forward.y = 0; forward.Normalize();
        Vector3 side = new Vector3(-forward.z, 0, forward.x);
        var sign = new GameObject("Warning " + message.Replace('\n', ' '));
        sign.transform.SetParent(transform, false);
        sign.transform.SetPositionAndRotation(circuit.Point(index) + side * 9.4f + Vector3.down * .1f,
            Quaternion.LookRotation(-forward, Vector3.up));
        // Visible from the approach; signs are placed beyond the barrier.
        AddSignQuad(sign.transform, "Post", -.07f, .07f, 0, 2.1f, 0, post);
        AddSignQuad(sign.transform, "Red border", -1.45f, 1.45f, 1.8f, 3.2f, .01f, border);
        AddSignQuad(sign.transform, "White face", -1.32f, 1.32f, 1.92f, 3.08f, .02f, face);
        var label = new GameObject("Warning lettering"); label.transform.SetParent(sign.transform, false);
        label.transform.localPosition = new Vector3(0, 2.5f, .035f);
        label.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        var text = label.AddComponent<TextMesh>(); text.text = message;
        text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center;
        text.characterSize = .08f; text.fontSize = 42; text.color = new Color(.04f, .04f, .04f);
    }
    private void AddSignQuad(Transform parent, string name, float left, float right, float bottom, float top,
        float depth, Material material)
    {
        var mesh = new Mesh { name = "Ridge warning " + name }; meshes.Add(mesh);
        mesh.vertices = new[] { new Vector3(left, bottom, depth), new Vector3(right, bottom, depth),
            new Vector3(left, top, depth), new Vector3(right, top, depth) };
        mesh.triangles = new[] { 0, 1, 2, 1, 3, 2 }; mesh.RecalculateNormals(); mesh.RecalculateBounds();
        var obj = new GameObject(name); obj.transform.SetParent(parent, false);
        obj.AddComponent<MeshFilter>().sharedMesh = mesh; obj.AddComponent<MeshRenderer>().sharedMaterial = material;
    }
    private void BuildTerrain(NeonRidgeCircuit circuit, Material material)
    {
        const int cells=80; float minX=float.PositiveInfinity,maxX=float.NegativeInfinity,minZ=float.PositiveInfinity,maxZ=float.NegativeInfinity;
        foreach(Vector3 p in circuit.Centre) { minX=Mathf.Min(minX,p.x);maxX=Mathf.Max(maxX,p.x);minZ=Mathf.Min(minZ,p.z);maxZ=Mathf.Max(maxZ,p.z); }
        minX-=350;maxX+=350;minZ-=350;maxZ+=350;
        var verts=new Vector3[(cells+1)*(cells+1)];var uv=new Vector2[verts.Length];var tri=new int[cells*cells*6];
        for(int z=0;z<=cells;z++) for(int x=0;x<=cells;x++)
        {
            float px=Mathf.Lerp(minX,maxX,(float)x/cells),pz=Mathf.Lerp(minZ,maxZ,(float)z/cells);
            int at=z*(cells+1)+x;verts[at]=new Vector3(px,TerrainHeight(circuit,px,pz),pz);uv[at]=new Vector2(px/10f,pz/10f);
            if(x==cells||z==cells)continue;
            int q=(z*cells+x)*6,a=at,b=at+1,c0=at+cells+1,d0=c0+1;
            tri[q]=a;tri[q+1]=c0;tri[q+2]=b;tri[q+3]=b;tri[q+4]=c0;tri[q+5]=d0;
        }
        var mesh=new Mesh{name="Ridge hills"};meshes.Add(mesh);mesh.vertices=verts;mesh.uv=uv;mesh.triangles=tri;mesh.RecalculateNormals();
        RecalculateNormalMapTangents(mesh, material);mesh.RecalculateBounds();
        var go=new GameObject("Ridge hills");go.transform.SetParent(transform,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=material;
        go.AddComponent<MeshCollider>().sharedMesh=mesh;
    }
    private static float TerrainHeight(NeonRidgeCircuit circuit,float px,float pz)
    {
        float nearest=float.PositiveInfinity,weightedHeight=0,totalWeight=0;
        for(int i=0;i<NeonRidgeCircuit.Samples;i+=2)
        {
            Vector3 c=circuit.Centre[i];float dx=px-c.x,dz=pz-c.z,d=dx*dx+dz*dz;
            nearest=Mathf.Min(nearest,d);float w=1f/((d+400f)*(d+400f));weightedHeight+=c.y*w;totalWeight+=w;
        }
        float distance=Mathf.Sqrt(nearest);
        float hill=Mathf.SmoothStep(0,1,Mathf.InverseLerp(45,180,distance))*Mathf.PerlinNoise((px+2100)*.004f,(pz+3200)*.004f)*22f;
        return weightedHeight/Mathf.Max(totalWeight,1e-20f)-1.8f+hill;
    }
    private static void AddBroadCrown(List<Vector3> v,List<int> t,Vector3 p,float radius)
    {
        const int sides=8, rings=4;int start=v.Count;
        for(int r=0;r<=rings;r++)
        {
            float phi=Mathf.PI*r/rings, y=Mathf.Cos(phi)*radius, ring=Mathf.Sin(phi)*radius;
            for(int i=0;i<sides;i++){float a=i*Mathf.PI*2/sides;v.Add(p+new Vector3(Mathf.Cos(a)*ring,y,Mathf.Sin(a)*ring));}
        }
        for(int r=0;r<rings;r++)for(int i=0;i<sides;i++)
        {int a=start+r*sides+i,b=start+r*sides+(i+1)%sides,c=a+sides,d=b+sides;t.Add(a);t.Add(c);t.Add(b);t.Add(b);t.Add(c);t.Add(d);}
    }
    private void BuildGround(NeonRidgeCircuit circuit, Material material, int sign)
    {
        var v = new Vector3[(NeonRidgeCircuit.Samples + 1) * 2]; var uv = new Vector2[v.Length]; var tris = new int[NeonRidgeCircuit.Samples * 6];
        for (int i = 0; i <= NeonRidgeCircuit.Samples; i++)
        {
            int n = i % NeonRidgeCircuit.Samples; Vector3 forward = circuit.Forward(n); forward.y = 0; forward.Normalize();
            Vector3 side = new Vector3(-forward.z, 0, forward.x) * sign;
            Vector3 p = transform.InverseTransformPoint(circuit.Point(n));
            v[2*i] = p + side * 8.35f + Vector3.down * .05f;
            v[2*i+1] = p + side * 30f + Vector3.down * 1.4f;
            uv[2*i] = new Vector2(0, i*.8f); uv[2*i+1] = new Vector2(3, i*.8f);
            if (i == NeonRidgeCircuit.Samples) continue;
            int a=2*i,t=6*i;
            if (sign > 0) { tris[t]=a; tris[t+1]=a+1; tris[t+2]=a+2; tris[t+3]=a+1; tris[t+4]=a+3; tris[t+5]=a+2; }
            else { tris[t]=a; tris[t+1]=a+2; tris[t+2]=a+1; tris[t+3]=a+1; tris[t+4]=a+2; tris[t+5]=a+3; }
        }
        var mesh = new Mesh { name = "Ridge grassy embankment" }; meshes.Add(mesh);
        mesh.vertices=v; mesh.uv=uv; mesh.triangles=tris; mesh.RecalculateNormals();
        RecalculateNormalMapTangents(mesh, material); mesh.RecalculateBounds();
        var go=new GameObject(sign<0?"Left grassy embankment":"Right grassy embankment"); go.transform.SetParent(transform,false);
        go.AddComponent<MeshFilter>().sharedMesh=mesh; go.AddComponent<MeshRenderer>().sharedMaterial=material;
        go.AddComponent<MeshCollider>().sharedMesh=mesh;
    }
    private static void AddTrunk(List<Vector3> v, List<int> t, Vector3 p, float height)
    {
        const int sides=6; int start=v.Count;
        for(int i=0;i<sides;i++) { float a=i*Mathf.PI*2/sides; Vector3 r=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*.28f; v.Add(p+r);v.Add(p+r+Vector3.up*height); }
        for(int i=0;i<sides;i++) { int a=start+2*i,b=start+2*((i+1)%sides);t.Add(a);t.Add(a+1);t.Add(b);t.Add(a+1);t.Add(b+1);t.Add(b); }
    }
    private static void AddCone(List<Vector3> v, List<int> t, Vector3 p, float height, float radius)
    {
        const int sides=8; int start=v.Count; v.Add(p+Vector3.up*height);
        for(int i=0;i<sides;i++) { float a=i*Mathf.PI*2/sides; v.Add(p+new Vector3(Mathf.Cos(a)*radius,0,Mathf.Sin(a)*radius)); }
        for(int i=0;i<sides;i++) { t.Add(start);t.Add(start+1+(i+1)%sides);t.Add(start+1+i); }
    }
    private Material MakeMaterial(Color color)
    {
        var mat=new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")) { enableInstancing=true };
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        ownedMaterials.Add(mat); return mat;
    }
    // These generated UV meshes use the shared URP PBR materials. Normal maps
    // need a tangent basis, whereas the solid-colour decorative materials do
    // not. This does not change vertices, indices or collision geometry.
    private static void RecalculateNormalMapTangents(Mesh mesh, Material material)
    {
        if (mesh != null && material != null && material.IsKeywordEnabled("_NORMALMAP") &&
            mesh.vertexCount > 0 && mesh.uv.Length == mesh.vertexCount)
            mesh.RecalculateTangents();
    }
    private void CreateMesh(string name,List<Vector3> vertices,List<int> triangles,Material material)
    {
        var mesh=new Mesh { name=name }; if(vertices.Count>65535) mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
        meshes.Add(mesh); mesh.SetVertices(vertices); mesh.SetTriangles(triangles,0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
        var go=new GameObject(name);go.transform.SetParent(transform,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=material;
    }
    private void OnDestroy()
    {
        foreach(var mesh in meshes) if(mesh!=null) { if(Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); }
        foreach(var mat in ownedMaterials) if(mat!=null) { if(Application.isPlaying) Destroy(mat); else DestroyImmediate(mat); }
    }
}

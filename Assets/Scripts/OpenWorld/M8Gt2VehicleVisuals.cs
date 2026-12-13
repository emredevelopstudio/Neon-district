using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Binds the supplied M8 and GT2 meshes to the shared physical chassis. Their
// exported wheel pieces are grouped by the existing four WheelColliders.
public sealed class M8Gt2VehicleVisuals : MonoBehaviour
{
    private sealed class Wheel
    {
        public NeonWheelVisualPose pose;
        public WheelCollider collider;
        public Transform steer, roll;
        public Vector3 rest;
        public float angle;
    }
    private readonly List<Wheel> wheels = new List<Wheel>(4);
    private readonly List<Mesh> meshes = new List<Mesh>();
    private readonly List<Material> materials = new List<Material>();
    private PrototypeCarController car;
    private Material m8TailLens;
    private NeonVehicleLightingSystem lights;
    private Transform steering;
    private float steeringAngle;
    public int ConnectedWheelCount => wheels.Count;
    public bool SteeringConnected => steering != null;

    public void Configure(PrototypeCarController controller, bool m8, bool audi = false, string audiId = null)
    {
        if (controller == null || controller.wheels == null || controller.wheels.Length != 4 || transform.childCount == 0) return;
        var sources = new List<MeshFilter>[4]; var brakes = new List<Transform>[4];
        for (int i = 0; i < 4; i++) { sources[i] = new List<MeshFilter>(); brakes[i] = new List<Transform>(); }
        var groups = new Transform[4];
        bool blendkit = m8 && FindPrefix("mycar-wheel.Ft.L") != null;
        if (m8 || audi)
        {
            string[] names = blendkit ? new[] { "mycar-wheel.Ft.L", "mycar-wheel.Ft.R", "mycar-wheel.Bk.L", "mycar-wheel.Bk.R" } :
                             audi ? new[] { "3DWheel Front L", "3DWheel Front R", "3DWheel Rear L", "3DWheel Rear R" }
                                  : new[] { "3DWheel Front L_", "3DWheel Front R_", "3DWheel Rear L_", "3DWheel Rear R_" };
            for (int i = 0; i < 4; i++)
            {
                groups[i] = FindPrefix(names[i]);
                if (groups[i] == null) { Debug.LogWarning("M8 wheel group missing: " + names[i]); return; }
                sources[i].AddRange(groups[i].GetComponentsInChildren<MeshFilter>());
            }
            foreach (Transform part in GetComponentsInChildren<Transform>())
            {
                string n = part.name;
                string[] brakeNames = blendkit ? new[] { "mycar-wheelbrake.Ft.L", "mycar-wheelbrake.Ft.R", "mycar-wheelbrake.Bk.L", "mycar-wheelbrake.Bk.R" } :
                                      audi ? new[] { "Calliper Front L", "Calliper Front R", "Calliper Rear L", "Calliper Rear R" }
                                           : new[] { "Calliper Front L_", "Calliper Front R_", "Calliper Rear L_", "Calliper Rear R_" };
                for (int i = 0; i < 4; i++) if (n.StartsWith(brakeNames[i], StringComparison.Ordinal)) brakes[i].Add(part);
            }
        }
        else
        {
            foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>())
            {
                var r = filter.GetComponent<Renderer>();
                if (r == null || r.sharedMaterial == null || !r.sharedMaterial.name.Equals("wheel", StringComparison.OrdinalIgnoreCase)) continue;
                Vector3 p = transform.InverseTransformPoint(r.bounds.center);
                int i = (p.z > 0f ? 0 : 2) + (p.x > 0f ? 1 : 0);
                sources[i].Add(filter);
            }
            foreach (Transform part in GetComponentsInChildren<Transform>())
            {
                if (!(part.name == "group1" || part.name == "group2" || part.name == "group3" || part.name == "group4")) continue;
                var r = part.GetComponentInChildren<Renderer>(); if (r == null) continue;
                Vector3 p = transform.InverseTransformPoint(r.bounds.center);
                brakes[(p.z > 0f ? 0 : 2) + (p.x > 0f ? 1 : 0)].Add(part);
            }
        }
        var centers = new Vector3[4];
        for (int i = 0; i < 4; i++)
        {
            if (sources[i].Count == 0) { Debug.LogWarning("Vehicle wheel mesh missing " + i); return; }
            bool set = false; Bounds b = default;
            foreach (var filter in sources[i])
            {
                var r = filter != null ? filter.GetComponent<Renderer>() : null;
                if (r == null || !r.enabled) continue;
                if (!set) { b = r.bounds; set = true; } else b.Encapsulate(r.bounds);
            }
            if (!set) return;
            centers[i] = b.center;
        }
        var remaining = new List<int> { 0, 1, 2, 3 };
        for (int i = 0; i < 4; i++)
        {
            var collider = controller.wheels[i]?.collider; if (collider == null) return;
            Vector3 pos = collider.transform.TransformPoint(collider.center); int bestIndex = -1; float best = float.PositiveInfinity;
            foreach (int candidate in remaining)
            {
                Vector3 delta = centers[candidate] - pos; delta.y = 0f;
                if (delta.sqrMagnitude < best) { best = delta.sqrMagnitude; bestIndex = candidate; }
            }
            if (bestIndex < 0 || best > .8f * .8f) { Debug.LogWarning("Vehicle wheels do not match chassis"); return; }
            remaining.Remove(bestIndex);
            var steer = new GameObject("New car steering pivot " + (i + 1)).transform; steer.SetParent(transform, false); steer.position = centers[bestIndex];
            var roll = new GameObject("New car rolling pivot " + (i + 1)).transform; roll.SetParent(steer, false);
            CombineWheel(sources[bestIndex], roll);
            foreach (Transform part in brakes[bestIndex]) if (part != null) part.SetParent(steer, true);
            wheels.Add(new Wheel { collider = collider, steer = steer, roll = roll, rest = steer.localPosition });
        }
        if (!audi) { if (blendkit) ConnectDonorSteeringWheel(); else SplitSteeringWheel(m8); SetupGlassAndPaint(m8); }
        else SplitSteeringWheel(false, new Vector3(-.348f,.050f,.368f));
        car = controller;
        Debug.Log((m8 ? "M8" : "GT2 RS") + " wheel groups connected: " + wheels.Count);
    }

    // The Sketchfab F92 cabin has separate original rim, buttons and badge.
    // Keep them together around the source wheel centre as the driver steers.
    private void ConnectDonorSteeringWheel()
    {
        var parts = new List<Transform>(); Renderer rim = null;
        foreach (var r in GetComponentsInChildren<MeshRenderer>())
        {
            if (!r.enabled || !r.name.StartsWith("m8f92_steer", StringComparison.OrdinalIgnoreCase)) continue;
            if (r.name.IndexOf("steeringbox", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            parts.Add(r.transform);
            if (r.name.StartsWith("m8f92_steer.002", StringComparison.OrdinalIgnoreCase)) rim = r;
        }
        if (rim == null || parts.Count < 3) { Debug.LogWarning("M8 donor steering parts missing"); return; }
        steering = new GameObject("New car cockpit steering pivot").transform;
        steering.SetParent(transform, false); steering.position = rim.bounds.center;
        foreach (var part in parts) part.SetParent(steering, true);
    }

    // Both imports merge the wheel into an interior mesh. Weld only coincident
    // vertices for identifying complete wheel components, preserving UVs and
    // moving the original buttons together with the rim.
    private void SplitSteeringWheel(bool m8, Vector3? customCenter = null)
    {
        Vector3 center = customCenter ?? (m8 ? new Vector3(-.40f,.19f,.27f) : new Vector3(-.34f,.10f,.23f));
        var candidates = new List<(MeshFilter filter, MeshRenderer renderer, List<int> fixedFaces, List<int> movingFaces)>();
        bool foundRim = false;
        foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>())
        {
            var renderer = filter.GetComponent<MeshRenderer>(); var mesh = filter.sharedMesh;
            if (renderer == null || !renderer.enabled || mesh == null || !mesh.isReadable || mesh.subMeshCount != 1) continue;
            string name = renderer.sharedMaterial != null ? renderer.sharedMaterial.name.ToLowerInvariant() : "";
            if (!name.Contains("interior") && !name.Contains("carbon") && !name.Contains("badge") && !name.Contains("coloured")) continue;
            Vector3[] vertices = mesh.vertices; int[] indices = mesh.GetTriangles(0);
            Matrix4x4 matrix = transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            int[] roots = new int[vertices.Length]; var points = new Vector3[vertices.Length]; var weld = new Dictionary<Vector3Int,int>();
            for (int i = 0; i < vertices.Length; i++)
            {
                roots[i] = i; points[i] = matrix.MultiplyPoint3x4(vertices[i]); var p = points[i];
                var key = new Vector3Int(Mathf.RoundToInt(p.x*10000),Mathf.RoundToInt(p.y*10000),Mathf.RoundToInt(p.z*10000));
                if (weld.TryGetValue(key,out int other)) Union(roots,i,other); else weld.Add(key,i);
            }
            for (int i = 0; i + 2 < indices.Length; i += 3) { Union(roots,indices[i],indices[i+1]); Union(roots,indices[i],indices[i+2]); }
            var boxes = new Dictionary<int,Bounds>();
            foreach (int i in indices)
            {
                int root = Root(roots,i);
                if (boxes.TryGetValue(root,out var box)) { box.Encapsulate(points[i]); boxes[root] = box; }
                else boxes.Add(root,new Bounds(points[i],Vector3.zero));
            }
            var moving = new HashSet<int>();
            foreach (var item in boxes)
            {
                Vector3 lo = item.Value.min-center, hi = item.Value.max-center;
                if (lo.x < -.24f || hi.x > .24f || lo.y < -.23f || hi.y > .23f || lo.z < -.15f || hi.z > .15f) continue;
                moving.Add(item.Key);
                if (item.Value.size.x > .30f && item.Value.size.y > .28f) foundRim = true;
            }
            var fixedFaces = new List<int>(); var movingFaces = new List<int>();
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                var target = moving.Contains(Root(roots,indices[i])) ? movingFaces : fixedFaces;
                target.Add(indices[i]); target.Add(indices[i+1]); target.Add(indices[i+2]);
            }
            if (fixedFaces.Count > 0 && movingFaces.Count > 0) candidates.Add((filter,renderer,fixedFaces,movingFaces));
        }
        if (!foundRim || candidates.Count == 0) { Debug.LogWarning("Original steering-wheel pieces could not be isolated safely"); return; }
        steering = new GameObject("New car cockpit steering pivot").transform; steering.SetParent(transform,false); steering.localPosition = center;
        foreach (var source in candidates)
        {
            var fixedMesh = Instantiate(source.filter.sharedMesh); var movingMesh = Instantiate(source.filter.sharedMesh);
            fixedMesh.SetTriangles(source.fixedFaces,0); movingMesh.SetTriangles(source.movingFaces,0);
            fixedMesh.RecalculateBounds(); movingMesh.RecalculateBounds(); meshes.Add(fixedMesh); meshes.Add(movingMesh); source.filter.sharedMesh = fixedMesh;
            var part = new GameObject(source.filter.name + " steering wheel").transform; part.SetParent(source.filter.transform.parent,false);
            part.localPosition=source.filter.transform.localPosition; part.localRotation=source.filter.transform.localRotation; part.localScale=source.filter.transform.localScale;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh=movingMesh;
            var copy=part.gameObject.AddComponent<MeshRenderer>(); copy.sharedMaterials=source.renderer.sharedMaterials;
            copy.shadowCastingMode=source.renderer.shadowCastingMode; copy.receiveShadows=source.renderer.receiveShadows;
            part.SetParent(steering,true);
        }
    }
    private static int Root(int[] parent,int i) { while(parent[i]!=i) { parent[i]=parent[parent[i]]; i=parent[i]; } return i; }
    private static void Union(int[] parent,int a,int b) { a=Root(parent,a); b=Root(parent,b); if(a!=b) parent[b]=a; }

    private void CombineWheel(List<MeshFilter> filters, Transform pivot)
    {
        var batches = new Dictionary<Material,List<CombineInstance>>();
        foreach (var filter in filters)
        {
            var renderer = filter != null ? filter.GetComponent<MeshRenderer>() : null;
            var mesh = filter != null ? filter.sharedMesh : null;
            if (renderer == null || !renderer.enabled || mesh == null || !mesh.isReadable) continue;
            var source = renderer.sharedMaterials;
            for (int s = 0; s < mesh.subMeshCount && s < source.Length; s++)
            {
                var material = source[s]; if (material == null) continue;
                if (!batches.TryGetValue(material, out var batch)) { batch = new List<CombineInstance>(); batches.Add(material, batch); }
                batch.Add(new CombineInstance { mesh = mesh, subMeshIndex = s, transform = pivot.worldToLocalMatrix * filter.transform.localToWorldMatrix });
            }
            renderer.enabled = false;
        }
        foreach (var batch in batches)
        {
            var mesh = new Mesh { name = "Combined source wheel", indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(batch.Value.ToArray(), true, true); meshes.Add(mesh);
            var part = new GameObject("Original wheel surfaces"); part.transform.SetParent(pivot, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh; part.AddComponent<MeshRenderer>().sharedMaterial = batch.Key;
        }
    }

    // The M8 export contains hundreds of tiny wheel pieces. Combine their
    // original meshes by material for a stationary garage display too.
    public void OptimizeParkedM8(bool audi = false)
    {
        string[] names=audi ? new[]{"3DWheel Front L","3DWheel Front R","3DWheel Rear L","3DWheel Rear R",
            "Calliper Front L_","Calliper Front R_","Calliper Rear L_","Calliper Rear R_"}
            : new[]{"3DWheel Front L_","3DWheel Front R_","3DWheel Rear L_","3DWheel Rear R_",
            "Calliper Front L_","Calliper Front R_","Calliper Rear L_","Calliper Rear R_"};
        foreach(string name in names)
        {
            Transform source=FindPrefix(name);if(source==null)continue;
            var filters=new List<MeshFilter>(source.GetComponentsInChildren<MeshFilter>());if(filters.Count==0)continue;
            var pivot=new GameObject("Parked M8 wheel detail").transform;pivot.SetParent(transform,false);
            CombineWheel(filters,pivot);
        }
    }

    public void SetupGlassAndPaint(bool m8)
    {
        var template = Resources.Load<Material>("NeonVillaOutlookGlass");
        Material glass = null, paint = null, frontLampGlass = null, rearLampGlass = null;
        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
        {
            var source = renderer.sharedMaterials; bool changed = false;
            for (int i = 0; i < source.Length; i++)
            {
                var mat = source[i]; if (mat == null) continue;
                string name = mat.name.ToLowerInvariant();
                bool window = m8 ? name.Contains("2020window_material") || name == "wind" : name == "glass";
                if (window && template != null)
                {
                    if (glass == null)
                    {
                        glass = new Material(template) { name = "glass" }; materials.Add(glass);
                        glass.SetColor("_BaseColor", new Color(.25f,.30f,.34f,.12f));
                        glass.SetFloat("_Surface",1f); glass.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha); glass.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
                        glass.SetFloat("_ZWrite",0f); glass.SetFloat("_Cull",(float)CullMode.Off); glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        glass.SetOverrideTag("RenderType","Transparent"); glass.renderQueue=(int)RenderQueue.Transparent;
                    }
                    source[i] = glass; renderer.shadowCastingMode = ShadowCastingMode.Off; changed = true;
                }
                else if (m8 && name == "headlight glass" && template != null)
                {
                    // This asset uses one opaque default for both clear front
                    // covers and rear lenses. Preserve each authored mesh and
                    // make it translucent so its light guides remain visible.
                    bool rear = renderer.name == "Cube.025";
                    var lens = rear ? rearLampGlass : frontLampGlass;
                    if (lens == null)
                    {
                        var lensTemplate = rear ? Resources.Load<Material>("M8RearLampLens") : template;
                        if (lensTemplate == null) continue;
                        lens = new Material(lensTemplate) { name = rear ? "M8 Blendkit rear lens" : "M8 Blendkit front lens" };
                        lens.SetColor("_BaseColor", rear ? new Color(.38f,.006f,.004f,.18f) : new Color(.30f,.34f,.38f,.07f));
                        lens.SetColor("_EmissionColor", Color.black); lens.SetFloat("_Cull", 0f);
                        materials.Add(lens); if (rear) rearLampGlass = lens; else frontLampGlass = lens;
                    }
                    source[i] = lens; renderer.shadowCastingMode = ShadowCastingMode.Off; changed = true;
                }
                else if (m8 && name == "red_glass")
                {
                    // The imported cover also includes the bumper reflectors.
                    // Split only the upper rear lamp triangles from that mesh.
                    var filter=renderer.GetComponent<MeshFilter>();
                    var mesh=filter!=null?filter.sharedMesh:null;
                    var lensTemplate=Resources.Load<Material>("M8RearLampLens");
                    if(mesh!=null && mesh.isReadable && lensTemplate!=null && mesh.subMeshCount==source.Length)
                    {
                        var vertices=mesh.vertices;var indices=mesh.GetTriangles(i);
                        var lamp=new List<int>();var other=new List<int>();
                        var matrix=transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                        for(int t=0;t+2<indices.Length;t+=3)
                        {
                            Vector3 p=matrix.MultiplyPoint3x4((vertices[indices[t]]+vertices[indices[t+1]]+vertices[indices[t+2]])/3f);
                            var target=p.z < -1.5f && p.y > .06f && Mathf.Abs(p.x)>.3f?lamp:other;
                            target.Add(indices[t]);target.Add(indices[t+1]);target.Add(indices[t+2]);
                        }
                        if(lamp.Count>0 && other.Count>0)
                        {
                            var copy=Instantiate(mesh);copy.name=mesh.name+" M8 tail cover";
                            int slot=copy.subMeshCount;copy.subMeshCount=slot+1;
                            copy.SetTriangles(other,i);copy.SetTriangles(lamp,slot);meshes.Add(copy);filter.sharedMesh=copy;
                            var lens=new Material(lensTemplate){name="M8 original red lens"};
                            lens.SetColor("_BaseColor",new Color(.38f,.008f,.006f,.16f));
                            lens.SetColor("_SpecColor",new Color(.14f,.14f,.14f,1f));materials.Add(lens);lens.EnableKeyword("_EMISSION");m8TailLens=lens;
                            Array.Resize(ref source,slot+1);source[slot]=lens;changed=true;
                        }
                    }
                }
                else if (m8 && (name.Contains("2020paint_material") || name == "black carpaint"))
                {
                    if (paint == null) { paint = new Material(mat) { name = mat.name + " adjusted" }; materials.Add(paint); if (paint.HasProperty("roughnessFactor")) paint.SetFloat("roughnessFactor", .26f); }
                    source[i] = paint; changed = true;
                }
            }
            if (changed) renderer.sharedMaterials = source;
        }
    }

    private Transform FindPrefix(string name)
    {
        Transform result = null; foreach (Transform part in GetComponentsInChildren<Transform>())
            if (part.name.StartsWith(name, StringComparison.Ordinal)) { if (result != null) return null; result = part; }
        return result;
    }
    private void LateUpdate()
    {
        if(m8TailLens!=null)
        {
            if(lights==null)lights=GetComponentInParent<NeonVehicleLightingSystem>();
            bool guided=GetComponent<M8RearGuideAppearance>() is M8RearGuideAppearance g && g.Applied;
            bool braking=!guided && lights!=null && lights.BrakeLightsOn;
            bool on=!guided && lights!=null && lights.PositionLightsOn;
            m8TailLens.SetColor("_BaseColor",braking?new Color(.65f,.008f,.004f,.42f):
                on?new Color(.42f,.008f,.006f,.22f):new Color(.38f,.008f,.006f,.16f));
            m8TailLens.SetColor("_EmissionColor",braking?new Color(.55f,.004f,.002f,1f):
                on?new Color(.12f,.001f,.001f,1f):Color.black);
        }

        foreach (var wheel in wheels)
        {
            if (wheel.collider == null) continue;
            if (wheel.pose == null) wheel.pose = new NeonWheelVisualPose(wheel.collider, wheel.steer, wheel.roll);
            wheel.pose.Update();
        }
        if (steering != null && car != null)
        {
            steeringAngle = Mathf.Lerp(steeringAngle, car.SteeringAngle * 14f, 1f - Mathf.Exp(-20f * Time.deltaTime));
            steering.localRotation = Quaternion.AngleAxis(steeringAngle, new Vector3(0,.35f,-.94f).normalized);
        }
    }
    private void OnDestroy() { foreach (var m in meshes) if (m != null) Destroy(m); foreach (var m in materials) if (m != null) Destroy(m); }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Supra A80 (Pooya_dh source model). The original wheel, brake and steering
// meshes are kept. Source materials are replaced by physically plausible
// instances: the Sketchfab export leaves most metallic factors at the glTF
// default of 1, uses glossy roughness 0.5 on tyre rubber and has no tyre UVs.
// The UV-less tyre mesh therefore receives a cylindrical tread/sidewall unwrap.
[DefaultExecutionOrder(32200)]
public sealed class ToyotaSupraA80Visuals : MonoBehaviour
{
    static readonly HashSet<string> WheelParts = new HashSet<string> {
        "Object_120", "Object_122", "Object_149", "Object_151", "Object_110", "Object_128", "Object_168", "Object_198"
    };
    static readonly HashSet<string> TyreParts = new HashSet<string> { "Object_122", "Object_151" };
    // Calipers are mounted on the uprights: they steer and travel with the
    // wheel but do not rotate. They were previously fixed to the body.
    static readonly HashSet<string> CaliperParts = new HashSet<string> { "Object_107", "Object_125", "Object_165", "Object_195" };
    // Headlamp and rear lamp cover lenses share "Glass" with the windows.
    static readonly HashSet<string> LampLensParts = new HashSet<string> { "Object_115", "Object_173", "Object_135" };
    internal const int TreadRepeats = 24;
    internal const string PaintName = "Supra A80 paint";
    internal const string WheelName = "Supra A80 alloy wheel";
    internal const string CaliperName = "Supra A80 caliper paint";
    internal const string WindowName = "Supra A80 window glazing";
    // QA comparison renders only; never set by gameplay.
    internal static bool QaSourceMaterials;

    readonly List<Mesh> generated = new List<Mesh>();
    readonly List<Material> materials = new List<Material>();
    readonly List<NeonWheelVisualPose> poses = new List<NeonWheelVisualPose>();
    readonly int[] trianglesByWheel = new int[4];
    readonly Vector3[] authoredHub = new Vector3[4];
    PrototypeCarController car;
    PrototypeFollowCamera followCamera;
    Transform steeringPivot;
    float vibrationLoad, vibrationTime;
    bool appearanceConfigured;
    public int BoundWheelCount => poses.Count;
    public int TriangleIndicesForWheel(int i) => i>=0 && i<4 ? trianglesByWheel[i] : 0;
    public int UnwrappedTyreMeshes { get; private set; }
    public int MountedCalipers { get; private set; }
    internal IReadOnlyList<NeonWheelVisualPose> Poses => poses;
    // Current visual hub relative to the hub position modelled in the GLB
    // (holder space, metres). Negative y: wheel tucked further into the arch.
    internal Vector3 HubOffsetFromModel(int i) => i>=0 && i<poses.Count ? poses[i].Steering.localPosition-authoredHub[i] : Vector3.zero;

    public void ConfigureAppearance()
    {
        if (appearanceConfigured) return;
        appearanceConfigured = true;
        if (QaSourceMaterials) { ConfigureLegacyGlazing(); return; }
        var cache = new Dictionary<string, Material>();
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            var source = r.sharedMaterial; if (source == null) continue;
            string objectName = r.name, materialName = source.name;
            Material replacement = null;
            switch (materialName)
            {
                case "Paint": replacement = Cached(cache, PaintName, () => Paint(source)); break;
                case "Rubber":
                    if (TyreParts.Contains(objectName) && r.TryGetComponent<MeshFilter>(out var tyreFilter))
                    {
                        if (UnwrapTyre(tyreFilter)) replacement = Cached(cache, "tyre", () => Tyre(source));
                        else replacement = Cached(cache, "seal", () => Dielectric(source, "Supra A80 tyre rubber (no UV)", new Color(.028f,.028f,.03f,1f), .82f));
                    }
                    else replacement = Cached(cache, "seal", () => Dielectric(source, "Supra A80 seal rubber", new Color(.022f,.022f,.024f,1f), .72f));
                    break;
                case "Aluminium": replacement = Cached(cache, WheelName, () => Metal(source, WheelName, new Color(.70f,.71f,.72f,1f), .80f, .27f)); break;
                case "Brake_Disc": replacement = Cached(cache, "disc", () => Metal(source, "Supra A80 brake disc", new Color(.40f,.40f,.41f,1f), .92f, .40f)); break;
                case "Brake_Caliper": replacement = Cached(cache, CaliperName, () => Dielectric(source, CaliperName, new Color(.32f,.018f,.016f,1f), .30f)); break;
                case "Grille": replacement = Cached(cache, "grille", () => Dielectric(source, "Supra A80 grille plastic", new Color(.018f,.018f,.019f,1f), .55f)); break;
                // Arch liners, inner bumper structure and underbody trays.
                case "Skirt_Chassis": case "Bumper_Chassis":
                    replacement = Cached(cache, "liner", () => Dielectric(source, "Supra A80 underbody", new Color(.032f,.032f,.034f,1f), .78f)); break;
                case "Plastic": replacement = Cached(cache, "trim", () => Dielectric(source, "Supra A80 satin trim", new Color(.02f,.02f,.021f,1f), .58f)); break;
                case "Exhaust": replacement = Cached(cache, "exhaust", () => Metal(source, "Supra A80 exhaust tip", new Color(.74f,.73f,.71f,1f), 1f, .24f)); break;
                // Proposed only: the separately named original instrument cover.
                // Preserve its geometry and source neutral .8/.25 tint; URP
                // glazing approximates the source transmission explicitly.
                case "glass" when objectName == "Object_232":
                    replacement = Cached(cache, "instrument cover", () => Glazing("Supra A80 instrument glazing", new Color(.8f,.8f,.8f,.25f)));
                    break;
                case "Glass":
                    replacement = LampLensParts.Contains(objectName)
                        ? Cached(cache, "lens", () => Glazing("Supra A80 lamp lens", new Color(.92f,.95f,.97f,.07f)))
                        : Cached(cache, WindowName, () => Glazing(WindowName, new Color(.72f,.84f,.9f,.12f)));
                    break;
                case "material_0":
                    // Fully transparent (alpha 0) helper surfaces: no visible
                    // contribution, only transparent overdraw and sorting cost.
                    if (source.HasProperty("baseColorFactor") && source.GetColor("baseColorFactor").a <= .001f) r.enabled = false;
                    break;
                case "Bright_White_Light": case "Bright_Red_Light": case "Trunk_Stoplight":
                    // Keep the original optics visible, but let the shared light
                    // system control illumination instead of permanent emission.
                    replacement = Cached(cache, materialName, () => Unlit(source));
                    break;
            }
            if (replacement != null) r.sharedMaterial = replacement;
        }
        // The imported interior/gauge textures default to anisotropic level 1
        // and blur at the shallow angles seen from the seat and chase camera.
        foreach (var m in materials) RaiseAnisotropy(m);
        foreach (var r in GetComponentsInChildren<Renderer>(true)) RaiseAnisotropy(r.sharedMaterial);
    }

    Material Cached(Dictionary<string, Material> cache, string key, Func<Material> create)
    {
        if (cache.TryGetValue(key, out var existing)) return existing;
        var made = create();
        if (made != null) { cache[key] = made; materials.Add(made); }
        return made;
    }

    static Material Paint(Material source)
    {
        var shader = Resources.Load<Shader>("NeonM4ControlledPaint");
        var paint = new Material(source) { name = PaintName };
        if (shader != null && shader.isSupported)
        {
            paint.shader = shader;
            // The body panels are single-surface; the source material is double-sided.
            paint.SetFloat("_Cull", (float)CullMode.Off);
            paint.SetFloat("_HighlightStrength", .55f);
        }
        // Toyota Super White (040): a solid, non-metallic white under clearcoat.
        // The source used a green-tinted white with 20 % metal, which greyed it.
        SetColor(paint, new Color(.80f,.805f,.79f,1f));
        SetFloat(paint, "metallicFactor", 0f); SetFloat(paint, "roughnessFactor", .10f);
        return paint;
    }

    static Material Tyre(Material source)
    {
        var template = Resources.Load<Material>("SupraA80/SupraTyreRubber");
        if (template == null) return Dielectric(source, "Supra A80 tyre rubber", new Color(.028f,.028f,.03f,1f), .82f);
        return new Material(template) { name = "Supra A80 tyre rubber" };
    }

    static Material Dielectric(Material source, string name, Color color, float roughness)
    {
        var m = new Material(source) { name = name };
        SetColor(m, color); SetFloat(m, "metallicFactor", 0f); SetFloat(m, "roughnessFactor", roughness);
        return m;
    }

    static Material Metal(Material source, string name, Color color, float metallic, float roughness)
    {
        var m = new Material(source) { name = name };
        SetColor(m, color); SetFloat(m, "metallicFactor", metallic); SetFloat(m, "roughnessFactor", roughness);
        return m;
    }

    static Material Unlit(Material source)
    {
        var dark = new Material(source) { name = source.name + " unlit base" };
        if (dark.HasProperty("emissiveFactor")) dark.SetColor("emissiveFactor", Color.black);
        if (dark.HasProperty("_EmissionColor")) dark.SetColor("_EmissionColor", Color.black);
        return dark;
    }

    static Material Glazing(string name, Color tint)
    {
        var template = Resources.Load<Material>("NeonAutomotiveGlazing");
        if (template == null) { Debug.LogError("Supra glazing template missing"); return null; }
        var glass = new Material(template) { name = name };
        if (glass.HasProperty("_BaseColor")) glass.SetColor("_BaseColor", tint);
        if (glass.HasProperty("_Color")) glass.SetColor("_Color", tint);
        if (glass.HasProperty("_Cull")) glass.SetFloat("_Cull", (float)CullMode.Off);
        return glass;
    }

    void ConfigureLegacyGlazing()
    {
        Material glass = null;
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            var source = r.sharedMaterial; if (source == null) continue;
            if (source.name == "Glass") { if (glass == null) { glass = Glazing("Supra A80 clear glazing", new Color(.72f,.84f,.9f,.12f)); if (glass != null) materials.Add(glass); } if (glass != null) r.sharedMaterial = glass; }
            else if (source.name == "Bright_White_Light" || source.name == "Bright_Red_Light" || source.name == "Trunk_Stoplight")
            { var m = Unlit(source); materials.Add(m); r.sharedMaterial = m; }
        }
    }

    static void SetColor(Material m, Color c)
    {
        if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", c);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
    }
    static void SetFloat(Material m, string name, float value) { if (m.HasProperty(name)) m.SetFloat(name, value); }
    static void RaiseAnisotropy(Material m)
    {
        if (m == null) return;
        foreach (string property in m.GetTexturePropertyNames())
        {
            var texture = m.GetTexture(property);
            if (texture != null && texture.anisoLevel < 8) texture.anisoLevel = 8;
        }
    }

    // Cylindrical unwrap around the axle of each of the two tyres in the mesh:
    // u wraps TreadRepeats times around the circumference, v follows the
    // cross-section (outer sidewall .00-.23, tread .23-.77, inner sidewall .77-1).
    // Triangles crossing the atan2 seam get duplicated vertices (u + repeats).
    bool UnwrapTyre(MeshFilter filter)
    {
        var mesh = filter.sharedMesh;
        if (mesh == null || !mesh.isReadable || mesh.vertexCount < 64) return false;
        Matrix4x4 toModel = transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
        var vertices = mesh.vertices; var normals = mesh.normals; int count = vertices.Length;
        var p = new Vector3[count];
        var min = new Vector3[2]; var max = new Vector3[2]; var seen = new bool[2];
        for (int i = 0; i < count; i++)
        {
            p[i] = toModel.MultiplyPoint3x4(vertices[i]);
            int s = p[i].x >= 0f ? 1 : 0;
            if (!seen[s]) { min[s] = max[s] = p[i]; seen[s] = true; }
            else { min[s] = Vector3.Min(min[s], p[i]); max[s] = Vector3.Max(max[s], p[i]); }
        }
        if (!seen[0] || !seen[1]) return false;
        var centre = new Vector3[2]; var rMin = new float[2]; var rMax = new float[2]; var aMin = new float[2]; var aMax = new float[2];
        for (int s = 0; s < 2; s++)
        {
            centre[s] = (min[s] + max[s]) * .5f; rMin[s] = float.MaxValue; rMax[s] = 0f; aMin[s] = float.MaxValue; aMax[s] = float.MinValue;
        }
        var radial = new float[count]; var axial = new float[count]; var angle = new float[count];
        for (int i = 0; i < count; i++)
        {
            int s = p[i].x >= 0f ? 1 : 0; Vector3 d = p[i] - centre[s];
            float sign = centre[s].x >= 0f ? 1f : -1f;
            radial[i] = Mathf.Sqrt(d.y * d.y + d.z * d.z); axial[i] = d.x * sign;   // + = outboard
            angle[i] = (Mathf.Atan2(d.z, d.y) / (2f * Mathf.PI) + .5f) * TreadRepeats;
            rMin[s] = Mathf.Min(rMin[s], radial[i]); rMax[s] = Mathf.Max(rMax[s], radial[i]);
            aMin[s] = Mathf.Min(aMin[s], axial[i]); aMax[s] = Mathf.Max(aMax[s], axial[i]);
        }
        var uv = new List<Vector2>(count + count / 8);
        var positions = new List<Vector3>(vertices); var normalList = new List<Vector3>(normals.Length == count ? normals : new Vector3[count]);
        for (int i = 0; i < count; i++)
        {
            int s = p[i].x >= 0f ? 1 : 0;
            uv.Add(new Vector2(angle[i], ProfileV(axial[i], radial[i], aMin[s], aMax[s], rMin[s], rMax[s])));
        }
        var seam = new Dictionary<int, int>();
        int half = TreadRepeats / 2;
        var submeshes = new List<int[]>();
        for (int sm = 0; sm < mesh.subMeshCount; sm++)
        {
            if (mesh.GetTopology(sm) != MeshTopology.Triangles) return false;
            int[] ix = mesh.GetTriangles(sm);
            for (int k = 0; k + 2 < ix.Length; k += 3)
            {
                float u0 = uv[ix[k]].x, u1 = uv[ix[k + 1]].x, u2 = uv[ix[k + 2]].x;
                if (Mathf.Max(u0, Mathf.Max(u1, u2)) - Mathf.Min(u0, Mathf.Min(u1, u2)) <= half) continue;
                for (int j = 0; j < 3; j++)
                {
                    int v = ix[k + j]; if (uv[v].x >= half) continue;
                    if (!seam.TryGetValue(v, out int copy))
                    {
                        copy = positions.Count; seam[v] = copy;
                        positions.Add(positions[v]); normalList.Add(normalList[v]); uv.Add(new Vector2(uv[v].x + TreadRepeats, uv[v].y));
                    }
                    ix[k + j] = copy;
                }
            }
            submeshes.Add(ix);
        }
        var unwrapped = new Mesh { name = mesh.name + " Supra tyre UV" };
        if (positions.Count > 65535) unwrapped.indexFormat = IndexFormat.UInt32;
        unwrapped.SetVertices(positions); unwrapped.SetNormals(normalList); unwrapped.SetUVs(0, uv);
        unwrapped.subMeshCount = submeshes.Count;
        for (int sm = 0; sm < submeshes.Count; sm++) unwrapped.SetTriangles(submeshes[sm], sm, false);
        unwrapped.RecalculateBounds(); unwrapped.RecalculateTangents();
        generated.Add(unwrapped); filter.sharedMesh = unwrapped; UnwrappedTyreMeshes++;
        return true;
    }

    // Nearest edge of the (axial, radial) cross-section rectangle.
    internal static float ProfileV(float a, float r, float inner, float outer, float rMin, float rMax)
    {
        float height = Mathf.Max(.001f, rMax - rMin), width = Mathf.Max(.001f, outer - inner);
        float toOuter = Mathf.Abs(outer - a), toInner = Mathf.Abs(a - inner), toTread = Mathf.Abs(rMax - r);
        float side = Mathf.Clamp01((r - rMin) / height);
        if (toTread <= toOuter && toTread <= toInner) return .23f + .54f * Mathf.Clamp01((outer - a) / width);
        return toOuter <= toInner ? .23f * side : 1f - .23f * side;
    }

    public void Configure(PrototypeCarController controller)
    {
        ConfigureAppearance();
        if(controller==null || controller.wheels==null || controller.wheels.Length!=4)return;
        var renderers=GetComponentsInChildren<MeshRenderer>(true);
        bool marker=false;
        foreach(var t in GetComponentsInChildren<Transform>(true)) if(t.name=="Toyota Supra 1997_127")marker=true;
        if(!marker){Debug.LogWarning("Supra source model marker missing");return;}
        var pivots=new Transform[4]; var steeringPivots=new Transform[4]; var centres=new Vector3[4];
        for(int i=0;i<4;i++)
        {
            var collider=controller.wheels[i]?.collider;if(collider==null)return;
            centres[i]=controller.transform.InverseTransformPoint(collider.transform.TransformPoint(collider.center));
            var steer=new GameObject("Supra steering pivot "+i).transform;steer.SetParent(transform,false);steer.position=collider.transform.TransformPoint(collider.center);steeringPivots[i]=steer;
            var roll=new GameObject("Supra rolling pivot "+i).transform;roll.SetParent(steer,false);pivots[i]=roll;
        }
        // Group wheel triangles around the modelled hubs, not the collider
        // mounts: the mounts sit ~80 mm above the hubs (suspension droop), so
        // the lowest tyre strip fell outside the window and stayed fixed to
        // the body while the rest of the tyre rotated.
        var hubs=(Vector3[])centres.Clone();
        foreach(var renderer in renderers)
        {
            if(!TyreParts.Contains(renderer.name))continue;
            var tf=renderer.GetComponent<MeshFilter>();var tm=tf!=null?tf.sharedMesh:null;if(tm==null||!tm.isReadable)continue;
            Matrix4x4 m=controller.transform.worldToLocalMatrix*tf.transform.localToWorldMatrix;
            var tv=tm.vertices;var side=new Bounds[2];var seen=new bool[2];
            foreach(var v in tv){Vector3 p=m.MultiplyPoint3x4(v);int s=p.x>=0f?1:0;if(!seen[s]){side[s]=new Bounds(p,Vector3.zero);seen[s]=true;}else side[s].Encapsulate(p);}
            for(int s=0;s<2;s++)
            {
                if(!seen[s])continue;Vector3 c=side[s].center;int best=-1;float score=.4f*.4f;
                for(int w=0;w<4;w++){float dx=c.x-centres[w].x,dz=c.z-centres[w].z,d=dx*dx+dz*dz;if(d<score){score=d;best=w;}}
                if(best>=0)hubs[best]=c;
            }
        }
        foreach(var renderer in renderers)
        {
            if(!WheelParts.Contains(renderer.name))continue;
            var filter=renderer.GetComponent<MeshFilter>();var mesh=filter!=null?filter.sharedMesh:null;
            if(mesh==null || !mesh.isReadable)continue;
            var vertices=mesh.vertices;var groups=new List<int>[5,mesh.subMeshCount];
            for(int w=0;w<5;w++)for(int s=0;s<mesh.subMeshCount;s++)groups[w,s]=new List<int>();
            Matrix4x4 toCar=controller.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
            for(int s=0;s<mesh.subMeshCount;s++)
            {
                if(mesh.GetTopology(s)!=MeshTopology.Triangles)continue;
                int[] ix=mesh.GetTriangles(s);
                for(int k=0;k+2<ix.Length;k+=3)
                {
                    Vector3 p=toCar.MultiplyPoint3x4((vertices[ix[k]]+vertices[ix[k+1]]+vertices[ix[k+2]])/3f);
                    int best=4;float score=float.MaxValue;
                    for(int w=0;w<4;w++)
                    {
                        Vector3 d=p-hubs[w];if(Mathf.Abs(d.x)>.23f || Mathf.Abs(d.y)>.36f || Mathf.Abs(d.z)>.36f)continue;
                        if(d.sqrMagnitude<score){score=d.sqrMagnitude;best=w;}
                    }
                    groups[best,s].Add(ix[k]);groups[best,s].Add(ix[k+1]);groups[best,s].Add(ix[k+2]);
                }
            }
            for(int w=0;w<5;w++)
            {
                int count=0;for(int s=0;s<mesh.subMeshCount;s++)count+=groups[w,s].Count;if(count==0)continue;
                var piece=Instantiate(mesh);piece.name=mesh.name+" Supra part "+w;generated.Add(piece);
                for(int s=0;s<mesh.subMeshCount;s++)piece.SetTriangles(groups[w,s],s,false);
                if(w==4)filter.sharedMesh=piece;
                else
                {
                    var clone=Instantiate(renderer.gameObject,renderer.transform.parent,false);
                    clone.name=renderer.name+" Supra rotating "+w;clone.GetComponent<MeshFilter>().sharedMesh=piece;
                    clone.transform.SetParent(pivots[w],true);trianglesByWheel[w]+=count;
                }
            }
            int remaining=0;for(int s=0;s<mesh.subMeshCount;s++)remaining+=groups[4,s].Count;
            if(remaining==0)renderer.enabled=false;
        }
        // Each caliper object belongs to one corner. Mount it on that corner's
        // steering pivot so it follows steering and suspension travel.
        foreach(var renderer in renderers)
        {
            if(!CaliperParts.Contains(renderer.name))continue;
            Vector3 c=controller.transform.InverseTransformPoint(renderer.bounds.center);
            int best=-1;float score=.36f*.36f;
            for(int w=0;w<4;w++){float d=(c-centres[w]).sqrMagnitude;if(d<score){score=d;best=w;}}
            if(best<0)continue;
            renderer.transform.SetParent(steeringPivots[best],true);MountedCalipers++;
        }
        // Build each visual pose only after its original rim and tyre triangles
        // have been assigned, so the true rotation axis can be measured.
        for(int i=0;i<4;i++)
        {
            // The shared measurement uses the vertex mean, which this tyre's
            // uneven tessellation shifts 15-20 mm off the axle (visible wobble,
            // tyre sinking/floating with rotation). The tyre is a solid of
            // revolution, so its bounding-box centre is the true hub.
            bool hasHub=TryTyreHub(pivots[i],steeringPivots[i],out Vector3 hub);
            poses.Add(hasHub
                ? new NeonWheelVisualPose(controller.wheels[i].collider,steeringPivots[i],pivots[i],default,true,Vector3.right,hub)
                : new NeonWheelVisualPose(controller.wheels[i].collider,steeringPivots[i],pivots[i],default,true));
            // The pose moved the pivot onto the measured hub of the unmodified
            // model; keep it to report ride-height changes against the artwork.
            authoredHub[i]=steeringPivots[i].localPosition;
        }
        foreach(var t in GetComponentsInChildren<Transform>(true))
            if(t.name.StartsWith("Steering_Wheel_",StringComparison.Ordinal))
            {
                var rs=t.GetComponentsInChildren<Renderer>();if(rs.Length==0)break;
                Bounds b=rs[0].bounds;for(int i=1;i<rs.Length;i++)b.Encapsulate(rs[i].bounds);
                steeringPivot=new GameObject("Supra steering wheel pivot").transform;steeringPivot.SetParent(transform,false);steeringPivot.position=b.center;t.SetParent(steeringPivot,true);break;
            }
        car=controller;
        for(int i=0;i<4;i++)if(trianglesByWheel[i]==0)Debug.LogWarning("Supra wheel has no mesh: "+i);
        if(MountedCalipers!=4)Debug.LogWarning("Supra calipers mounted: "+MountedCalipers);
    }

    static bool TryTyreHub(Transform rolling, Transform frame, out Vector3 hub)
    {
        hub = default; bool any = false; Bounds b = default;
        foreach (var f in rolling.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!TyreParts.Contains(f.name.Split(' ')[0]) || f.sharedMesh == null || !f.sharedMesh.isReadable) continue;
            var v = f.sharedMesh.vertices;
            foreach (int i in f.sharedMesh.triangles)
            {
                Vector3 p = frame.InverseTransformPoint(f.transform.TransformPoint(v[i]));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
            }
        }
        if (!any || b.size.y < .4f || Mathf.Abs(b.size.y - b.size.z) > .03f) return false;
        hub = b.center; return true;
    }

    void LateUpdate()
    {
        if(car==null)return;foreach(var p in poses)p.Update();
        if(steeringPivot!=null)steeringPivot.localRotation=Quaternion.AngleAxis(-car.SteeringAngle*14f,new Vector3(0,.35f,-.94f).normalized);
        ApplyCockpitVibration();
    }

    // A balanced inline six barely shakes the shell; what the driver feels is
    // mount and drivetrain buzz rising with crank torque and engine speed.
    // Applied after the follow camera (execution order) to the cockpit view only.
    void ApplyCockpitVibration()
    {
        if (followCamera == null) followCamera = FindFirstObjectByType<PrototypeFollowCamera>();
        if (followCamera == null || !followCamera.isActiveAndEnabled || !followCamera.IsFirstPerson) return;
        if (Time.timeScale <= 0f || NeonPauseMenu.IsPaused || !car.EngineRunning) return;
        float peak = Mathf.Max(1f, car.RegularPeakTorqueNm);
        float torque = Mathf.Clamp01(car.CurrentEngineTorqueNm / peak);
        float revs = Mathf.InverseLerp(700f, Mathf.Max(1500f, car.MaxEngineRpm), car.EngineRpm);
        float target = .18f + .82f * torque * Mathf.Lerp(.35f, 1f, revs) + .35f * car.LimiterCutAmount;
        vibrationLoad = Mathf.Lerp(vibrationLoad, target, 1f - Mathf.Exp(-Time.deltaTime / .08f));
        vibrationTime += Time.deltaTime * Mathf.Lerp(9f, 26f, revs);
        float amplitude = .00045f * vibrationLoad;   // metres; < 0.5 mm
        var t = followCamera.transform;
        t.position += t.rotation * new Vector3((Mathf.PerlinNoise(vibrationTime, 3.1f) - .5f) * amplitude,
            (Mathf.PerlinNoise(7.7f, vibrationTime) - .5f) * amplitude * 1.6f, 0f);
        t.rotation *= Quaternion.Euler((Mathf.PerlinNoise(vibrationTime * .7f, 11f) - .5f) * .05f * vibrationLoad, 0f,
            (Mathf.PerlinNoise(19f, vibrationTime * .7f) - .5f) * .04f * vibrationLoad);
    }

    void OnDestroy(){foreach(var m in generated)if(m!=null)Destroy(m);foreach(var m in materials)if(m!=null)Destroy(m);}
}

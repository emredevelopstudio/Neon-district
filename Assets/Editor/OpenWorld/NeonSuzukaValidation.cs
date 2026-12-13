#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Acceptance checks against the generated physical track and its actual materials.</summary>
public static class NeonSuzukaValidation
{
    [Serializable] sealed class Report
    {
        public bool passed;
        public string error;
        public float planarLength, spatialLength, maxSupportError, minNormalY = 1, bridgeClearance, maxGroundGap;
        public int groundConnectionProbes;
        public int apronProbes,apronSeamProbes,garageApproachProbes,kerbProbes;
        public float maxApronSeamError;
        public int roadProbes, pitProbes, accessProbes, clearCorridorProbes, meshes, vertices, roadRenderers, grassRenderers;
        public List<string> images = new List<string>();
    }
    static Report report;
    static Transform owner;

    [MenuItem("Neon District/Suzuka/Validate geometry and render")]
    public static void Run()
    {
        string output = Path.GetFullPath(Path.Combine(Application.dataPath, "../Projektmaterial/Suzuka"));
        Directory.CreateDirectory(output);
        report = new Report();
        var root = new GameObject("Temporary Suzuka physical acceptance");
        owner = root.transform;
        bool oldBackfaces = Physics.queriesHitBackfaces;
        Color oldAmbient = RenderSettings.ambientLight;
        AmbientMode oldMode = RenderSettings.ambientMode;
        bool oldFog = RenderSettings.fog;
        Light oldSun = RenderSettings.sun;
        try
        {
            var circuit = root.AddComponent<NeonSuzukaCircuit>(); circuit.Build();
            var scenery = root.AddComponent<NeonSuzukaScenery>(); scenery.Build(circuit);
            Require(circuit.Built && scenery.Built, "Track or scenery did not finish");
            Require(scenery.LabelsFitBoards(out string labelError),"Depth-tested lettering exceeds its physical sign: "+labelError);
            Physics.SyncTransforms();
            // Measure the produced loop, rather than accepting its advertised length.
            var path = NeonSuzukaCircuit.Centerline;
            for (int i = 1; i < path.Count; i++)
            {
                Vector3 delta = path[i] - path[i - 1];
                report.planarLength += new Vector2(delta.x, delta.z).magnitude;
                report.spatialLength += delta.magnitude;
            }
            Require(Mathf.Abs(report.planarLength - 5807f) < 1f, "Measured planar length " + report.planarLength);
            Require(Vector3.Distance(path[0], path[path.Count - 1]) < .001f, "Loop is open");
            ValidateMeshesAndMaterials(root);
            MeshCollider road = FindCollider(root, "Suzuka continuous road collider");
            for (float s = 0; s < NeonSuzukaCircuit.Length; s += 10f)
            foreach (float lateral in new[] { -10f, -7.55f, -5f, 0f, 5f, 7.55f, 10f })
            {
                Vector3 p = NeonSuzukaCircuit.Surface(s, lateral);
                Probe(road, p, "lap " + s + "/" + lateral); report.roadProbes++;
                if(Mathf.Abs(lateral)==7.55f)
                {
                    Require(Mathf.Abs(p.y-NeonSuzukaCircuit.Point(s).y-.025f)<.0001f,"Kerb crest profile missing at "+s);
                    report.kerbProbes++;
                }
                ClearCorridor(p, "lap " + s + "/" + lateral);
                foreach(var hit in Physics.RaycastAll(p+Vector3.up*.25f,Vector3.down,.6f,~0,QueryTriggerInteraction.Ignore))
                    if(hit.collider.transform.IsChildOf(owner)&&hit.collider.GetComponent<Renderer>()!=null&&hit.collider.GetComponent<Renderer>().sharedMaterial==NeonLandscapeSurface.Ground)
                        Require(hit.point.y<p.y+.015f,"Meadow covers racing surface at "+s+"/"+lateral+" by "+(hit.point.y-p.y));
                if(!NeonSuzukaEarthworks.OnBridge(s,3f))GroundConnection(p,"lap "+s+"/"+lateral);
            }
            ValidateRibbon(FindCollider(root, "Suzuka pit lane"), NeonSuzukaCircuit.PitLine, 2.5f, true);
            ValidateRibbon(FindCollider(root, "Suzuka access road"), NeonSuzukaCircuit.AccessLine, 4f, false);
            ValidateServiceApron(root);
            Vector3 lower = NeonSuzukaCircuit.Point(NeonSuzukaCircuit.UnderpassStation);
            Vector3 upper = NeonSuzukaCircuit.Point(NeonSuzukaCircuit.BridgeStation);
            for(float s=NeonSuzukaCircuit.BridgeStation-56f;s<NeonSuzukaCircuit.BridgeStation+56f;s+=4f)
            foreach(float bridgeSide in new[]{-17f,17f})GroundConnection(NeonSuzukaCircuit.Surface(s,bridgeSide),"bridge safety wall "+s+"/"+bridgeSide);
            Require(new Vector2(lower.x - upper.x, lower.z - upper.z).magnitude < .05f, "Crossover paths do not cross");
            Physics.queriesHitBackfaces = true;
            float clearance = float.PositiveInfinity;
            foreach (var hit in Physics.RaycastAll(lower + Vector3.up * .1f, Vector3.up, 20f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.transform.IsChildOf(owner)) clearance = Mathf.Min(clearance, hit.point.y - lower.y);
            report.bridgeClearance = clearance;
            Require(!float.IsInfinity(clearance) && clearance > 5f, "Underpass ceiling clearance " + clearance);
            Require(scenery.PitBays >= 10 && scenery.Grandstands > 0 && scenery.FerrisWheelBuilt, "Suzuka landmarks are missing");
            Physics.queriesHitBackfaces = oldBackfaces;
            RenderSettings.fog = false; RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.62f, .66f, .70f);
            var sunOwner = new GameObject("Suzuka validation sun"); sunOwner.transform.SetParent(owner);
            sunOwner.transform.rotation = Quaternion.Euler(48, -35, 0);
            var sun = sunOwner.AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.6f;
            sun.shadows = LightShadows.Soft; RenderSettings.sun = sun;
            Capture(output, "Suzuka-Editor-Overview.png", NeonSuzukaCircuit.Origin + new Vector3(250, 1800, -1200), NeonSuzukaCircuit.Origin, 48f);
            Vector3 start = NeonSuzukaCircuit.Point(30f);
            Capture(output, "Suzuka-Editor-Start.png", start - NeonSuzukaCircuit.Forward(30f) * 45f + Vector3.up * 21f,
                start + NeonSuzukaCircuit.Forward(30f) * 70f, 64f);
            Capture(output, "Suzuka-Editor-Bridge.png", lower - NeonSuzukaCircuit.Forward(NeonSuzukaCircuit.UnderpassStation) * 60f + Vector3.up * 24f,
                upper, 61f);
            Capture(output, "Suzuka-Ground-Start.png", NeonSuzukaCircuit.Surface(110f,23f)+Vector3.up*.6f,
                NeonSuzukaCircuit.Surface(125f,7f),65f);
            int approach=180;Vector3 ap=NeonSuzukaCircuit.AccessLine[approach];
            Vector3 af=(NeonSuzukaCircuit.AccessLine[approach+1]-NeonSuzukaCircuit.AccessLine[approach-1]).normalized;
            Vector3 side=new Vector3(-af.z,0,af.x).normalized;
            Capture(output,"Suzuka-Ground-Access.png",ap+side*22f-af*15f+Vector3.up*1.4f,ap,65f);
            Vector3 junction=NeonSuzukaCircuit.Surface(NeonSuzukaCircuit.AccessJoinStation,-30f)-NeonSuzukaCircuit.Forward(NeonSuzukaCircuit.AccessJoinStation)*12f;
            float floor=NeonSuzukaCircuit.GroundHeight(junction.x,junction.z);
            foreach(var hit in Physics.RaycastAll(junction+Vector3.up*40f,Vector3.down,100f))
                if(hit.collider.name==NeonSuzukaEarthworks.BankName||hit.collider.name=="Suzuka grass terrain")floor=Mathf.Max(floor,hit.point.y);
            junction.y=floor+1.5f;
            Capture(output,"Suzuka-Ground-Junction.png",junction,NeonSuzukaCircuit.Point(NeonSuzukaCircuit.AccessJoinStation+22f),68f);
            report.passed = true;
        }
        catch (Exception e) { report.error = e.ToString(); Debug.LogError("SUZUKA GEOMETRY FAIL " + e); }
        finally
        {
            Physics.queriesHitBackfaces = oldBackfaces;
            RenderSettings.ambientLight = oldAmbient; RenderSettings.ambientMode = oldMode;
            RenderSettings.fog = oldFog; RenderSettings.sun = oldSun;
            UnityEngine.Object.DestroyImmediate(root);
            File.WriteAllText(Path.Combine(output, "Suzuka-Geometry-QA.json"), JsonUtility.ToJson(report, true));
        }
        if (report.passed) Debug.Log("SUZUKA GEOMETRY PASS " + JsonUtility.ToJson(report));
        if (!report.passed) throw new InvalidOperationException(report.error);
    }

    static void ValidateMeshesAndMaterials(GameObject root)
    {
        Require(NeonRoadSurface.Shared != null && NeonLandscapeSurface.Ground != null, "Current shared surface material missing");
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
        {
            Mesh mesh = filter.sharedMesh; if (mesh == null) continue;
            report.meshes++; Vector3[] vertices = mesh.vertices; report.vertices += vertices.Length;
            foreach (Vector3 v in vertices) Require(Finite(v), "Non-finite mesh vertex: " + filter.name);
            foreach (Vector3 n in mesh.normals) Require(Finite(n), "Non-finite normal: " + filter.name);
            foreach (Vector4 t in mesh.tangents) Require(Finite(new Vector3(t.x, t.y, t.z)) && !float.IsNaN(t.w), "Invalid tangent: " + filter.name);
            foreach (int index in mesh.triangles) Require(index >= 0 && index < vertices.Length, "Invalid mesh index: " + filter.name);
        }
        foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
        {
            bool road = renderer.name.StartsWith("Suzuka racing surface ") || renderer.name == "Suzuka pit lane" || renderer.name == "Suzuka access road" || renderer.name == NeonSuzukaCircuit.ServiceApronName;
            if (road)
            {
                Require(renderer.sharedMaterials.Length > 0 && renderer.sharedMaterials[0] == NeonRoadSurface.Shared,
                    "Road does not use the current shared asphalt: " + renderer.name);
                report.roadRenderers++;
            }
            if (renderer.name == "Suzuka grass terrain")
            {
                Require(renderer.sharedMaterial == NeonLandscapeSurface.Ground, "Grass does not use the current shared meadow");
                report.grassRenderers++;
            }
        }
        Require(report.roadRenderers > 2 && report.grassRenderers > 0, "Road or grass render geometry missing");
        Require(NeonRoadSurface.Shared.mainTexture != null && NeonLandscapeSurface.Ground.mainTexture != null, "Surface texture missing");
        Require(NeonRoadSurface.Shared.shader.name==NeonRoadSurface.ShaderName&&NeonRoadSurface.MetresPerTile==2f,"Asphalt world projection differs from the shared map surface");
    }

    static void ValidateServiceApron(GameObject root)
    {
        var apron=FindCollider(root,NeonSuzukaCircuit.ServiceApronName);
        Require(NeonRoadFastTravel.IsRoadSurface(apron),"Service apron is not recognized as asphalt by grass/grip systems");
        for(int row=0;row<NeonSuzukaCircuit.PitLine.Count-1;row++)
        {
            float station=NeonSuzukaCircuit.PitRowStation(row);
            if(station<-33f||station>325f)continue;
            Vector3 inner=NeonSuzukaCircuit.ServiceApronPoint(row,0f),edge=NeonSuzukaCircuit.PitEdge(row,-4.5f);
            float seam=Vector3.Distance(inner,edge);report.maxApronSeamError=Mathf.Max(report.maxApronSeamError,seam);
            Require(seam<.0001f,"Pit/apron boundary is not welded at "+station);report.apronSeamProbes++;
            foreach(float fraction in new[]{0f,.5f})foreach(float across in new[]{.125f,.375f,.625f,.875f})
            {
                Vector3 p=Vector3.Lerp(NeonSuzukaCircuit.ServiceApronPoint(row,across),NeonSuzukaCircuit.ServiceApronPoint(row+1,across),fraction);
                Probe(apron,p,"garage apron "+station+"/"+across);ClearCorridor(p,"garage apron "+station+"/"+across);
                GroundConnection(p,"garage apron "+station+"/"+across);report.apronProbes++;
            }
        }
        // All door approaches must now cross the old outer-wall location freely.
        for(int bay=0;bay<20;bay++)foreach(float along in new[]{-5f,0f,5f})
        {
            float station=-25f+bay*18f+along;
            Vector3 p=NeonSuzukaCircuit.Surface(station,-35f);
            Require(apron.Raycast(new Ray(p+Vector3.up*2f,Vector3.down),out var hit,4f),"Garage approach lacks asphalt: "+bay);
            ClearCorridor(hit.point,"garage "+bay+" approach");report.garageApproachProbes++;
        }
    }

    static MeshCollider FindCollider(GameObject root, string name)
    {
        foreach (var collider in root.GetComponentsInChildren<MeshCollider>()) if (collider.name == name) return collider;
        throw new InvalidOperationException("Missing physical surface " + name);
    }
    static void Probe(Collider collider, Vector3 point, string label)
    {
        Require(collider.Raycast(new Ray(point + Vector3.up * .35f, Vector3.down), out var hit, .8f), "No road support: " + label);
        float gap = Mathf.Abs(hit.point.y - point.y); report.maxSupportError = Mathf.Max(report.maxSupportError, gap);
        report.minNormalY = Mathf.Min(report.minNormalY, hit.normal.y);
        Require(gap < .06f && hit.normal.y > .7f, "Road support height/normal: " + label + " gap=" + gap + " normal=" + hit.normal);
    }
    static void ClearCorridor(Vector3 p, string label)
    {
        // The ray begins above the road. Any owned surface in the vehicle's
        // first three metres of headroom is a physical obstruction.
        foreach (var hit in Physics.RaycastAll(p + Vector3.up * .3f, Vector3.up, 2.7f, ~0, QueryTriggerInteraction.Ignore))
            Require(!hit.collider.transform.IsChildOf(owner), "Trackside scenery obstructs " + label + ": " + hit.collider.name);
        // A second ray from above catches barriers whose solid volume contains
        // the lower ray origin (PhysX normally ignores a ray's containing mesh).
        foreach (var hit in Physics.RaycastAll(p + Vector3.up * 3f, Vector3.down, 2.7f, ~0, QueryTriggerInteraction.Ignore))
            Require(!hit.collider.transform.IsChildOf(owner), "Trackside scenery occupies " + label + ": " + hit.collider.name);
        report.clearCorridorProbes++;
    }
    static void ValidateRibbon(MeshCollider collider, IReadOnlyList<Vector3> path, float halfWidth, bool pit)
    {
        for (int i = 0; i < path.Count - 1; i++)
        {
            Vector3 f = (path[i + 1] - path[i]).normalized, side = new Vector3(-f.z, 0, f.x).normalized;
            foreach (float t in new[] { 0f, .5f, 1f })
            foreach (float lateral in new[] { -halfWidth, 0f, halfWidth })
            {
                Vector3 point = pit ? Vector3.Lerp(path[i], path[i + 1], t) + side * lateral :
                    Vector3.Lerp(NeonSuzukaCircuit.AccessSurface(i,lateral),NeonSuzukaCircuit.AccessSurface(i+1,lateral),t);
                Probe(collider, point, collider.name + " segment " + i); ClearCorridor(point, collider.name + " segment " + i);
                if(point.x>5004)GroundConnection(point,collider.name+" segment "+i);
                if (pit) report.pitProbes++; else report.accessProbes++;
            }
        }
    }

    static void GroundConnection(Vector3 p,string label)
    {
        float highest=float.NegativeInfinity;
        foreach(var hit in Physics.RaycastAll(p+Vector3.up*.02f,Vector3.down,20f,~0,QueryTriggerInteraction.Ignore))
            if(hit.collider.transform.IsChildOf(owner)&&hit.collider.name==NeonSuzukaEarthworks.BankName)
                highest=Mathf.Max(highest,hit.point.y);
        Require(!float.IsNegativeInfinity(highest),"No embankment below asphalt: "+label);
        float gap=p.y-highest;report.maxGroundGap=Mathf.Max(report.maxGroundGap,gap);report.groundConnectionProbes++;
        Require(gap>=-.015f&&gap<.24f,"Asphalt floats above embankment: "+label+" gap="+gap);
    }

    static void Capture(string output, string name, Vector3 eye, Vector3 target, float fov)
    {
        var go = new GameObject("Suzuka acceptance camera"); go.transform.SetParent(owner);
        var camera = go.AddComponent<Camera>(); camera.enabled = false;
        camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
        camera.fieldOfView = fov; camera.nearClipPlane = .15f; camera.farClipPlane = 5000f;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.40f, .57f, .70f);
        var data = go.AddComponent<UniversalAdditionalCameraData>(); data.renderPostProcessing = false;
        var rt = new RenderTexture(1920, 1080, 24); var pixels = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        RenderTexture previous = RenderTexture.active;
        try
        {
            camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
            pixels.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); pixels.Apply();
            string file = Path.Combine(output, name); File.WriteAllBytes(file, pixels.EncodeToPNG()); report.images.Add(file);
        }
        finally
        {
            camera.targetTexture = null; RenderTexture.active = previous;
            UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(pixels);
        }
    }
    static bool Finite(Vector3 v) => !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z) && !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);
    static void Require(bool condition, string error) { if (!condition) throw new InvalidOperationException(error); }
}
#endif

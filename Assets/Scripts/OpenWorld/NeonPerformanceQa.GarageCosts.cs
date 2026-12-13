using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class NeonPerformanceQa
{
    [Serializable] sealed class GarageGeometryRow
    {
        public string name;public int renderers,visibleRenderers;public long triangles,vertices;
    }
    [Serializable] sealed class GarageLightRow
    {
        public string name,type,shadows;public float intensity,range;public Vector3 position;
    }
    [Serializable] sealed class GarageInventory
    {
        public string method="Mesh inventory, not GPU draw totals. Render-category isolation is frozen, diagnostic only, restored after each probe, not gameplay FPS. Costs overlap and cannot be added.";
        public List<GarageGeometryRow> models=new List<GarageGeometryRow>();
        public List<GarageLightRow> lights=new List<GarageLightRow>();
    }
    IEnumerator SurveyGarageCosts(VillaVehicleSelection selection)
    {
        Require(NeonSaveSystem.IsDiagnosticRun,"Garage render isolation requires protected diagnostics");
        report.method="Native1080p DX12 Ultra frozen garage render-category isolation; original/candidate/original controls. Removed diagnostic categories are restored; no quality reduction is enabled for ordinary play. These probes are not gameplay FPS and category costs are not additive.";
        site=new Site{name="Villa-Sa-Cala-Garage-Kosten",start=anchor.transform.position};
        var inventory=new GarageInventory();var renderers=new List<Renderer>();
        var dictionary=(IDictionary)typeof(VillaVehicleSelection).GetField("parked",Hidden).GetValue(selection);
        var roots=new List<GameObject>{car.gameObject};
        foreach(DictionaryEntry entry in dictionary)if(entry.Value is GameObject root)roots.Add(root);
        var planes=GeometryUtility.CalculateFrustumPlanes(live);
        foreach(var root in roots)
        {
            var row=new GarageGeometryRow{name=root.name};
            foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if(!renderer.enabled||renderer.forceRenderingOff||!renderer.gameObject.activeInHierarchy)continue;
                if(!renderers.Contains(renderer))renderers.Add(renderer);
                row.renderers++;if(GeometryUtility.TestPlanesAABB(planes,renderer.bounds))row.visibleRenderers++;
                var filter=renderer.GetComponent<MeshFilter>();var mesh=filter!=null?filter.sharedMesh:(renderer is SkinnedMeshRenderer skinned?skinned.sharedMesh:null);
                if(mesh==null)continue;row.vertices+=mesh.vertexCount;
                for(int sub=0;sub<mesh.subMeshCount;sub++)if(mesh.GetTopology(sub)==MeshTopology.Triangles)row.triangles+=(long)mesh.GetIndexCount(sub)/3;
            }
            inventory.models.Add(row);
        }
        var lights=FindObjectsByType<Light>(FindObjectsSortMode.None);
        foreach(var light in lights)if(light.enabled)
            inventory.lights.Add(new GarageLightRow{name=light.name,type=light.type.ToString(),shadows=light.shadows.ToString(),intensity=light.intensity,range=light.range,position=light.transform.position});
        File.WriteAllText(Path.Combine(output,"Garage-render-inventory.json"),JsonUtility.ToJson(inventory,true));
        var shadows=new ShadowCastingMode[renderers.Count];var forced=new bool[renderers.Count];
        for(int i=0;i<renderers.Count;i++){shadows[i]=renderers[i].shadowCastingMode;forced[i]=renderers[i].forceRenderingOff;}
        var lightShadows=new LightShadows[lights.Length];
        for(int i=0;i<lights.Length;i++)lightShadows[i]=lights[i].shadows;
        float oldTime=Time.timeScale;Time.timeScale=0;
        NeonInteriorVehicleVisibility.SetForDiagnostic(false);
        try
        {
            double until=Time.realtimeSinceStartupAsDouble+15;
            while(Time.realtimeSinceStartupAsDouble<until)yield return EndFrame;
            bool roofComparison=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-roof-shadow-comparison")>=0;
            var modes=roofComparison?new[]{"none","roof-covered-shadow","none"}:new[]{"none","cars-colour","none","cars-shadows","none","main-shadows","none","additional-shadows","none"};
            foreach(string mode in modes)
            {
                NeonRoofShadowGuard.SetForDiagnostic(mode=="roof-covered-shadow");
                for(int i=0;i<renderers.Count;i++)
                {
                    var r=renderers[i];r.shadowCastingMode=shadows[i];r.forceRenderingOff=forced[i];
                    if(mode=="cars-shadows")r.shadowCastingMode=ShadowCastingMode.Off;
                    if(mode=="cars-colour")
                    {
                        if(shadows[i]==ShadowCastingMode.Off)r.forceRenderingOff=true;
                        else r.shadowCastingMode=ShadowCastingMode.ShadowsOnly;
                    }
                }
                for(int i=0;i<lights.Length;i++)
                {
                    bool omit=mode=="main-shadows"&&lights[i].type==LightType.Directional||mode=="additional-shadows"&&lights[i].type!=LightType.Directional;
                    lights[i].shadows=omit?LightShadows.None:lightShadows[i];
                }
                report.isolation=mode;
                int index=report.probes.Count;
                yield return Measure("Isolation-"+index.ToString("D2")+"-"+mode,roofComparison?8:6,false,false);
            }
            if(roofComparison)yield return CaptureRoofReview();
        }
        finally
        {
            NeonRoofShadowGuard.SetForDiagnostic(false);
            for(int i=0;i<renderers.Count;i++)if(renderers[i]!=null){renderers[i].shadowCastingMode=shadows[i];renderers[i].forceRenderingOff=forced[i];}
            for(int i=0;i<lights.Length;i++)if(lights[i]!=null)lights[i].shadows=lightShadows[i];
            Time.timeScale=oldTime;
        }
    }
}

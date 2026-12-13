#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

// Real generated meshes and PhysX, one disposable cell at a time. This is a
// geometry test; the Windows controller fixture supplies physical drive proof.
public static class NeonDistrictExpansionCollisionAudit
{
    [Serializable] sealed class ParcelDump {public NeonWorldExpansionPlan.Plot[] plots;public NeonWorldExpansionPlan.Road[] roads;}
    public static void Diagnose()
    {
        var cell=NeonWorldExpansionPlan.ForCell(6,5);
        File.WriteAllText(NeonDistrictExpansionBuild.Output+"/Gefaelle-Diagnose.json",JsonUtility.ToJson(new ParcelDump{plots=cell.plots.ToArray(),roads=cell.roads.ToArray()},true));
        EditorApplication.Exit(0);
    }
    static readonly RaycastHit[] hits=new RaycastHit[64];
    static readonly StringBuilder findings=new StringBuilder("x;z;id;kind;worldX;worldY;worldZ;contacts\n");
    public static void Run()
    {
        try { Validate(); EditorApplication.Exit(0); }
        catch(Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    public static void Validate()
    {
        Directory.CreateDirectory(NeonDistrictExpansionBuild.Output);
        var diagnostic=NeonWorldExpansionPlan.ForCell(6,5);
        File.WriteAllText(NeonDistrictExpansionBuild.Output+"/Gefaelle-Diagnose.json",JsonUtility.ToJson(new ParcelDump{plots=diagnostic.plots.ToArray(),roads=diagnostic.roads.ToArray()},true));
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var csv=new StringBuilder("x;z;roads;plots;roadProbes;roadMissing;driveProbes;driveMissing;vehicleSweeps;blocked;meshTriangles;renderers;status\n");
        int totalMissing=0,totalBlocked=0,totalProbes=0;
        for(int z=0;z<10;z++)for(int x=0;x<10;x++)
        {
            var cell=NeonWorldExpansionPlan.ForCell(x,z);var root=new GameObject($"Audit {x}-{z}");
            int roadProbes=0,roadMissing=0,driveProbes=0,driveMissing=0,sweeps=0,blocked=0;
            try
            {
                OpenWorldLandscape.Generate(root.transform,x,z,NeonLandscapeSurface.Ground,
                    Resources.Load<Material>("NeonNature/Bark"),Resources.Load<Material>("NeonNature/Leaves"),
                    NeonCity50Materials.Get("BrickRed"),NeonCity50Materials.Get("GlassBlue"));
                NeonOpenWorldRoads.BuildChunk(root.transform,x,z,NeonRoadSurface.Shared,NeonRoadSurface.WhitePaint);
                AddNeighborRoadSupport(root.transform,x,z);
                var work=OpenWorldLandscape.BuildExpansion(root.transform,x,z);
                try{while(work.MoveNext()) {}}finally{(work as IDisposable)?.Dispose();}
                Physics.SyncTransforms();
                foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))
                    if(renderer.name.StartsWith("Infill ",StringComparison.Ordinal)||renderer.name.StartsWith("District ",StringComparison.Ordinal))
                        foreach(var material in renderer.sharedMaterials)
                            if(material==null||material.shader==null)throw new InvalidOperationException("Missing district material: "+renderer.name);
                foreach(var road in cell.roads)
                {
                    for(int i=1;i<road.points.Length;i++)
                    {
                        Vector3 a=road.points[i-1],b=road.points[i],d=b-a,r=new Vector3(d.z,0,-d.x).normalized;
                        for(int at=0;at<2;at++)foreach(float side in new[]{-.43f,-.25f,0,.25f,.43f})
                        {
                            var p=Vector3.Lerp(a,b,at*.5f)+r*(road.width*side);roadProbes++;
                            if(!Support(x,z,road.id,p,true))roadMissing++;
                        }
                        if(road.districtExtension&&i%3==0)
                            foreach(float side in new[]{-1f,1f})
                            {
                                var p=(a+b)*.5f+r*side*(road.width*.25f)+Vector3.up*1.1f;
                                var contacts=Physics.OverlapBox(p,new Vector3(.95f,.65f,2.2f),Quaternion.LookRotation(d),~0,QueryTriggerInteraction.Ignore);
                                sweeps++;
                                foreach(var contact in contacts)
                                {blocked++;findings.AppendLine(FormattableString.Invariant($"{x};{z};{road.id};vehicle-envelope;{p.x};{p.y};{p.z};{contact.name}"));break;}
                            }
                    }
                }
                foreach(var plot in cell.plots)
                {
                    Vector3 end=NeonWorldExpansionPlan.DriveEnd(plot),d=end-plot.entry,r=new Vector3(d.z,0,-d.x).normalized;
                    for(int at=0;at<=12;at++)foreach(float side in new[]{-2.3f,0,2.3f})
                    {
                        Vector3 p=Vector3.Lerp(plot.entry,end,at/12f)+r*side+Vector3.up*.014f;
                        p.y+=Vector3.Dot(r*side,plot.roadTangent)*plot.roadGradient*(1-at/12f);driveProbes++;
                        if(!Support(x,z,plot.id,p,false))driveMissing++;
                    }
                }
                long triangles=0;int renderers=root.GetComponentsInChildren<Renderer>(true).Length;
                foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true))if(filter.sharedMesh!=null)
                    for(int s=0;s<filter.sharedMesh.subMeshCount;s++)triangles+=(long)filter.sharedMesh.GetIndexCount(s)/3;
                csv.AppendLine($"{x};{z};{cell.roads.Count};{cell.plots.Count};{roadProbes};{roadMissing};{driveProbes};{driveMissing};{sweeps};{blocked};{triangles};{renderers};"+
                    (roadMissing+driveMissing+blocked==0?"Geometry passed - Windows drive acceptance separate":"Needs correction"));
                totalMissing+=roadMissing+driveMissing;totalBlocked+=blocked;totalProbes+=roadProbes+driveProbes;
                File.WriteAllText(NeonDistrictExpansionBuild.Output+"/100-Chunks-Kollision.csv",csv.ToString());
                File.WriteAllText(NeonDistrictExpansionBuild.Output+"/Kollisionsbefunde.csv",findings.ToString());
                Debug.Log($"DISTRICT COLLISION CELL {x},{z}: road={roadMissing}/{roadProbes}; drive={driveMissing}/{driveProbes}; blocked={blocked}");
            }
            finally{Object.DestroyImmediate(root);Physics.SyncTransforms();}
        }
        File.WriteAllText(NeonDistrictExpansionBuild.Output+"/Kollision-Ergebnis.txt",$"Cells=100\nProbes={totalProbes}\nMissingOrObstructedSupport={totalMissing}\nBlockedVehicleEnvelopes={totalBlocked}\nPhysicalDrive=False\n");
        if(totalMissing+totalBlocked>0)throw new InvalidOperationException($"District geometry needs correction: {totalMissing} unsupported/blocked points, {totalBlocked} vehicle envelopes");
    }
    static void AddNeighborRoadSupport(Transform parent,int x,int z)
    {
        // A port straddles a streaming boundary. Include only the neighbour's
        // exact ORIGINAL grid half-strip, never patch the cell under test.
        float x0=-5000+x*1000,z0=-5000+z*1000;
        var bands=new[]{new Rect(x0-8,z0-8,8,1016),new Rect(x0+1000,z0-8,8,1016),
            new Rect(x0,z0-8,1000,8),new Rect(x0,z0+1000,1000,8)};
        var vertices=new List<Vector3>();var triangles=new List<int>();
        foreach(var road in NeonOpenWorldRoads.GetMapRoadSurfaces())foreach(var band in bands)
        {
            float loX=Mathf.Max(road.xMin,band.xMin),hiX=Mathf.Min(road.xMax,band.xMax),
                loZ=Mathf.Max(road.yMin,band.yMin),hiZ=Mathf.Min(road.yMax,band.yMax);
            if(hiX<=loX||hiZ<=loZ)continue;
            int nx=Mathf.Max(1,Mathf.CeilToInt((hiX-loX)/100)),nz=Mathf.Max(1,Mathf.CeilToInt((hiZ-loZ)/100));
            for(int zz=0;zz<nz;zz++)for(int xx=0;xx<nx;xx++)
            {
                float ax=Mathf.Lerp(loX,hiX,xx/(float)nx),bx=Mathf.Lerp(loX,hiX,(xx+1f)/nx),
                    az=Mathf.Lerp(loZ,hiZ,zz/(float)nz),bz=Mathf.Lerp(loZ,hiZ,(zz+1f)/nz);
                int first=vertices.Count;
                vertices.Add(new Vector3(ax,.025f,az));vertices.Add(new Vector3(ax,.025f,bz));
                vertices.Add(new Vector3(bx,.025f,bz));vertices.Add(new Vector3(bx,.025f,az));
                triangles.AddRange(new[]{first,first+1,first+2,first,first+2,first+3});
            }
        }
        if(vertices.Count==0)return;
        var mesh=new Mesh{name="Exact neighboring original road strips"};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();
        var go=new GameObject("Audit neighbor original asphalt");go.transform.SetParent(parent,false);
        go.AddComponent<MeshCollider>().sharedMesh=mesh;go.AddComponent<OpenWorldGeneratedMesh>().mesh=mesh;
        go.AddComponent<NeonExpansionSurface>().PublicRoad=true;
    }
    static bool Support(int x,int z,string id,Vector3 p,bool road)
    {
        int count=Physics.RaycastNonAlloc(p+Vector3.up*.65f,Vector3.down,hits,1.4f,~0,QueryTriggerInteraction.Ignore);
        bool supported=false,blocked=false;
        for(int i=0;i<count;i++)
        {
            var hit=hits[i];
            if(hit.normal.y>.8f&&hit.point.y>p.y+.048f)blocked=true;
            if(hit.normal.y<.8f||Mathf.Abs(hit.point.y-p.y)>.048f)continue;
            if(road?NeonRoadFastTravel.IsRoadSurface(hit.collider):hit.collider.name=="Infill driveway"||hit.collider.name=="Infill entrance paving")supported=true;
        }
        if(supported&&!blocked)return true;
        findings.Append(FormattableString.Invariant($"{x};{z};{id};{(road?"road":"driveway")};{p.x:F3};{p.y:F3};{p.z:F3};"));
        for(int i=0;i<count;i++)findings.Append(FormattableString.Invariant($"{hits[i].collider.name}({hits[i].collider.transform.parent?.name}):{hits[i].point.y:F3}|"));
        findings.AppendLine();return false;
    }
}
#endif

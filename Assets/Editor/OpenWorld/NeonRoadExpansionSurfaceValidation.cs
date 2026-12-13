#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

// Exercises the production mesh/collider builder for every streamed infill
// road, including all master-plan pieces. Live terrain/obstruction and actual
// wheel contact are separately tested by NeonRoadExpansionWindowsQa.
public static class NeonRoadExpansionSurfaceValidation
{
    const string Folder="Projektmaterial/Strassenausbau/Abnahme";
    public static void Run()
    {
        try{Validate();EditorApplication.Exit(0);}
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    public static void Validate()
    {
        Directory.CreateDirectory(Folder);
        var build=typeof(OpenWorldLandscape).GetMethod("ExpansionRoad",BindingFlags.Static|BindingFlags.NonPublic);
        if(build==null)throw new InvalidOperationException("Production infill builder missing");
        var csv=new StringBuilder("road;class;metres;probes;missing;clippedMouth;maximumGrade;renderers;triangles\n");
        var errors=new StringBuilder();int roads=0,probes=0,missing=0,clips=0,triangles=0;float maxRibbonOffset=0f;
        var ids=new System.Collections.Generic.HashSet<string>();
        foreach(var road in NeonWorldExpansionPlan.Roads)
        {
            var root=new GameObject("Temporary road collision validation");
            try
            {
                if(!ids.Add(road.id))throw new InvalidOperationException("Duplicate road id: "+road.id);
                build.Invoke(null,new object[]{root.transform,road});
                var junctionWarp=OpenWorldLandscape.CreateExpansionJunctionWarp(road);
                Physics.SyncTransforms();
                MeshCollider asphalt=null;
                foreach(var col in root.GetComponentsInChildren<MeshCollider>())
                    if(col.name=="Infill asphalt")asphalt=col;
                if(asphalt==null||!asphalt.enabled||asphalt.isTrigger||asphalt.sharedMesh==null)
                    throw new InvalidOperationException("Missing solid asphalt mesh: "+road.id);
                var renderer=asphalt.GetComponent<MeshRenderer>();
                if(renderer==null||renderer.sharedMaterial!=NeonRoadSurface.Shared)
                    throw new InvalidOperationException("Noncanonical asphalt: "+road.id);
                int rp=0,rm=0,rc=0;float grade=0;
                for(int i=1;i<road.points.Length;i++)
                {
                    Vector3 a=road.points[i-1],b=road.points[i],d=b-a;
                    float horizontal=new Vector2(d.x,d.z).magnitude;
                    if(horizontal<.001f)continue;
                    grade=Mathf.Max(grade,Mathf.Abs(d.y)/horizontal);
                    int steps=Mathf.Max(1,Mathf.CeilToInt(horizontal/3f));
                    Vector3 Right(int index){var tangent=road.points[Mathf.Min(road.points.Length-1,index+1)]-road.points[Mathf.Max(0,index-1)];return new Vector3(tangent.z,0,-tangent.x).normalized;}
                    for(int step=0;step<steps;step++)foreach(float side in new[]{-.38f,0f,.38f})
                    {
                        float t=(step+.5f)/steps;
                        Vector3 point=Vector3.Lerp(a,b,t)+Vector3.Lerp(Right(i-1),Right(i),t)*(road.width*side);
                        bool clipped=false;
                        if(road.masterPlan)clipped=OpenWorldLandscape.IsExpansionRoadPointClipped(road,i,point,.015f);
                        // Legacy loops deliberately clip the part owned by
                        // the original 14 m axis. Test only their own ribbon.
                        if(!road.masterPlan&&!road.alley)
                        {
                            bool vertical=Mathf.Abs(road.points[0].x-road.points[road.points.Length-1].x)<.01f;
                            float axis=vertical?road.points[0].x:road.points[0].z;
                            var middle=road.points[road.points.Length/2];
                            float sign=Mathf.Sign((vertical?middle.x:middle.z)-axis);
                            if(((vertical?point.x:point.z)-axis)*sign<7.015f)clipped=true;
                        }
                        if(clipped){rc++;continue;}
                        point=junctionWarp.Warp(point,0f);
                        rp++;
                        bool supported=asphalt.Raycast(new Ray(point+Vector3.up*.5f,Vector3.down),out var hit,1f);
                        float heightOffset=supported?Mathf.Abs(hit.point.y-point.y):float.PositiveInfinity;
                        if(supported)maxRibbonOffset=Mathf.Max(maxRibbonOffset,heightOffset);
                        // A twisted, sloping quad is triangulated, whereas
                        // this lane-envelope probe interpolates its four
                        // corners bilinearly. Allow 12 cm of crossfall; still
                        // reject actual holes, steps and unsafe surface slopes.
                        if(!supported||heightOffset>.12f||hit.normal.y<.94f)
                        {rm++;if(rm<8)errors.AppendLine(road.id+" "+point.ToString("F3")+" hit="+supported+" offset="+heightOffset+" normal="+hit.normal);}
                    }
                }
                int rt=0;foreach(var filter in root.GetComponentsInChildren<MeshFilter>())rt+=filter.sharedMesh.triangles.Length/3;
                csv.AppendLine(FormattableString.Invariant($"{road.id};{road.planClass};{road.length:F1};{rp};{rm};{rc};{grade:F4};{root.GetComponentsInChildren<MeshRenderer>().Length};{rt}"));
                roads++;probes+=rp;missing+=rm;clips+=rc;triangles+=rt;
            }
            finally
            {
                // The production lifetime helpers release generated meshes.
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
        File.WriteAllText(Folder+"/Fahrbahn-Collider.csv",csv.ToString());
        File.WriteAllText(Folder+"/Fahrbahn-Befunde.txt",errors.ToString());
        bool passed=roads>0&&probes>10000&&missing==0;
        string summary=$"Passed={passed}\nRoads={roads}\nProbes={probes}\nMissing={missing}\nMaximumTriangulatedRibbonOffset={maxRibbonOffset}\nMouthSamplesOwnedByJoinedRoad={clips}\nGeneratedTrianglesWholeWorld={triangles}\nScope=Production asphalt meshes/colliders; live scene and wheel drive tested separately\n";
        File.WriteAllText(Folder+"/Fahrbahn-Collider.txt",summary);
        Debug.Log("ROAD EXPANSION COLLIDER "+summary);
        if(!passed)throw new InvalidOperationException("Road collider holes: "+missing);
    }
}
#endif

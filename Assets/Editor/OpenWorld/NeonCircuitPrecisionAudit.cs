#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Reports numerical precision separately from the finite spacing of collision probes.
public static class NeonCircuitPrecisionAudit
{
    [Serializable] sealed class Report { public string method="Double-precision length of actual float vertices; 0.5 m longitudinal / eleven lateral collider probes, including every curb edge and crown. This is not a proof of every point at millimetre spacing."; public bool passed; public List<Course> courses=new List<Course>(); }
    [Serializable] sealed class Course
    {
        public string id; public double lengthMetres,declaredLengthMetres,lengthErrorMillimetres,maxGradePercent,minimumRadiusMetres,closureMillimetres,maxSupportErrorMillimetres;
        public int probes,missingSupport,nonFiniteVertices,degenerateTriangles,colliders; public List<string> issues=new List<string>();
    }
    public static void Run()
    {
        try {EditorApplication.Exit(Inspect()?0:1);}
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    public static bool Inspect()
    {
        var report=new Report();string output="Projektmaterial/Rennstrecken-Integritaet/Baseline.json";
        string[] args=Environment.GetCommandLineArgs();int arg=Array.IndexOf(args,"-neon-precision-output");if(arg>=0&&arg+1<args.Length)output=Path.GetFullPath(args[arg+1]);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            Audit(report,"ridge");Audit(report,"ring");Audit(report,"suzuka");report.passed=true;
            foreach(var c in report.courses)if(c.missingSupport>0||c.nonFiniteVertices>0||c.degenerateTriangles>0)report.passed=false;
            Directory.CreateDirectory(Path.GetDirectoryName(output));File.WriteAllText(output,JsonUtility.ToJson(report,true));
            Debug.Log("CIRCUIT PRECISION "+(report.passed?"PASS ":"FAIL ")+output);return report.passed;
    }
    static double Distance(Vector3 a,Vector3 b){double x=(double)b.x-a.x,y=(double)b.y-a.y,z=(double)b.z-a.z;return Math.Sqrt(x*x+y*y+z*z);}
    static void Audit(Report report,string id)
    {
        var root=new GameObject("Precision survey "+id);var c=new Course{id=id};report.courses.Add(c);
        try
        {
            Vector3[] line;Func<float,float,Vector3> surface;
            if(id=="ridge")
            {
                var ridge=root.AddComponent<NeonRidgeCircuit>();ridge.Build(NeonRoadSurface.Shared,new Vector3(0,2500,0));
                line=new Vector3[NeonRidgeCircuit.Samples+1];for(int i=0;i<line.Length;i++)line[i]=ridge.Point(i);c.declaredLengthMetres=ridge.Length;
                var stations=new double[line.Length];for(int i=1;i<line.Length;i++)stations[i]=stations[i-1]+Distance(line[i-1],line[i]);
                surface=(s,l)=>{int lo=0,hi=line.Length-1;while(hi-lo>1){int mid=(hi+lo)/2;if(stations[mid]<=s)lo=mid;else hi=mid;}
                    float t=(float)((s-stations[lo])/(stations[hi]-stations[lo]));
                    Vector3 a=ridge.Forward(lo),b=ridge.Forward(hi);a.y=b.y=0;a.Normalize();b.Normalize();
                    Vector3 side=Vector3.Lerp(new Vector3(-a.z,0,a.x),new Vector3(-b.z,0,b.x),t);
                    return Vector3.Lerp(line[lo],line[hi],t)+side*l+Vector3.up*NeonRidgeCircuit.CurbHeight(l);};
            }
            else if(id=="ring")
            {root.AddComponent<NeonRingCircuit>().Build(NeonRoadSurface.Shared);line=new List<Vector3>(NeonRingCircuit.Centerline).ToArray();surface=NeonRingCircuit.Surface;c.declaredLengthMetres=NeonRingCircuit.Length;}
            else
            {root.AddComponent<NeonSuzukaCircuit>().Build();line=new List<Vector3>(NeonSuzukaCircuit.Centerline).ToArray();surface=NeonSuzukaCircuit.Surface;c.declaredLengthMetres=NeonSuzukaCircuit.Length;}
            c.minimumRadiusMetres=double.MaxValue;
            for(int i=0;i<line.Length-1;i++)
            {
                Vector3 a=line[i],b=line[i+1];c.lengthMetres+=Distance(a,b);
                double dx=(double)b.x-a.x,dz=(double)b.z-a.z;c.maxGradePercent=Math.Max(c.maxGradePercent,100*Math.Abs((double)b.y-a.y)/Math.Max(.00001,Math.Sqrt(dx*dx+dz*dz)));
                Vector3 p=line[(i+line.Length-2)%(line.Length-1)];double ux=(double)a.x-p.x,uz=(double)a.z-p.z,vx=dx,vz=dz,cross=Math.Abs(ux*vz-uz*vx);
                if(cross>1e-9)c.minimumRadiusMetres=Math.Min(c.minimumRadiusMetres,Math.Sqrt((ux*ux+uz*uz)*(vx*vx+vz*vz)*((ux+vx)*(ux+vx)+(uz+vz)*(uz+vz)))/(2*cross));
            }
            c.closureMillimetres=1000*Distance(line[0],line[line.Length-1]);c.lengthErrorMillimetres=1000*(c.declaredLengthMetres-c.lengthMetres);
            if(c.maxGradePercent>8)c.issues.Add("Steep grade exceeds eight percent: inspect crests and wheel contact during driving.");
            foreach(var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var m=filter.sharedMesh;if(m==null)continue;var v=m.vertices;
                int invalidBefore=c.nonFiniteVertices,degenerateBefore=c.degenerateTriangles;
                foreach(var p in v)if(float.IsNaN(p.x)||float.IsNaN(p.y)||float.IsNaN(p.z)||float.IsInfinity(p.x)||float.IsInfinity(p.y)||float.IsInfinity(p.z))c.nonFiniteVertices++;
                var t=m.triangles;for(int i=0;i<t.Length;i+=3)if(Vector3.Cross(v[t[i+1]]-v[t[i]],v[t[i+2]]-v[t[i]]).sqrMagnitude<1e-12f)c.degenerateTriangles++;
                if(c.nonFiniteVertices>invalidBefore||c.degenerateTriangles>degenerateBefore)c.issues.Add(filter.name+": nonfinite="+(c.nonFiniteVertices-invalidBefore)+"; degenerate="+(c.degenerateTriangles-degenerateBefore));
            }
            Physics.SyncTransforms();c.colliders=root.GetComponentsInChildren<Collider>().Length;
            float edge=id=="ridge"?5.5f:id=="ring"?6.5f:7f,crest=id=="ridge"?5.8f:id=="ring"?6.9f:7.55f,outer=id=="ridge"?6.1f:id=="ring"?7.3f:8.1f;
            float[] laterals={-outer,-crest,-edge,-edge+.02f,-edge*.5f,0f,edge*.5f,edge-.02f,edge,crest,outer};
            for(float s=0;s<c.lengthMetres;s+=.5f)foreach(float lateral in laterals)
            {
                Vector3 p=surface(s,lateral);double closest=double.MaxValue;c.probes++;
                foreach(var hit in Physics.RaycastAll(p+Vector3.up*.5f,Vector3.down,1f,~0,QueryTriggerInteraction.Ignore))
                    if(hit.collider.transform.IsChildOf(root.transform))closest=Math.Min(closest,Math.Abs((double)hit.point.y-p.y));
                if(closest==double.MaxValue){c.missingSupport++;if(c.issues.Count<8)c.issues.Add("Missing support at "+p.ToString("F4"));}
                else c.maxSupportErrorMillimetres=Math.Max(c.maxSupportErrorMillimetres,closest*1000);
            }
        }
        finally {UnityEngine.Object.DestroyImmediate(root);}
    }
}
#endif

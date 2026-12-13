#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Independent collision probes across the access, pit merges and low curbs.</summary>
public static class NeonRingCoreValidation
{
    private sealed class Findings
    {
        public int Count;
        private readonly List<string> samples=new List<string>();
        public void Add(string message){Count++;if(samples.Count<20)samples.Add(message);}
        public override string ToString()=>"total="+Count+"; first "+samples.Count+": "+string.Join("; ",samples);
    }
    public static void ValidateAccessAndPit()
    {
        var findings=new Findings();
        ValidateRoadMaterial(findings);
        var access=NeonRingCircuit.AccessLine;
        int rays=0,obstacles=0;float maxAccessGrade=0,maxPitGrade=0,maxGap=0,maxCurb=0;
        for(int i=0;i<access.Count-1;i++)
        {
            Vector3 a=access[i],b=access[i+1],forward=(b-a).normalized;
            Vector3 side=new Vector3(-forward.z,0,forward.x).normalized;
            maxAccessGrade=Mathf.Max(maxAccessGrade,Grade(a,b));
            for(int k=0;k<3;k++)Probe(Vector3.Lerp(a,b,.5f)+side*((k-1)*3.3f),ref rays,ref maxGap,findings);
            Obstruction(Vector3.Lerp(a,b,.5f),forward,ref obstacles,findings);
        }
        for(float s=NeonRingCircuit.PitStart;s<NeonRingCircuit.PitEnd;s+=2f)
        {
            Vector3 a=NeonRingCircuit.PitPoint(s),b=NeonRingCircuit.PitPoint(s+2f);
            maxPitGrade=Mathf.Max(maxPitGrade,Grade(a,b));
            for(int k=0;k<3;k++)Probe(NeonRingCircuit.Surface(s,NeonRingCircuit.PitOffset(s)+(k-1)*2.9f),ref rays,ref maxGap,findings);
            Obstruction(a,(b-a).normalized,ref obstacles,findings);
        }
        for(float s=0;s<NeonRingCircuit.Length;s+=6f)
        {
            foreach(float side in new[]{-1f,1f})
            {
                Vector3 inner=NeonRingCircuit.Surface(s,side*6.5f),outer=NeonRingCircuit.Surface(s,side*7.3f);
                Vector3 crown=NeonRingCircuit.Surface(s,side*7f);
                float plane=Mathf.Lerp(inner.y,outer.y,.5f/.8f);
                maxCurb=Mathf.Max(maxCurb,crown.y-plane);
                Probe(inner,ref rays,ref maxGap,findings);Probe(crown,ref rays,ref maxGap,findings);Probe(outer,ref rays,ref maxGap,findings);
                Probe(NeonRingCircuit.Surface(s,side*13.5f),ref rays,ref maxGap,findings);
            }
        }
        if(maxAccessGrade>=.04f||maxPitGrade>=.04f)findings.Add($"Ring access/pit grade {maxAccessGrade:P3}/{maxPitGrade:P3}");
        if(maxCurb>.0351f)findings.Add("Ring curb taller than35mm: "+maxCurb);
        Vector3 end=access[access.Count-1];
        if(Vector3.Distance(end,NeonRingCircuit.PitPoint(100f))>.001f)findings.Add("Ring access/pit endpoint mismatch");
        if(Mathf.Abs(access[0].y-.025f)>.001f)findings.Add("Ring legacy road transition height changed");
        if(findings.Count>0)throw new Exception("Ring core collision scan FAIL rays="+rays+" obstacles="+obstacles+" "+findings);
        Debug.Log($"NEON RING ACCESS GEOMETRY PASS rays={rays} accessGrade={maxAccessGrade*100:F3}% pitGrade={maxPitGrade*100:F3}% curbCrown={maxCurb*1000:F2}mm supportError={maxGap*1000:F2}mm obstacles={obstacles}");
    }
    private static void ValidateRoadMaterial(Findings findings)
    {
        Material source=NeonRoadSurface.Shared;
        if(source==null){findings.Add("Fine aggregate asphalt source missing");return;}
        bool found=false;
        foreach(var circuit in UnityEngine.Object.FindObjectsByType<NeonRingCircuit>(FindObjectsSortMode.None))
        {
            Transform sector=circuit.transform.Find("Ring surface sector 0");
            if(sector==null)continue;found=true;
            var renderer=sector.GetComponent<MeshRenderer>();Material road=renderer!=null?renderer.sharedMaterial:null;
            if(road!=source){findings.Add("Ring road must use the shared street asphalt");continue;}
            if(road.shader.name!=NeonRoadSurface.ShaderName||Mathf.Abs(road.GetFloat("_MetresPerTile")-NeonRoadSurface.MetresPerTile)>.0001f)
                findings.Add("Ring asphalt world projection or scale differs from streets");
        }
        if(!found)findings.Add("No built Ring surface available for material validation");
    }
    private static float Grade(Vector3 a,Vector3 b)=>Mathf.Abs(b.y-a.y)/Mathf.Max(.001f,new Vector2(b.x-a.x,b.z-a.z).magnitude);
    private static void Probe(Vector3 p,ref int rays,ref float maxGap,Findings findings)
    {
        float terrain=OpenWorldLandscape.GroundSurfaceHeight(p.x,p.z);
        if(terrain>p.y-.04f)findings.Add("Terrain clearance<40mm at "+p.ToString("F3")+" terrain="+terrain.ToString("F3")+" clearance="+(p.y-terrain).ToString("F3"));
        bool supported=false;
        foreach(var hit in Physics.RaycastAll(p+Vector3.up*.3f,Vector3.down,.6f,~0,QueryTriggerInteraction.Ignore))
        {
            if(hit.collider.GetComponentInParent<NeonRingCircuit>()==null)continue;
            float gap=Mathf.Abs(hit.point.y-p.y);
            if(gap<.05f){supported=true;maxGap=Mathf.Max(maxGap,gap);}
        }
        if(!supported)findings.Add("Unsupported access/pit/curb/shoulder at "+p.ToString("F3"));
        rays++;
    }
    private static void Obstruction(Vector3 p,Vector3 forward,ref int count,Findings findings)
    {
        foreach(var collider in Physics.OverlapBox(p+Vector3.up*1.1f,new Vector3(.94f,.62f,1.9f),Quaternion.LookRotation(forward),~0,QueryTriggerInteraction.Ignore))
        {
            count++;
            findings.Add("Obstruction "+collider.name+" at "+p.ToString("F2"));
        }
    }
}
#endif

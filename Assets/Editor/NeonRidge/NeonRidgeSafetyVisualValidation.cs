#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public static class NeonRidgeSafetyVisualValidation
{
    public static void Run()
    {
        try {Check();EditorApplication.Exit(0);}
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    public static void Check()
    {
        var root=new GameObject("Ridge solid safety audit");
        try
        {
            var circuit=root.AddComponent<NeonRidgeCircuit>();circuit.Build(null,new Vector3(0,2500,0));
            int before=root.GetComponentsInChildren<Collider>().Length;
            var holder=new GameObject("Ridge safety visuals");holder.transform.SetParent(root.transform,false);
            holder.AddComponent<NeonRidgeSafetyVisual>().Build(circuit);Physics.SyncTransforms();
            if(holder.GetComponentsInChildren<Collider>().Length!=0||root.GetComponentsInChildren<Collider>().Length!=before)
                throw new Exception("Decorative rails changed physical collision");
            int rendered=0;
            foreach(var filter in holder.GetComponentsInChildren<MeshFilter>())
            {
                if(!filter.name.Contains(" steel "))continue;
                var mesh=filter.sharedMesh;if(mesh.vertexCount%72!=0)throw new Exception("Incomplete rail profile");
                rendered+=mesh.vertexCount/72;
                foreach(var n in mesh.normals)if(float.IsNaN(n.x)||n.sqrMagnitude<.9f)throw new Exception("Rail normal invalid");
            }
            int expected=0,probes=0;int mask=LayerMask.GetMask(NeonSuzukaScenery.BarrierLayerName);
            foreach(int sign in new[]{-1,1})
            {
                string name=sign<0?"Left barrier":"Right barrier";
                var renderer=circuit.transform.Find(name).GetComponent<MeshRenderer>();
                if(renderer.enabled)throw new Exception("Detailed safety cladding missing");
                for(int i=0;i<NeonRidgeCircuit.Samples;i++)
                {
                    Vector3 p=(circuit.Point(i)+circuit.Point(i+1))*.5f;
                    Vector3 f=circuit.Forward(i)+circuit.Forward(i+1);f.y=0;f.Normalize();Vector3 side=new Vector3(-f.z,0,f.x)*sign;
                    bool opening=sign<0&&((i>=655&&i<690)||(i>=20&&i<55)),found=false;
                    foreach(var hit in Physics.RaycastAll(p+Vector3.up*.5f,side,10f,mask))
                        if(hit.collider.name==name+" solid section")found=true;
                    if(found==opening)throw new Exception("Missing safety wall or blocked opening at "+i+" sign="+sign);
                    if(!opening)expected++;probes++;
                }
            }
            if(rendered!=expected)throw new Exception("Visible and physical safety segments differ: "+rendered+" / "+expected);
            Debug.Log("RIDGE SOLID SAFETY PASS: "+probes+" wall/opening rays; "+rendered+" detailed profiles; decorative collider count=0");
        }
        finally {UnityEngine.Object.DestroyImmediate(root);}
    }
}
#endif

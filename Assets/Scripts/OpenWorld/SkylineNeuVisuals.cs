using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Uses the supplied Skyline Z-Tune's original wheel, brake-disc and steering meshes.
public sealed class SkylineNeuVisuals : MonoBehaviour
{
    static readonly HashSet<string> WheelParts = new HashSet<string> {
        "Object_25", "Object_26"
    };
    readonly List<Mesh> generated = new List<Mesh>();
    readonly List<Material> materials = new List<Material>();
    readonly List<NeonWheelVisualPose> poses = new List<NeonWheelVisualPose>();
    readonly int[] trianglesByWheel = new int[4];
    PrototypeCarController car;
    NeonTyreSeating seating;
    Transform steeringPivot;
    public int BoundWheelCount => poses.Count;
    public int TriangleIndicesForWheel(int i) => i>=0 && i<4 ? trianglesByWheel[i] : 0;

    public void ConfigureAppearance()
    {
        Material glass=null;
        foreach(var r in GetComponentsInChildren<Renderer>(true))
        {
            var source=r.sharedMaterial; if(source==null)continue;
            if(string.Equals(source.name,"FrontWindow1Mtl",StringComparison.OrdinalIgnoreCase))
            {
                if(glass==null)
                {
                    var template=Resources.Load<Material>("NeonAutomotiveGlazing");
                    if(template==null){Debug.LogError("Skyline Z-Tune glazing template missing");continue;}
                    glass=new Material(template){name="Skyline Z-Tune A80 clear glazing"};
                    glass.SetColor("_BaseColor",new Color(.72f,.84f,.9f,.12f));
                    glass.SetColor("_Color",new Color(.72f,.84f,.9f,.12f));
                    glass.SetFloat("_Cull",(float)CullMode.Off);materials.Add(glass);
                }
                r.sharedMaterial=glass;
            }
            else if(source.name=="Body1Mtl" || source.name=="BodyPaint1Mtl" || source.name=="FrontBumper1Mtl")
            {
                // Retain the supplied color/texture while reducing metallic mirror reflections.
                var dark=new Material(source){name=source.name+" Z-Tune adjusted"};
                if(dark.HasProperty("metallicFactor"))dark.SetFloat("metallicFactor",.18f);
                if(dark.HasProperty("roughnessFactor"))dark.SetFloat("roughnessFactor",.28f);
                if(dark.HasProperty("_Metallic"))dark.SetFloat("_Metallic",.18f);
                if(dark.HasProperty("_Smoothness"))dark.SetFloat("_Smoothness",.72f);
                materials.Add(dark);r.sharedMaterial=dark;
            }
        }
    }
    public void Configure(PrototypeCarController controller)
    {
        ConfigureAppearance();
        if(controller==null || controller.wheels==null || controller.wheels.Length!=4)return;
        var renderers=GetComponentsInChildren<MeshRenderer>(true);
        bool marker=false;
        foreach(var t in GetComponentsInChildren<Transform>(true)) if(t.name=="Nissan Z Tune Nismo R34_0")marker=true;
        if(!marker){Debug.LogWarning("Skyline Z-Tune source model marker missing");return;}
        var pivots=new Transform[4]; var centres=new Vector3[4];
        for(int i=0;i<4;i++)
        {
            var collider=controller.wheels[i]?.collider;if(collider==null)return;
            centres[i]=controller.transform.InverseTransformPoint(collider.transform.TransformPoint(collider.center));
            var steer=new GameObject("Skyline Z-Tune steering pivot "+i).transform;steer.SetParent(transform,false);steer.position=collider.transform.TransformPoint(collider.center);
            var roll=new GameObject("Skyline Z-Tune rolling pivot "+i).transform;roll.SetParent(steer,false);pivots[i]=roll;
            poses.Add(new NeonWheelVisualPose(collider,steer,roll));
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
                        Vector3 d=p-centres[w];if(Mathf.Abs(d.x)>.23f || Mathf.Abs(d.y)>.36f || Mathf.Abs(d.z)>.36f)continue;
                        if(d.sqrMagnitude<score){score=d.sqrMagnitude;best=w;}
                    }
                    groups[best,s].Add(ix[k]);groups[best,s].Add(ix[k+1]);groups[best,s].Add(ix[k+2]);
                }
            }
            for(int w=0;w<5;w++)
            {
                int count=0;for(int s=0;s<mesh.subMeshCount;s++)count+=groups[w,s].Count;if(count==0)continue;
                var piece=Instantiate(mesh);piece.name=mesh.name+" Skyline Z-Tune part "+w;generated.Add(piece);
                for(int s=0;s<mesh.subMeshCount;s++)piece.SetTriangles(groups[w,s],s,false);
                if(w==4)filter.sharedMesh=piece;
                else
                {
                    var clone=Instantiate(renderer.gameObject,renderer.transform.parent,false);
                    clone.name=renderer.name+" Skyline Z-Tune rotating "+w;clone.GetComponent<MeshFilter>().sharedMesh=piece;
                    clone.transform.SetParent(pivots[w],true);trianglesByWheel[w]+=count;
                }
            }
            int remaining=0;for(int s=0;s<mesh.subMeshCount;s++)remaining+=groups[4,s].Count;
            if(remaining==0)renderer.enabled=false;
        }
        foreach(var t in GetComponentsInChildren<Transform>(true))
            if(t.name.StartsWith("Object_23",StringComparison.Ordinal))
            {
                var rs=t.GetComponentsInChildren<Renderer>();if(rs.Length==0)break;
                Bounds b=rs[0].bounds;for(int i=1;i<rs.Length;i++)b.Encapsulate(rs[i].bounds);
                steeringPivot=new GameObject("Skyline Z-Tune steering wheel pivot").transform;steeringPivot.SetParent(transform,false);steeringPivot.position=b.center;t.SetParent(steeringPivot,true);break;
            }
        car=controller;
        seating=NeonTyreSeating.Bind(transform,pivots,controller);
        if(GetComponent<SkylineZTuneCabin>()==null)gameObject.AddComponent<SkylineZTuneCabin>().Configure(controller);
        for(int i=0;i<4;i++)if(trianglesByWheel[i]==0)Debug.LogWarning("Skyline Z-Tune wheel has no mesh: "+i);
    }
    void LateUpdate()
    {
        if(car==null)return;
        if(seating)seating.RestoreRig();
        foreach(var p in poses)p.Update();
        if(seating)seating.SeatRig();
        if(steeringPivot!=null)steeringPivot.localRotation=Quaternion.AngleAxis(-car.SteeringAngle*14f,new Vector3(0,.35f,-.94f).normalized);
    }
    void OnDestroy(){foreach(var m in generated)if(m!=null)Destroy(m);foreach(var m in materials)if(m!=null)Destroy(m);}
}

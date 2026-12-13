using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Versioned adapter for the existing procedural AND baked mesh layouts.
/// Matches exact names and geometry; unknown future assets are left alone.</summary>
public sealed class NeonEnvironmentAdapter : MonoBehaviour
{
    private static readonly List<NeonEnvironmentProp> lamps=new List<NeonEnvironmentProp>();
    private static bool importedDone;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics(){ResetScene();}
    public static void ResetScene(){lamps.Clear();importedDone=false;NeonEnvironmentLampOutage.ResetScene();}
    public static void Process(Transform root)
    {
        if(root.GetComponent<NeonEnvironmentAdapter>()!=null)return;
        root.gameObject.AddComponent<NeonEnvironmentAdapter>();
        var filters=root.GetComponentsInChildren<MeshFilter>(true);
        var localLamps=new List<NeonEnvironmentProp>();
        foreach(var f in filters)
        {
            string n=f.name;
            if(n!="City streetlights"&&n!="Showcase signals and signs"&&n!="Workshop crossing signals"&&
               n!="Tree trunks"&&n!="Showcase facade frames and roof detail")continue;
            var b=NeonEnvironmentMeshBatch.Get(f); if(b==null){Debug.LogWarning("Environment adapter unreadable mesh: "+n);continue;}
            if(n=="City streetlights")
            {
                if(!b.ValidRange(16)) {Warn(n);continue;}
                for(int i=0;i<b.VertexCount;i+=16)
                {
                    Bounds bounds=b.Bounds(i,16);
                    if(!Size(bounds.size,new Vector3(.24f,5f,.24f)))continue;
                    var p=Create(root,b,i,16,NeonEnvironmentProp.Kind.Lamp,16);
                    localLamps.Add(p);
                }
            }
            else if(n=="Showcase signals and signs")
            {
                if(!b.ValidRange(96)){Warn(n);continue;}
                for(int i=0;i<b.VertexCount;i+=96)
                {
                    if(!Size(b.Bounds(i,24).size,new Vector3(.18f,4.8f,.18f))||
                       !Size(b.Bounds(i+48,24).size,new Vector3(.10f,4.4f,.10f))){Warn(n);continue;}
                    var p=Create(root,b,i,48,NeonEnvironmentProp.Kind.Signal,24);
                    AttachLenses(p,f.transform.parent,new[]{"Signal red lenses","Signal amber lenses","Signal green lenses"},i/96,24);
                    var sign=Create(root,b,i+48,48,NeonEnvironmentProp.Kind.Sign,24);
                    foreach(Transform sibling in f.transform.parent)
                        if(sibling.name=="Speed sign 30" && Horizontal(sibling.position,sign.transform.position)<.2f)
                        {sibling.SetParent(sign.transform,true);break;}
                }
            }
            else if(n=="Workshop crossing signals")
            {
                if(!b.ValidRange(72)){Warn(n);continue;}
                for(int i=0;i<b.VertexCount;i+=72)
                {
                    if(!Size(b.Bounds(i,24).size,new Vector3(.13f,4.3f,.13f))){Warn(n);continue;}
                    var p=Create(root,b,i,72,NeonEnvironmentProp.Kind.Signal,24);
                    AttachLenses(p,f.transform.parent,new[]{"Workshop signal red","Workshop signal amber","Workshop signal green"},i/72,48);
                }
            }
            else if(n=="Tree trunks")
            {
                if(!b.ValidRange(18)){Warn(n);continue;}
                for(int i=0;i<b.VertexCount;i+=18)
                {
                    Bounds bounds=b.Bounds(i,18);
                    if(bounds.size.y<2f||bounds.size.y>5f||bounds.size.x>1f||bounds.size.z>1f){Warn(n);continue;}
                    AddSolid(root,f.transform,bounds,"Fixed tree trunk");
                }
            }
            else
            {
                if(!b.ValidRange(24)){Warn(n);continue;}
                for(int i=0;i<b.VertexCount;i+=24)
                {
                    Bounds bounds=b.Bounds(i,24);
                    if(Size(bounds.size,new Vector3(.7f,1.4f,.7f)))
                        Create(root,b,i,24,NeonEnvironmentProp.Kind.Bin,24);
                    else if(Size(bounds.size,new Vector3(.32f,2.9f,.32f))||Size(bounds.size,new Vector3(.26f,3f,.26f))||Size(bounds.size,new Vector3(.30f,2.8f,.30f)))
                        b.TrackColliders(AddSolid(root,f.transform,bounds,"Fixed city tree"),i,24);
                }
            }
        }
        foreach(var f in filters)if(f.name=="Showcase streetlamp heads")
        {
            var b=NeonEnvironmentMeshBatch.Get(f);if(b==null||!b.ValidRange(24))continue;
            for(int i=0;i<b.VertexCount;i+=24)
            {
                Vector3 center=f.transform.TransformPoint(b.Bounds(i,24).center);
                foreach(var p in localLamps)if(Horizontal(p.transform.position,center)<.02f)
                {p.fragments.Add(new NeonEnvironmentMeshBatch.Fragment(b,i,24));break;}
            }
        }
    }
    private static void AttachLenses(NeonEnvironmentProp prop,Transform parent,string[] names,int index,int count)
    {
        foreach(string name in names)
        {
            Transform t=parent.Find(name);if(t==null)continue;
            var f=t.GetComponent<MeshFilter>();if(f==null)continue;
            var b=NeonEnvironmentMeshBatch.Get(f);
            if(b==null||!b.ValidRange(count)||index*count+count>b.VertexCount){Warn(name);continue;}
            prop.fragments.Add(new NeonEnvironmentMeshBatch.Fragment(b,index*count,count));
        }
    }
    private static bool Size(Vector3 a,Vector3 b)=>(a-b).sqrMagnitude<.0001f;
    private static float Horizontal(Vector3 a,Vector3 b)=>new Vector2(a.x-b.x,a.z-b.z).magnitude;
    private static void Warn(string n)=>Debug.LogWarning("Environment adapter skipped changed layout: "+n);
    private static string Id(NeonEnvironmentProp.Kind type,Vector3 p)=>
        string.Format(System.Globalization.CultureInfo.InvariantCulture,"env1/{0}/{1:F2}/{2:F2}/{3:F2}",type,p.x,p.y,p.z);
    private static NeonEnvironmentProp Create(Transform root,NeonEnvironmentMeshBatch batch,int first,int count,NeonEnvironmentProp.Kind kind,int colliderStride)
    {
        Bounds bounds=batch.Bounds(first,count);
        var go=new GameObject("Environment "+kind);
        go.transform.SetParent(root,false);
        go.transform.position=batch.transform.TransformPoint(new Vector3(bounds.center.x,bounds.min.y,bounds.center.z));
        for(int i=first;i<first+count;i+=colliderStride) AddBox(go.transform,batch.transform,batch.Bounds(i,colliderStride));
        var p=go.AddComponent<NeonEnvironmentProp>();
        p.Configure(kind,Id(kind,go.transform.position));
        p.fragments.Add(new NeonEnvironmentMeshBatch.Fragment(batch,first,count));
        batch.TrackColliders(go,first,count);
        return p;
    }
    private static void AddBox(Transform target,Transform source,Bounds bounds)
    {
        Matrix4x4 m=target.worldToLocalMatrix*source.localToWorldMatrix;
        var b=new Bounds(m.MultiplyPoint3x4(bounds.center),Vector3.zero);
        for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)for(int z=-1;z<=1;z+=2)
            b.Encapsulate(m.MultiplyPoint3x4(bounds.center+Vector3.Scale(bounds.extents,new Vector3(x,y,z))));
        var box=target.gameObject.AddComponent<BoxCollider>();box.center=b.center;box.size=b.size;
    }
    private static GameObject AddSolid(Transform root,Transform source,Bounds bounds,string name)
    {
        var go=new GameObject(name);go.transform.SetParent(root,false);
        AddBox(go.transform,source,bounds);
        go.AddComponent<NeonEnvironmentSolid>();
        return go;
    }
    /// <summary>City40/50 publishes this complete child after the chunk's initial scan.
    /// No dependency on the optional graphics assembly and no whole-world object search.</summary>
    public static bool ProcessPublicRealm(Transform chunk)
    {
        if(chunk.name!="Chunk 05-05")return false;
        Transform realm=chunk.Find("City 4.0 public realm");
        if(realm==null||realm.GetComponent<NeonEnvironmentAdapter>()!=null)return false;
        Transform garden=realm.Find("City40 pocket gardens");
        if(garden==null)return false;
        Transform metalObject=garden.Find("City40 seating frames and waste bins"),darkObject=garden.Find("City40 waste bin insets");
        // These two batches are finished last, after all trees and the plaza filter.
        if(metalObject==null||darkObject==null)return false;
        realm.gameObject.AddComponent<NeonEnvironmentAdapter>();
        int treeCount=0,binCount=0;
        foreach(var filter in garden.GetComponentsInChildren<MeshFilter>(true))
        {
            if(filter.name!="Tree trunk and connected twigs")continue;
            string owner=filter.transform.parent.name;
            if(!owner.StartsWith("City40 branching tree ",StringComparison.Ordinal)&&
               !owner.StartsWith("City50 upright hornbeam ",StringComparison.Ordinal)&&
               !owner.StartsWith("City50 spreading lime ",StringComparison.Ordinal))continue;
            var batch=NeonEnvironmentMeshBatch.Get(filter);
            bool valid=batch!=null&&batch.VertexCount>=192;
            for(int i=0;valid&&i<192;i+=48)
            {
                valid=batch.ValidFragment(i,48);
                if(valid)
                {
                    Bounds segment=batch.Bounds(i,48);
                    valid=segment.size.y>.3f&&segment.size.y<3f&&segment.size.x<1f&&segment.size.z<1f;
                }
            }
            if(!valid){Warn(filter.name);continue;}
            var solid=new GameObject("Fixed City40/50 trunk");solid.transform.SetParent(filter.transform.parent,false);
            // The first four 12-sided cylinders are the trunk; branches and leaves follow.
            for(int i=0;i<192;i+=48)AddBox(solid.transform,filter.transform,batch.Bounds(i,48));
            solid.AddComponent<NeonEnvironmentSolid>();treeCount++;
        }
        var metalFilter=metalObject.GetComponent<MeshFilter>();var darkFilter=darkObject.GetComponent<MeshFilter>();
        var metal=metalFilter==null?null:NeonEnvironmentMeshBatch.Get(metalFilter);
        var dark=darkFilter==null?null:NeonEnvironmentMeshBatch.Get(darkFilter);
        // Five benches (5*8*24 vertices), then three bins: shaft56 + rim144 + handles48 + lid24.
        bool binsValid=metal!=null&&dark!=null&&metal.VertexCount==1776&&dark.VertexCount==216;
        Vector2[] centers={new Vector2(43f,87f),new Vector2(69.5f,87f),new Vector2(44f,141.1f)};
        for(int i=0;binsValid&&i<3;i++)
        {
            binsValid=metal.ValidFragment(960+i*272,272)&&dark.ValidFragment(i*72,72);
            if(binsValid)
            {
                Bounds bounds=metal.Bounds(960+i*272,272);
                Vector3 center=metal.transform.TransformPoint(bounds.center);
                binsValid=Vector2.Distance(new Vector2(center.x,center.z),centers[i])<.03f&&
                    bounds.size.y>.9f&&bounds.size.y<1.02f&&bounds.size.x<.6f&&bounds.size.z<.6f;
            }
        }
        if(binsValid)for(int i=0;i<3;i++)
        {
            var prop=Create(garden,metal,960+i*272,272,NeonEnvironmentProp.Kind.Bin,272);
            prop.surface=NeonEnvironmentProp.Surface.Metal;
            prop.fragments.Add(new NeonEnvironmentMeshBatch.Fragment(dark,i*72,72));binCount++;
        }
        else Warn("City40 seating frames and waste bins");
        Debug.Log("ENVIRONMENT PUBLIC REALM: fixedTrees="+treeCount+"; movableBins="+binCount);
        return true;
    }
    public static void ProcessAuthored(Transform root)
    {
        if(root.GetComponent<NeonEnvironmentAdapter>()!=null)return;
        root.gameObject.AddComponent<NeonEnvironmentAdapter>();
        var children=new List<Transform>();
        foreach(Transform c in root)children.Add(c);
        foreach(var t in children)
        {
            if(t.name=="Roadside tree")
            {
                var trunk=t.Find("Trunk");
                if(trunk!=null&&trunk.GetComponent<Collider>()==null)
                {
                    var f=trunk.GetComponent<MeshFilter>();
                    if(f!=null&&f.sharedMesh!=null)AddSolid(t,trunk,f.sharedMesh.bounds,"Fixed authored trunk");
                }
            }
            if(t.name!="Streetlight pole")continue;
            var go=new GameObject("Environment authored Lamp");go.transform.SetParent(root,false);
            go.transform.position=new Vector3(t.position.x,0,t.position.z);
            foreach(var piece in children)
                if((piece.name=="Streetlight pole"||piece.name=="Streetlight arm"||piece.name=="Streetlight lamp")&&Mathf.Abs(piece.position.z-t.position.z)<.01f)
                {
                    piece.SetParent(go.transform,true);
                    foreach(var c in piece.GetComponents<Collider>())c.enabled=false;
                    var f=piece.GetComponent<MeshFilter>();
                    if(f!=null&&f.sharedMesh!=null)AddBox(go.transform,piece,f.sharedMesh.bounds);
                }
            var prop=go.AddComponent<NeonEnvironmentProp>();prop.Configure(NeonEnvironmentProp.Kind.Lamp,Id(NeonEnvironmentProp.Kind.Lamp,go.transform.position));
            lamps.Add(prop);prop.Broken+=LampFailed;
        }
    }
    public static void ProcessImportedLamps()
    {
        if(importedDone)return;
        var root=GameObject.Find("Workshop street night lighting");if(root==null)return;
        var targets=new List<Transform>();
        foreach(Transform t in root.transform)if(t.name.StartsWith("Poly Haven street lamp ",StringComparison.Ordinal))targets.Add(t);
        if(root.GetComponent<NeonEnvironmentLampOutage>()==null)root.AddComponent<NeonEnvironmentLampOutage>();
        if(targets.Count==0){importedDone=true;return;}
        foreach(var t in targets)
        {
            if(t.GetComponent<NeonEnvironmentProp>()!=null)continue;
            var r=t.GetComponentInChildren<MeshRenderer>();
            if(r==null)continue;
            Bounds world=r.bounds;
            var box=t.gameObject.AddComponent<BoxCollider>();
            // Narrow shaft collider with a separate head: the whole imported bounds would obstruct the street.
            Vector3 baseLocal=t.InverseTransformPoint(new Vector3(world.center.x,world.min.y,world.center.z));
            Vector3 size=t.InverseTransformVector(world.size);
            box.center=baseLocal+Vector3.up*size.y*.45f;box.size=new Vector3(.14f,size.y*.9f,.14f);
            var head=t.gameObject.AddComponent<BoxCollider>();head.center=baseLocal+Vector3.up*size.y*.94f;
            head.size=new Vector3(Mathf.Abs(size.x),size.y*.12f,Mathf.Abs(size.z));
            var p=t.gameObject.AddComponent<NeonEnvironmentProp>();p.Configure(NeonEnvironmentProp.Kind.Lamp,Id(NeonEnvironmentProp.Kind.Lamp,t.position));
            lamps.Add(p);p.Broken+=LampFailed;
        }
        importedDone=true;Physics.SyncTransforms();
        if(root.GetComponent<NeonEnvironmentLampOutage>()==null)root.AddComponent<NeonEnvironmentLampOutage>();
    }

    private readonly Dictionary<string,Mesh> ridgeCollisionMeshes=new Dictionary<string,Mesh>();
    public static void ProcessRidge(Transform root)
    {
        if(root.GetComponent<NeonEnvironmentAdapter>()!=null)return;
        var owner=root.gameObject.AddComponent<NeonEnvironmentAdapter>();
        foreach(Transform child in root)
        {
            if(child.name.StartsWith("Forest trunks ",StringComparison.Ordinal))
            {
                var filter=child.GetComponent<MeshFilter>();
                if(filter==null)continue;
                var batch=NeonEnvironmentMeshBatch.Get(filter);
                if(batch==null||!batch.ValidRange(12)){Warn(child.name);continue;}
                for(int i=0;i<batch.VertexCount;i+=12)
                {
                    Bounds b=batch.Bounds(i,12);
                    if(Mathf.Abs(b.size.x-.56f)<.01f&&b.size.y>3f&&b.size.y<7f)
                        AddSolid(root,child,b,"Fixed Ridge tree");
                }
            }
            if(!child.name.StartsWith("Ridge reference tree ",StringComparison.Ordinal))continue;
            var lod=child.GetComponent<LODGroup>();if(lod==null)continue;
            var levels=lod.GetLODs();if(levels.Length==0)continue;
            foreach(var renderer in levels[0].renderers)
            {
                if(renderer==null)continue;
                var filter=renderer.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)continue;
                Mesh source=filter.sharedMesh;var materials=renderer.sharedMaterials;
                for(int sub=0;sub<Mathf.Min(source.subMeshCount,materials.Length);sub++)
                {
                    if(materials[sub]==null)continue;
                    string name=materials[sub].name;
                    if(name!="pine_sapling_small_bark"&&name!="fir_sapling_medium_branches"&&name!="tree_small_02_trunk")continue;
                    string key=source.GetEntityId()+"/"+sub;
                    if(!owner.ridgeCollisionMeshes.TryGetValue(key,out var collision))
                    {
                        collision=WoodMesh(source,sub);
                        if(collision==null){Warn(name);continue;}
                        owner.ridgeCollisionMeshes.Add(key,collision);
                    }
                    var collider=filter.gameObject.AddComponent<MeshCollider>();
                    collider.sharedMesh=collision;
                    if(filter.GetComponent<NeonEnvironmentSolid>()==null)filter.gameObject.AddComponent<NeonEnvironmentSolid>();
                }
            }
        }
    }
    private static Mesh WoodMesh(Mesh source,int sub)
    {
        if(!source.isReadable||source.GetVertexAttributeFormat(UnityEngine.Rendering.VertexAttribute.Position)!=UnityEngine.Rendering.VertexAttributeFormat.Float32)return null;
        int[] original=source.GetTriangles(sub);
        var vertices=new List<Vector3>();var triangles=new int[original.Length];var map=new Dictionary<int,int>();
        // Read the interleaved source buffer without allocating all foliage vertices.
        using(var snapshot=Mesh.AcquireReadOnlyMeshData(source))
        {
            var data=snapshot[0];
            int stream=data.GetVertexAttributeStream(UnityEngine.Rendering.VertexAttribute.Position);
            int offset=data.GetVertexAttributeOffset(UnityEngine.Rendering.VertexAttribute.Position)/4;
            int stride=data.GetVertexBufferStride(stream)/4;
            var values=data.GetVertexData<float>(stream);
            for(int i=0;i<original.Length;i++)
            {
                int index=original[i];
                if(!map.TryGetValue(index,out int compact))
                {
                    compact=vertices.Count;map.Add(index,compact);
                    int start=index*stride+offset;
                    vertices.Add(new Vector3(values[start],values[start+1],values[start+2]));
                }
                triangles[i]=compact;
            }
        }
        var mesh=new Mesh {name="Environment solid wood "+source.name};
        mesh.SetVertices(vertices);mesh.triangles=triangles;mesh.RecalculateBounds();return mesh;
    }
    private void OnDestroy(){foreach(var mesh in ridgeCollisionMeshes.Values)if(mesh!=null)Destroy(mesh);}

    private static void LampFailed(NeonEnvironmentProp prop)
    {
        NeonEnvironmentLampOutage.DisableAt(prop.persistentId);
    }
}
/// <summary>Adapter for the existing six fixed night light pools. It changes only
/// a private mesh copy and the existing two pooled lights, after their LateUpdate.</summary>
[DefaultExecutionOrder(2000)]
public sealed class NeonEnvironmentLampOutage : MonoBehaviour
{
    private static readonly HashSet<float> failedZ=new HashSet<float>();
    private Mesh edited;private MeshFilter filter;private Light[] lights;
    private int applied;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics(){ResetScene();}
    public static void ResetScene(){failedZ.Clear();}
    public static void DisableAt(string id)
    {
        string[] parts=id.Split('/');
        if(parts.Length==5 && float.TryParse(parts[4],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out float z))failedZ.Add(z);
    }
    private void LateUpdate()
    {
        if(failedZ.Count==0)return;
        if(lights==null)lights=GetComponentsInChildren<Light>(true);
        foreach(var l in lights)if(l!=null&&failedZ.Contains(l.transform.position.z))l.enabled=false;
        if(applied==failedZ.Count)return;
        if(filter==null)
        {
            var t=transform.Find("Workshop street light pool illusion");
            if(t!=null)filter=t.GetComponent<MeshFilter>();
        }
        if(filter==null||filter.sharedMesh==null)return;
        if(edited==null){edited=Instantiate(filter.sharedMesh);filter.sharedMesh=edited;}
        Vector3[] v=edited.vertices;Color[] c=edited.colors;
        if(v.Length%120!=0||c.Length!=v.Length)return;
        for(int i=0;i<v.Length;i+=120)
            foreach(float z in failedZ)
                if(Mathf.Abs(v[i].z-z)<.02f) for(int j=i;j<i+120;j++)c[j].a=0;
        edited.colors=c;applied=failedZ.Count;
    }
    private void OnDestroy(){if(edited!=null)Destroy(edited);}
}



public sealed class NeonEnvironmentSolid : MonoBehaviour
{
    public NeonEnvironmentProp.Surface surface=NeonEnvironmentProp.Surface.Wood;
}




using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Keeps intact props batched; only released triangles get independent renderers.
/// Original imported/generated mesh ownership is never changed.</summary>
public sealed class NeonEnvironmentMeshBatch : MonoBehaviour
{
    public struct Fragment
    {
        public NeonEnvironmentMeshBatch batch;
        public int first, count;
        public Fragment(NeonEnvironmentMeshBatch b,int f,int c) { batch=b;first=f;count=c; }
    }
    private MeshFilter filter;
    private Mesh original, edited, observed;
    private Vector3[] vertices,normals;
    private Vector4[] tangents;
    private Vector2[] uv;
    private Color[] colors;
    private int[][] indices;
    private bool[] removed;
    private bool[] visible;
    private bool compatible=true;
    private sealed class Binding
    {
        public int first,count;
        public Collider[] shapes;
        public bool[] enabled;
    }
    private readonly List<Binding> bindings=new List<Binding>();
    private static readonly List<NeonEnvironmentMeshBatch> externalBatches=new List<NeonEnvironmentMeshBatch>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics(){externalBatches.Clear();}
    public Material[] Materials { get; private set; }
    public ShadowCastingMode Shadows { get; private set; }
    public MaterialPropertyBlock Properties { get; private set; }
    public int VertexCount => vertices.Length;
    public static NeonEnvironmentMeshBatch Get(MeshFilter source)
    {
        var b=source.GetComponent<NeonEnvironmentMeshBatch>();
        if(b!=null) return b;
        if(source.sharedMesh==null || !source.sharedMesh.isReadable) return null;
        b=source.gameObject.AddComponent<NeonEnvironmentMeshBatch>();
        b.filter=source; b.original=b.observed=source.sharedMesh;
        b.vertices=b.original.vertices; b.normals=b.original.normals; b.tangents=b.original.tangents;
        b.uv=b.original.uv; b.colors=b.original.colors;
        b.indices=new int[b.original.subMeshCount][];
        for(int s=0;s<b.indices.Length;s++) b.indices[s]=b.original.GetTriangles(s);
        b.removed=new bool[b.vertices.Length];
        b.visible=new bool[b.vertices.Length];b.UpdateVisibility();
        // This one known batch is also filtered by the optional City50 plaza owner.
        if(source.name=="Showcase facade frames and roof detail")externalBatches.Add(b);
        var r=source.GetComponent<MeshRenderer>();
        b.Materials=r.sharedMaterials;b.Shadows=r.shadowCastingMode;
        b.Properties=new MaterialPropertyBlock();r.GetPropertyBlock(b.Properties);
        return b;
    }
    public void TrackColliders(GameObject owner,int first,int count)
    {
        var shapes=owner.GetComponents<Collider>();var enabled=new bool[shapes.Length];
        for(int i=0;i<shapes.Length;i++)enabled[i]=shapes[i].enabled;
        bindings.Add(new Binding{first=first,count=count,shapes=shapes,enabled=enabled});
        UpdateBindings();
    }
    public static bool RefreshExternalMeshes()
    {
        bool changed=false;
        for(int i=externalBatches.Count-1;i>=0;i--)
            if(externalBatches[i]==null)externalBatches.RemoveAt(i);
            else changed|=externalBatches[i].Synchronize();
        return changed;
    }
    private static bool City50Private(Mesh mesh)=>mesh!=null&&
        mesh.name.EndsWith(" City50 selected complete plaza props omitted",System.StringComparison.Ordinal);
    private bool Synchronize()
    {
        Mesh current=filter!=null?filter.sharedMesh:null;
        if(current==observed)return false;
        observed=current;compatible=current!=null&&current.isReadable&&current.vertexCount==vertices.Length&&current.subMeshCount==indices.Length;
        if(compatible)
        {
            Vector3[] check=current.vertices;
            for(int i=0;i<check.Length;i++)if(check[i]!=vertices[i]){compatible=false;break;}
        }
        if(!compatible)
        {
            System.Array.Clear(visible,0,visible.Length);UpdateBindings();
            Debug.LogWarning("Environment physics left unsupported replacement mesh untouched: "+name);
            return true;
        }
        for(int s=0;s<indices.Length;s++)indices[s]=current.GetTriangles(s);
        // A visual owner may restore its predecessor when its root unloads.
        // Reapply only our released pieces while preserving its current omissions.
        bool needsMask=false;
        foreach(var sub in indices)foreach(int index in sub)if(removed[index]){needsMask=true;break;}
        if(needsMask)WriteRetained();
        UpdateVisibility();UpdateBindings();return true;
    }
    private void UpdateVisibility()
    {
        System.Array.Clear(visible,0,visible.Length);
        foreach(var sub in indices)foreach(int index in sub)if(!removed[index])visible[index]=true;
    }
    private bool Visible(int first,int count)
    {
        if(!compatible)return false;
        for(int i=first;i<first+count;i++)if(visible[i])return true;
        return false;
    }
    private void UpdateBindings()
    {
        foreach(var binding in bindings)
        {
            // Released debris owns its collider independently of the emptied source range.
            if(removed[binding.first])continue;
            bool show=Visible(binding.first,binding.count);
            for(int i=0;i<binding.shapes.Length;i++)if(binding.shapes[i]!=null)
                binding.shapes[i].enabled=binding.enabled[i]&&show;
        }
    }
    private Mesh Writable()
    {
        Mesh current=filter.sharedMesh;
        // City50 explicitly owns this private runtime clone and restores its predecessor
        // only while the clone stays assigned. Subtract our triangles in that clone;
        // never mutate its predecessor, a generated original, or an imported asset.
        if(City50Private(current))return current;
        if(edited==null){edited=Instantiate(current);edited.name=current.name+" (environment instance)";}
        filter.sharedMesh=edited;observed=edited;return edited;
    }
    private void WriteRetained()
    {
        Mesh target=Writable();
        for(int s=0;s<indices.Length;s++)
        {
            var retained=new List<int>();var sub=indices[s];
            for(int i=0;i<sub.Length;i+=3)
                if(!removed[sub[i]]&&!removed[sub[i+1]]&&!removed[sub[i+2]])
                {retained.Add(sub[i]);retained.Add(sub[i+1]);retained.Add(sub[i+2]);}
            target.SetTriangles(retained,s);
        }
    }
    public Bounds Bounds(int first,int count)
    {
        var b=new Bounds(vertices[first],Vector3.zero);
        for(int i=first+1;i<first+count;i++) b.Encapsulate(vertices[i]);
        return b;
    }
    public bool ValidRange(int stride)
    {
        if(stride<=0 || vertices.Length%stride!=0) return false;
        foreach(var sub in indices)
            for(int i=0;i<sub.Length;i+=3)
                if(sub[i]/stride!=sub[i+1]/stride || sub[i]/stride!=sub[i+2]/stride) return false;
        return true;
    }
    public bool ValidFragment(int first,int count)
    {
        if(first<0||count<=0||first+count>vertices.Length)return false;
        bool found=false;
        foreach(var sub in indices)for(int i=0;i<sub.Length;i+=3)
        {
            bool a=sub[i]>=first&&sub[i]<first+count,b=sub[i+1]>=first&&sub[i+1]<first+count,c=sub[i+2]>=first&&sub[i+2]<first+count;
            if(a||b||c){if(!a||!b||!c)return false;found=true;}
        }
        return found;
    }
    public Mesh Extract(int first,int count,Transform destination)
    {
        Synchronize();
        if(first<0 || count<=0 || first+count>vertices.Length || removed[first] || !Visible(first,count)) return null;
        var mesh=new Mesh { name="Released "+name, indexFormat=count>65535?IndexFormat.UInt32:IndexFormat.UInt16 };
        var v=new Vector3[count];var n=new Vector3[count];var t=new Vector4[count];
        var u=new Vector2[count];var c=new Color[count];
        Matrix4x4 matrix=destination.worldToLocalMatrix*transform.localToWorldMatrix;
        Matrix4x4 normalMatrix=matrix.inverse.transpose;
        for(int i=0;i<count;i++)
        {
            int k=first+i;v[i]=matrix.MultiplyPoint3x4(vertices[k]);
            if(normals.Length==vertices.Length) n[i]=normalMatrix.MultiplyVector(normals[k]).normalized;
            if(tangents.Length==vertices.Length)
            {
                var tangent=matrix.MultiplyVector(new Vector3(tangents[k].x,tangents[k].y,tangents[k].z)).normalized;
                t[i]=new Vector4(tangent.x,tangent.y,tangent.z,tangents[k].w);
            }
            if(uv.Length==vertices.Length)u[i]=uv[k];
            if(colors.Length==vertices.Length)c[i]=colors[k];
            removed[k]=true;
        }
        mesh.vertices=v;
        if(normals.Length==vertices.Length)mesh.normals=n;
        if(tangents.Length==vertices.Length)mesh.tangents=t;
        if(uv.Length==vertices.Length)mesh.uv=u;
        if(colors.Length==vertices.Length)mesh.colors=c;
        mesh.subMeshCount=indices.Length;
        Mesh target=Writable();
        for(int s=0;s<indices.Length;s++)
        {
            var released=new List<int>();var retained=new List<int>();
            var sub=indices[s];
            for(int i=0;i<sub.Length;i+=3)
            {
                int a=sub[i],b=sub[i+1],d=sub[i+2];
                if(a>=first&&a<first+count&&b>=first&&b<first+count&&d>=first&&d<first+count)
                {released.Add(a-first);released.Add(b-first);released.Add(d-first);}
                if(!removed[a]&&!removed[b]&&!removed[d])
                {retained.Add(a);retained.Add(b);retained.Add(d);}
            }
            mesh.SetTriangles(released,s); target.SetTriangles(retained,s);
        }
        if(normals.Length!=vertices.Length)mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        UpdateVisibility();
        return mesh;
    }
    private void OnDestroy() { externalBatches.Remove(this);if(edited!=null)Destroy(edited); }
}


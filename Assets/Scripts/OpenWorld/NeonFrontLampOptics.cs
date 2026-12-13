using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

// Instance-owned front-lamp materials. Glass is split by original triangles:
// windows, rear lenses and imported assets keep their original assignments.
public sealed class NeonFrontLampOptics : IDisposable
{
    sealed class GlassSlot
    {
        public MeshFilter filter;
        public Renderer renderer;
        public Mesh original, copy;
        public Material[] materials;
    }
    readonly List<GlassSlot> slots = new List<GlassSlot>();
    readonly List<Material> materials = new List<Material>();
    readonly List<Texture2D> textures = new List<Texture2D>();
    public Material Running { get; private set; }
    public Material Low { get; private set; }
    public Material High { get; private set; }

    public NeonFrontLampOptics(Transform chassis, Transform model, bool e92)
    {
        Material cluster=null, refracted=null;
        foreach(var r in model.GetComponentsInChildren<Renderer>())
        {
            if(!r.enabled)continue;
            foreach(var m in r.sharedMaterials)
            {
                if(m==null)continue;
                string n=m.name.ToLowerInvariant();
                if(n==(e92?"ligth":"lights"))cluster=m;
                if(n=="light_r")refracted=m;
            }
        }
        Running=Make(e92?null:cluster, new Color(.96f,.98f,1f),e92?1.2f:1.5f,"Front running optics");
        Low=Make(cluster,new Color(.96f,.98f,1f),2.4f,"Front low optics");
        High=Make(e92?refracted:cluster,new Color(.96f,.98f,1f),4.0f,"Front high optics");
        // The unlit source texture contains photographed dark reflections. It
        // remains the base colour, but cannot act as a useful emission mask.
        // A soft radial mask stays on the measured UV island of each lens.
        Low.SetTexture("_EmissionMap",LensMask(e92?new Vector2(.919f,.658f):new Vector2(.848f,.461f),
            e92?new Vector2(.064f,.053f):new Vector2(.134f,.132f)));
        High.SetTexture("_EmissionMap",e92?LensMask(new Vector2(.264f,.745f),new Vector2(.139f,.141f)):Low.GetTexture("_EmissionMap"));
        var template=Resources.Load<Material>("E92GtsLampLens");
        if(template==null)return;
        var clear=new Material(template){name="Front lamp clear glass"};materials.Add(clear);
        clear.SetColor("_BaseColor",new Color(.78f,.86f,.92f,.035f));
        clear.SetColor("_SpecColor",new Color(.055f,.055f,.055f,1));
        clear.SetFloat("_Smoothness",.75f);
        foreach(var f in model.GetComponentsInChildren<MeshFilter>())
        {
            var r=f.GetComponent<Renderer>();var mesh=f.sharedMesh;
            if(r==null||!r.enabled||mesh==null||!mesh.isReadable)continue;
            var source=r.sharedMaterials;var parts=new List<int[]>();var front=new List<int>();
            Vector3[] vertices=mesh.vertices;
            var matrix=chassis.worldToLocalMatrix*f.transform.localToWorldMatrix;
            for(int sub=0;sub<mesh.subMeshCount;sub++)
            {
                var indices=mesh.GetTriangles(sub);
                if(sub>=source.Length||source[sub]==null||
                    source[sub].name.ToLowerInvariant()!=(e92?"glass_light":"glass"))
                {parts.Add(indices);continue;}
                var keep=new List<int>();
                for(int i=0;i+2<indices.Length;i+=3)
                {
                    Vector3 center=matrix.MultiplyPoint3x4((vertices[indices[i]]+vertices[indices[i+1]]+vertices[indices[i+2]])/3f);
                    bool lamp=center.z>1.5f&&center.z<2.3f&&Mathf.Abs(center.x)>.4f&&Mathf.Abs(center.x)<.95f&&center.y>-.38f&&center.y<.15f;
                    var target=lamp?front:keep;target.Add(indices[i]);target.Add(indices[i+1]);target.Add(indices[i+2]);
                }
                parts.Add(keep.ToArray());
            }
            if(front.Count==0)continue;
            var copy=Object.Instantiate(mesh);copy.name=mesh.name+" front glass split";
            copy.subMeshCount=parts.Count+1;
            for(int s=0;s<parts.Count;s++)copy.SetTriangles(parts[s],s);
            copy.SetTriangles(front,parts.Count);
            var installed=new Material[parts.Count+1];Array.Copy(source,installed,Math.Min(source.Length,parts.Count));installed[parts.Count]=clear;
            slots.Add(new GlassSlot{filter=f,renderer=r,original=mesh,copy=copy,materials=source});
            f.sharedMesh=copy;r.sharedMaterials=installed;
        }
    }
    Material Make(Material source,Color color,float emission,string name)
    {
        var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=name};materials.Add(m);
        m.SetColor("_BaseColor",color);m.SetFloat("_Metallic",0f);m.SetFloat("_Smoothness",.48f);m.SetFloat("_Cull",0f);
        Texture texture=source!=null&&source.HasProperty("baseColorTexture")?source.GetTexture("baseColorTexture"):null;
        if(texture!=null){m.SetTexture("_BaseMap",texture);m.SetTexture("_EmissionMap",texture);}
        m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",color*emission);
        return m;
    }
    Texture2D LensMask(Vector2 center,Vector2 radius)
    {
        const int size=512;
        var texture=new Texture2D(size,size,TextureFormat.RGBA32,false,true){name="Optical lens emission falloff",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
        var pixels=new Color32[size*size];
        for(int y=0;y<size;y++)for(int x=0;x<size;x++)
        {
            Vector2 p=new Vector2(((x+.5f)/size-center.x)/radius.x,((y+.5f)/size-center.y)/radius.y);
            float r=p.magnitude;
            float value=Mathf.Exp(-r*r*1.65f)*Mathf.SmoothStep(0f,1f,Mathf.Clamp01((1.03f-r)/.22f));
            byte b=(byte)Mathf.RoundToInt(255f*value);pixels[y*size+x]=new Color32(b,b,b,255);
        }
        texture.SetPixels32(pixels);texture.Apply(false,true);textures.Add(texture);return texture;
    }
    public void Dispose()
    {
        foreach(var slot in slots)
        {
            if(slot.filter!=null&&slot.filter.sharedMesh==slot.copy)
            {
                slot.filter.sharedMesh=slot.original;
                if(slot.renderer!=null)slot.renderer.sharedMaterials=slot.materials;
            }
            if(slot.copy!=null)Object.Destroy(slot.copy);
        }
        slots.Clear();
        foreach(var m in materials)if(m!=null)Object.Destroy(m);
        materials.Clear();
        foreach(var texture in textures)if(texture!=null)Object.Destroy(texture);
        textures.Clear();
    }
}

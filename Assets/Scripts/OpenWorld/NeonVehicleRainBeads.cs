using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Sparse, surface-attached water beads. The original paint/glass materials remain intact.
public sealed class NeonVehicleRainBeads : MonoBehaviour
{
    sealed class Patch
    {
        public MeshFilter filter;
        public Renderer source, droplets;
        public Mesh mesh;
        public Vector3[] vertices, normals;
        public Matrix4x4 toCar;
        public Matrix4x4 normalToCar;
        public readonly List<int> triangles = new List<int>();
        public readonly List<float> areas = new List<float>();
        public readonly List<bool> glass = new List<bool>();
        public float area;
    }
    readonly List<Patch> patches = new List<Patch>();
    readonly List<Renderer> wetPaint = new List<Renderer>();
    static readonly int PaintWater = Shader.PropertyToID("_PaintWater");
    MaterialPropertyBlock paintBlock;
    float appliedPaintWater;
    Material water;
    Transform chassis;
    float wetness, nextRoofCheck;
    bool sheltered;
    public int BeadCount { get; private set; }
    public int BodyBeadCount { get; private set; }
    public int GlassBeadCount { get; private set; }
    public int SurfaceCount => patches.Count;
    public float WaterAmount => wetness;
    public void Configure(Transform model, Transform reference, string id, float heightOffset)
    {
        Clear(); chassis = reference;
        if (model == null) return;
        var shader = Resources.Load<Shader>("Weather/VehicleBeads");
        if (shader == null) { Debug.LogError("Exterior water bead shader missing"); return; }
        water = new Material(shader) { name = "Surface attached clear water beads" };
        float total = 0;
        foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
        {
            Mesh mesh = filter.sharedMesh; var renderer = filter.GetComponent<Renderer>();
            if (mesh == null || !mesh.isReadable || renderer == null || !renderer.gameObject.activeInHierarchy || filter.name.StartsWith("Exterior water beads")) continue;
            var materials = renderer.sharedMaterials;
            if (id == "bmw_m4_f82")
                foreach (var material in materials)
                    if (material != null && material.name.StartsWith("carpaint", StringComparison.OrdinalIgnoreCase))
                    { wetPaint.Add(renderer); break; }
            bool eligible = false;
            for (int sub = 0; sub < materials.Length; sub++) if (Eligible(materials[sub],renderer.name,id)) { eligible=true; break; }
            if (!eligible) continue;
            var patch = new Patch { filter=filter, source=renderer, vertices=mesh.vertices, normals=mesh.normals,
                toCar=reference.worldToLocalMatrix*filter.transform.localToWorldMatrix };
            patch.normalToCar=patch.toCar.inverse.transpose;
            for (int sub=0; sub<mesh.subMeshCount&&sub<materials.Length; sub++)
            {
                if (!Eligible(materials[sub],renderer.name,id)) continue;
                int[] indices=mesh.GetTriangles(sub);
                bool glass=materials[sub].name.ToLowerInvariant().Contains("glass")||materials[sub].name.ToLowerInvariant().Contains("window");
                for(int i=0;i+2<indices.Length;i+=3)
                {
                    Vector3 a=patch.toCar.MultiplyPoint3x4(patch.vertices[indices[i]]), b=patch.toCar.MultiplyPoint3x4(patch.vertices[indices[i+1]]), c=patch.toCar.MultiplyPoint3x4(patch.vertices[indices[i+2]]);
                    Vector3 cross=Vector3.Cross(b-a,c-a), mid=(a+b+c)/3, normal=cross.normalized;
                    if (patch.normals.Length==patch.vertices.Length) normal=patch.normalToCar.MultiplyVector(patch.normals[indices[i]]).normalized;
                    if(mid.y<heightOffset-.46f || Vector3.Dot(normal,mid-new Vector3(0,heightOffset-.30f,-.1f))<-.05f) continue;
                    // The front windscreen has its own wiper-coupled water simulation.
                    if(glass && mid.z>.12f && Mathf.Abs(normal.x)<.65f && Mathf.Abs(normal.y)>.15f && normal.y*normal.z>0) continue;
                    float area=cross.magnitude*.5f; if(area<.000001f)continue;
                    patch.area+=area;patch.areas.Add(patch.area);
                    patch.glass.Add(glass);
                    patch.triangles.Add(indices[i]);patch.triangles.Add(indices[i+1]);patch.triangles.Add(indices[i+2]);
                }
            }
            if(patch.area>.001f){patches.Add(patch);total+=patch.area;}
        }
        int budget=GetComponent<PrototypeCarController>()!=null?(NeonGraphicsQuality.IsIntegratedIntel?8000:14000):1800;
        var random=new System.Random(8042026);
        foreach(var patch in patches)
        {
            int count=Mathf.Clamp(Mathf.RoundToInt(budget*patch.area/Mathf.Max(.001f,total)),1,budget);
            Build(patch,count,random);BeadCount+=count;
            // Release the imported CPU copies; the droplets retain only their small new mesh.
            patch.vertices=null;patch.normals=null;patch.triangles.Clear();patch.areas.Clear();patch.glass.Clear();
        }
        sheltered=NeonWeatherSystem.Instance==null||NeonWeatherSystem.Instance.HasRoof(reference.position+Vector3.up*(heightOffset+.75f),reference);
        wetness=sheltered?0:Mathf.Max(NeonWeatherSystem.Wetness*.8f,NeonWeatherSettings.RainAmount*.35f);
        nextRoofCheck=Time.time+.4f;
    }
    static bool Eligible(Material material,string mesh,string id)
    {
        if(material==null)return false;
        string name=material.name.ToLowerInvariant(), part=mesh.ToLowerInvariant();
        if(id=="bugatti_chiron"&&name.StartsWith("chiron "))name=name.Substring(7);
        if(part.Contains("interior")||part.Contains("cockpit")||part.Contains("dashboard"))return false;
        if(name.Contains("light")||name.Contains("lamp")||name.Contains("seat")||name.Contains("rim")||name.Contains("wheel")||name.Contains("interior")||name.Contains("mirror"))return false;
        return name.Contains("paint")||name.Contains("glass")||name.Contains("window")||name.StartsWith("skin_0")||
            id=="nissan_skyline_rb26"&&(part=="main_main_0"||part=="door_l_main_0"||part=="door_r_main_0")||
            id=="c63_coupe"&&name.StartsWith("c63mat_amg_c63_base_004")||
            id=="porsche_911_gt2_rs"&&name.StartsWith("coloured")||
            id=="bugatti_chiron"&&(name.StartsWith("primary")||name.StartsWith("secondary")||name.StartsWith("chassis_ok")||name.StartsWith("bump_rear_ok"));
    }
    void Build(Patch patch,int count,System.Random random)
    {
        var positions=new Vector3[count*4];var normals=new Vector3[count*4];var uv=new Vector2[count*4];var variation=new Vector3[count*4];var indices=new int[count*6];
        Matrix4x4 fromCar=patch.toCar.inverse;
        for(int n=0;n<count;n++)
        {
            float choice=(float)random.NextDouble()*patch.area;
            int tri=patch.areas.BinarySearch(choice);if(tri<0)tri=~tri;tri=Mathf.Min(tri,patch.areas.Count-1);
            if(patch.glass[tri])GlassBeadCount++;else BodyBeadCount++;
            int ia=patch.triangles[tri*3],ib=patch.triangles[tri*3+1],ic=patch.triangles[tri*3+2];
            float r=Mathf.Sqrt((float)random.NextDouble()),s=(float)random.NextDouble();
            Vector3 weights=new Vector3(1-r,r*(1-s),r*s);
            Vector3 point=patch.vertices[ia]*weights.x+patch.vertices[ib]*weights.y+patch.vertices[ic]*weights.z;
            Vector3 localNormal=patch.normals.Length==patch.vertices.Length?(patch.normals[ia]*weights.x+patch.normals[ib]*weights.y+patch.normals[ic]*weights.z).normalized:
                Vector3.Cross(patch.vertices[ib]-patch.vertices[ia],patch.vertices[ic]-patch.vertices[ia]).normalized;
            Vector3 normal=patch.normalToCar.MultiplyVector(localNormal).normalized;
            Vector3 tangent=Vector3.Cross(Vector3.down,normal).normalized;
            if(tangent.sqrMagnitude<.5f)tangent=Vector3.right;
            Vector3 down=Vector3.Cross(normal,tangent).normalized;
            // Fahrzeuge 03.12.2026: 2.8-7.5 mm instead of 1.8-4.6 mm; the small beads were below one pixel
            // from the chase camera, so rain on the car could hardly be seen.
            float seed=(float)random.NextDouble(), radius=Mathf.Lerp(.0028f,.0075f,seed*seed);
            float stretch=seed>.90f?Mathf.Lerp(1.8f,4.8f,(seed-.90f)*10):1.15f;
            Vector3 p=patch.toCar.MultiplyPoint3x4(point)+normal*.0012f;
            Vector3 tx=tangent*radius,ty=down*radius*stretch;
            int v=n*4,t=n*6;
            positions[v]=fromCar.MultiplyPoint3x4(p-tx-ty);positions[v+1]=fromCar.MultiplyPoint3x4(p+tx-ty);
            positions[v+2]=fromCar.MultiplyPoint3x4(p+tx+ty);positions[v+3]=fromCar.MultiplyPoint3x4(p-tx+ty);
            uv[v]=new Vector2(0,0);uv[v+1]=new Vector2(1,0);uv[v+2]=new Vector2(1,1);uv[v+3]=new Vector2(0,1);
            for(int j=0;j<4;j++){normals[v+j]=localNormal;variation[v+j]=new Vector3(seed,stretch,patch.glass[tri]?1:0);}
            indices[t]=v;indices[t+1]=v+1;indices[t+2]=v+2;indices[t+3]=v;indices[t+4]=v+2;indices[t+5]=v+3;
        }
        patch.mesh=new Mesh{name="Exterior water beads · surface attached"};
        if(positions.Length>65535)patch.mesh.indexFormat=IndexFormat.UInt32;
        patch.mesh.vertices=positions;patch.mesh.normals=normals;patch.mesh.uv=uv;patch.mesh.SetUVs(1,variation);patch.mesh.triangles=indices;patch.mesh.RecalculateBounds();
        var go=new GameObject("Exterior water beads · "+patch.filter.name);go.transform.SetParent(patch.filter.transform,false);
        go.AddComponent<MeshFilter>().sharedMesh=patch.mesh;
        var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=water;renderer.shadowCastingMode=ShadowCastingMode.Off;
        patch.droplets=renderer;
    }
    void LateUpdate()
    {
        if(water==null||chassis==null)return;
        if(Time.time>=nextRoofCheck)
        {nextRoofCheck=Time.time+.5f;sheltered=NeonWeatherSystem.Instance==null||NeonWeatherSystem.Instance.HasRoof(chassis.position+Vector3.up*.85f,chassis);}
        float rain=sheltered?0:NeonWeatherSettings.RainAmount;
        wetness=Mathf.MoveTowards(wetness,rain>0?Mathf.Lerp(.3f,1,rain):0,Time.deltaTime*(rain>0?.22f:.014f));
        float film = Mathf.Round(wetness * 24) / 24f;
        if (wetPaint.Count > 0 && film != appliedPaintWater) SetPaintWater(film);
        var camera=Camera.main;float distance=camera!=null?(camera.transform.position-chassis.position).sqrMagnitude:10000;
        bool visible=wetness>.025f&&distance<22*22;
        water.SetFloat("_WaterAmount",wetness);water.SetFloat("_Rain",rain);
        foreach(var patch in patches)if(patch.droplets!=null)patch.droplets.enabled=visible&&patch.source!=null&&patch.source.enabled&&!patch.source.forceRenderingOff;
    }
    void SetPaintWater(float film)
    {
        appliedPaintWater = film;
        paintBlock ??= new MaterialPropertyBlock();
        foreach (var renderer in wetPaint)
        {
            if (renderer == null) continue;
            renderer.GetPropertyBlock(paintBlock);
            paintBlock.SetFloat(PaintWater, film);
            renderer.SetPropertyBlock(paintBlock);
        }
    }
    void Clear()
    {
        if (appliedPaintWater != 0) SetPaintWater(0);
        wetPaint.Clear();
        foreach(var patch in patches)
        {if(patch.droplets!=null)Destroy(patch.droplets.gameObject);if(patch.mesh!=null)Destroy(patch.mesh);}
        patches.Clear();BeadCount=BodyBeadCount=GlassBeadCount=0;if(water!=null)Destroy(water);
    }
    void OnDestroy()=>Clear();
}

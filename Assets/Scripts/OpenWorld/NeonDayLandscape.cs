using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// The exterior sun owns these render-only resources. None of the meshes are
// registered for physics, navigation, AI, or map generation.
public sealed class NeonDayLandscape : MonoBehaviour
{
    const string Folder = "NeonLandscape/Day/";
    static readonly Dictionary<Material, Material> dayPatches = new();
    static readonly List<(Renderer renderer, Material original, Material day)> patches = new();
    static readonly HashSet<string> organic = new() { "grass_path_3", "forest_ground_04", "forest_leaves_03", "rocky_gravel", "gravel_floor_02" };
    static Mesh middleGrass, farGrass;
    static readonly Dictionary<Material,Material> warmSurfaces=new();
    static ShaderVariantCollection warmSky;
    internal static void WarmSurfaces(Action<Material,Mesh,int,bool> add, Material lawn, Mesh ground)
    {
        // The loading camera can start at night. Explicit material keywords submit
        // the daytime programs with the same vertex layouts as the streamed world.
        Material Day(Material source)
        {
            if(warmSurfaces.TryGetValue(source,out var existing) && existing)return existing;
            var copy=new Material(source){hideFlags=HideFlags.HideAndDontSave};
            copy.EnableKeyword("NEON_LOCAL_DAY");
            warmSurfaces[source]=copy;
            return copy;
        }
        var grass=Day(lawn);
        add(grass,GrassTuft(false),0,true);
        add(grass,GrassTuft(true),0,true);
        var soil=Day(NeonLandscapeSurface.Ground);
        add(soil,ground,0,false);
        if(warmSky)return;
        var sky=Resources.Load<Shader>("NeonGraphics/PanoramicSeamless");
        warmSky=new ShaderVariantCollection{hideFlags=HideFlags.HideAndDontSave};
        warmSky.Add(new ShaderVariantCollection.ShaderVariant(sky,PassType.Normal));
        warmSky.Add(new ShaderVariantCollection.ShaderVariant(sky,PassType.Normal,"NEON_LOCAL_DAY"));
        warmSky.WarmUp();
    }
    static readonly List<(LODGroup group,LOD[] original,LOD[] day)> forestLods=new();
    internal static void RegisterForestLod(LODGroup group,LOD[] original)=>RegisterDayLod(group,original,null,true);
    // Daylight levels of a tree. Forest trees switch earlier; every tree may bring one
    // shadow stand-in per level. The authored array stays untouched for the night.
    internal static void RegisterDayLod(LODGroup group,LOD[] original,Renderer[] casters,bool forest)
    {
        bool distances=forest && original.Length>=3,changed=distances;
        var day=(LOD[])original.Clone();
        if(distances)
        {
            // Spend the full tree mesh on silhouettes spanning a substantial part of
            // the frame. Preserve the last silhouette and its authored cull distance.
            day[0].screenRelativeTransitionHeight=Mathf.Min(.84f,Mathf.Max(.58f,original[0].screenRelativeTransitionHeight*1.45f));
            day[1].screenRelativeTransitionHeight=Mathf.Min(day[0].screenRelativeTransitionHeight-.04f,
                Mathf.Max(.22f,original[1].screenRelativeTransitionHeight*1.65f));
        }
        if(casters!=null)
            for(int i=0;i<day.Length && i<casters.Length;i++)
            {
                if(!casters[i])continue;
                var members=new Renderer[day[i].renderers.Length+1];
                day[i].renderers.CopyTo(members,0);
                members[members.Length-1]=casters[i];
                day[i].renderers=members;
                changed=true;
            }
        if(!changed)return;
        forestLods.Add((group,original,day));
        if(!NeonCityLighting.NightActive)group.SetLODs(day);
    }

    // Both tufts fit inside the accepted native lawn footprint. Each blade is
    // individually tapered. At a grazing angle the eye sees separate tips instead
    // of the three intersecting rectangles in the photographic canopy impostor.
    internal static Mesh GrassTuft(bool distant)
    {
        ref Mesh cached=ref (distant?ref farGrass:ref middleGrass);
        if(!cached) cached=CreateGrassTuft(distant);
        return cached;
    }
    static Mesh CreateGrassTuft(bool distant)
    {
        int count=distant?12:21;
        var positions=new List<Vector3>();
        var normals=new List<Vector3>();
        var colours=new List<Color32>();
        var uvs=new List<Vector2>();
        var tangents=new List<Vector4>();
        var triangles=new List<int>();
        var rng=new System.Random(distant?401:397);
        float Next()=> (float)rng.NextDouble();
        void Vertex(Vector3 p,Vector3 n,Color32 colour,Vector2 uv)
        {
            positions.Add(p); normals.Add(n); colours.Add(colour); uvs.Add(uv);
            tangents.Add(new Vector4(1,0,0,1));
        }
        for(int i=0;i<count;i++)
        {
            float phi=i*2.399963f+Next()*.26f,reach=.315f*Mathf.Sqrt((i+Next())/count);
            var root=new Vector3(Mathf.Cos(phi)*reach,0,Mathf.Sin(phi)*reach);
            float turn=Next()*Mathf.PI*2;
            var facing=new Vector3(Mathf.Sin(turn),0,Mathf.Cos(turn));
            var side=Vector3.Cross(Vector3.up,facing);
            float h=Mathf.Lerp(.11f,.24f,Next()),w=Mathf.Lerp(.015f,.027f,Next())*(distant?1.35f:1);
            var tip=root+Vector3.up*h+facing*(.025f+.076f*Next());
            var n=(Vector3.up*.79f+facing*.36f).normalized;
            byte green=(byte)Mathf.Lerp(77,134,Next());
            var blade=new Color32((byte)(green*.76f),green,(byte)(green*.47f),160);
            int start=positions.Count;
            Vertex(root-side*w,n,blade,Vector2.zero);
            Vertex(root+side*w,n,blade,Vector2.right);
            if(distant)
            {
                Vertex(tip,n,blade,new Vector2(.5f,1));
                triangles.AddRange(new[]{start,start+2,start+1});
            }
            else
            {
                var bend=Vector3.Lerp(root,tip,.56f)-facing*.019f+Vector3.up*.019f;
                Vertex(bend-side*w*.59f,n,blade,new Vector2(0,.56f));
                Vertex(bend+side*w*.59f,n,blade,new Vector2(1,.56f));
                Vertex(tip,n,blade,new Vector2(.5f,1));
                triangles.AddRange(new[]{start,start+2,start+1,start+1,start+2,start+3,start+2,start+4,start+3});
            }
        }
        var cached=new Mesh{name=distant?"Meadow distant blades":"Meadow middle blades"};
        cached.SetVertices(positions);cached.SetNormals(normals);cached.SetColors(colours);
        cached.SetUVs(0,uvs);cached.SetTangents(tangents);cached.SetTriangles(triangles,0);
        cached.RecalculateBounds();cached.UploadMeshData(true);
        return cached;
    }
    static readonly int active = Shader.PropertyToID("_NeonLandDay");
    Light source;
    UniversalAdditionalLightData lightData;
    Texture previousCookie;
    Vector2 previousSize, previousOffset;
    Texture2D cookie;
    Material earth;
    Bank[] banks;
    Mesh fern;
    Material fernMaterial;
    readonly Dictionary<Vector2Int,List<Vector4>> fernSites=new();
    readonly Dictionary<Vector2Int,Matrix4x4[]> fernCells=new();
    float check;
    Vector2 drift;
    readonly List<Mesh> meshes = new();
    readonly List<GameObject> groundObjects = new();

    struct Bank { public Vector2 centre; public float width, depth, height, angle; public bool built; }

    public static void SetDay(Light sun, bool day)
    {
        if (!sun) return;
        var owner = sun.GetComponent<NeonDayLandscape>();
        if (!owner && day) owner = sun.gameObject.AddComponent<NeonDayLandscape>();
        if (owner) owner.enabled = day;
        for(int i=forestLods.Count-1;i>=0;i--)
        {
            var tree=forestLods[i];
            if(!tree.group)forestLods.RemoveAt(i);
            else tree.group.SetLODs(day?tree.day:tree.original);
        }
        for (int i=patches.Count-1;i>=0;i--)
        {
            var p=patches[i];
            if (!p.renderer) patches.RemoveAt(i);
            else p.renderer.sharedMaterial=day?p.day:p.original;
        }
    }
    internal static Material Patch(Material source)
    {
        if (!organic.Contains(source.name)) return source;
        if (dayPatches.TryGetValue(source,out var material) && material) return material;
        material = new Material(NeonLandscapeSurface.Ground) { name=source.name+" – Tagesboden", enableInstancing=true };
        // A gravel yard remains gravel even beyond the immediate asphalt verge.
        float habitat = source.name.Contains("gravel") ? 1 : source.name.Contains("leaves") ? 2 :
            source.name.Contains("forest") ? 3 : 0;
        material.SetFloat("_NeonGroundKind",habitat);
        dayPatches[source]=material;
        return material;
    }
    internal static void BindPatch(Renderer renderer,Material source)
    {
        var day=Patch(source);
        if (day!=source) patches.Add((renderer,source,day));
        renderer.sharedMaterial=NeonCityLighting.NightActive?source:day;
    }
    void Awake()
    {
        source=GetComponent<Light>();
        lightData=source.GetUniversalAdditionalLightData();
        cookie=Resources.Load<Texture2D>(Folder+"CloudTransmission");
        Shader.SetGlobalTexture("_NeonHabitat",Resources.Load<Texture2D>(Folder+"Habitat"));
        Shader.SetGlobalTexture("_NeonWoodland",Resources.Load<Texture2D>(Folder+"Woodland"));
        Shader.SetGlobalTexture("_NeonLawnRoot",Resources.Load<Texture2D>(Folder+"LawnRoot"));
        Shader.SetGlobalTexture("_NeonForestShoulder",Resources.Load<Texture2D>(Folder+"ForestShoulder"));
        earth=NeonLandscapeSurface.Ground;
        BindLayer("Clover",earth,"_DryMap","_DryNormal","_DryMask");
        BindLayer("Dry",earth);
        BindLayer("Litter",Resources.Load<Material>("ExteriorPack/Ground/forest_leaves_03"));
        BindLayer("Humus",Resources.Load<Material>("ExteriorPack/Ground/forest_ground_04"));
        BindLayer("Gravel",Resources.Load<Material>("ExteriorPack/Ground/gravel_floor_02"));
        Shader.SetGlobalTexture("_NeonMoss",Resources.Load<Texture2D>("LandscapeScans/ForestMossBase"));
        Shader.SetGlobalTexture("_NeonMossNormal",Resources.Load<Texture2D>("LandscapeScans/ForestMossNormal"));
        Shader.SetGlobalTexture("_NeonMossMask",Resources.Load<Texture2D>("LandscapeScans/ForestMossMetalSmooth"));
        ApplyGroundGrade();
        var sites=Resources.Load<TextAsset>(Folder+"Banks");
        using var reader=new BinaryReader(new MemoryStream(sites.bytes,false));
        banks=new Bank[reader.ReadInt32()];
        for(int i=0;i<banks.Length;i++)
            banks[i]=new Bank { centre=new Vector2(reader.ReadSingle(),reader.ReadSingle()),width=reader.ReadSingle(),
                depth=reader.ReadSingle(),height=reader.ReadSingle(),angle=reader.ReadSingle() };
    }
    void Start()
    {
        fern=Resources.Load<Mesh>("NeonForest/Fern");
        fernMaterial=Resources.Load<Material>("NeonForest/Fern");
        ReadFernSites("Understory");
        ReadFernSites("ShoulderPlants");
    }
    void ReadFernSites(string asset)
    {
        var seed=Resources.Load<TextAsset>(Folder+asset);
        using var reader=new BinaryReader(new MemoryStream(seed.bytes,false));
        int count=reader.ReadInt32();
        for(int i=0;i<count;i++)
        {
            var p=new Vector4(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
            var key=Cell(p.x,p.y);
            if(!fernSites.TryGetValue(key,out var sites)) fernSites.Add(key,sites=new List<Vector4>());
            sites.Add(p);
        }
    }
    static Vector2Int Cell(float x,float z)=>new Vector2Int(Mathf.FloorToInt(x/64),Mathf.FloorToInt(z/64));
    float BankHeight(Vector2 p)
    {
        foreach(var b in banks)
        {
            var v=p-b.centre;
            if(v.sqrMagnitude>b.width*b.width) continue;
            float c=Mathf.Cos(b.angle),s=Mathf.Sin(b.angle);
            float u=(v.x*c+v.y*s)/b.width,w=(-v.x*s+v.y*c)/b.depth;
            float crown=Mathf.Max(0,1-u*u-w*w);
            if(crown>0)return b.height*crown*crown;
        }
        return 0;
    }
    void LateUpdate()
    {
        if(!fern || !fernMaterial || !NeonMapRebuildMode.Enabled) return;
        var camera=Camera.main;
        if(!camera) return;
        var eye=camera.transform.position;
        var centre=Cell(eye.x,eye.z);
        GeometryUtility.CalculateFrustumPlanes(camera,fernPlanes);
        for(int z=centre.y-3;z<=centre.y+3;z++)
        for(int x=centre.x-3;x<=centre.x+3;x++)
        {
            var key=new Vector2Int(x,z);
            if(!fernSites.TryGetValue(key,out var seeds))continue;
            // The existing fern fade ends before the corners of the old 7x7
            // submission grid. Cull whole off-screen cells before allocating matrices.
            var bounds=new Bounds(new Vector3((x+.5f)*64,eye.y,(z+.5f)*64),new Vector3(66,500,66));
            if(bounds.SqrDistance(eye)>112*112 || !GeometryUtility.TestPlanesAABB(fernPlanes,bounds))continue;
            if(!fernCells.TryGetValue(key,out var matrices))
            {
                var plants=new List<Matrix4x4>(seeds.Count);
                foreach(var p in seeds)
                {
                    var cover=NeonExactMapTerrain.CoverAt(p.x,p.y);
                    if(cover==NeonExactMapTerrain.Cover.Water || cover==NeonExactMapTerrain.Cover.Pier)continue;
                    float y=NeonExactMapTerrain.SurfaceHeight(p.x,p.y)+BankHeight(new Vector2(p.x,p.y));
                    plants.Add(Matrix4x4.TRS(new Vector3(p.x,y-.015f,p.y),Quaternion.Euler(0,p.z,0),Vector3.one*p.w));
                }
                fernCells.Add(key,matrices=plants.ToArray());
            }
            if(matrices.Length>0) Graphics.DrawMeshInstanced(fern,0,fernMaterial,matrices,matrices.Length,null,
                ShadowCastingMode.Off,true,0,camera,LightProbeUsage.Off);
        }
    }
    readonly Plane[] fernPlanes=new Plane[6];
    // Daylight reflectance of the photographed layers (multiplies each scan), order:
    // clover, dry grass, humus, moss, leaf litter, gravel. Until 2026-11-30 humus,
    // moss and litter were .43/.54/.42, .17/.32/.24 and .60/.75/.55 with a further
    // .40/.55/.35 below the canopy: 1-2 % albedo, which the display curve lost entirely.
    internal static readonly Color[] GroundTints={
        new Color(.25f,.60f,.30f),new Color(.46f,.84f,.62f),new Color(1.00f,1.04f,.88f),
        new Color(.36f,.62f,.42f),new Color(1.80f,1.90f,2.10f),new Color(.50f,.49f,.44f)};
    internal static Color GroundCanopy=new Color(.86f,.90f,.82f);
    internal static Color GroundBounce=new Color(.28f,.38f,.56f);
    static readonly string[] GroundLayers={"Clover","Dry","Humus","Moss","Litter","Gravel"};
    internal static void ApplyGroundGrade()
    {
        for(int i=0;i<GroundLayers.Length;i++)Shader.SetGlobalVector("_NeonDay"+GroundLayers[i],GroundTints[i]);
        Shader.SetGlobalVector("_NeonDayCanopy",GroundCanopy);
        Shader.SetGlobalVector("_NeonDayBounce",GroundBounce);
    }
    static void BindLayer(string name,Material source,string baseMap="_BaseMap",string normal="_BumpMap",string mask="_MetallicGlossMap")
    {
        string prefix="_Neon"+name;
        Shader.SetGlobalTexture(prefix,source.GetTexture(baseMap));
        Shader.SetGlobalTexture(prefix+"Normal",source.GetTexture(normal));
        Shader.SetGlobalTexture(prefix+"Mask",source.GetTexture(mask));
    }
    void OnEnable()
    {
        previousCookie=source.cookie;
        previousSize=lightData.lightCookieSize;
        previousOffset=lightData.lightCookieOffset;
        lightData.lightCookieSize=new Vector2(620,520);
        lightData.lightCookieOffset=drift;
        source.cookie=cookie;
        foreach(var go in groundObjects) go.SetActive(true);
        Shader.EnableKeyword("NEON_LOCAL_DAY");
        Shader.SetGlobalFloat(active,1);
    }
    void Update()
    {
        // URP expects the cookie translation in light-space metres.
        drift+=new Vector2(.94f,.37f)*Time.deltaTime;
        drift=new Vector2(Mathf.Repeat(drift.x,620),Mathf.Repeat(drift.y,520));
        lightData.lightCookieOffset=drift;
        if (Time.unscaledTime<check || !NeonMapRebuildMode.Enabled) return;
        check=Time.unscaledTime+.16f;
        var camera=Camera.main;
        if (!camera) return;
        var p=camera.transform.position;
        for(int i=0;i<banks.Length;i++)
        {
            if (banks[i].built || (banks[i].centre-new Vector2(p.x,p.z)).sqrMagnitude>230*230) continue;
            banks[i].built=true;
            BuildBank(banks[i]);
            break;
        }
    }
    void BuildBank(Bank bank)
    {
        // Sample the same triangular support as the rendered native parcels.
        // The rim sinks into the original surface, covering submillimetre seams.
        const int rings=7, sectors=32;
        var vertices=new Vector3[1+rings*sectors];
        var indices=new int[(2*rings-1)*sectors*3];
        var c=bank.centre;
        float baseY=NeonExactMapTerrain.SurfaceHeight(c.x,c.y);
        var centre=new Vector3(c.x,baseY,c.y);
        vertices[0]=Vector3.up*(bank.height-.009f);
        int tri=0;
        for(int ring=1;ring<=rings;ring++)
        for(int k=0;k<sectors;k++)
        {
            float t=(float)ring/rings,phi=k*(Mathf.PI*2/sectors);
            float u=bank.width*t*Mathf.Cos(phi),v=bank.depth*t*Mathf.Sin(phi);
            float x=c.x+Mathf.Cos(bank.angle)*u-Mathf.Sin(bank.angle)*v;
            float z=c.y+Mathf.Sin(bank.angle)*u+Mathf.Cos(bank.angle)*v;
            var cover=NeonExactMapTerrain.CoverAt(x,z);
            if (cover==NeonExactMapTerrain.Cover.Water || cover==NeonExactMapTerrain.Cover.Pier) return;
            int a=1+(ring-1)*sectors+k,b=1+(ring-1)*sectors+(k+1)%sectors;
            vertices[a]=new Vector3(x,NeonExactMapTerrain.SurfaceHeight(x,z)+bank.height*(1-t*t)*(1-t*t)-.009f,z)-centre;
            if (ring==1){indices[tri++]=0;indices[tri++]=b;indices[tri++]=a;}
            else
            {
                indices[tri++]=a-sectors;indices[tri++]=b;indices[tri++]=a;
                indices[tri++]=a-sectors;indices[tri++]=b-sectors;indices[tri++]=b;
            }
        }
        var mesh=new Mesh {name="Wiesenböschung", vertices=vertices,triangles=indices};
        mesh.RecalculateNormals();mesh.RecalculateBounds();mesh.UploadMeshData(true);
        var go=new GameObject(mesh.name);
        go.transform.position=centre;
        go.AddComponent<MeshFilter>().sharedMesh=mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial=earth;
        meshes.Add(mesh);groundObjects.Add(go);
    }
    void OnDisable()
    {
        Shader.DisableKeyword("NEON_LOCAL_DAY");
        Shader.SetGlobalFloat(active,0);
        foreach(var go in groundObjects) if(go) go.SetActive(false);
        if (source && source.cookie==cookie)
        {
            source.cookie=previousCookie;
            lightData.lightCookieSize=previousSize;
            lightData.lightCookieOffset=previousOffset;
        }
    }
    void OnDestroy()
    {
        foreach(var mesh in meshes) if(mesh) Destroy(mesh);
        foreach(var go in groundObjects) if(go) Destroy(go);
    }
}

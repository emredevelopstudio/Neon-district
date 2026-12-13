using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// These visual parcels stream independently of the navigation and collision owners.
public sealed class NeonExteriorPlaces : MonoBehaviour
{
    const string Folder = "ExteriorPack/";
    string[] PlaceNames = { "Boulevard", "Homes", "Freight", "Forest" };
    Vector2[] Centres = {
        new Vector2(-929.147f,664.172f), new Vector2(-1267.797f,706.67f),
        new Vector2(-312.610f,2748.742f), new Vector2(2232f,2187f)
    };
    static readonly Dictionary<string,GameObject> Models = new();
    static readonly Dictionary<string,Material> Grounds = new();
    GameObject[] places;
    readonly GameObject[] daylightEdges = new GameObject[3];

    internal static void SetDayEdges(bool visible)
    {
        if (!owner) return;
        foreach (var tree in owner.canopies) tree.Apply(visible);
        foreach (var edge in owner.daylightEdges)
            if (edge) edge.SetActive(visible);
    }
    bool[] ready;
    readonly List<Mesh> surfaces = new();
    readonly HashSet<Vector3> convertedTrees = new();
    readonly HashSet<Vector3> convertedCells = new();
    static NeonExteriorPlaces owner;
    Camera view;
    Coroutine planting;
    float nextCheck;
    int modelsPlaced;

    [Serializable] sealed class Extension { public string name; public float x,z; }
    [Serializable] sealed class Extensions { public Extension[] sites; }
    static readonly Dictionary<string,NeonStreetParking> parking = new();
    static Mesh fernMesh;
    static Material fernMaterial, leafMaterial;
    static GameObject barrel;
    readonly List<Light> worklights = new();
    readonly List<(LODGroup group, float size, CanopyLevel canopy)> outerTrees = new();
    int treeQuality = -1;

    sealed class CanopyLevel
    {
        internal Renderer renderer;
        internal Material[] original, daylight;
        internal ShadowCastingMode shadow;
        internal bool far, budgetShadow;
        // Daylight only: this level casts its sun shadow with the mesh of the next
        // coarser level. The atlas receives a third of the triangles and far fewer
        // overlapping alpha-tested cards; the visible crown is untouched.
        internal Renderer caster;
        internal void Apply(bool day)
        {
            if (!renderer) return;
            renderer.sharedMaterials = day ? daylight : original;
            bool standIn = day && DayShadowStandIns && caster && !far && !budgetShadow && shadow != ShadowCastingMode.Off;
            renderer.shadowCastingMode = (day && far) || budgetShadow || standIn ? ShadowCastingMode.Off : shadow;
            if (caster) caster.enabled = standIn;
        }
    }
    internal static bool DayShadowStandIns = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-full-tree-shadows") < 0;
    static Renderer ShadowStandIn(Renderer coarse, Material[] materials)
    {
        var filter = coarse ? coarse.GetComponent<MeshFilter>() : null;
        if (!(coarse is MeshRenderer) || !filter || !filter.sharedMesh) return null;
        var owner = new GameObject("Tagesschatten") { layer = coarse.gameObject.layer };
        owner.transform.SetParent(coarse.transform, false);
        owner.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
        var caster = owner.AddComponent<MeshRenderer>();
        caster.sharedMaterials = materials;
        caster.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        caster.receiveShadows = false;
        caster.lightProbeUsage = LightProbeUsage.Off;
        caster.reflectionProbeUsage = ReflectionProbeUsage.Off;
        caster.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        caster.enabled = false;
        return caster;
    }
    readonly List<CanopyLevel> canopies = new();
    static readonly Dictionary<Material,Material> dayLeaves = new();
    static Shader leafShader;

    static Material DayLeaf(Material source)
    {
        string name=source.name;
        if (!name.StartsWith("spruce_needles",StringComparison.Ordinal) &&
            !name.StartsWith("birch_leaves",StringComparison.Ordinal) &&
            !name.StartsWith("maple_leaves",StringComparison.Ordinal) &&
            !name.StartsWith("maple_autumn_leaves",StringComparison.Ordinal)) return source;
        if (dayLeaves.TryGetValue(source,out var day) && day) return day;
        if (!leafShader) leafShader=Resources.Load<Shader>("NeonNature/DayCanopy");
        day=new Material(source) {shader=leafShader, name=source.name+" daylight"};
        day.SetFloat("_MapleLeaf",name.StartsWith("maple_",StringComparison.Ordinal)?1f:0f);
        day.EnableKeyword("_ALPHATEST_ON");
        day.enableInstancing=source.enableInstancing;
        dayLeaves[source]=day;
        return day;
    }

    Renderer[] PrepareTree(LOD[] levels, bool extension)
    {
        var casters=new Renderer[levels.Length];
        int first=canopies.Count;
        for (int i=0;i<levels.Length;i++)
        foreach (var renderer in levels[i].renderers)
        {
            var original=renderer.sharedMaterials;
            var row=new CanopyLevel {renderer=renderer,original=original,daylight=Array.ConvertAll(original,DayLeaf),
                shadow=renderer.shadowCastingMode,far=i==levels.Length-1};
            row.budgetShadow=extension && row.far && treeQuality<=3;
            canopies.Add(row);
        }
        // One renderer per level in the four tree species: pair each level with the next one.
        if (canopies.Count-first==levels.Length)
            for (int i=0;i<levels.Length-1;i++)
            {
                var row=canopies[first+i]; var coarse=canopies[first+i+1];
                if (row.shadow!=ShadowCastingMode.Off)
                    casters[i]=row.caster=ShadowStandIn(coarse.renderer,coarse.daylight);
            }
        for (int i=first;i<canopies.Count;i++) canopies[i].Apply(!NeonCityLighting.NightActive);
        return casters;
    }

    void SetOuterTreeQuality(int index, bool budget)
    {
        var tree = outerTrees[index];
        tree.group.size = tree.size * (budget ? .75f : 1f);
        tree.canopy.budgetShadow=budget;
        tree.canopy.Apply(!NeonCityLighting.NightActive);
    }

    void Awake()
    {
        owner = this;
        var index = Resources.Load<TextAsset>(Folder+"Sites/StreetExtensions");
        var extensions = JsonUtility.FromJson<Extensions>(index.text).sites;
        int original = Centres.Length;
        Array.Resize(ref PlaceNames, original + extensions.Length);
        Array.Resize(ref Centres, PlaceNames.Length);
        for (int i=0; i<extensions.Length; i++)
        {
            PlaceNames[original+i]=extensions[i].name;
            Centres[original+i]=new Vector2(extensions[i].x,extensions[i].z);
        }
        places = new GameObject[Centres.Length];
        ready = new bool[places.Length];
    }

    static void LoadArt()
    {
        if (Models.Count != 0) return;
        foreach (var key in new[] { "norway-spruce","young-spruce","silver-birch","sugar-maple","bilberry-bush",
            "clipped-hedge-straight","clipped-hedge-corner","concrete-wall","folding-steel-bollard",
            "shipping-container-20ft","wooden-pallet","shrub_03","modular_chainlink_fence","large_iron_gate",
            "utility_box_02","fire_hydrant","metal_trash_can","modular_street_seating","garden-pier" })
        {
            var prefab=Resources.Load<GameObject>(Folder+"Models/"+key);
            if(!prefab)throw new InvalidDataException("Missing exterior model "+key);
            Models.Add(key,prefab);
        }
        foreach (var prop in Resources.LoadAll<GameObject>(Folder+"StreetFurniture"))
            Models.Add(prop.name,prop);
        foreach (var car in Resources.LoadAll<NeonStreetParking>(Folder+"Parking"))
            parking.Add(car.name,car);
        fernMesh = Resources.Load<Mesh>("NeonForest/Fern");
        fernMaterial = Resources.Load<Material>("NeonForest/Fern");
        barrel = Resources.Load<GameObject>("NeonWorldLife/Prefabs/barrel_03");
        leafMaterial = Resources.Load<Material>("NeonDistrictAtmosphere/StreetWeathering");
        if (!fernMesh || !fernMaterial || !barrel || !leafMaterial || parking.Count!=3 || !Models.ContainsKey("park-contact"))
            throw new InvalidDataException("Missing street furniture or civilian meshes");
        foreach (var material in Resources.LoadAll<Material>(Folder+"Ground"))
            Grounds.Add(material.name, material);
        if (Models.Count < 18 || Grounds.Count != 9)
            throw new InvalidDataException("Exterior art catalogue incomplete: "+Models.Count+" models, "+Grounds.Count+" surfaces");
    }

    internal static void CollectWarmup(Action<Material,Mesh,int,bool> add)
    {
        LoadArt();
        foreach (var prefab in Models.Values)
        foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
        {
            var materials = filter.GetComponent<MeshRenderer>().sharedMaterials;
            for (int slot=0; slot<materials.Length; slot++)
            {
                add(materials[slot],filter.sharedMesh,slot,false);
                add(materials[slot],filter.sharedMesh,slot,true);
                var day=DayLeaf(materials[slot]);
                if (day!=materials[slot])
                {
                    add(day,filter.sharedMesh,slot,false);
                    add(day,filter.sharedMesh,slot,true);
                }
            }
        }
        foreach(var car in parking.Values) car.Warm(add);
        add(fernMaterial,fernMesh,0,false);
        add(fernMaterial,fernMesh,0,true);
        foreach(var filter in barrel.GetComponentsInChildren<MeshFilter>(true))
        {
            var mats=filter.GetComponent<MeshRenderer>().sharedMaterials;
            for(int i=0;i<mats.Length;i++) add(mats[i],filter.sharedMesh,i,false);
        }
        var blades=Resources.Load<Material>("NeonCityGreen/LawnNear");
        add(blades,NeonDayLandscape.GrassTuft(false),0,true);
        add(blades,NeonDayLandscape.GrassTuft(true),0,true);
        var groundMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        NeonDayLandscape.WarmSurfaces(add,blades,groundMesh);
        foreach (var material in Grounds.Values)
        {
            add(material,groundMesh,0,false);
            var day=NeonDayLandscape.Patch(material);
            if(day!=material) add(day,groundMesh,0,false);
        }
    }

    // A normal DrawMesh call does not exercise Unity's per-renderer LOD fade.
    // Give representative real renderers a partial screen-size overlap during loading.
    internal static void PrepareLodFixtures(Transform fixture, Camera camera, int layer)
    {
        LoadArt();
        var variants = new HashSet<string>();
        int cell=0;
        foreach(var prefab in Models.Values)
        {
            var source=prefab.GetComponentsInChildren<MeshFilter>(true);
            var filter=source[source.Length-1];
            var materials=filter.GetComponent<MeshRenderer>().sharedMaterials;
            foreach(var sourceMaterial in materials)
            foreach(var material in new[]{sourceMaterial,DayLeaf(sourceMaterial)})
            {
                string key=material.shader.name+string.Join(" ",material.shaderKeywords);
                if(!variants.Add(key))continue;
                var go=new GameObject("Exterior LOD transition");go.layer=layer;
                go.transform.SetParent(fixture,false);
                go.transform.position=camera.transform.position+new Vector3((cell%5-2)*.72f,(cell/5)*.64f,4f);
                var lods=new LOD[2];
                for(int level=0;level<2;level++)
                {
                    var child=new GameObject("Warm LOD");child.layer=layer;child.transform.SetParent(go.transform,false);
                    var mesh=filter.sharedMesh;
                    float scale=.58f/Mathf.Max(.01f,mesh.bounds.size.magnitude);
                    child.transform.localScale=Vector3.one*scale;
                    child.transform.localPosition=-mesh.bounds.center*scale;
                    child.AddComponent<MeshFilter>().sharedMesh=mesh;
                    var renderer=child.AddComponent<MeshRenderer>();
                    var slots=new Material[mesh.subMeshCount];for(int j=0;j<slots.Length;j++)slots[j]=material;
                    renderer.sharedMaterials=slots;
                    lods[level]=new LOD(level==0?.5f:.01f,new Renderer[]{renderer}){fadeTransitionWidth=.8f};
                }
                var group=go.AddComponent<LODGroup>();group.fadeMode=LODFadeMode.CrossFade;group.SetLODs(lods);
                group.localReferencePoint=Vector3.zero;
                group.size=2f*4f*Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f)*.60f/Mathf.Max(.1f,QualitySettings.lodBias);
                cell++;
            }
        }
    }

    void LateUpdate()
    {
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + .20f;
        if (!view || !view.isActiveAndEnabled) view=Camera.main;
        if (!view || !NeonMapRebuildMode.Enabled) return;
        var pos = view.transform.position;
        var eye = new Vector2(pos.x,pos.z);
        int quality = QualitySettings.GetQualityLevel();
        if (quality != treeQuality)
        {
            treeQuality = quality;
            for (int i=0;i<outerTrees.Count;i++) SetOuterTreeQuality(i,quality<=3);
        }
        for (int i=0;i<places.Length;i++)
        {
            float radius = i==3 ? 460f : i<4 ? 330f : 200f;
            bool near=(eye-Centres[i]).sqrMagnitude < radius*radius;
            if (near && !places[i])
            {
                places[i]=new GameObject("Exterior • "+PlaceNames[i]);
                places[i].transform.SetParent(transform,false);
                StartCoroutine(Populate(i));
            }
            else if (places[i] && places[i].activeSelf!=near) places[i].SetActive(near);
        }
        foreach(var lamp in worklights)
            lamp.enabled = NeonCityLighting.NightActive && (lamp.transform.position-pos).sqrMagnitude < 75f*75f;
        if (places[3] && places[3].activeSelf && planting==null)
            planting=StartCoroutine(ReplaceForest());
    }

    static string NameFrom(BinaryReader reader) => Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32()));
    IEnumerator Populate(int place)
    {
        LoadArt();
        var parent=places[place].transform;
        var data=Resources.Load<TextAsset>(Folder+"Sites/"+PlaceNames[place]);
        if (!data) throw new InvalidDataException(PlaceNames[place]);
        using var reader=new BinaryReader(new MemoryStream(data.bytes,false));
        if (reader.ReadInt32()!=1) throw new InvalidDataException(data.name);
        int count=reader.ReadInt32();
        for (int i=0;i<count;i++)
        {
            string model=NameFrom(reader);
            float x=reader.ReadSingle(), z=reader.ReadSingle(), lift=reader.ReadSingle();
            float yaw=reader.ReadSingle(), scale=reader.ReadSingle();
            var pos=new Vector3(x,NeonExactMapTerrain.SurfaceHeight(x,z)+lift,z);
            Place(model,parent,pos,yaw,scale,place>=4);
            if ((i+1)%18==0) yield return null;
        }
        int patches=reader.ReadInt32();
        for (int i=0;i<patches;i++)
        {
            string material=NameFrom(reader);
            float lift=reader.ReadSingle(), metres=reader.ReadSingle();
            int n=reader.ReadInt32(), indexCount=reader.ReadInt32();
            var vertices=new Vector3[n];var uv=new Vector2[n];
            var centre=Centres[place];
            for (int v=0;v<n;v++)
            {
                float x=reader.ReadSingle(), z=reader.ReadSingle();
                vertices[v]=new Vector3(x-centre.x,NeonExactMapTerrain.SurfaceHeight(x,z)+lift,z-centre.y);
                uv[v]=new Vector2(x,z)/metres;
                if ((v+1)%512==0) yield return null;
            }
            var indices=new int[indexCount];
            for(int j=0;j<indices.Length;j++) indices[j]=reader.ReadInt32();
            var mesh=new Mesh {name=material+" • "+PlaceNames[place],indexFormat=n>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            mesh.vertices=vertices;mesh.uv=uv;mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.UploadMeshData(true);surfaces.Add(mesh);
            var go=new GameObject(material);go.transform.SetParent(parent,false);go.transform.position=new Vector3(centre.x,0,centre.y);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();
            NeonDayLandscape.BindPatch(renderer,Grounds[material]);
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            yield return null;
        }
        if (place < daylightEdges.Length)
        {
            var edge = new GameObject("Daylight frontage trees");
            edge.transform.SetParent(parent,false);
            daylightEdges[place] = edge;
            edge.SetActive(!NeonCityLighting.NightActive);
            var fill = Resources.Load<TextAsset>(Folder+"Sites/DayEdge-"+PlaceNames[place]);
            using var rows = new BinaryReader(new MemoryStream(fill.bytes,false));
            if (rows.ReadInt32()!=1) throw new InvalidDataException(fill.name);
            int trees = rows.ReadInt32();
            for (int i=0; i<trees; i++)
            {
                string key = NameFrom(rows);
                float x=rows.ReadSingle(), z=rows.ReadSingle(), lift=rows.ReadSingle();
                float yaw=rows.ReadSingle(), scale=rows.ReadSingle();
                Place(key,edge.transform,new Vector3(x,NeonExactMapTerrain.SurfaceHeight(x,z)+lift,z),yaw,scale,true);
                if ((i+1)%5==0) yield return null;
            }
        }
        ready[place]=true;
        Debug.Log("EXTERIOR PARCEL READY "+PlaceNames[place]+" props="+count+" surfaces="+patches);
    }

    void Place(string key,Transform parent,Vector3 position,float yaw,float scale,bool extension=false)
    {
        var turn = Quaternion.Euler(0,yaw,0);
        if (parking.TryGetValue(key, out var car))
        {
            // Sample the underlying parcel plane once. Wheels and the contact footprint share it.
            float x=position.x,z=position.z;
            var normal=new Vector3(NeonExactMapTerrain.SurfaceHeight(x-.5f,z)-NeonExactMapTerrain.SurfaceHeight(x+.5f,z),1,
                NeonExactMapTerrain.SurfaceHeight(x,z-.5f)-NeonExactMapTerrain.SurfaceHeight(x,z+.5f)).normalized;
            car.Place(parent,position,Quaternion.LookRotation(Vector3.ProjectOnPlane(turn*Vector3.forward,normal),normal),Models["park-contact"]);
            modelsPlaced++;
            return;
        }
        if (key=="fern")
        {
            var fern=new GameObject("Randfarn");
            fern.transform.SetParent(parent,false);fern.transform.SetPositionAndRotation(position,turn);
            fern.transform.localScale=Vector3.one*scale;
            fern.AddComponent<MeshFilter>().sharedMesh=fernMesh;
            var renderer=fern.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=fernMaterial;renderer.shadowCastingMode=ShadowCastingMode.Off;
            modelsPlaced++;return;
        }
        if (key=="leaf-patch")
        {
            var patch=new GameObject("Laub im Bankett");patch.SetActive(false);
            patch.transform.SetParent(parent,false);
            patch.transform.SetPositionAndRotation(position,Quaternion.Euler(90,yaw,0));
            var decal=patch.AddComponent<DecalProjector>();
            decal.material=leafMaterial;decal.size=new Vector3(.88f,1.60f,.35f);
            decal.uvScale=new Vector2(.25f,.5f);decal.uvBias=new Vector2(.5f,.5f);
            decal.drawDistance=50;decal.fadeScale=.7f;decal.fadeFactor=.85f;
            patch.SetActive(true);modelsPlaced++;return;
        }
        var model=Instantiate(key=="barrel" ? barrel : Models[key],position,turn,parent);
        if (key=="norway-spruce" || key=="silver-birch" || key=="sugar-maple" || key=="young-spruce")
        {
            // Keep the continuous treeline, but skip distant crown shadows on the Intel presets.
            var group=model.GetComponent<LODGroup>();
            var levels=group.GetLODs();
            var casters=PrepareTree(levels,extension && key!="young-spruce");
            NeonDayLandscape.RegisterDayLod(group,levels,casters,!extension && InWood(position));
            if (extension && key!="young-spruce")
            {
                outerTrees.Add((group,group.size,canopies[canopies.Count-1]));
                SetOuterTreeQuality(outerTrees.Count-1,treeQuality<=3);
            }
        }
        if (key=="floodlight")
        {
            var mount=new GameObject("Hoflicht");mount.transform.SetParent(model.transform,false);
            mount.transform.localPosition=new Vector3(0,-.16f,.23f);
            mount.transform.localRotation=Quaternion.Euler(52,0,0);
            var lamp=mount.AddComponent<Light>();lamp.type=LightType.Spot;
            lamp.range=9f;lamp.spotAngle=78;lamp.innerSpotAngle=42;lamp.intensity=5.2f;
            lamp.color=new Color(1,.84f,.63f);lamp.shadows=LightShadows.None;
            lamp.enabled=false;worklights.Add(lamp);
        }
        model.transform.localScale=Vector3.one*scale;
        modelsPlaced++;
    }
    static bool InWood(Vector3 p)
    {
        float dx=p.x-2232f,dz=p.z-2187f;
        return Mathf.Abs(dx*.83f+dz*.558f)<145 && Mathf.Abs(-dx*.558f+dz*.83f-10)<90;
    }

    IEnumerator ReplaceForest()
    {
        // Defer one frame so the coroutine handle is set even if no forest is loaded.
        yield return null;
        int draws=0;
        var chunks=NeonForestRenderer.Chunks;
        for(int i=0;i<chunks.Count;i++)
        {
            var chunk=chunks[i];
            if(!chunk || !chunk.isActiveAndEnabled || chunk.cells==null) continue;
            foreach(var cell in chunk.cells)
            {
                if (cell==null || cell.trees==null || cell.bounds.SqrDistance(new Vector3(2232,0,2187))>230*230 || !convertedCells.Add(cell.bounds.center)) continue;
                foreach(var tree in cell.trees)
                {
                    if(!InWood(tree.position)|| !convertedTrees.Add(tree.position))continue;
                    bool fir=tree.species!=2;
                    Place(fir?"norway-spruce":"silver-birch",places[3].transform,tree.position,tree.yaw,tree.height/(fir?20.59f:18.20f));
                    if(++draws%16==0)yield return null;
                }
            }
        }
        planting=null;
    }

    internal static bool HasReplacement(Vector3 p) =>
        InWood(p) && owner && owner.places[3] && owner.places[3].activeSelf && owner.convertedTrees.Contains(p);
    internal static bool ReplacesCanopy(float x,float z) =>
        InWood(new Vector3(x,0,z)) && owner && owner.places[3] && owner.places[3].activeSelf && owner.convertedTrees.Count>0;

    internal static bool ReplacesYard(string id) =>
        id=="map:block:185:3/building" || id=="map:block:127:5/building/1" || id=="map:block:128:1/building";

    // Called by the grass worker, using only immutable metre coordinates.
    internal static bool SuppressGrass(float x,float z)
    {
        float dx=x+312.61035f,dz=z-2748.74219f;
        float right=-.3263632f*dx-.9452444f*dz,front=.9452444f*dx-.3263632f*dz;
        if(right>=-37 && right<=43 && front>=-34 && front<=14) return true;
        dx=x-2232f;dz=z-2187f;
        return Mathf.Abs(dx*.83f+dz*.558f)<141 && Mathf.Abs(-dx*.558f+dz*.83f-10)<86 &&
            Mathf.Sin(x*.47f+z*.65f)+Mathf.Sin(z*.29f)<1.22f;
    }

    public override string ToString() => "models="+modelsPlaced+" trees="+convertedTrees.Count+" ready="+string.Join(",",ready);
    void OnDestroy()
    {
        if(owner==this)owner=null;
        foreach(var mesh in surfaces)if(mesh)Destroy(mesh);
    }
}

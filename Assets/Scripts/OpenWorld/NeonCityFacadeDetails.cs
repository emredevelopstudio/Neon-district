using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Decorative meshes follow the published model origins and disappear with their
// streaming cells. The building prefabs, colliders and road cache own no part of them.
internal sealed class NeonCityFacadeDetails : MonoBehaviour
{
    const float SectorSize = 96;
    static readonly string[] models = {
        "neo_retail_podium_tower", "neo_l_corner_apartments", "neo_metal_logistics_hall",
        "neo_h_campus_offices", "neo_compact_townhomes"
    };
    static readonly string[] surfacePaths = {
        "NeonStreetAssets/Bricks029", "NeonNaturePilot/modular_urban_apartments_facade_trim_02",
        "QuartierFontanelles/Werkstattlack"
    };

    sealed class Front
    {
        public NeonMapUrbanLayout.Building building;
        public int model;
        public Matrix4x4 pose;
        public bool positioned;
    }
    readonly Dictionary<Vector2Int,List<Front>> sectors = new();
    readonly List<Matrix4x4>[] visible = new List<Matrix4x4>[models.Length];
    readonly Mesh[] meshes = new Mesh[models.Length];
    readonly Mesh[] daylightMeshes = new Mesh[models.Length];
    readonly RenderParams[] surfaces = new RenderParams[surfacePaths.Length];
    RenderParams daylightBrick;
    // Low paired planting beds in the ground-floor recess of the L and H modules.
    readonly List<Matrix4x4> plantedBeds=new List<Matrix4x4>(8);
    Mesh shrub;
    GameObject parked;
    NeonDistrict.LivingCity.CityTrafficVehicleSpec parkedModel;
    static NeonDistrict.LivingCity.CityTrafficVehicleSpec ParkedModel() =>
        Resources.Load<NeonDistrict.LivingCity.CityTrafficVehicleSpec>("TrafficVehicles/traffic_hatchback");
    RenderParams shrubSurface;
    Camera view;
    NeonWorldStreamer streamer;
    Vector2 lastEye;
    int revision = -1;
    bool ready;

    static Vector2Int Sector(Vector2 p) =>
        new Vector2Int(Mathf.FloorToInt(p.x/SectorSize), Mathf.FloorToInt(p.y/SectorSize));

    internal static void CollectWarmup(System.Action<Material,Mesh,int,bool> add)
    {
        // The five meshes have the same three submeshes, vertex layout and passes.
        var car=ParkedModel();
        if(car && car.Prefab)
            foreach(var filter in car.Prefab.GetComponentsInChildren<MeshFilter>())
            {
                var materials=filter.GetComponent<MeshRenderer>().sharedMaterials;
                for(int i=0;i<materials.Length && i<filter.sharedMesh.subMeshCount;i++)
                    add(materials[i],filter.sharedMesh,i,false);
            }
        var mesh=Resources.Load<Mesh>("NeonCityFronts/"+models[0]);
        add(Resources.Load<Material>("NeonMap/ParcelFrontage/ShrubShared0"),
            Resources.Load<Mesh>("NeonForest/ShrubMiddlePart0"),0,true);
        for (int slot=0; slot<surfacePaths.Length; slot++)
            add(Resources.Load<Material>(surfacePaths[slot]),mesh,slot,true);
        add(Resources.Load<Material>("NeonMapFacade/FrontBrick"),
            Resources.Load<Mesh>("NeonCityFronts/Day/"+models[0]),0,true);
        var crown = Resources.Load<GameObject>("QuartierFontanelles/Couronne2");
        var plaster = Resources.Load<Material>("NeonCity50/PlasterCream");
        var brick = Resources.Load<Material>("NeonMapFacade/FrontBrick");
        foreach (var renderer in crown.GetComponentsInChildren<MeshRenderer>(true))
        {
            var slot = System.Array.IndexOf(renderer.sharedMaterials, plaster);
            if (slot >= 0) add(brick, renderer.GetComponent<MeshFilter>().sharedMesh, slot, false);
        }
    }

    void Initialize()
    {
        for (int i=0; i<models.Length; i++)
        {
            meshes[i]=Resources.Load<Mesh>("NeonCityFronts/"+models[i]);
            daylightMeshes[i]=Resources.Load<Mesh>("NeonCityFronts/Day/"+models[i]);
            visible[i]=new List<Matrix4x4>(32);
        }
        for (int i=0; i<surfaces.Length; i++)
            surfaces[i]=new RenderParams(Resources.Load<Material>(surfacePaths[i]))
            {
                shadowCastingMode=ShadowCastingMode.On, receiveShadows=true,
                lightProbeUsage=LightProbeUsage.Off, reflectionProbeUsage=ReflectionProbeUsage.Simple
            };
        parkedModel=ParkedModel();
        daylightBrick = new RenderParams(Resources.Load<Material>("NeonMapFacade/FrontBrick"))
        {
            shadowCastingMode=ShadowCastingMode.On, receiveShadows=true,
            lightProbeUsage=LightProbeUsage.Off, reflectionProbeUsage=ReflectionProbeUsage.Simple
        };
        if(parkedModel && parkedModel.Prefab)
        {
            // Prepared civilian prop contains only Transform, MeshFilter and MeshRenderer.
            parked=Instantiate(parkedModel.Prefab,transform,false);
            parked.name="Parkender Kompaktwagen im Innenhof";
            parked.SetActive(false);
        }
        shrub=Resources.Load<Mesh>("NeonForest/ShrubMiddlePart0");
        shrubSurface=new RenderParams(Resources.Load<Material>("NeonMap/ParcelFrontage/ShrubShared0"))
        {
            shadowCastingMode=ShadowCastingMode.Off,receiveShadows=true,
            matProps=new MaterialPropertyBlock(),lightProbeUsage=LightProbeUsage.Off
        };
        shrubSurface.matProps.SetFloat("_RootFade",1);
        shrubSurface.matProps.SetVector("_Fade",new Vector4(0,0,30,39));
        foreach (var building in NeonMapUrbanLayout.Shared.Buildings)
        {
            if (!building.Placed || !building.ExternalModel) continue;
            int model=System.Array.IndexOf(models,building.SourceAssetId);
            if (model<0) continue;
            var key=Sector(building.Center);
            if (!sectors.TryGetValue(key,out var block)) sectors.Add(key,block=new List<Front>());
            block.Add(new Front {building=building,model=model});
        }
        ready=true;
    }

    void Collect(Vector2 eye)
    {
        Front parking=null;float nearestParking=58f*58f;
        plantedBeds.Clear();
        foreach (var batch in visible) batch.Clear();
        var origin=Sector(eye);
        for (int z=-1; z<=1; z++)
        for (int x=-1; x<=1; x++)
        {
            if (!sectors.TryGetValue(origin+new Vector2Int(x,z),out var block)) continue;
            foreach (var front in block)
            {
                var b=front.building;
                if ((b.Center-eye).sqrMagnitude>SectorSize*SectorSize ||
                    !streamer.IsChunkLoaded(new Vector2Int(b.ChunkX,b.ChunkZ))) continue;
                if (!front.positioned)
                {
                    var ground=NeonMapBuildingPhysicalEnvelope.Ground(b,out _);
                    front.pose=Matrix4x4.TRS(new Vector3(b.Center.x,ground,b.Center.y),
                        Quaternion.Euler(0,b.Yaw,0),Vector3.one*b.UniformScale);
                    front.positioned=true;
                }
                visible[front.model].Add(front.pose);
                // The right-hand recess of this module has a 4.63 m clear parallel bay.
                // Keep the real car at 1:1 scale and clear the gate and the service wall.
                float distance=(b.Center-eye).sqrMagnitude;
                if(front.model==1 && parkedModel && parkedModel.Size.z+.12f<=4.63f*b.UniformScale && distance<nearestParking)
                { nearestParking=distance;parking=front; }
                if ((front.model==1 || front.model==3) && plantedBeds.Count<8 && (b.Center-eye).sqrMagnitude<45*45)
                {
                    bool apartment=front.model==1;
                    float centre=apartment ? 3.10f : 0f,dx=apartment ? 3.42f : 2.09f;
                    float bedDepth=apartment ? 3.47f : 4.695f;
                    for(int side=-1;side<=1;side+=2)
                        plantedBeds.Add(front.pose*Matrix4x4.TRS(new Vector3(centre+side*dx,.33f,bedDepth),
                            Quaternion.Euler(0,side<0?180:0,0),new Vector3(.36f,.60f,.52f)));
                }
            }
        }
        if(parked)
        {
            if(parking!=null)
            {
                var b=parking.building;
                var floor=parking.pose.MultiplyPoint3x4(new Vector3(4.9f,.057f,1.75f));
                float wheelBase=parkedModel.WheelPositions[0].y-parkedModel.WheelRadius;
                parked.transform.SetPositionAndRotation(floor-Vector3.up*wheelBase,Quaternion.Euler(0,b.Yaw+90,0));
            }
            if(parked.activeSelf!=(parking!=null))parked.SetActive(parking!=null);
        }
        lastEye=eye;
        revision=streamer.ChunkRevision;
    }

    void OnDisable()
    {
        if(parked)parked.SetActive(false);
        revision=-1;
    }

    void LateUpdate()
    {
        if (!SystemInfo.supportsInstancing || !NeonReferenceWorldRevision.Enabled ||
            !NeonMapUrbanLayout.Ready || QualitySettings.GetQualityLevel()<2)
        {
            if(parked && parked.activeSelf){parked.SetActive(false);revision=-1;}
            return;
        }
        if (!view || !view.isActiveAndEnabled) view=Camera.main;
        if (!streamer)
        {
            streamer=FindAnyObjectByType<NeonWorldStreamer>();
            revision=-1;
        }
        if (!view || !streamer) return;
        if (!ready) Initialize();
        Vector3 position=view.transform.position;
        var eye=new Vector2(position.x,position.z);
        if (revision!=streamer.ChunkRevision || (eye-lastEye).sqrMagnitude>36) Collect(eye);
        if(shrub && plantedBeds.Count>0)
        {
            shrubSurface.matProps.SetVector("_FadeOrigin",new Vector4(position.x,position.y,position.z,1));
            Graphics.RenderMeshInstanced(shrubSurface,shrub,0,plantedBeds);
        }
        for (int model=0; model<meshes.Length; model++)
        {
            var instances=visible[model];
            if (instances.Count==0) continue;
            var mesh = NeonCityLighting.NightActive ? meshes[model] : daylightMeshes[model];
            for (int surface=0; surface<surfaces.Length; surface++)
                Graphics.RenderMeshInstanced(surface == 0 && !NeonCityLighting.NightActive ? daylightBrick : surfaces[surface],mesh,surface,instances);
        }
    }
}

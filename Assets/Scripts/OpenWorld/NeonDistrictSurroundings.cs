using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Decorative planting and service yards. All positions are derived from the
// published map in metres. None of these batches participates in physics.
internal sealed partial class NeonDistrictSurroundings : MonoBehaviour
{
    enum Surface { Crown, Fir, Trunk, Hedge, Concrete, Steel, Timber }
    struct Item { public Surface surface; public Matrix4x4 pose; }
    sealed class Yard
    {
        public NeonMapUrbanLayout.Building building;
        public List<Item> items;
    }
    const float CellSize=80;
    readonly Dictionary<Vector2Int,List<Yard>> lots=new();
    readonly List<Yard> nearby=new(100);
    readonly List<Matrix4x4>[] batches=new List<Matrix4x4>[7];
    static Mesh[] meshes;
    static Material[] materials;
    MaterialPropertyBlock foliage;
    Camera view;
    NeonWorldStreamer stream;
    Vector2 priorEye;
    int previousLevel=-1,previousRevision=-1;
    bool indexed, needsMore;
    Vector2 eye;
    static Vector2Int Cell(Vector2 point)=>Vector2Int.FloorToInt(point/CellSize);
    static Vector3 Ground(Vector2 point)=>new Vector3(point.x,NeonExactMapTerrain.SurfaceHeight(point.x,point.y),point.y);
    static void Bin<T>(Dictionary<Vector2Int,List<T>> bins,Vector2 point,T value)
    {
        var key=Cell(point);
        if(!bins.TryGetValue(key,out var entries))bins.Add(key,entries=new List<T>());
        entries.Add(value);
    }
    static void PrepareMaterials()
    {
        if(materials!=null && materials[0])return;
        var cube=Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        meshes=new[]{Resources.Load<Mesh>("NeonForest/WoodlandBroadleaf"),Resources.Load<Mesh>("NeonForest/WoodlandFir"),
            Resources.GetBuiltinResource<Mesh>("Cylinder.fbx"),Resources.Load<Mesh>("NeonForest/ShrubMiddlePart0"),cube,cube,cube};
        string[] paths={"NeonForest/WoodlandFoliage","NeonForest/WoodlandFoliage","NeonCityGreen/Tree0Bark",
            "NeonMap/ParcelFrontage/ShrubShared0","Workshop42/brushed_concrete_03","QuartierFontanelles/Werkstattlack","FontanellesHouse/Materials/Pale timber floor"};
        materials=new Material[paths.Length];
        for(int i=0;i<paths.Length;i++)
        {
            var source=Resources.Load<Material>(paths[i]);
            if(!source)throw new InvalidOperationException("Missing district surface "+paths[i]);
            materials[i]=source.enableInstancing ? source : new Material(source){enableInstancing=true,name="District "+source.name};
        }
    }
    internal static void CollectWarmup(Action<Material,Mesh,int,bool> add)
    {
        PrepareMaterials();
        for(int i=0;i<materials.Length;i++)add(materials[i],meshes[i],0,true);
    }
    void Index()
    {
        PrepareMaterials();
        for(int i=0;i<batches.Length;i++)batches[i]=new List<Matrix4x4>(256);
        foliage=new MaterialPropertyBlock();
        foliage.SetFloat("_RootFade",1);
        foreach(var b in NeonMapUrbanLayout.Shared.Buildings)
        {
            if(!b.Placed)continue;
            if(NeonExteriorPlaces.ReplacesYard(b.Id)){IndexWall(b);continue;}
            Bin(lots,b.Center,new Yard{building=b});
            IndexWall(b);
        }
        IndexVerges();
        indexed=true;
    }
    static bool Free(Vector2 point,float radius)
    {
        if(NeonExactMapTerrain.WaterAt(point.x,point.y,out _) || NeonMapUrbanLayout.VegetationOccupied(point,radius) ||
            NeonExactBuildingLayout.VegetationOccupied(point,radius))return false;
        var road=NeonExactRoadLayout.Shared.Nearest(point);
        return road.Segment!=null && road.DistanceMetres>road.Segment.HalfCorridorWidth+radius+1f;
    }
    static void Put(List<Item> items,Surface surface,Vector3 p,float yaw,Vector3 size)
        =>items.Add(new Item{surface=surface,pose=Matrix4x4.TRS(p,Quaternion.Euler(0,yaw,0),size)});
    static void Grow(List<Item> items,Vector2 p,float height,float yaw,bool fir)
    {
        if(!Free(p,2.2f) || !NeonExactMapTerrain.NativeGroundIsGreen(p,out _))return;
        var ground=Ground(p);
        Put(items,Surface.Trunk,ground+Vector3.up*(height*.235f),yaw,new Vector3(height*.037f,height*.237f,height*.04f));
        Put(items,fir?Surface.Fir:Surface.Crown,ground,yaw,new Vector3(height*(fir?1.28f:1.09f),height,height));
        if(!fir)Put(items,Surface.Crown,ground+new Vector3(height*.10f,height*.05f,0),yaw+61,new Vector3(height*.82f,height*.81f,height*.83f));
    }
    static void Plan(Yard yard)
    {
        var b=yard.building;
        var shape=NeonMapBuildingPhysicalEnvelope.For(b);
        var items=yard.items=new List<Item>(42);
        var front=shape.Front;var right=shape.Right;
        bool industry=b.SourceAssetId!=null && (b.SourceAssetId.Contains("metal") || b.SourceAssetId.Contains("logistics") || b.SourceAssetId.Contains("factory"));
        var rear=shape.Center-front*(shape.Size.y*.5f+4.5f);
        float yaw=Mathf.Atan2(front.x,front.y)*Mathf.Rad2Deg;
        // Leave the frontage, driveway and plot entrances open. Independent
        // footprint checks keep rows clear on narrow and irregular blocks.
        for(int i=-2;i<=2;i++)
        {
            float jitter=Mathf.Repeat((b.PaletteSeed+i*17)*.38197f,1);
            var p=rear+right*(i*7.7f)+front*(jitter*2-1);
            Grow(items,p-front*(6.8f+jitter*3),6.8f+jitter*4.6f,yaw+i*57,industry && i%2==0);
            if(!Free(p,2))continue;
            var g=Ground(p);
            if(industry){
                Put(items,Surface.Concrete,g+Vector3.up*.34f,yaw,new Vector3(3.7f,.7f,.4f));
                Put(items,Surface.Steel,g+Vector3.up*1.12f,yaw,new Vector3(3.7f,.07f,.07f));
                for(int side=-1;side<=1;side+=2)
                    Put(items,Surface.Steel,g+new Vector3(right.x,0,right.y)*side*1.7f+Vector3.up*.77f,yaw,new Vector3(.08f,.78f,.08f));
            }
            else Put(items,Surface.Hedge,g,yaw,new Vector3(1.45f,1.35f,1.25f));
        }
        var flank=shape.Center+right*(shape.Size.x*.5f+6.35f);
        if(!Free(flank,4.45f))return;
        var basePoint=Ground(flank);
        if(Mathf.Abs(Ground(flank+front*3.6f).y-basePoint.y)>.20f || Mathf.Abs(Ground(flank-right*2.5f).y-basePoint.y)>.16f)return;
        Put(items,Surface.Concrete,basePoint+Vector3.up*.037f,yaw,new Vector3(5.6f,.075f,6.8f));
        for(int side=-1;side<=1;side+=2)
        {
            var kerb=basePoint+new Vector3(right.x,0,right.y)*(side*2.82f);
            Put(items,Surface.Concrete,kerb+Vector3.up*.105f,yaw,new Vector3(.15f,.21f,6.8f));
        }
        if(industry){
            var stack=basePoint+new Vector3(front.x,0,front.y)*1.75f;
            for(int row=0;row<4;row++){
                for(int slat=0;slat<5;slat++)
                    Put(items,Surface.Timber,stack+new Vector3(right.x,0,right.y)*((slat-2)*.26f)+Vector3.up*(.22f+row*.16f),yaw,new Vector3(.21f,.05f,.85f));
                Put(items,Surface.Timber,stack+Vector3.up*(.14f+row*.16f),yaw,new Vector3(1.18f,.10f,.56f));
            }
        }else{
            for(int bay=-1;bay<=1;bay++){
                var stop=basePoint+new Vector3(right.x,0,right.y)*(bay*1.68f)+new Vector3(front.x,0,front.y)*2.45f;
                Put(items,Surface.Concrete,stop+Vector3.up*.145f,yaw,new Vector3(1.26f,.14f,.28f));
            }
        }
    }
    // Plant shelterbelts in unbuilt green parcels around the urban fringe.
    // A row follows the local road bearing; gaps, a second staggered row and
    // different crown heights keep the skyline from becoming a straight wall.
    readonly Dictionary<Vector2Int,List<Item>> belts=new();
    List<Item> Shelterbelt(Vector2Int cell)
    {
        var trees=new List<Item>(60);
        belts.Add(cell,trees);
        bool urban=false;
        for(int dz=-1;dz<=1 && !urban;dz++)for(int dx=-1;dx<=1;dx++)
            if(lots.ContainsKey(cell+new Vector2Int(dx,dz))){urban=true;break;}
        if(!urban)return trees;
        var rng=new System.Random(unchecked(cell.x*73856093 ^ cell.y*19349663));
        var centre=new Vector2((cell.x+.24f+(float)rng.NextDouble()*.52f)*CellSize,
            (cell.y+.22f+(float)rng.NextDouble()*.56f)*CellSize);
        var road=NeonExactRoadLayout.Shared.Nearest(centre);
        if(road.Segment==null)return trees;
        var axis=road.TangentXZ;var normal=new Vector2(-axis.y,axis.x);
        for(int row=0;row<2;row++)for(int k=-3;k<=3;k++)
        {
            float variation=(float)rng.NextDouble();
            if(variation<.16f)continue;
            var pt=centre+axis*(k*8.4f+row*3.5f+variation*2)+normal*(row*5.2f+variation*2.6f);
            Grow(trees,pt,7.2f+variation*6.1f,variation*290f+k*39,row==1 && k%3==0);
        }
        return trees;
    }
    void AddBelts(Vector2Int centre,int level)
    {
        int radius=level>=5?4:2;
        int planned=0;
        for(int ring=0;ring<=radius;ring++)
        for(int z=-ring;z<=ring;z++)for(int x=-ring;x<=ring;x++)
        {
            if(Mathf.Max(Mathf.Abs(x),Mathf.Abs(z))!=ring)continue;
            var cell=centre+new Vector2Int(x,z);
            if(!belts.TryGetValue(cell,out var belt))
            {
                if(planned>=3){needsMore=true;continue;}
                belt=Shelterbelt(cell);planned++;
            }
            foreach(var item in belt)
            {
                var dst=batches[(int)item.surface];
                if(dst.Count<(level>=5?950:340))dst.Add(item.pose);
            }
        }
    }
    void Collect(int level)
    {
        int radius=level>=5 ? 3:2;
        float range=level>=5?210:131;
        nearby.Clear();
        var cell=Cell(eye);
        for(int z=-radius;z<=radius;z++)for(int x=-radius;x<=radius;x++)
            if(lots.TryGetValue(cell+new Vector2Int(x,z),out var list))
                foreach(var yard in list)
                    if((yard.building.Center-eye).sqrMagnitude<range*range && stream.IsChunkLoaded(new Vector2Int(yard.building.ChunkX,yard.building.ChunkZ)))nearby.Add(yard);
        nearby.Sort(CompareYards);
        foreach(var batch in batches)batch.Clear();
        needsMore=false;
        int built=0;
        foreach(var yard in nearby)
        {
            if(yard.items==null){if(built>=4){needsMore=true;continue;}Plan(yard);built++;}
            foreach(var item in yard.items){
                int index=(int)item.surface;
                if(batches[index].Count >= (level>=5?850:270))continue;
                if(index==(int)Surface.Hedge && batches[index].Count>=(level>=5?27:12))continue;
                batches[index].Add(item.pose);
            }
        }
        AddBelts(cell,level);
    }
    int CompareYards(Yard a,Yard b)=>((a.building.Center-eye).sqrMagnitude).CompareTo((b.building.Center-eye).sqrMagnitude);
    void LateUpdate()
    {
        int level=QualitySettings.GetQualityLevel();
        bool exterior=level>=3 && !NeonGraphicsQuality.LegacyProfile && !NeonGraphicsQuality.InteriorShadowsActive &&
            !NeonDestinationPresentation.ShowroomVisitor && NeonMapRebuildMode.Enabled && NeonMapUrbanLayout.Ready;
        if(!exterior){if(previousLevel>=0)Suspend();return;}
        if(!view || !view.isActiveAndEnabled)view=Camera.main;
        if(!stream)stream=FindAnyObjectByType<NeonWorldStreamer>();
        if(!view || !stream)return;
        if(!indexed)Index();
        var pos=view.transform.position;eye=new Vector2(pos.x,pos.z);
        bool moved=(eye-priorEye).sqrMagnitude>36 || previousLevel!=level || stream.ChunkRevision!=previousRevision;
        if(moved || needsMore)Collect(level);
        if(moved){RefreshMarks(level);priorEye=eye;previousRevision=stream.ChunkRevision;previousLevel=level;}
        UpdateDistrictProbe(level);
        foliage.SetVector("_FadeOrigin",new Vector4(pos.x,pos.y,pos.z,1));
        foliage.SetVector("_Fade",level>=5?new Vector4(0,0,252,315):new Vector4(0,0,120,158));
        for(int i=0;i<batches.Length;i++){
            if(batches[i].Count==0)continue;
            var rp=new RenderParams(materials[i]){matProps=i<=3?foliage:null,shadowCastingMode=ShadowCastingMode.On,
                receiveShadows=true,lightProbeUsage=LightProbeUsage.Off};
            Graphics.RenderMeshInstanced(rp,meshes[i],0,batches[i]);
        }
    }
    void Suspend()
    {
        foreach(var p in marks)if(p)p.enabled=false;
        foreach(var slot in districtCaptures)if(slot.probe)slot.probe.enabled=false;
        previousLevel=-1;
    }
    void OnDisable()=>Suspend();
}
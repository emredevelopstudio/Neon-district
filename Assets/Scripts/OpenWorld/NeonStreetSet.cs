using System.Collections.Generic;
using NeonDistrict.LivingCity;
using UnityEngine;

// Local coordinates in metres. The completed meshes move with their streamed owner.
internal sealed class NeonStreetSet : MonoBehaviour
{
    readonly Dictionary<Material,NeonPilotBatch> batches = new();
    readonly List<Material> owned = new();
    readonly List<Light> pools = new();
    Material steel, concrete, enamel, teal, lettering, whiteTube, cyanTube, redTube, rubber;
    Material oxide, marine, zinc;
    readonly List<MeshRenderer> propShadows = new();
    readonly List<Transform> streetTrees = new();
    readonly List<MeshRenderer> treeCards = new();
    readonly List<MeshRenderer[]> treeSections = new();
    NeonForestBank.Species streetSpecies;
    MaterialPropertyBlock treeFade;
    bool? fullStreetTrees;
    bool? lastPremium;
    bool clubFront;
    Transform parkedCars;

    internal static NeonStreetSet Build(Transform owner,Vector3 position,Quaternion rotation,
        NeonDestinations.Site site,float kerb=0)
    {
        var set = new GameObject(site == null ? "Boulevard / Nachtlinie" : site.Name+" / street furniture").AddComponent<NeonStreetSet>();
        set.Palette();
        if (site == null) set.Boulevard(kerb);
        else if (site == NeonDestinations.Drift) set.Quay();
        else set.Club();
        foreach (var batch in set.batches) batch.Value.Finish(batch.Key != set.rubber && batch.Key != set.lettering);
        set.batches.Clear();
        set.transform.SetParent(owner,false);
        set.transform.SetPositionAndRotation(position,rotation);
        set.SetNight(NeonCityLighting.NightActive);
        return set;
    }

    Material Paint(string name,Color color,float metal,float gloss,float emission=0)
    {
        var material = new Material(steel) {name=name};
        material.SetColor("_BaseColor",color);
        material.SetFloat("_Metallic",metal); material.SetFloat("_Smoothness",gloss);
        if (emission>0)
        {
            material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor",color*emission);
        }
        owned.Add(material);
        return material;
    }
    void Palette()
    {
        steel=NeonCity40.Material("MetalDark");
        concrete=Resources.Load<Material>("NeonAutobahn20/Concrete");
        rubber=NeonCity40.Material("Rubber");
        enamel=Paint("Graphite enamel",new Color(.12f,.16f,.18f),.45f,.63f);
        teal=Paint("Petrol enamel",new Color(.085f,.32f,.34f),.4f,.61f);
        lettering=Paint("Reflective ivory",new Color(.85f,.78f,.61f),.24f,.58f);
        whiteTube=Paint("Warm fluorescent tube",new Color(1,.69f,.37f),.12f,.7f,4.3f);
        cyanTube=Paint("Ice blue neon glass",new Color(.12f,.87f,1),.18f,.7f,4);
        redTube=Paint("Cherry neon glass",new Color(1,.085f,.19f),.15f,.7f,4.4f);
    }
    NeonPilotBatch Batch(Material m)
    {
        if (!batches.TryGetValue(m,out var batch)) batches.Add(m,batch=new NeonPilotBatch(transform,m.name,m));
        return batch;
    }
    void Box(Material m,float x,float y,float z,float width,float height,float depth) =>
        Batch(m).Box(new Vector3(x,y,z),new Vector3(width,height,depth));
    void Pipe(Material m,Vector3 a,Vector3 b,float radius) => Batch(m).Cylinder(a,b,radius,radius,8);
    void Model(GameObject asset,Vector3 position,float yaw,float height=0, Transform parent=null)
    {
        if (!asset) return;
        var model=Instantiate(asset,parent ? parent : transform,false);
        model.transform.SetLocalPositionAndRotation(position,Quaternion.Euler(0,yaw,0));
        // These displays share source prefabs with interactive props. Keep the existing driveable area.
        foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled=false;
        var renderers=model.GetComponentsInChildren<MeshRenderer>();
        foreach(var renderer in renderers)
            if(renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On) propShadows.Add(renderer);
        if (height<=0) return;
        if (renderers.Length==0) return;
        Bounds bounds=renderers[0].bounds;
        foreach (var r in renderers) bounds.Encapsulate(r.bounds);
        float scale=height/Mathf.Max(.01f,bounds.size.y);
        model.transform.localScale*=scale;
        model.transform.localPosition+=Vector3.up*(position.y-bounds.min.y)*scale;
    }
    void Prop(string id,float x,float y,float z,float angle=0) =>
        Model(Resources.Load<GameObject>("NeonWorldLife/Prefabs/"+id),new Vector3(x,y,z),angle);
    void Label(string words,Vector3 position,float yaw,float width)
    {
        var label=new GameObject(words).AddComponent<TextMesh>();
        label.transform.SetParent(transform,false);
        label.transform.SetLocalPositionAndRotation(position,Quaternion.Euler(0,yaw,0));
        label.anchor=TextAnchor.MiddleCenter; label.fontSize=72; label.characterSize=.20f;
        label.text=words; label.color=new Color(.92f,.89f,.79f);
        label.gameObject.AddComponent<NeonAutobahnDepthText>().Configure(label);
        float len=label.GetComponent<MeshRenderer>().localBounds.size.x;
        label.transform.localScale=Vector3.one*(width/Mathf.Max(.05f,len));
    }
    void Pool(Vector3 lens,Vector3 aim,Color color,float power,float range)
    {
        var l=new GameObject("Local pool").AddComponent<Light>();
        l.transform.SetParent(transform,false);
        l.transform.SetLocalPositionAndRotation(lens,Quaternion.LookRotation(aim-lens));
        l.type=LightType.Spot; l.range=range; l.intensity=power;
        l.spotAngle=105; l.innerSpotAngle=50; l.color=color; l.shadows=LightShadows.None;
        l.enabled=false; pools.Add(l);
    }
    internal void SetNight(bool value)
    {

        bool premium=NeonGraphicsQuality.PremiumSurfacesActive;
        if (lastPremium!=premium)
        {
            foreach (var r in propShadows) r.shadowCastingMode=premium
                ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            lastPremium=premium;
        }
        if (clubFront && premium && !parkedCars)
        {
            parkedCars=new GameObject("Parked club cars").transform;
            parkedCars.SetParent(transform,false);
            foreach(int side in new[]{-1,1})
            {
                var car=CityTrafficVehicleCatalog.Get(side<0?"traffic_bmw_e46":"traffic_vw_polo");
                if(car && car.Prefab)
                {
                    Model(car.Prefab,new Vector3(side*29,0,-4),side<0?24:152,0,parkedCars);
                    NeonTyreSeating.BindClub(parkedCars.GetChild(parkedCars.childCount-1),car.WheelPaths);
                }
            }
        }
        if(parkedCars) parkedCars.gameObject.SetActive(premium);
        int budget=premium ? pools.Count : 4;
        for (int i=0;i<pools.Count;i++) pools[i].enabled=value && i<budget;
    }
    void Club()
    {
        clubFront=true;
        // Origin at the centre of the club canopy's leading edge, +Z towards the back wall.
        for (int bay=-4;bay<=4;bay++)
        {
            float x=bay*10.7f;
            Box(enamel,x,2.3f,11.8f,.4f,4.6f,.52f);
            Box(teal,x,4.2f,10.25f,9.9f,.5f,1.05f);
            Box(bay%3==0 ? redTube : cyanTube,x,3.91f,9.72f,8.8f,.085f,.12f);
            for(int slat=0;slat<6;slat++) Box(steel,x+2.8f,2.25f+slat*.13f,11.52f,2.5f,.075f,.30f);
            Pipe(steel,new Vector3(x-4.8f,4.44f,2.7f),new Vector3(x+4.8f,4.44f,2.7f),.11f);
            Pipe(teal,new Vector3(x-4.8f,4.42f,3.1f),new Vector3(x+4.8f,4.42f,3.1f),.08f);
            if ((bay&1)==0)
                Pool(new Vector3(x,4.3f,3),new Vector3(x,.3f,9),new Color(.53f,.74f,1),40,16);
        }
        foreach (int side in new[]{-1,1})
        {
            float x=side*24;
            if (side<0)
            {
                const float fasciaCenter=-2*10.7f;
                Box(enamel,fasciaCenter,4.98f,-.25f,6f,.82f,.40f);
                Box(redTube,fasciaCenter,4.61f,-.49f,5.8f,.06f,.09f);
                Label("REIFENDIENST",new Vector3(fasciaCenter,4.99f,-.48f),0,4.65f);
            }
            else
            {
                Box(enamel,x,4.98f,-.25f,11.5f,1.35f,.40f);
                Box(redTube,x,4.33f,-.49f,11.3f,.085f,.09f);
                Label("NACHTWERK",new Vector3(x,5,-.48f),0,9);
            }
            Prop("utility_box_01",x+4,0,8.3f,180);
            Prop("tool_cart",x-2,0,5.1f,12);
            for(int stack=0;stack<3;stack++) for(int row=0;row<(stack==0?3:2);row++)
                Prop("old_tyre",x+stack*.94f,row*.235f,-1.5f,stack*34+row*17);
            Box(concrete,x, .40f,-4.8f,5.6f,.76f,.62f);
            for(int j=-2;j<=2;j++) Box(lettering,x+j,.55f,-5.12f,.44f,.22f,.04f);
        }
        // Slotted forecourt drains define the edges of the shallow wet bays.
        foreach (int side in new[]{-1,1})
        {
            Box(steel,side*15,.015f,.7f,.29f,.028f,6);
            for (int slot=0;slot<18;slot++) Box(enamel,side*15,.034f,-2.05f+slot*.32f,.20f,.014f,.12f);
        }
        Prop("portable_generator",-15,0,6,15);
    }
    Material FreightPaint(string name,Color color)
    {
        var m=Paint(name,color,.46f,.58f);
        m.SetTexture("_BaseMap",Resources.Load<Texture2D>("Workshop50/painted_metal_shutter_diff_2k"));
        m.SetTexture("_BumpMap",Resources.Load<Texture2D>("Workshop50/painted_metal_shutter_nor_gl_2k"));
        m.SetTexture("_MetallicGlossMap",Resources.Load<Texture2D>("Workshop50/shutter_metallic_smoothness"));
        m.EnableKeyword("_METALLICSPECGLOSSMAP");
        m.SetTextureScale("_BaseMap",new Vector2(.47f,.52f)); m.EnableKeyword("_NORMALMAP");
        m.SetFloat("_BumpScale",.72f);
        return m;
    }
    void Freight(float x,float y,float z,Material paint,string serial)
    {
        const float w=2.44f,h=2.59f,len=12.18f;
        Box(paint,x,y+h*.5f,z,w,h,len);
        foreach(int side in new[]{-1,1})
        {
            float flank=x+side*w*.5f;
            for(int rib=0;rib<26;rib++) Box(paint,flank,y+1.29f,z-5.65f+rib*.45f,.09f,2.33f,.12f);
            for(int end=-1;end<=1;end+=2) for(int top=0;top<=1;top++)
                Box(zinc,flank,y+.12f+top*2.35f,z+end*5.96f,.19f,.24f,.25f);
            Box(paint,x+side*.59f,y+1.28f,z-6.12f,1.12f,2.4f,.10f);
            Box(zinc,x+side*.72f,y+1.25f,z-6.2f,.055f,2.22f,.07f);
        }
        Label(serial,new Vector3(x-1.28f,y+1.65f,z+.55f),90,4.5f);
    }
    void Quay()
    {
        oxide=FreightPaint("Oxide red cargo",new Color(.82f,.34f,.18f));
        marine=FreightPaint("Baltic teal cargo",new Color(.22f,.65f,.72f));
        zinc=Paint("Container corner castings",new Color(.61f,.59f,.48f),.76f,.49f);
        for(int bay=0;bay<4;bay++)
        {
            float z=193.2f+bay*13.3f;
            Freight(131,0,z,bay%2==0?oxide:marine,"SHF   0"+(27+bay));
            if(bay!=2) Freight(131,2.59f,z,bay%2==0?marine:oxide,"NORD  /  KAI");
            Freight(134,0,z,marine,"HLC   72");
        }
        // Light the actual gantry trusses from their service platforms.
        foreach (int z in new[]{104,247})
        {
            Pool(new Vector3(128,2,z-5),new Vector3(136,17,z),new Color(.42f,.71f,1),1150,39);
            Pool(new Vector3(143,19,z-2),new Vector3(166,23,z),new Color(.6f,.84f,1),750,38);
            Box(cyanTube,132,14.95f,z-6.87f,1.4f,.16f,.12f);
            Box(redTube,191.6f,24.76f,z,.32f,.25f,.32f);
        }
        foreach(int z in new[]{155,166,190,205,222})
        {
            Batch(concrete).Cylinder(new Vector3(126,0,z),new Vector3(126,1,z),.4f,.33f,10);
            Box(whiteTube,126,.75f,z,.68f,.065f,.68f);
            if(z<185) continue;
            Pipe(zinc,new Vector3(126,1,z),new Vector3(126,1,z+6.3f),.043f);
            Pipe(zinc,new Vector3(126,0,z+6.3f),new Vector3(126,1.15f,z+6.3f),.06f);
        }
        Prop("industrial_pastic_container",130,0,187,90);
        Prop("wooden_crate_01",133,0,185,9);
        Prop("hand_truck",129,0,189,25);
        Prop("barrel_03",127,0,190,-8);
        foreach(int z in new[]{194,218,237})
        {
            Pipe(steel,new Vector3(127,0,z),new Vector3(127,7,z),.13f);
            Box(enamel,127,7,z,.95f,.36f,.75f);
            Box(whiteTube,127,6.79f,z,.78f,.075f,.61f);
            Pool(new Vector3(127,6.75f,z),new Vector3(130,1,z+3),NeonYardLightCones.Sodium,240,28);
        }
        // Broken wet tyre arcs, two contact patches on the existing drift apron.
        for(int track=0;track<2;track++) for(int i=0;i<31;i++)
        {
            if(i%13==0) continue;
            float r=12+track*1.57f, a=(i*3.65f+18)*Mathf.Deg2Rad, b=a+.062f;
            Vector3 P(float angle,float radius) => new Vector3(107+Mathf.Cos(angle)*radius,.012f,185+Mathf.Sin(angle)*radius);
            Batch(rubber).UpQuad(P(a,r),P(a,r+.19f),P(b,r+.19f),P(b,r));
        }
    }
    void Boulevard(float kerb)
    {
        // Opposite staggered pools keep both the carriageway and shop thresholds legible.
        for(int i=0;i<9;i++)
        {
            int side=(i&1)==0?1:-1;
            float x=side*(kerb+1.1f), z=-12+i*10.5f;
            Pipe(steel,new Vector3(x,0,z),new Vector3(x,6.8f,z),.10f);
            Pipe(steel,new Vector3(x,6.7f,z),new Vector3(x-side*2.8f,7.25f,z),.084f);
            Box(enamel,x-side*2.8f,7.22f,z,1.08f,.20f,.49f);
            Box(whiteTube,x-side*2.8f,7.10f,z,.91f,.055f,.42f);
            Pool(new Vector3(x-side*2.8f,7.05f,z),new Vector3(x-side*4.2f,0,z+2),NeonYardLightCones.Sodium,210,30);
        }
        // Cantilevered passenger shelter with route board, slatted screen and seating.
        float k=kerb+1.8f;
        Box(enamel,-k-1,2.72f,12,2.5f,.22f,7.4f);
        Box(cyanTube,-k+.25f,2.60f,12,.07f,.08f,7.2f);
        for(int i=-1;i<=1;i++)
        {
            Box(steel,-k-1.8f,1.35f,12+i*3,.12f,2.7f,.12f);
            for(int j=0;j<5;j++) Box(teal,-k-1.84f,1.08f+.18f*j,12+i*2.2f,.1f,.10f,2.12f);
        }
        Box(teal,-k,2.2f,8.6f,.18f,1.07f,1.04f);
        Label("H",new Vector3(-k+.11f,2.23f,8.6f),-90,.62f);
        Prop("painted_wooden_bench",-k-1,0,12,90);
        Prop("metal_trash_can",-k,0,16,25);
        Prop("utility_box_01",k,0,7,90);
        Model(Resources.Load<GameObject>("NeonDowntown/Props/Hydrant"),new Vector3(k,.03f,3),30,.8f);
        var planting=Resources.Load<NeonForestBank>("NeonForest/Bank");
        streetSpecies=planting.species[2];
        treeFade=new MaterialPropertyBlock();
        for(int i=0;i<3;i++)
        {
            float z=28+i*19, x=(i%2==0?-1:1)*(kerb+2.3f);
            Box(concrete,x,.17f,z,2.1f,.34f,2.1f);
            Box(NeonCity40.Material("Soil"),x,.343f,z,1.85f,.024f,1.85f);
            NeonStreetPlanting.Place(transform,planting.ferns[0],new Vector3(x-.36f,.34f,z+.27f),
                new Vector3(.92f,.42f,.85f),i*71);
            NeonStreetPlanting.Place(transform,planting.wildflowers[0],new Vector3(x+.42f,.34f,z-.31f),
                new Vector3(.73f,.35f,.66f),i*37);
            if(i==0)
            {
                // Low foliage in the pharmacy bed leaves the entire fascia visible.
                NeonStreetPlanting.Place(transform,planting.shrubsMiddle[0],new Vector3(x,.34f,z),
                    new Vector3(1.63f,.81f,1.19f),26f);
                continue;
            }
            // Reuse the prepared deciduous street LOD, including its original bark and foliage materials.
            var trunk=new GameObject("Street tree").transform;
            trunk.SetParent(transform,false);
            trunk.SetLocalPositionAndRotation(new Vector3(x,.32f,z),Quaternion.Euler(0,i*111,0));
            trunk.localScale=Vector3.one*5.2f;
            streetTrees.Add(trunk);
            var sections=new MeshRenderer[streetSpecies.middle.Length];
            for(int part=0;part<sections.Length;part++)
            {
                var child=new GameObject("Tree section",typeof(MeshFilter),typeof(MeshRenderer));
                child.transform.SetParent(trunk,false);
                child.GetComponent<MeshFilter>().sharedMesh=streetSpecies.middle[part].mesh;
                sections[part]=child.GetComponent<MeshRenderer>();
                sections[part].sharedMaterial=streetSpecies.middle[part].material;
            }
            treeSections.Add(sections);
            var card=new GameObject("Street tree distance view",typeof(MeshFilter),typeof(MeshRenderer));
            card.transform.SetParent(transform,false);
            float h=trunk.localScale.y/streetSpecies.heightFraction;
            card.transform.localPosition=trunk.localPosition+trunk.localRotation*(streetSpecies.crownOffset*trunk.localScale.y)
                -Vector3.up*(streetSpecies.baseFraction*h);
            card.transform.localScale=new Vector3(h*streetSpecies.aspect,h,1);
            card.GetComponent<MeshFilter>().sharedMesh=planting.billboard;
            var portrait=card.GetComponent<MeshRenderer>();
            portrait.sharedMaterial=streetSpecies.views[0];
            portrait.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            portrait.enabled=false;
            treeCards.Add(portrait);
        }
        // Galvanized guard rail and enamel stop marker at the ends of the block.
        for (int i=0;i<5;i++)
        {
            Box(steel,-k,.43f,42+i*2.5f,.12f,.80f,.14f);
            if (i<4) Box(steel,-k+.09f,.66f,43.25f+i*2.5f,.12f,.22f,2.55f);
        }
        Pipe(steel,new Vector3(k,0,24),new Vector3(k,2.8f,24),.045f);
        Box(teal,k,2.55f,24,1.15f,.62f,.07f);
        Label("NORDKAI",new Vector3(k,2.56f,23.95f),0,.94f);
        // Shop windows, pilasters, a projecting fascia and framed, individually lit bays.
        for(int i=0;i<3;i++)
        {
            int side=i==1?-1:1;
            float front=side*(kerb+4.2f), z=14+i*19;
            Box(enamel,front+side*1.6f,2.2f,z,3.3f,4.4f,12.8f);
            Box(teal,front,3.72f,z,1.1f,.83f,13.05f);
            Box(i==1?redTube:cyanTube,front-side*.56f,3.24f,z,.09f,.075f,13.05f);
            Label(i==0?"RADIO   NORD":i==1?"NACHTAPOTHEKE":"FOTO   KINO",
                new Vector3(front-side*.57f,3.72f,i==0 ? z+3.4f : z),side*90,i==0 ? 4.5f : 6.2f);
            for(int bay=-2;bay<=2;bay++)
            {
                Box(steel,front-side*.12f,1.5f,z+bay*2.43f,.28f,2.95f,.18f);
                var glass=NeonCity40.Material(bay%3==0 ? "GlassWarm" : "ShopGlass");
                Box(glass,front-side*.13f,1.57f,z+bay*2.43f+.96f,.15f,2.32f,1.78f);
                Box(enamel,front-side*.23f,1.05f,z+bay*2.43f+.96f,.12f,.06f,1.82f);
                Box(whiteTube,front-side*.19f,2.57f,z+bay*2.43f+.96f,.09f,.09f,1.72f);
            }
            if (i!=1)
            {
                Box(NeonCity40.Material("BrickRed"),front+side*1.9f,5.46f,z+1.4f,2.8f,2.8f,8.8f);
                Box(concrete,front+side*.55f,4.42f,z+1.4f,1.7f,.21f,8.95f);
                Box(steel,front-side*.25f,5.32f,z+1.4f,.075f,.08f,8.8f);
                for (int rail=0;rail<=12;rail++)
                    Box(steel,front-side*.25f,4.89f,z-2.92f+rail*.72f,.045f,.82f,.045f);
                for (int upper=0;upper<3;upper++)
                    Box(NeonCity40.Material(upper==1?"GlassBlue":"GlassWarm"),front+side*.45f,5.58f,z-1.55f+upper*2.92f,.20f,1.72f,1.85f);
                Box(concrete,front+side*1.8f,6.91f,z+1.4f,3.22f,.19f,9.08f);
            }
            Pool(new Vector3(front-side*.6f,3.15f,z),new Vector3(front-side*2.7f,0,z),new Color(1,.68f,.40f),44,14);
        }
    }
    internal void UpdateTrees(Camera camera)
    {
        const float start=16, end=26;
        bool premium=NeonGraphicsQuality.PremiumSurfacesActive;
        if(fullStreetTrees==premium && premium)return;
        for(int i=0;i<treeCards.Count;i++)
        {
            var tree=streetTrees[i];
            var card=treeCards[i];
            if(fullStreetTrees!=premium)
            {
                var p=tree.position;
                treeFade.SetVector("_FadeOrigin",new Vector4(p.x,p.y,p.z,-1));
                treeFade.SetFloat("_RootFade",1);
                treeFade.SetVector("_Fade",new Vector4(0,0,start,end));
                foreach(var section in treeSections[i]) section.SetPropertyBlock(premium?null:treeFade);
                treeFade.SetVector("_Fade",new Vector4(start,end,185,210));
                card.SetPropertyBlock(treeFade);
            }
            var facing=camera.transform.position-tree.position;
            facing.y=0;
            bool near=premium || facing.sqrMagnitude<end*end;
            if(tree.gameObject.activeSelf!=near)tree.gameObject.SetActive(near);
            card.enabled=!premium && facing.sqrMagnitude>start*start;
            if(!card.enabled)continue;
            card.transform.rotation=Quaternion.LookRotation(-facing);
            float angle=Mathf.Atan2(facing.x,-facing.z)*Mathf.Rad2Deg+tree.eulerAngles.y+45;
            var view=streetSpecies.views[Mathf.FloorToInt(Mathf.Repeat(angle,360)/90)];
            if(card.sharedMaterial!=view)card.sharedMaterial=view;
        }
        fullStreetTrees=premium;
    }
    void OnDestroy() { foreach(var material in owned) if(material) Destroy(material); }
}

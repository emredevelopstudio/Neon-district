#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Explicit authoring only. Existing completion prefabs are always retained.
public static partial class NeonVillaCompletionAuthoring
{
    const string Folder="Assets/Resources/VillaCompletion/";
    static Material oak,stone,bronze,black,glow,glass,chrome,plaster,floor,linen;
    public static void Run()
    {
        AssetDatabase.Refresh();
        oak=Resources.Load<Material>("VillaLuxury/Oak");stone=Resources.Load<Material>("VillaLuxury/Marble");
        bronze=Resources.Load<Material>("VillaLuxury/Champagne bronze");black=Resources.Load<Material>("VillaLuxury/Graphite");
        glow=Resources.Load<Material>("VillaLuxury/Warm diffuser");bool newGlass=!File.Exists(Folder+"Clear safety glass.mat");
        glass=Clone("Clear safety glass",Resources.Load<Material>("NeonVillaOutlookGlass"),new Color(.68f,.86f,.90f,.12f),.9f,Vector2.one);
        if(newGlass){glass.SetFloat("_Cull",0);EditorUtility.SetDirty(glass);}
        chrome=Resources.Load<Material>("VillaPrivateSuite/Brushed nickel");linen=Resources.Load<Material>("VillaLuxury/Woven ivory");
        plaster=Clone("Mineral warm plaster",Resources.Load<Material>("VillaPremiumAssets/VillaFacadeStucco"),new Color(.82f,.79f,.73f),.17f,new Vector2(4,3));
        floor=Clone("Honed collection stone",Resources.Load<Material>("SaCalaGarageFloor"),new Color(.43f,.47f,.48f),.37f,new Vector2(16,14));
        Create(false);Create(true);Spa(false);Spa(true);Skin(false);Skin(true);DiningClearance();BetterAssetFit(false);BetterAssetFit(true);PremiumTablet();AssetDatabase.SaveAssets();
        Debug.Log("VILLA COMPLETION AUTHORING PASS: two editable fitted kitchens and interiors; second-villa vestibule, automatic door, refined stair and collection garage.");
    }
    static Material Clone(string name,Material source,Color tint,float smooth,Vector2 repeat)
    {
        string path=Folder+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);if(m!=null)return m;
        if(source==null)throw new InvalidOperationException("Missing material "+name);
        m=new Material(source){name=name};m.SetColor("_BaseColor",tint);m.SetFloat("_Smoothness",smooth);
        m.SetTextureScale("_BaseMap",repeat);m.SetTextureScale("_BumpMap",repeat);AssetDatabase.CreateAsset(m,path);return m;
    }
    static Transform Group(Transform root,string name,Vector3 position)
    {var t=new GameObject(name).transform;t.SetParent(root,false);t.localPosition=position;return t;}
    static GameObject Box(Transform root,string name,Vector3 position,Vector3 size,Material mat,bool solid=false)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(root,false);go.transform.localPosition=position;go.transform.localScale=size;go.GetComponent<Renderer>().sharedMaterial=mat;
        if(!solid)UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());return go;
    }
    static GameObject Model(Transform root,string resource,string name,Vector3 position,Vector3 size,float yaw,bool fitted=true)
    {
        var source=Resources.Load<GameObject>(resource);if(source==null)throw new InvalidOperationException("Missing model "+resource);
        var go=(GameObject)PrefabUtility.InstantiatePrefab(source);go.name=name;go.transform.SetParent(root,false);go.transform.localRotation=Quaternion.Euler(0,yaw,0);
        foreach(var c in go.GetComponentsInChildren<Collider>(true))UnityEngine.Object.DestroyImmediate(c);
        var rr=go.GetComponentsInChildren<Renderer>(true);Bounds b=rr[0].bounds;foreach(var r in rr)b.Encapsulate(r.bounds);
        bool swap=Mathf.Abs(Vector3.Dot(go.transform.right,Vector3.forward))>.7f;
        if(fitted)go.transform.localScale=Vector3.Scale(go.transform.localScale,swap?new Vector3(size.z/b.size.z,size.y/b.size.y,size.x/b.size.x):new Vector3(size.x/b.size.x,size.y/b.size.y,size.z/b.size.z));
        else go.transform.localScale*=Mathf.Min(size.x/b.size.x,Mathf.Min(size.y/b.size.y,size.z/b.size.z));
        b=rr[0].bounds;foreach(var r in rr)b.Encapsulate(r.bounds);go.transform.position+=new Vector3(position.x-b.center.x,position.y-b.min.y,position.z-b.center.z);
        if(resource.Contains("cabinet") || resource.Contains("sink_island") || resource.EndsWith("mixer") || resource.EndsWith("breakfast_island") || resource.EndsWith("appliance_tower"))foreach(var r in rr)
        {
            var mats=r.sharedMaterials;for(int i=0;i<mats.Length;i++)if(mats[i]!=null)
            {
                switch(mats[i].name.ToLowerInvariant())
                {case "front":case "carcass":mats[i]=oak;break;case "surface":mats[i]=stone;break;case "metal":mats[i]=chrome;break;case "glass":mats[i]=glass;break;case "dark":mats[i]=black;break;}
            }r.sharedMaterials=mats;
        }
        return go;
    }
    static void Spot(Transform root,string name,Vector3 position,float range,float intensity,float angle=75)
    {
        var l=Group(root,name,position).gameObject.AddComponent<Light>();l.type=LightType.Spot;l.transform.localRotation=Quaternion.Euler(90,0,0);
        l.range=range;l.intensity=intensity;l.spotAngle=angle;l.innerSpotAngle=angle*.65f;l.color=new Color(1,.89f,.77f);l.shadows=LightShadows.None;
    }
    static void Rod(Transform root,string name,Vector3 a,Vector3 b,float width,Material m)
    {var go=Box(root,name,(a+b)*.5f,new Vector3(width,width,Vector3.Distance(a,b)),m);go.transform.localRotation=Quaternion.LookRotation(b-a);}
    static GameObject Rounded(Transform root,string name,Vector3 position,Vector3 size,float radius,Material mat)
    {
        var verts=new List<Vector3>();var triangles=new List<int>();var uv=new List<Vector2>();const int sides=32;
        for(int ring=0;ring<4;ring++)for(int i=0;i<sides;i++)
        {
            int corner=i/8;float angle=(corner*90+(i%8)*90f/7)*Mathf.Deg2Rad;
            float inset=ring==0||ring==3?.012f:0,rr=Mathf.Max(.015f,radius-inset);
            float x=Mathf.Cos(angle)*(rr)+(corner==0||corner==3?1:-1)*(size.x*.5f-radius);
            float z=Mathf.Sin(angle)*(rr)+(corner<2?1:-1)*(size.z*.5f-radius);
            float y=ring==0?0:ring==1?.012f:ring==2?size.y-.012f:size.y;
            verts.Add(new Vector3(x,y,z));uv.Add(new Vector2(x,z));
        }
        for(int ring=0;ring<3;ring++)for(int i=0;i<sides;i++){int a=ring*sides+i,b=ring*sides+(i+1)%sides;triangles.AddRange(new[]{a,a+sides,b+sides,a,b+sides,b});}
        verts.Add(new Vector3(0,size.y,0));uv.Add(Vector2.zero);for(int i=0;i<sides;i++)triangles.AddRange(new[]{verts.Count-1,3*sides+(i+1)%sides,3*sides+i});
        var mesh=new Mesh{name=name};mesh.SetVertices(verts);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
        string path=Folder+root.root.name+" "+name+".asset";var saved=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(saved!=null){UnityEngine.Object.DestroyImmediate(mesh);mesh=saved;}else AssetDatabase.CreateAsset(mesh,path);
        var go=Group(root,name,position).gameObject;go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=mat;return go;
    }
    static void Pendant(Transform root,string id,Vector3 p,float ceiling,float length)
    {
        Rounded(root,id+" bronze luminaire",p,new Vector3(length,.075f,.20f),.075f,black);
        Rounded(root,id+" opal lens",p-Vector3.up*.015f,new Vector3(length-.08f,.028f,.14f),.045f,glow);
        foreach(float side in new[]{-.35f,.35f})Rod(root,"Suspension cable",p+Vector3.right*(length*side),new Vector3(p.x+length*side,ceiling,p.z),.008f,black);
        Spot(root,id+" downward light",p-Vector3.up*.10f,7,2.5f,85);
    }
    static void Guard(Transform root,string name,Vector3 position,Vector3 size)
    {Box(root,name,position,size,black,true).GetComponent<Renderer>().enabled=false;}
    static void Kitchen(Transform root,bool second)
    {
        float h=second?NeonMeditationVilla.HouseFloor:VillaInteriorEnvironment.HouseElevation;
        if(second)
        {
            foreach(float x in new[]{6.2f,7f,9.8f})Model(root,"VillaCompletion/drawer_cabinet","Fitted kitchen drawers "+x,new Vector3(x,h+.04f,31.2f),new Vector3(.76f,.94f,.68f),180);
            Model(root,"VillaCompletion/appliance_tower","Built-in oven and microwave",new Vector3(10.9f,h+.04f,31.2f),new Vector3(.94f,2.3f,.68f),180);
            Model(root,"VillaCompletion/sink_island","Stone sink cabinet",new Vector3(8.5f,h+.04f,31.2f),new Vector3(1.8f,.94f,.68f),180);
            Model(root,"VillaCompletion/mixer","Curved kitchen mixer",new Vector3(8.5f,h+.98f,31.42f),new Vector3(.2f,.28f,.2f),180);
            Model(root,"VillaCompletion/breakfast_island","Detailed stone breakfast island",new Vector3(8.2f,h+.04f,28.2f),new Vector3(2.5f,.96f,1.1f),180);
            Guard(root,"Fitted rear kitchen guard",new Vector3(8.6f,h+.49f,31.2f),new Vector3(5.85f,.94f,.68f));
            Guard(root,"Island cabinet guard",new Vector3(8.2f,h+.49f,28.2f),new Vector3(2.5f,.94f,1.1f));
            Box(root,"Stone backsplash",new Vector3(8.55f,h+1.31f,31.60f),new Vector3(5.8f,.65f,.045f),stone);
            foreach(float x in new[]{6.25f,7.05f,7.85f,8.65f,9.45f})Model(root,"VillaCompletion/wall_cabinet","Glazed kitchen wall unit "+x,new Vector3(x,h+1.65f,31.55f),new Vector3(.76f,.72f,.33f),180);
            Box(root,"Shielded kitchen task light",new Vector3(8,h+1.61f,31.3f),new Vector3(4,.022f,.04f),glow);
            Pendant(root,"Kitchen island",new Vector3(8.2f,h+2.75f,28.2f),13.1f,2.1f);
            Cooktop(root,new Vector3(8.2f,h+1.01f,28.2f),false);
        }
        else
        {
            Model(root,"VillaCompletion/appliance_tower","Built-in oven and microwave",new Vector3(11.3f,h+.04f,18f),new Vector3(.68f,2.3f,.94f),-90);
            Model(root,"VillaCompletion/sink_island","Stone sink cabinet",new Vector3(11.3f,h+.04f,19.5f),new Vector3(.68f,.94f,1.8f),-90);
            Model(root,"VillaCompletion/mixer","Curved kitchen mixer",new Vector3(11.5f,h+.98f,19.5f),new Vector3(.2f,.28f,.2f),-90);
            foreach(float z in new[]{20.8f,21.6f,22.4f,23.2f})Model(root,"VillaCompletion/drawer_cabinet","Fitted kitchen drawers "+z,new Vector3(11.3f,h+.04f,z),new Vector3(.68f,.94f,.76f),-90);
            Guard(root,"Fitted kitchen guard",new Vector3(11.3f,h+.49f,20.7f),new Vector3(.68f,.94f,5.85f));
            Box(root,"Stone backsplash",new Vector3(11.69f,h+1.31f,21.7f),new Vector3(.045f,.65f,3.8f),stone);
            foreach(float z in new[]{20.8f,21.6f,22.4f,23.2f})Model(root,"VillaCompletion/wall_cabinet","Glazed kitchen wall unit "+z,new Vector3(11.55f,h+1.65f,z),new Vector3(.33f,.72f,.76f),-90);
            Box(root,"Shielded kitchen task light",new Vector3(11.3f,h+1.61f,21.8f),new Vector3(.04f,.022f,3.8f),glow);
            Spot(root,"Kitchen task illumination",new Vector3(10.95f,h+3.4f,21),5,2.6f,65);
            Cooktop(root,new Vector3(11.3f,h+.99f,21.8f),true);
        }
    }
    static void Cooktop(Transform root,Vector3 p,bool turn)
    {
        var cook=Group(root,"Flush induction cooktop",p);if(turn)cook.localRotation=Quaternion.Euler(0,90,0);
        Rounded(cook,"Cooktop glass "+(turn?"first":"second"),Vector3.zero,new Vector3(.72f,.024f,.52f),.035f,black);
        foreach(float x in new[]{-.18f,.18f})foreach(float z in new[]{-.13f,.13f})
        {
            var disk=GameObject.CreatePrimitive(PrimitiveType.Cylinder);disk.name="Induction etched zone";disk.transform.SetParent(cook,false);disk.transform.localPosition=new Vector3(x,.026f,z);disk.transform.localScale=new Vector3(.19f,.0004f,.19f);disk.GetComponent<Renderer>().sharedMaterial=chrome;UnityEngine.Object.DestroyImmediate(disk.GetComponent<Collider>());
        }
    }
    static void Rooms(Transform root,bool second)
    {
        float h=second?NeonMeditationVilla.HouseFloor:VillaInteriorEnvironment.HouseElevation;
        Vector3 table=second?new Vector3(2.3f,h+.76f,28):new Vector3(6.5f,h+.78f,25.5f);float width=second?3.1f:4.5f,depth=second?1.45f:2f;
        Rounded(root,"Solid dining top "+(second?"second":"first"),table,new Vector3(width,.09f,depth),.20f,oak);
        foreach(float side in new[]{-.28f,.28f})
        {
            Rounded(root,"Dining stone pedestal "+(second?"second":"first")+side,new Vector3(table.x+side*width,h+.04f,table.z),new Vector3(.32f,.72f,depth*.6f),.09f,stone);
        }
        Pendant(root,"Dining",new Vector3(table.x,h+3.0f,table.z),h+(second?7.5f:5.35f),second?2:3.2f);
        foreach(float x in new[]{-8f,-3.5f})
        {
            float z=second?28.5f:26.7f;
            Spot(root,"Seating soft downlight",new Vector3(x,h+4.1f,z),7,2.2f,72);
        }
        foreach(float z in new[]{34f,40.5f})
        {
            Box(root,"Private hallway architrave",new Vector3(0,h+2.65f,z),new Vector3(2.65f,.065f,.08f),bronze);
            Spot(root,"Private corridor shielded downlight",new Vector3(0,h+3.3f,z),4,1.3f,62);
        }
        foreach(float side in new[]{-1f,1f})
        {
            // Proper perimeter skirtings and framed reveals finish the large
            // wall/floor junction without changing any window opening.
            Box(root,"Living shadow skirting",new Vector3(side*11.80f,h+.13f,28.5f),new Vector3(.07f,.18f,7),black);
            Box(root,"Private suite skirting",new Vector3(side*11.80f,h+.13f,37.4f),new Vector3(.07f,.18f,6.3f),oak);
            foreach(float z in new[]{35.5f,39.3f})
            {
                Box(root,"Private doorway bronze jamb",new Vector3(side*1.39f,h+1.35f,z),new Vector3(.04f,2.6f,.07f),bronze);
            }
        }
        Kitchen(root,second);
    }
    static void Vestibule(Transform root,NeonVillaCompletionFinish finish)
    {
        var hall=Group(root,"Garage vestibule - 3.5m clear approach",Vector3.zero);
        foreach(float x in new[]{-11.65f,-8.35f})Box(hall,"Vestibule stone side wall",new Vector3(x,1.55f,12.3f),new Vector3(.16f,3.02f,3.8f),plaster,true);
        Box(hall,"Vestibule ceiling",new Vector3(-10,3.08f,12.3f),new Vector3(3.4f,.15f,3.8f),plaster,true);
        foreach(float x in new[]{-11.27f,-8.73f})Box(hall,"Portal stone return",new Vector3(x,1.55f,10.55f),new Vector3(.76f,3.02f,.18f),stone,true);
        Box(hall,"Portal lintel",new Vector3(-10,2.82f,10.55f),new Vector3(1.8f,.49f,.18f),stone,true);
        // Raised finish remains only 12mm above the existing support slab.
        Box(hall,"Vestibule threshold stone",new Vector3(-10,.047f,12.3f),new Vector3(3.1f,.012f,3.8f),stone);
        foreach(float x in new[]{-10.88f,-9.12f})Box(hall,"Door bronze jamb",new Vector3(x,1.31f,10.45f),new Vector3(.045f,2.55f,.12f),bronze);
        Box(hall,"Door bronze header",new Vector3(-10,2.57f,10.45f),new Vector3(1.8f,.045f,.12f),bronze);
        var door=Group(hall,"Automatic single-leaf collection door",Vector3.zero).gameObject.AddComponent<NeonVillaDoor>();
        var hinge=Group(door.transform,"Oak door hinge",new Vector3(-10.83f,.06f,10.45f));
        var leaf=Box(hinge,"Oak single door leaf",new Vector3(.82f,1.23f,0),new Vector3(1.64f,2.46f,.065f),oak,true);
        foreach(float z in new[]{-.044f,.044f})Box(hinge,"Recessed bronze door pull",new Vector3(1.48f,1.25f,z),new Vector3(.035f,.5f,.03f),bronze);
        finish.doorHinge=hinge;finish.doorLeaf=leaf.GetComponent<BoxCollider>();
        Spot(hall,"Vestibule recessed light",new Vector3(-10,2.95f,12.5f),4,1.8f,65);
        Box(hall,"Vestibule concealed diffuser",new Vector3(-10,3.00f,12.3f),new Vector3(2.6f,.025f,.045f),glow);
        // Existing tread collisions stay in their exact saved locations.
        float rise=NeonMeditationVilla.HouseFloor/28f,run=9f/28f;
        var vertices=new[]{new Vector3(-10.9f,.04f,14.15f),new Vector3(-9.1f,.04f,14.15f),new Vector3(-10.9f,5.56f,23.15f),new Vector3(-9.1f,5.56f,23.15f),new Vector3(-10.9f,.04f,23.15f),new Vector3(-9.1f,.04f,23.15f)};
        var mesh=new Mesh{name="Solid stair soffit"};mesh.vertices=vertices;mesh.triangles=new[]{0,2,3,0,3,1,0,4,2,1,3,5,0,1,5,0,5,4,4,5,3,4,3,2};mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,Folder+"Solid stair soffit.asset");
        var support=Group(root,"Solid stair soffit",Vector3.zero).gameObject;support.AddComponent<MeshFilter>().sharedMesh=mesh;support.AddComponent<MeshRenderer>().sharedMaterial=oak;support.AddComponent<MeshCollider>().sharedMesh=mesh;
        for(int i=0;i<28;i++)Box(root,"Stone tread bronze nosing "+i,new Vector3(-10,(i+1)*rise+.004f,14.15f+i*run+.012f),new Vector3(1.77f,.012f,.035f),bronze);
        foreach(float x in new[]{-10.98f,-9.02f})
        {
            Rod(root,"Continuous stair handrail",new Vector3(x,1.18f,14.15f),new Vector3(x,6.58f,23.15f),.055f,bronze);
            var panel=new Mesh{name="Tailored stair guard "+x};panel.vertices=new[]{new Vector3(x,.22f,14.15f),new Vector3(x,5.62f,23.15f),new Vector3(x,6.55f,23.15f),new Vector3(x,1.15f,14.15f)};panel.triangles=x<-10?new[]{0,2,1,0,3,2}:new[]{0,1,2,0,2,3};panel.RecalculateNormals();panel.RecalculateBounds();AssetDatabase.CreateAsset(panel,Folder+"Stair guard "+x+".asset");
            var guard=Group(root,"Stair safety glass",Vector3.zero).gameObject;guard.AddComponent<MeshFilter>().sharedMesh=panel;guard.AddComponent<MeshRenderer>().sharedMaterial=glass;guard.AddComponent<MeshCollider>().sharedMesh=panel;
            for(int i=1;i<28;i+=5)Box(root,"Stair guard upright",new Vector3(x,(i+1)*rise+.46f,14.15f+(i+.5f)*run),new Vector3(.035f,.92f,.035f),bronze);
        }
    }
    static void Garage(Transform root)
    {
        var saved=Resources.Load<GameObject>("MeditationVillaV2/MeditationVilla");var anchors=saved.transform.Find("Parking anchors");
        for(int i=0;i<anchors.childCount;i++)
        {
            var p=anchors.GetChild(i).localPosition;
            Pendant(root,"Collection bay "+i,new Vector3(p.x,4.65f,p.z),5.25f,1.45f);
        }
        foreach(float side in new[]{-1f,1f})foreach(float z in new[]{-10f,-3f,4f,10f})
        {
            var panel=Group(root,"Framed collection wall panel",new Vector3(side*15.72f,2.55f,z));panel.localRotation=Quaternion.Euler(0,side>0?-90:90,0);
            Rounded(panel,"Collection panel "+side+" "+z,Vector3.zero,new Vector3(4.6f,.055f,2.4f),.06f,oak).transform.localRotation=Quaternion.Euler(90,0,0);
            Box(panel,"Panel bronze border",new Vector3(0,1.22f,-.02f),new Vector3(4.7f,.035f,.055f),bronze);
            Spot(root,"Collection wall wash",new Vector3(side*14.7f,4.8f,z),6,2,68);
        }
        Model(root,"VillaPremiumAssets/modern_wooden_cabinet/modern_wooden_cabinet_1k","Collection storage cabinet",new Vector3(11.7f,.05f,12.8f),new Vector3(5.3f,1.4f,.62f),180);
        Guard(root,"Collection cabinet guard",new Vector3(11.7f,.72f,12.8f),new Vector3(5.3f,1.34f,.62f));
        Rounded(root,"Garage stone console",new Vector3(11.7f,1.45f,12.8f),new Vector3(5.45f,.075f,.73f),.06f,stone);
        foreach(float x in new[]{-7f,7f})Box(root,"Aquarium stone reveal",new Vector3(x,2.4f,13.77f),new Vector3(4.1f,4.5f,.065f),plaster);
        var tank=Group(root,"Aquarium living fish",Vector3.zero);
        for(int i=0;i<16;i++)Model(tank,"VillaCompletion/"+(i%3==0?"trout":"perch"),"Natural aquarium fish "+i,new Vector3(-3.1f+(i%5)*1.45f,1.25f+(i%4)*2.1f,13.75f+(i%2)*.65f),new Vector3(.48f,.22f,.13f),0,false);
    }
    static void Create(bool second)
    {
        string name=second?"SecondVillaCompletion":"FirstVillaCompletion",path=Folder+name+".prefab";
        if(File.Exists(path)){Debug.Log("Preserving authored completion prefab: "+path);return;}
        var go=new GameObject(name);
        try
        {
            var finish=go.AddComponent<NeonVillaCompletionFinish>();finish.meditation=second;
            var surfaces=new List<NeonVillaCompletionFinish.SurfaceChange>();
            foreach(string old in second?new[]{"Meditation kitchen counter","Meditation kitchen island","Meditation kitchen island stone","Meditation dining tabletop","Meditation stair handrail","Gallery pendant diffuser","Meditation house ceiling light","Fish body","Fish tail"}:new[]{"Kitchen low cabinet","Kitchen stone counter","Kitchen backsplash","Cabinet face","Kitchen cabinet pull","Kitchen sink inset","Kitchen faucet","Kitchen faucet spout","Kitchen cooktop","Kitchen burner","Dining tabletop","Dining table leg","Living ceiling light"})
                surfaces.Add(new NeonVillaCompletionFinish.SurfaceChange{name=old,hide=true,disableCollision=old=="Kitchen low cabinet" || old=="Meditation kitchen counter" || old=="Meditation kitchen island"});
            if(second)
            {
                surfaces.Add(new NeonVillaCompletionFinish.SurfaceChange{name="Meditation stair tread ",prefix=true,material=stone});
                surfaces.Add(new NeonVillaCompletionFinish.SurfaceChange{name="Meditation garage floor",material=floor});
                foreach(string old in new[]{"Meditation garage left wall","Meditation garage right wall","Meditation rear left","Meditation rear centre","Meditation rear right"})surfaces.Add(new NeonVillaCompletionFinish.SurfaceChange{name=old,material=plaster});
                finish.legacyLights=new[]{"Gallery warm light","Meditation living light","Meditation private room light"};
                Vestibule(go.transform,finish);Garage(go.transform);
            }
            else finish.legacyLights=new[]{"Living warm ceiling light"};
            finish.surfaces=surfaces.ToArray();Rooms(go.transform,second);
            PrefabUtility.SaveAsPrefabAsset(go,path);
        }
        finally{UnityEngine.Object.DestroyImmediate(go);}
    }
    static void Spa(bool second)
    {
        string path=Folder+(second?"SecondVillaCompletion":"FirstVillaCompletion")+".prefab";
        var root=PrefabUtility.LoadPrefabContents(path);
        try
        {
            if(root.transform.Find("Spa finishes")!=null)return;
            var details=Group(root.transform,"Spa finishes",Vector3.zero);float h=second?NeonMeditationVilla.HouseFloor:VillaInteriorEnvironment.HouseElevation;
            if(second)
            {
                Box(details,"Bathroom stone wet-zone floor",new Vector3(6.75f,h+.014f,37.0f),new Vector3(10.3f,.02f,7.7f),stone);
                Box(details,"Bathroom stone feature wall",new Vector3(6.8f,h+1.6f,40.80f),new Vector3(9.9f,3.1f,.045f),stone);
            }
            else
            {
                var finish=root.GetComponent<NeonVillaCompletionFinish>();var list=new List<NeonVillaCompletionFinish.SurfaceChange>(finish.surfaces);
                list.Add(new NeonVillaCompletionFinish.SurfaceChange{name="Bathroom tiled rear wall",material=stone});finish.surfaces=list.ToArray();
            }
            foreach(float x in second?new[]{3.4f,10.6f}:new[]{5.9f,10.8f})
            {
                float z=second?40.68f:41.72f;
                Rounded(details,"Spa bronze sconce "+x,new Vector3(x,h+1.65f,z),new Vector3(.13f,.48f,.10f),.04f,bronze);
                Box(details,"Spa opal diffuser",new Vector3(x,h+1.89f,z-.06f),new Vector3(.07f,.38f,.02f),glow);
            }
            PrefabUtility.SaveAsPrefabAsset(root,path);
        }
        finally{PrefabUtility.UnloadPrefabContents(root);}
    }
    static void Skin(bool second)
    {
        string path=Folder+(second?"SecondVillaCompletion":"FirstVillaCompletion")+".prefab";
        var root=PrefabUtility.LoadPrefabContents(path);
        try
        {
            if(root.transform.Find("Facade and quiet finishes")!=null)return;
            var detail=Group(root.transform,"Facade and quiet finishes",Vector3.zero);
            var wallStone=Clone("Quiet spa stone",stone,new Color(.88f,.87f,.83f),.32f,new Vector2(2.8f,1.8f));
            var facade=Clone("Facade limestone",stone,new Color(.77f,.77f,.72f),.24f,new Vector2(3.8f,1.6f));
            float h=second?NeonMeditationVilla.HouseFloor:VillaInteriorEnvironment.HouseElevation;
            var finish=root.GetComponent<NeonVillaCompletionFinish>();var changes=new List<NeonVillaCompletionFinish.SurfaceChange>(finish.surfaces);
            if(!second)
            {
                changes.Add(new NeonVillaCompletionFinish.SurfaceChange{name="Private wing right wall",material=wallStone});
                changes.Add(new NeonVillaCompletionFinish.SurfaceChange{name="Private wing left wall",material=plaster});
                changes.Add(new NeonVillaCompletionFinish.SurfaceChange{name="Private wing rear wall",material=plaster});
                changes.Add(new NeonVillaCompletionFinish.SurfaceChange{name="Villa CC0 pendant",hide=true});
                foreach(var light in root.GetComponentsInChildren<Light>(true))if(light.name=="Private corridor shielded downlight")light.transform.localPosition=new Vector3(light.transform.localPosition.x,h+2.9f,light.transform.localPosition.z);
            }
            else foreach(string old in new[]{"Meditation house front left","Meditation house front right","Meditation house left wall","Meditation house right front pier","Meditation house right rear pier"})changes.Add(new NeonVillaCompletionFinish.SurfaceChange{name=old,material=plaster});
            finish.surfaces=changes.ToArray();
            foreach(float side in new[]{-1f,1f})
            {
                Box(detail,"Entrance limestone plinth",new Vector3(side*10f,.38f,-14.32f),new Vector3(11.5f,.55f,.065f),facade);
                foreach(float z in new[]{-10.1f,-3.4f,3.4f,10.1f})
                {
                    Box(detail,"Side facade limestone panel",new Vector3(side*16.18f,2.65f,z),new Vector3(.065f,4.25f,6.55f),facade);
                    Box(detail,"Facade vertical shadow joint",new Vector3(side*16.22f,2.65f,z+3.31f),new Vector3(.025f,4.30f,.035f),black);
                }
                Box(detail,"Facade lower shadow reveal",new Vector3(side*16.23f,.44f,0),new Vector3(.04f,.07f,27.5f),black);
            }
            foreach(float x in new[]{-8f,-3.5f})
            {
                float z=second?28.5f:26.7f;
                Rounded(detail,"Seating spotlight housing "+x,new Vector3(x,h+4.17f,z),new Vector3(.3f,.10f,.3f),.1f,black);
                Rounded(detail,"Seating spotlight lens "+x,new Vector3(x,h+4.14f,z),new Vector3(.22f,.025f,.22f),.08f,glow);
                Rod(detail,"Spotlight suspension",new Vector3(x,h+4.27f,z),new Vector3(x,h+(second?7.5f:5.35f),z),.009f,black);
            }
            foreach(float x in new[]{-7f,7f})
            {
                float height=second?3.8f:2.92f;
                Rounded(detail,"Private downlight bezel "+x,new Vector3(x,h+height,37.5f),new Vector3(.20f,.055f,.20f),.07f,bronze);
                Spot(detail,"Private room downward illumination",new Vector3(x,h+height-.035f,37.5f),5.5f,2.5f,85);
            }
            if(second)
            {
                foreach(float z in new[]{15.5f,18.5f,21.5f,24.5f,27.5f,30.5f})Box(detail,"Upper facade timber fin",new Vector3(-12.18f,9.35f,z),new Vector3(.18f,7.25f,.13f),oak);
                foreach(float z in new[]{17.6f,20.55f,23.5f,26.45f,29.4f})Box(detail,"Panorama bronze frame cap",new Vector3(12.12f,9.15f,z),new Vector3(.09f,5.3f,.095f),bronze);
                foreach(float side in new[]{-1f,1f})Box(detail,"Upper facade coping",new Vector3(side*12.13f,13.3f,23.5f),new Vector3(.18f,.13f,19.2f),black);
            }
            PrefabUtility.SaveAsPrefabAsset(root,path);
        }
        finally{PrefabUtility.UnloadPrefabContents(root);}
    }
    static void DiningClearance()
    {
        string path=Folder+"FirstVillaCompletion.prefab";var root=PrefabUtility.LoadPrefabContents(path);
        try
        {
            if(root.transform.Find("Dining clear of stair opening")!=null)return;
            var group=Group(root.transform,"Dining clear of stair opening",Vector3.zero);
            foreach(Transform item in root.transform)
                if(item.name=="Solid dining top first" || item.name.StartsWith("Dining stone pedestal first") ||
                    item.name=="Dining bronze luminaire" || item.name=="Dining opal lens" || item.name=="Dining downward light" ||
                    (item.name=="Suspension cable" && Mathf.Abs(item.localPosition.z-25.5f)<.05f))
                {
                    item.localPosition+=Vector3.forward;
                    if(item.name=="Solid dining top first"){var collision=item.gameObject.AddComponent<BoxCollider>();collision.center=new Vector3(0,.045f,0);collision.size=new Vector3(4.5f,.09f,2f);}
                }
            float h=VillaInteriorEnvironment.HouseElevation;int index=0;
            foreach(float x in new[]{5f,6.5f,8f})foreach(float z in new[]{24.95f,28.05f})
            {
                Model(group,"SaCalaFurniture/dining_chair_02/dining_chair_02_1k","Dining chair on supported floor "+(++index),new Vector3(x,h+.05f,z),new Vector3(.74f,1.1f,.74f),z<26?0:180,false);
                Guard(group,"Dining chair collision "+index,new Vector3(x,h+.5f,z),new Vector3(.65f,.94f,.68f));
            }
            Rounded(group,"Tailored dining rug",new Vector3(6.5f,h+.054f,26.5f),new Vector3(6.4f,.025f,4),.15f,linen);
            var finish=root.GetComponent<NeonVillaCompletionFinish>();var changes=new List<NeonVillaCompletionFinish.SurfaceChange>(finish.surfaces);
            foreach(string old in new[]{"Dining tabletop","Dining chair seat","Dining chair back","Villa detailed dining chair","Dining rug"})changes.Add(new NeonVillaCompletionFinish.SurfaceChange{name=old,hide=true,disableCollision=true});
            finish.surfaces=changes.ToArray();PrefabUtility.SaveAsPrefabAsset(root,path);
        }
        finally{PrefabUtility.UnloadPrefabContents(root);}
    }
    static Bounds BoundsOf(GameObject go)
    {var rr=go.GetComponentsInChildren<Renderer>(true);var bounds=rr[0].bounds;foreach(var r in rr)bounds.Encapsulate(r.bounds);return bounds;}
    static void Resize(GameObject go,Vector3 size)
    {
        var old=BoundsOf(go);bool swap=Mathf.Abs(Vector3.Dot(go.transform.right,Vector3.forward))>.7f;
        go.transform.localScale=Vector3.Scale(go.transform.localScale,swap?new Vector3(size.z/old.size.z,size.y/old.size.y,size.x/old.size.x):new Vector3(size.x/old.size.x,size.y/old.size.y,size.z/old.size.z));
        var b=BoundsOf(go);go.transform.position+=new Vector3(old.center.x-b.center.x,old.min.y-b.min.y,old.center.z-b.center.z);
    }
    static void BetterAssetFit(bool second)
    {
        string path=Folder+(second?"Second":"First")+"VillaCompletion.prefab";var root=PrefabUtility.LoadPrefabContents(path);
        try
        {
            if(root.transform.Find("Modern fitted furniture and appliances")!=null)return;
            var group=Group(root.transform,"Modern fitted furniture and appliances",Vector3.zero);float h=second?NeonMeditationVilla.HouseFloor:VillaInteriorEnvironment.HouseElevation;
            foreach(Transform item in root.transform)
            {
                if(!second && item.name.StartsWith("Fitted kitchen drawers"))Resize(item.gameObject,new Vector3(.68f,.94f,.76f));
                if(!second && item.name=="Stone sink cabinet")Resize(item.gameObject,new Vector3(.68f,.94f,1.8f));
                if(!second && item.name.StartsWith("Glazed kitchen wall unit"))Resize(item.gameObject,new Vector3(.33f,.72f,.76f));
                if(item.name=="Built-in oven and microwave")
                {Resize(item.gameObject,second?new Vector3(.70f,2.3f,.68f):new Vector3(.68f,2.3f,.70f));if(second)item.localPosition+=Vector3.left*.35f;}
                if(item.name=="Flush induction cooktop")item.gameObject.SetActive(false);
                if(item.name=="Fitted rear kitchen guard"){item.localPosition=new Vector3(8.36f,h+.49f,31.2f);item.localScale=new Vector3(5.16f,.94f,.68f);}
                if(item.name=="Fitted kitchen guard"){item.localPosition=new Vector3(11.3f,h+.49f,20.6f);item.localScale=new Vector3(.68f,.94f,6f);}
            }
            float yaw=second?180:-90;
            Model(group,"VillaCompletion/steam_oven","Fitted compact steam oven",second?new Vector3(10.55f,h+.89f,31.14f):new Vector3(11.24f,h+.89f,18),second?new Vector3(.64f,.46f,.56f):new Vector3(.56f,.46f,.64f),yaw);
            Model(group,"VillaCompletion/microwave","Fitted compact microwave",second?new Vector3(10.55f,h+1.39f,31.14f):new Vector3(11.24f,h+1.39f,18),second?new Vector3(.64f,.37f,.56f):new Vector3(.56f,.37f,.64f),yaw);
            Model(group,"VillaCompletion/induction","Detailed induction glass hob",second?new Vector3(8.2f,h+1.01f,28.2f):new Vector3(11.3f,h+.99f,21.8f),second?new Vector3(.76f,.045f,.55f):new Vector3(.55f,.045f,.76f),yaw);
            Model(group,"VillaCompletion/coffee_machine","Countertop espresso machine",second?new Vector3(6.2f,h+.98f,31.2f):new Vector3(11.3f,h+.98f,23.18f),second?new Vector3(.30f,.42f,.35f):new Vector3(.35f,.42f,.30f),yaw);
            var sofa=Model(group,"VillaCompletion/tuxedo_sofa","Contemporary upholstered lounge sofa",second?new Vector3(-5.3f,h+.05f,29.3f):new Vector3(-7.2f,h+.05f,27),second?new Vector3(3.9f,1.18f,1.5f):new Vector3(4.7f,1.18f,1.55f),180,false);
            var b=BoundsOf(sofa);Guard(group,"Upholstered sofa guard",new Vector3(b.center.x,b.center.y,b.center.z),new Vector3(b.size.x*.98f,b.size.y*.90f,b.size.z*.95f));
            var finish=root.GetComponent<NeonVillaCompletionFinish>();var changes=new List<NeonVillaCompletionFinish.SurfaceChange>(finish.surfaces);
            foreach(string old in new[]{"Sofa base","Sofa back","Sofa arm","Lounge seat cushion","Lounge back cushion","Sa Cala detailed sofa section","Meditation sofa","Meditation detailed sofa","CC0 sculpted lounge sofa","Kitchen ceramic vase"})
                changes.Add(new NeonVillaCompletionFinish.SurfaceChange{name=old,hide=true,disableCollision=true});
            finish.surfaces=changes.ToArray();PrefabUtility.SaveAsPrefabAsset(root,path);
        }
        finally{PrefabUtility.UnloadPrefabContents(root);}
    }
    static TextMesh DeviceText(Transform root,string name,string value,Vector3 position,float size,Color color)
    {
        var text=Group(root,name,position).gameObject.AddComponent<TextMesh>();text.text=value;text.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");text.fontSize=64;text.characterSize=size;text.anchor=TextAnchor.MiddleLeft;text.color=color;
        text.GetComponent<Renderer>().sharedMaterial=text.font.material;return text;
    }
    static GameObject DevicePlate(Transform root,string name,Vector3 p,Vector3 size,float radius,Material mat)
    {var go=Rounded(root,name,p,new Vector3(size.x,size.z,size.y),radius,mat);go.transform.localRotation=Quaternion.Euler(-90,0,0);return go;}
    static void PremiumTablet()
    {
        string path="Assets/Resources/VillaVehicleTablet/VehicleTablet.prefab";var root=PrefabUtility.LoadPrefabContents(path);
        try
        {
            if(root.transform.Find("Premium tablet shell")!=null)return;
            foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))renderer.enabled=false;
            var shell=Group(root.transform,"Premium tablet shell",Vector3.zero);var cyan=Clone("Tablet neon cyan",glow,new Color(.06f,.75f,.85f),.55f,Vector2.one);cyan.SetColor("_EmissionColor",new Color(.02f,.65f,.85f)*1.6f);cyan.EnableKeyword("_EMISSION");
            var display=Clone("Tablet deep glass",black,new Color(.013f,.027f,.038f),.74f,Vector2.one);
            DevicePlate(shell,"Brushed aluminium bezel",new Vector3(0,0,-.032f),new Vector3(1.08f,.70f,.022f),.06f,chrome);
            DevicePlate(shell,"Graphite unibody",new Vector3(0,0,-.055f),new Vector3(1.055f,.675f,.014f),.055f,black);
            DevicePlate(shell,"Optically bonded screen",new Vector3(0,0,-.071f),new Vector3(.995f,.615f,.006f),.045f,display);
            Box(shell,"Neon header light",new Vector3(-.441f,.217f,-.080f),new Vector3(.013f,.105f,.002f),cyan);
            DeviceText(shell,"Collection branding","NEON / COLLECTION",new Vector3(-.402f,.245f,-.082f),.0068f,Color.white);
            DeviceText(shell,"Vehicle catalogue caption","MODELL   /   RANG   /   LEISTUNG",new Vector3(-.403f,.184f,-.082f),.0034f,new Color(.52f,.69f,.75f));
            Box(shell,"Screen divider",new Vector3(0,.126f,-.082f),new Vector3(.84f,.0018f,.001f),chrome);
            // Sculpted car silhouette and metric tiles make this a device,
            // rather than a label pasted on a wall.
            DevicePlate(shell,"Screen car silhouette",new Vector3(-.12f,-.003f,-.084f),new Vector3(.38f,.082f,.002f),.025f,cyan);
            DevicePlate(shell,"Screen car roof",new Vector3(-.12f,.047f,-.085f),new Vector3(.20f,.071f,.002f),.028f,cyan);
            foreach(float x in new[]{-.24f,.015f})DevicePlate(shell,"Screen wheel "+x,new Vector3(x,-.052f,-.086f),new Vector3(.058f,.058f,.002f),.028f,black);
            DeviceText(shell,"Specification teaser","DEIN\nFUHRPARK",new Vector3(.16f,.017f,-.086f),.0053f,Color.white);
            var count=DeviceText(shell,"Owned count","FAHRZEUGE",new Vector3(-.414f,-.132f,-.086f),.0045f,Color.white);
            var status=DeviceText(shell,"Device action","SAMMLUNG OEFFNEN",new Vector3(-.414f,-.188f,-.086f),.00325f,new Color(.43f,.85f,.89f));
            Box(shell,"Progress channel",new Vector3(0,-.252f,-.083f),new Vector3(.83f,.011f,.002f),chrome);
            var fill=Group(shell,"Neon loading origin",new Vector3(-.415f,-.252f,-.087f));var accent=Box(fill,"Neon loading fill",new Vector3(.415f,0,0),new Vector3(.83f,.009f,.002f),cyan).GetComponent<Renderer>();
            var view=shell.gameObject.AddComponent<NeonVillaTabletDeviceView>();view.loadingFill=fill;view.count=count;view.status=status;view.accent=accent;
            PrefabUtility.SaveAsPrefabAsset(root,path);
        }
        finally{PrefabUtility.UnloadPrefabContents(root);}
    }
    public static void Build(){Run();NeonGltfColorSpaceGuard.Validate();NeonVillaSevenBayBuild.Run();}
}
#endif

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// The pedestrian lookout stands west of the boulevard. Cars stop at street level.
internal sealed class NeonFontanellesLookout : MonoBehaviour
{
    internal const float LaneZ = 643f, Yaw = 90f;
    internal static readonly Vector3 Lookout = new Vector3(-1033f,7.32f,638.75f);
    internal const int BayCount=6;
    const float FirstBayZ=652.85f, BayPitch=3.25f, BayY=.16f;
    internal static Vector3 Bay(int index) => new Vector3(-961f,BayY,FirstBayZ+BayPitch*index);
    internal static readonly Vector3 ReturnBay = Bay(BayCount-1);
    internal static readonly Vector3 Parking = ReturnBay+Vector3.up*.8f;
    internal static readonly Vector3 ReturnEntrance = new Vector3(-951.5f,.04f,FirstBayZ-2.1f);
    internal static readonly Vector3 Street = new Vector3(ReturnEntrance.x,ReturnEntrance.y,ReturnBay.z);
    internal static readonly Vector3 RecordingCorner = Bay(0)+new Vector3(-6.35f,0,.7f);
    internal static readonly Vector3 Skyline = new Vector3(-854f, 49f, 468f);
    internal const string PlaceName = "Stadtterrasse Fontanelles";
    const float West=-1044, East=-1021, DeckY=7.2f, South=637f, North=649f;
    Mesh deckMesh;
    readonly List<Mesh> detailMeshes=new List<Mesh>();
    Light terraceLamp;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register()
    {
        SceneManager.sceneLoaded -= Build;
        SceneManager.sceneLoaded += Build;
    }

    static void Build(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "NeonDistrictOpenWorld") return;
        var root = new GameObject("Fontanelles · Stadtterrasse");
        SceneManager.MoveGameObjectToScene(root, scene);
        root.AddComponent<NeonFontanellesLookout>().BuildTerrace();
    }

    internal static bool OnAccess(Vector3 p) => (p.x >= -1045 && p.x <= -1020 && p.z >= South-2 && p.z <= North+1)
        || (p.x>=-969 && p.x<=-953 && p.z>=FirstBayZ-BayPitch*.5f && p.z<=ReturnBay.z+BayPitch*.5f);

    void BuildTerrace()
    {
        var stone = Resources.Load<Material>("NeonCity50/StoneCool");
        var metal = Resources.Load<Material>("NeonCity50/MetalDark");
        var paint = NeonRoadSurface.WhitePaint;
        var lightStrip = Resources.Load<Material>("NeonCity50/GlassWarmLit");
        var vertices = new List<Vector3>();
        var uv = new List<Vector2>();
        var top = new List<int>();
        var sides = new List<int>();
        void Quad(List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int n = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            float w = Vector3.Distance(d,a) / 4, h = Vector3.Distance(b,a) / 4;
            uv.Add(Vector2.zero); uv.Add(new Vector2(0,h)); uv.Add(new Vector2(w,h)); uv.Add(new Vector2(w,0));
            triangles.AddRange(new[]{ n,n+1,n+2,n,n+2,n+3 });
        }
        var sw=new Vector3(West,DeckY,South); var nw=new Vector3(West,DeckY,North);
        var ne=new Vector3(East,DeckY,North); var se=new Vector3(East,DeckY,South);
        Vector3 Bottom(Vector3 p) => new Vector3(p.x,-.4f,p.z);
        Quad(top,sw,nw,ne,se);
        Quad(sides,Bottom(sw),sw,se,Bottom(se)); Quad(sides,Bottom(ne),ne,nw,Bottom(nw));
        Quad(sides,Bottom(nw),nw,sw,Bottom(sw)); Quad(sides,Bottom(se),se,ne,Bottom(ne));
        // A narrow stair returns along the north wall, within the length of the
        // lookout. Its treads and risers share the deck's single static collider.
        const float gateX=-1039, stairWidth=1.65f, startX=gateX+stairWidth, endX=-1023;
        const float topY=7.2f, innerZ=North, outerZ=North+stairWidth;
        float footY=NeonExactMapTerrain.GroundHeight(endX,outerZ)+.015f;
        int steps=Mathf.CeilToInt((topY-footY)/.165f);
        void Tread(float x0,float x1,float y)
        {
            Quad(sides,new Vector3(x0,y,innerZ),new Vector3(x0,y,outerZ),
                new Vector3(x1,y,outerZ),new Vector3(x1,y,innerZ));
        }
        Tread(gateX,startX,topY);
        for(int i=0;i<steps;i++)
        {
            float x0=Mathf.Lerp(startX,endX,i/(float)steps),x1=Mathf.Lerp(startX,endX,(i+1f)/steps);
            float high=Mathf.Lerp(topY,footY,i/(float)steps),low=Mathf.Lerp(topY,footY,(i+1f)/steps);
            Quad(sides,new Vector3(x0,low,innerZ),new Vector3(x0,high,innerZ),
                new Vector3(x0,high,outerZ),new Vector3(x0,low,outerZ));
            Tread(x0,x1,low);
            Quad(sides,new Vector3(x0,low-.22f,outerZ),new Vector3(x0,low,outerZ),
                new Vector3(x1,low,outerZ),new Vector3(x1,low-.22f,outerZ));
        }
        deckMesh = new Mesh { name = "Stadtterrasse · Aussichtsplatz und Treppe" };
        deckMesh.SetVertices(vertices); deckMesh.SetUVs(0,uv); deckMesh.subMeshCount=2;
        deckMesh.SetTriangles(top,0); deckMesh.SetTriangles(sides,1); deckMesh.RecalculateNormals(); deckMesh.RecalculateTangents(); deckMesh.RecalculateBounds();
        gameObject.AddComponent<MeshFilter>().sharedMesh=deckMesh;
        gameObject.AddComponent<MeshRenderer>().sharedMaterials=new[]{NeonCity40.Material("Paving"),stone};
        gameObject.AddComponent<MeshCollider>().sharedMesh=deckMesh;
        var details=new Dictionary<Material,List<CombineInstance>>();
        void Beam(string label, Vector3 a, Vector3 b, float width, float height, Material material, bool solid=true)
        {
            var item=GameObject.CreatePrimitive(PrimitiveType.Cube);
            item.name=label; item.transform.SetParent(transform,false);
            item.transform.SetPositionAndRotation((a+b)*.5f, Quaternion.LookRotation(b-a,Vector3.up));
            item.transform.localScale=new Vector3(width,height,(b-a).magnitude);
            item.GetComponent<Renderer>().sharedMaterial=material;
            if (!solid) { var collider=item.GetComponent<Collider>(); collider.enabled=false; Destroy(collider); }
            var filter=item.GetComponent<MeshFilter>();
            if(!filter.sharedMesh.isReadable) return;
            if(!details.TryGetValue(material,out var group)) details.Add(material,group=new List<CombineInstance>());
            group.Add(new CombineInstance{mesh=filter.sharedMesh,transform=item.transform.localToWorldMatrix});
            Destroy(item.GetComponent<Renderer>()); Destroy(filter);
            if(!solid) Destroy(item);
        }
        foreach(float z in new[]{South+.15f,North-.15f})
        {
            float openingEnd=z>LaneZ?startX:-1036.1f;
            void Rail(string label,float y,float width,float height,Material finish)
            {
                Beam(label,new Vector3(West,y,z),new Vector3(gateX,y,z),width,height,finish);
                Beam(label,new Vector3(openingEnd,y,z),new Vector3(East,y,z),width,height,finish);
            }
            Rail("Sockel aus Sichtbeton",DeckY+.12f,.30f,.24f,stone);
            for(int post=0;post<=8;post++)
            {
                float x=Mathf.Lerp(West,East,post/8f);
                if(x>gateX && x<openingEnd)continue;
                Beam("Geländerpfosten",new Vector3(x,7.78f,z-.035f),new Vector3(x,7.78f,z+.035f),.075f,.78f,metal);
            }
            foreach(float y in new[]{7.64f,7.88f,8.17f}) Rail("Stahlreling",y,.065f,.055f,metal);
        }
        Beam("Treppenhandlauf",new Vector3(gateX,topY+.91f,outerZ),new Vector3(startX,topY+.91f,outerZ),.055f,.055f,metal);
        Beam("Treppenhandlauf",new Vector3(startX,topY+.91f,outerZ),new Vector3(endX,footY+.91f,outerZ),.055f,.055f,metal);
        for(int i=0;i<=7;i++)
        {
            float t=i/7f,x=Mathf.Lerp(startX,endX,t),y=Mathf.Lerp(topY,footY,t)+.43f;
            Beam("Treppenpfosten",new Vector3(x,y,outerZ-.03f),new Vector3(x,y,outerZ+.03f),.06f,.92f,metal);
        }
        Beam("Westbrüstung",new Vector3(-1043.85f,7.6f,South),new Vector3(-1043.85f,7.6f,North),.27f,.8f,stone);
        // Only the pedestrian deck ends here. Open steelwork keeps the street
        // and the district visible between the posts from the benches.
        float edgeX=East-.15f;
        for(int i=0;i<=5;i++)
        {
            float z=Mathf.Lerp(South+.15f,North-.15f,i/5f);
            Beam("Pfosten am Aussichtspunkt",new Vector3(edgeX,DeckY+.52f,z-.026f),
                new Vector3(edgeX,DeckY+.52f,z+.026f),.052f,1.04f,metal);
        }
        foreach(float h in new[]{.37f,.68f,1.04f})
        {
            float diameter=h>1f?.034f:.013f;
            Beam("Seilgeländer am Aussichtspunkt",new Vector3(edgeX,DeckY+h,South+.15f),
                new Vector3(edgeX,DeckY+h,North-.15f),diameter,diameter,metal);
        }
        float bayCenterZ=(FirstBayZ+ReturnBay.z)*.5f;
        Beam("Haltebucht am Boulevard",new Vector3(-968.65f,-.04f,bayCenterZ),
            new Vector3(-954.5f,-.04f,bayCenterZ),BayCount*BayPitch,.40f,NeonRoadSurface.Shared);
        for(int i=0;i<=BayCount;i++)
        {
            var line=Bay(i)-Vector3.forward*(BayPitch*.5f)+Vector3.up*.008f;
            Beam("Parkmarkierung am Boulevard",line-Vector3.right*2.9f,line+Vector3.right*2.9f,.075f,.012f,paint,false);
        }
        Beam("Geländer am Halteplatz",RecordingCorner+new Vector3(-1,.85f,-1.5f),
            RecordingCorner+new Vector3(-1,.85f,2.7f),.06f,.07f,metal);
        foreach(float offset in new[]{-1.5f,2.7f})
        {
            var post=RecordingCorner+new Vector3(-1,.42f,offset);
            Beam("Geländerpfosten am Halteplatz",post-Vector3.forward*.03f,post+Vector3.forward*.03f,.06f,.86f,metal);
        }
        Beam("Promenade",new Vector3(-1043.5f,7.26f,638.75f),new Vector3(-1021.4f,7.26f,638.75f),2.7f,.12f,stone);
        var bench=Resources.Load<GameObject>("NeonWorldLife/Prefabs/painted_wooden_bench");
        var planter=Resources.Load<GameObject>("NeonWorldLife/Prefabs/planter_box_02");
        var planting=Resources.Load<NeonForestBank>("NeonForest/Bank");
        foreach(float x in new[]{-1037f,-1027f})
            PlaceProp(bench,new Vector3(x,7.32f,639.2f),165,1.18f);
        foreach(float x in new[]{-1041.5f,-1032f,-1022.8f})
        {
            float rim=PlaceProp(planter,new Vector3(x,7.32f,638.8f),0,1.55f);
            NeonStreetPlanting.Place(transform,planting.shrubsMiddle[0], new Vector3(x,rim-.09f,638.8f),
                new Vector3(1.31f,.68f,.62f),x<-1035?4:-5);
            foreach(float dx in new[]{-.44f,.46f})
                NeonStreetPlanting.Place(transform,planting.ferns[0],new Vector3(x+dx,rim-.10f,638.91f),
                    new Vector3(.57f,.32f,.52f),x*7+dx*140);
        }
        Beam("Leuchtenstele",new Vector3(-1032,8.60f,639.9f),new Vector3(-1032,8.60f,640.04f),.14f,2.55f,metal);
        Beam("Lichtkopf",new Vector3(-1032,9.86f,639.87f),new Vector3(-1032,9.86f,640.58f),.19f,.11f,metal,false);
        Beam("Warmweiße Lichtfläche",new Vector3(-1032,9.80f,640.07f),new Vector3(-1032,9.80f,640.54f),.13f,.03f,lightStrip,false);
        var luminaire=new GameObject("Leselicht der Stadtterrasse");
        luminaire.transform.SetParent(transform,false);
        luminaire.transform.position=new Vector3(-1032,9.72f,640.26f);
        terraceLamp=luminaire.AddComponent<Light>();
        terraceLamp.type=LightType.Point; terraceLamp.color=new Color(1,.76f,.49f);
        terraceLamp.range=8; terraceLamp.intensity=2; terraceLamp.shadows=LightShadows.None;
        UpdateLamp(); InvokeRepeating(nameof(UpdateLamp),1f,1f);
        NeonQuartierArt.Place(transform,"Belvedere",new Vector3(-1033f,7.32f,638.72f),0);
        foreach(float x in new[]{-1042f,-1035.4f,-1026.1f})
        {
            float planterTop=PlaceProp(planter,new Vector3(x,7.32f,636.40f),90,1.4f);
            NeonStreetPlanting.Place(transform,planting.shrubsMiddle[0],new Vector3(x,planterTop-.10f,636.4f),
                new Vector3(1.23f,.52f,.64f),x<-1030?84:96);
        }
        foreach(var group in details)
        {
            var item=new GameObject(group.Key.name+" · Terrassendetails");
            item.transform.SetParent(transform,false);
            var mesh=new Mesh{name=item.name};
            mesh.CombineMeshes(group.Value.ToArray()); detailMeshes.Add(mesh);
            item.AddComponent<MeshFilter>().sharedMesh=mesh;
            item.AddComponent<MeshRenderer>().sharedMaterial=group.Key;
        }
    }
    void UpdateLamp() => terraceLamp.enabled=NeonCityLighting.NightActive;

    float PlaceProp(GameObject prefab,Vector3 ground,float yaw,float span)
    {
        var item=Instantiate(prefab,ground,Quaternion.identity,transform);
        var parts=item.GetComponentsInChildren<Renderer>();
        Bounds bounds=parts[0].bounds;
        foreach(var part in parts) bounds.Encapsulate(part.bounds);
        float scale=span/Mathf.Max(bounds.size.x,bounds.size.z);
        var pivot=ground-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
        var rotation=Quaternion.Euler(0,yaw,0);
        item.transform.localScale*=scale;
        item.transform.SetPositionAndRotation(ground+rotation*(scale*pivot),rotation);
        return ground.y+scale*bounds.size.y;
    }
    void OnDestroy()
    {
        if(deckMesh!=null) Destroy(deckMesh);
        foreach(var mesh in detailMeshes) Destroy(mesh);
    }
}

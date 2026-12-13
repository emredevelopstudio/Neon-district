using UnityEngine;
using UnityEngine.Rendering;

internal static partial class NeonDestinations
{
    internal const float DealerFloor = RoadY + .04f;
    internal const float DealerGallery = DealerFloor + 4.7f;
    internal const float DealerPodiumRise = .6f;
    internal const float DealerStairStart = 71.32f;
    internal const int DealerSteps = 28;

    private static Material DealerFinish(string key, string source, Color tint, float smoothness)
    {
        if (Finishes.TryGetValue(key, out var cached) && cached != null) return cached;
        var original = Resources.Load<Material>(source);
        var result = original != null ? new Material(original) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
        result.name = "Destinations / " + key;
        result.SetColor("_BaseColor", tint);
        result.SetFloat("_Smoothness", smoothness);
        result.mainTextureScale = Vector2.one * .35f;
        Finishes[key] = result;
        return result;
    }

    private static void BuildGalleryDealer(Lot b)
    {
        bool dark = b.Site.Id == "stadtblick";
        bool performance = b.Site.Id == "osttor";
        var stone = DealerFinish(dark ? "Basalt gallery" : "Pearl limestone gallery",
            dark ? "VillaSurfaceRefresh/Honed graphite stone" : "VillaSurfaceRefresh/Honed ivory travertine",
            dark ? new Color(.83f,.79f,.72f) : new Color(.93f,.93f,.91f), .72f);
        var wall = DealerFinish(dark ? "Warm charcoal mineral wall" : "Ivory mineral wall",
            "VillaSurfaceRefresh/Warm mineral plaster",
            dark ? new Color(.39f,.36f,.31f) : new Color(.96f,.94f,.89f), .38f);
        var oak = DealerFinish(dark ? "Smoked showroom oak" : "Natural showroom oak",
            "VillaSurfaceRefresh/Natural oak veneer",
            dark ? new Color(.64f,.45f,.29f) : new Color(.91f,.78f,.61f), .35f);
        var ceiling = Finish(dark ? "Warm graphite ceiling" : "Warm ivory ceiling",
            dark ? new Color(.29f,.25f,.21f) : new Color(.88f,.86f,.81f), 0,.25f);
        var bronze = performance
            ? Finish("Showroom satin titanium", new Color(.57f,.62f,.66f), .57f,.48f)
            : Finish("Showroom satin champagne bronze", new Color(.61f,.45f,.28f), .58f,.51f);
        var trim = Finish("Gallery anthracite",new Color(.04f,.048f,.052f),.55f,.48f);
        var led = Finish("Gallery 3000K diffuser",new Color(1,.81f,.55f),0,.5f,true);
        led.SetFloat("_Cull",0);bronze.SetFloat("_Cull",0);
        ceiling.EnableKeyword("_EMISSION");
        ceiling.SetColor("_EmissionColor",dark?new Color(.055f,.044f,.032f):new Color(.13f,.125f,.11f));
        wall.EnableKeyword("_EMISSION");
        wall.SetColor("_EmissionColor", dark ? new Color(.034f,.025f,.018f) : new Color(.067f,.061f,.052f));
        var joint = Finish(dark ? "Basalt joints" : "Limestone joints",
            dark ? new Color(.20f,.185f,.17f) : new Color(.70f,.67f,.60f),0,.3f);
        Color warm = dark ? new Color(1,.79f,.57f) : new Color(1,.91f,.77f);

        b.Slab("Dealer forecourt asphalt",b.Asphalt,-53,15,53,102);
        b.Bays(-47,22,8); b.Bays(18,22,8);
        for(int side=-1;side<=1;side+=2)b.Pole(side*34,39,6.5f,warm);
        b.GalleryPose();
        b.Slab("Dealer pedestrian approach",stone,-6,45,6,54,DealerFloor);
        for(int side=-1;side<=1;side+=2)
        {
            DealerPlant(b,side*8,49,DealerFloor,bronze);
        }
        // Continuous ground floor, structural mezzanine slab and load bearing columns.
        b.Box(stone,0,72,DealerFloor-.14f,42,.28f,36,true);
        b.Box(stone,-2.45f,81.5f,DealerGallery-.24f,37.1f,.48f,17,true);
        b.Box(stone,18.55f,85,DealerGallery-.24f,4.9f,.48f,10,true);
        b.Box(dark ? bronze : wall,-2.45f,72.96f,DealerGallery-.23f,37.1f,.44f,.10f);
        b.Box(bronze,-2.45f,72.88f,DealerGallery-.395f,37.1f,.05f,.05f);
        b.Box(led,-2.45f,73.02f,DealerGallery-.45f,37.1f,.018f,.07f);
        b.Box(ceiling,-2.45f,81.5f,DealerGallery-.51f,37.1f,.07f,16.8f);
        foreach(float x in new[]{-19.8f,-5.2f,5.2f,19.8f})
        {
            b.Box(wall,x,76.15f,DealerFloor+2.1f,.45f,4.2f,.5f,true);
            b.Box(bronze,x,75.87f,DealerFloor+2.1f,.05f,4.1f,.04f);
        }
        b.Box(trim,-2.45f,76.15f,DealerGallery-.4f,37.1f,.34f,.55f);
        b.Box(wall,0,90.15f,5.4f,42.5f,10.8f,.45f,true);
        b.Box(wall,21.15f,72, .35f,.4f,.7f,36,true);
        b.Box(wall,-21.15f,72,.35f,.4f,.7f,36,true);
        // Side glazing is broken into storeys with mullions and a continuous sill.
        for(int side=-1;side<=1;side+=2)
        {
            for(int i=0;i<7;i++)
            {
                float z=54+i*6;
                b.Box(wall,side*21.05f,z,5.35f,.48f,10.7f,.38f,true);
                if(i<6)
                {
                    b.Box(DisplayGlass(),side*21.05f,z+3,5.4f,.07f,9.9f,5.7f,true);
                    b.Box(trim,side*21.03f,z+3,5.38f,.14f,10.08f,.085f);
                }
            }
            b.Box(trim,side*21,72,4.7f,.15f,.09f,36);
            b.Box(trim,side*21,72,8.15f,.15f,.085f,36);
            b.Box(trim,side*21,72,.73f,.16f,.065f,36);
        }
        DealerFacade(b, wall, stone, bronze, trim, led, warm, dark);
        // Skylight over the double-height atrium; real roof around the opening.
        b.Box(ceiling,-14.15f,72,10.72f,14.3f,.3f,36.6f,true);
        b.Box(ceiling,14.15f,72,10.72f,14.3f,.3f,36.6f,true);
        b.Box(ceiling,0,57,10.72f,14,.3f,6.6f,true);
        b.Box(ceiling,0,82.5f,10.72f,14,.3f,15.6f,true);
        b.Box(DisplayGlass(),0,67.5f,10.82f,14,.06f,15);
        for(int x=-7;x<=7;x+=2) b.Box(trim,x,67.5f,10.79f,.065f,.14f,15);
        for(int z=60;z<=75;z+=3) b.Box(trim,0,z,10.79f,14,.14f,.065f);
        // Stone tile joints are flush; no small collision obstacles.
        for(float x=-19.2f;x<21;x+=2.4f) b.Box(joint,x,72,DealerFloor+.001f,.008f,.002f,36);
        for(float z=54;z<90;z+=2.4f) b.Box(joint,0,z,DealerFloor+.001f,42,.002f,.008f);
        for(float x=-19.2f;x<21;x+=2.4f) b.Box(joint,x,x<16?81.5f:85,DealerGallery+.001f,.008f,.002f,x<16?17:10);
        for(float z=73;z<90;z+=2.4f) b.Box(joint,z<80?-2.45f:0,z,DealerGallery+.001f,z<80?37.1f:42,.002f,.008f);
        DealerInteriorWall(b, wall, stone, oak, bronze, trim, led, dark);

        DealerStairs(b,stone,bronze,led);
        DealerRail(b,new Vector3(-20.7f,DealerGallery,73.02f),new Vector3(16.05f,DealerGallery,73.02f),bronze);
        DealerRail(b,new Vector3(16.05f,DealerGallery,73.02f),new Vector3(16.05f,DealerGallery,80),bronze);
        // Gallery edges abut solid/glazed walls. The stair opening is the only rail break.
        DealerRail(b,new Vector3(20.05f,DealerGallery,80.02f),new Vector3(20.7f,DealerGallery,80.02f),bronze);

        for(int i=0;i<b.Site.Models.Length;i++)
        {
            Vector2 slot=DisplaySlot(b.Site,i);
            bool hero=i==7;
            float y=hero?DealerGallery:DealerFloor;
            DealerContactShadow(b,slot,y+(hero ? DealerPodiumRise : 0f),DisplayYaw(b.Site,i,slot.x));
            if(hero)
            {
                for(int tier=0;tier<3;tier++)
                {
                    float top=(tier+1)*.2f,radius=3.5f-tier*.4f;
                    b.Batch(stone).Disc(b.P(slot.x,slot.y,y+top),radius,96);
                    b.Batch(bronze).Cylinder(b.P(slot.x,slot.y,y+.015f),b.P(slot.x,slot.y,y+top),radius,radius,96);
                    b.Batch(led).Ring(b.P(slot.x,slot.y,y+top+.005f),radius-.06f,radius,96);
                    var podium=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    podium.name="Highlight podium 20 cm step "+(tier+1);podium.transform.SetParent(b.Root,false);
                    podium.transform.position=b.P(slot.x,slot.y,y+top*.5f);
                    podium.transform.localScale=new Vector3(radius*2,top*.5f,radius*2);
                    podium.GetComponent<Collider>().enabled=false;Object.Destroy(podium.GetComponent<Collider>());
                    podium.GetComponent<Renderer>().enabled=false;
                    var collision=podium.AddComponent<MeshCollider>();collision.sharedMesh=podium.GetComponent<MeshFilter>().sharedMesh;collision.convex=true;
                }
                DealerRing(b,slot.x,slot.y,9.2f,3.9f,bronze,led);
                b.Fixture(slot.x,slot.y-1.3f,9,8,dark?42:25,warm,true);
            }
            DealerVehiclePlaque(b, slot, y, i, bronze, trim);
        }
        // Recessed tracks run along the car rows instead of floating bars above each bay.
        foreach(float x in new[]{-15f,-9.5f,9.5f,15f})
        {
            b.Box(trim,x,64.35f,10.547f,.15f,.055f,19.5f);
            for(int i=0;i<3;i++)
            {
                float z=58.6f+i*6.2f;
                b.Box(led,x,z,10.511f,.064f,.02f,1.65f);
                if(Mathf.Abs(x)<10) b.Fixture(x,z+1.8f,10.42f,14,dark?46:40,warm,true);
            }
        }
        foreach(float x in new[]{-12f,0,11.7f})
        {
            b.Box(trim,x,81.8f,DealerGallery-.555f,5.8f,.025f,.16f);
            for(int i=-1;i<=1;i++)
                b.Box(led,x+i*1.9f,81.8f,DealerGallery-.574f,.23f,.02f,.085f);
            b.Fixture(x,84.3f,DealerGallery-.60f,9,dark?24:18,warm,true);
        }
        b.Box(trim,0,86.8f,10.535f,36,.07f,.16f);
        for(int i=0;i<6;i++) b.Box(led,-15+i*6f,86.8f,10.487f,1.8f,.026f,.075f);
        // Reception under the gallery: seller stands visibly behind an open counter.
        b.Box(stone,11.7f,84.7f,DealerFloor+.53f,5.4f,1.06f,1.05f,true);
        b.Box(stone,11.7f,84.69f,DealerFloor+1.085f,5.6f,.11f,1.19f);
        b.Box(bronze,11.7f,84.11f,DealerFloor+.47f,5.2f,.84f,.055f);
        for(int i=0;i<45;i++) b.Box(oak,9.12f+i*.117f,84.065f,DealerFloor+.48f,.045f,.86f,.055f);
        b.Box(led,11.7f,84.0f,DealerFloor+.08f,5.25f,.04f,.04f);
        b.Box(trim,12.4f,84.8f,DealerFloor+1.29f,.7f,.4f,.07f);
        b.Label("Empfang",11.7f,84.013f,DealerFloor+.75f,.030f,new Color(.95f,.89f,.72f));
        b.Label(b.Site.Seller,11.7f,84.01f,DealerFloor+.58f,.019f,new Color(.90f,.84f,.72f));
        DealerFittedLabel(b, b.Site.Name, b.P(11.7f, 89.60f, 2.65f), Quaternion.identity,
            .055f, 3.4f, new Color(.94f,.89f,.79f));
        DealerLounge(b,-12,86,DealerFloor,stone,bronze);
        DealerLounge(b,-12,86,DealerGallery,stone,bronze);
        foreach(Vector2 p in new[]{new Vector2(-19,58),new Vector2(19,58),new Vector2(-19,86),new Vector2(17,88)})
            DealerPlant(b,p.x,p.y,DealerFloor,bronze);
        DealerPlant(b,-19,88,DealerGallery,bronze);DealerPlant(b,13,88,DealerGallery,bronze);
        b.ResetPose();
        b.Fence(-52,53,-52,99);b.Fence(52,53,52,99);b.Fence(-52,99,52,99);
    }

    private static void DealerFacade(Lot b, Material wall, Material stone, Material metal, Material trim,
        Material light, Color warm, bool dark)
    {
        Material glass = DisplayGlass();
        Material surround = dark ? trim : wall;
        // The outer frame is continuous. The lower edge of each display pane has a stone plinth.
        b.Box(surround, 0, 53.93f, 10.66f, 42.85f, .62f, 1.12f);
        b.Box(metal, 0, 53.34f, 10.34f, 42.85f, .043f, .09f);
        foreach (int side in new[] { -1, 1 })
        {
            b.Box(surround, side * 20.92f, 54, 5.33f, .76f, 10.65f, .9f, true);
            b.Box(surround, side * 2.56f, 54, 5.33f, .40f, 10.65f, .62f, true);
            b.Box(stone, side * 11.73f, 53.99f, .24f, 17.95f, .36f, .5f);
            for (int pane = 0; pane < 5; pane++)
            {
                float x = side * (4.53f + pane * 3.61f);
                b.Box(glass, x, 54.05f, 5.34f, 3.61f, 9.85f, .065f, true);
                b.Box(trim, side * (2.72f + pane * 3.61f), 54, 5.34f, .085f, 9.89f, .22f);
            }
            foreach (float y in new[] { .44f, 4.72f, 8.14f, 10.23f })
                b.Box(trim, side * 11.73f, 54, y, 18.02f, .085f, .19f);

            // Glazed door leaves are parked at the sides of the wide, step-free entrance.
            float doorX = side * 1.98f;
            b.Box(glass, doorX, 54.03f, 1.55f, .78f, 2.88f, .062f, true);
            b.Box(trim, side * 1.57f, 54, 1.55f, .055f, 2.93f, .12f);
            b.Box(trim, doorX, 54, .16f, .82f, .10f, .12f);
            b.Box(metal, side * 1.64f, 53.927f, 1.23f, .07f, .24f, .035f);
            b.Box(metal, side * 3.65f, 51.8f, .40f, .11f, .8f, .11f);
        }
        b.Box(glass, 0, 54.03f, 6.66f, 4.72f, 7.14f, .065f, true);
        b.Box(trim, 0, 54, 3.06f, 4.78f, .15f, .20f);
        b.Box(trim, 0, 54, 8.14f, 4.72f, .085f, .19f);
        b.Box(surround, 0, 52.8f, 4.13f, 6.35f, .60f, 2.85f);
        b.Box(metal, 0, 51.36f, 3.87f, 6.37f, .043f, .095f);
        b.Box(trim, 0, 51.326f, 4.16f, 5.6f, .43f, .04f);
        DealerFittedLabel(b, b.Site.Name, b.P(0, 51.298f, 4.16f), Quaternion.identity,
            .071f, 4.7f, new Color(.94f, .90f, .82f));
        for (int i = -1; i <= 1; i++)
            b.Box(light, i * 1.64f, 52.77f, 3.821f, .27f, .022f, .11f);
        b.Fixture(0, 52.8f, 3.77f, 7, dark ? 12 : 9, warm, true);

        var mat = Finish("Recessed showroom entry mat", new Color(.14f, .144f, .141f), 0, .19f);
        b.Box(mat, 0, 54.64f, DealerFloor + .005f, 3.08f, .012f, 1.7f);
        for (int i = -1; i <= 1; i++)
            b.Box(metal, 0, 53.82f + i * .045f, DealerFloor + .005f, 3.12f, .012f, .013f);
    }

    private static void DealerInteriorWall(Lot b, Material wall, Material stone, Material oak, Material metal,
        Material trim, Material light, bool dark)
    {
        Material backdrop = dark ? stone : wall;
        Color wordmark = dark ? new Color(.91f, .80f, .60f) : new Color(.34f, .29f, .22f);

        b.Box(backdrop, 0, 89.79f, 7.4f, 14.5f, 4.95f, .24f);
        b.Box(metal, 0, 89.65f, 7.2f, 2.15f, .018f, .06f);
        DealerFittedLabel(b, "NEON DISTRICT", b.P(0, 89.645f, 7.52f), Quaternion.identity,
            .073f, 3.8f, wordmark);
        DealerFittedLabel(b, "Fahrzeuggalerie", b.P(0, 89.642f, 6.96f), Quaternion.identity,
            .032f, 2.2f, wordmark);

        foreach (float x in new[] { -12f, 11.7f })
        {
            b.Box(oak, x, 89.78f, 7.45f, 7.7f, 5.0f, .24f);
            for (int i = 0; i < 34; i++)
                b.Box(oak, x - 3.72f + i * .225f, 89.61f, 7.45f, .082f, 4.94f, .14f);
            b.Box(metal, x, 89.61f, 9.98f, 7.7f, .075f, .22f);
            b.Box(light, x, 89.47f, 9.936f, 7.62f, .021f, .039f);
            b.Box(oak, x, 89.76f, 2.13f, 9.1f, 3.98f, .28f);
            b.Box(light, x, 89.57f, 4.08f, 9.02f, .026f, .07f);
            foreach (int side in new[] { -1, 1 })
            {
                float edge = x + side * 4.20f;
                b.Box(trim, edge, 89.55f, 2.53f, .105f, .96f, .16f);
                b.Box(light, edge, 89.45f, 2.53f, .037f, .77f, .049f);
            }
        }

        // A framed relief gives the waiting area a focal point opposite the sales desk.
        b.Box(metal, -12, 89.58f, 2.58f, 4.96f, 1.71f, .12f);
        b.Box(trim, -12, 89.501f, 2.58f, 4.81f, 1.55f, .045f);
        var sculpture = b.Batch(metal);
        Vector2[] silhouette = {
            new Vector2(-1.98f,-.21f), new Vector2(-1.51f,.05f), new Vector2(-.92f,.16f),
            new Vector2(-.44f,.47f), new Vector2(.51f,.46f), new Vector2(1.06f,.12f),
            new Vector2(1.64f,.04f), new Vector2(2.02f,-.20f)
        };
        for (int i = 1; i < silhouette.Length; i++)
        {
            Vector2 a = silhouette[i - 1], c = silhouette[i];
            sculpture.Cylinder(b.P(-12 + a.x, 89.465f, 2.58f + a.y),
                b.P(-12 + c.x, 89.465f, 2.58f + c.y), .025f, .025f, 8);
        }
    }

    private static void DealerVehiclePlaque(Lot b, Vector2 slot, float floor, int index, Material metal, Material trim)
    {
        float x = slot.x + (slot.x > 0 ? -2.8f : 2.8f);
        float z = slot.y - 2.4f;
        Quaternion rotation = Quaternion.Euler(34, slot.x > 0 ? 22 : -22, 0);
        Vector3 center = b.P(x, z, floor + .98f);
        Vector3 front = rotation * Vector3.back;
        Vector3 up = rotation * Vector3.up;
        Vector3 right = rotation * Vector3.right;
        var paper = Finish("Warm white showroom plaque", new Color(.88f, .85f, .78f), 0, .33f);

        b.Box(trim, x, z + .05f, floor + .035f, .30f, .065f, .27f);
        b.Box(metal, x, z + .05f, floor + .49f, .052f, .94f, .071f);
        DealerPlaqueFace(b.Batch(metal), center, right * .286f, up * .182f);
        DealerPlaqueFace(b.Batch(paper), center + front * .007f, right * .269f, up * .165f);

        string name = VillaVehicleSelection.DisplayName(b.Site.Models[index]);
        DealerFittedLabel(b, name, center + up * .037f + front * .012f, rotation,
            .012f, .479f, new Color(.13f, .135f, .12f));
        string caption = (index + 1).ToString("00") + (index == 7 ? "   /   GALERIE" : "   /   AUSSTELLUNG");
        DealerFittedLabel(b, caption, center - up * .060f + front * .012f, rotation,
            .008f, .456f, new Color(.38f, .32f, .24f));
    }

    private static void DealerPlaqueFace(NeonPilotBatch batch, Vector3 center, Vector3 halfRight, Vector3 halfUp)
    {
        batch.Quad(center - halfRight - halfUp, center - halfRight + halfUp,
            center + halfRight + halfUp, center + halfRight - halfUp);
    }

    private static void DealerFittedLabel(Lot b, string words, Vector3 point, Quaternion rotation,
        float size, float maximumWidth, Color color)
    {
        Vector3 local = b.Local(point);
        TextMesh text = b.Label(words, local.x, local.z, local.y, size, color);
        text.transform.rotation = rotation;
        float width = text.GetComponent<MeshRenderer>().localBounds.size.x;
        if (width > maximumWidth) text.characterSize *= maximumWidth / width;
    }

    private static void DealerStairs(Lot b,Material stone,Material metal,Material led)
    {
        float rise=(DealerGallery-DealerFloor)/DealerSteps;
        for(int i=0;i<DealerSteps;i++)
        {
            float top=DealerFloor+(i+1)*rise,z=DealerStairStart+i*.31f;
            b.Box(stone,18.05f,z+.155f,DealerFloor+(top-DealerFloor)*.5f,3.8f,top-DealerFloor,.31f,true);
            b.Box(led,18.05f,z+.012f,top-.035f,3.5f,.025f,.02f);
        }
        foreach(float x in new[]{16.12f,19.98f})
            DealerRail(b,new Vector3(x,DealerFloor,DealerStairStart),new Vector3(x,DealerGallery,80),metal);
        b.Label("Galerie  ↑",18.05f,71.305f,.11f,.021f,new Color(.89f,.82f,.65f));
    }

    private static void DealerContactShadow(Lot b,Vector2 slot,float y,float yaw)
    {
        const string key="Soft showroom contact";
        if(!Finishes.TryGetValue(key,out var material) || material==null)
        {
            material=new Material(DisplayGlass()){name="Destinations / "+key};
            var texture=new Texture2D(64,64,TextureFormat.RGBA32,false){name="Showroom contact falloff",wrapMode=TextureWrapMode.Clamp};
            var pixels=new Color[4096];
            for(int v=0;v<64;v++)for(int u=0;u<64;u++)
            {
                float x=(u-31.5f)/29,z=(v-31.5f)/29;
                float distance=Mathf.Pow(Mathf.Abs(x),4)+Mathf.Pow(Mathf.Abs(z),4);
                pixels[v*64+u]=new Color(0,0,0,(1-Mathf.SmoothStep(.15f,1,distance))*.47f);
            }
            texture.SetPixels(pixels);texture.Apply(false,true);
            material.SetTexture("_BaseMap",texture);material.SetColor("_BaseColor",Color.white);
            material.SetFloat("_Smoothness",0);material.SetFloat("_Metallic",0);
            material.DisableKeyword("_ALPHATEST_ON");
            material.SetFloat("_Surface",1);material.SetFloat("_ZWrite",0);material.SetFloat("_Cull",0);
            material.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);material.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");material.SetOverrideTag("RenderType","Transparent");material.renderQueue=2998;
            Finishes[key]=material;
        }
        Quaternion rotation=Quaternion.Euler(0,yaw,0);
        Vector3 center=b.P(slot.x,slot.y,y+.009f);
        b.Batch(material).QuadUV01(center+rotation*new Vector3(-1.35f,0,-2.7f),center+rotation*new Vector3(-1.35f,0,2.7f),
            center+rotation*new Vector3(1.35f,0,2.7f),center+rotation*new Vector3(1.35f,0,-2.7f));
    }

    private static void DealerRail(Lot b,Vector3 a,Vector3 c,Material metal)
    {
        int count=Mathf.CeilToInt(Vector3.Distance(a,c)/1.4f);
        for(int i=0;i<count;i++)
        {
            Vector3 p=Vector3.Lerp(a,c,i/(float)count),q=Vector3.Lerp(a,c,(i+1)/(float)count);
            Vector3 wp=b.P(p.x,p.z,p.y),wq=b.P(q.x,q.z,q.y);
            b.Batch(metal).Cylinder(wp,wq+Vector3.up*.001f,.022f,.022f,6);
            b.Batch(metal).Cylinder(wp,wp+Vector3.up*1.12f,.025f,.025f,8);
            b.Batch(metal).Cylinder(wp+Vector3.up*1.12f,wq+Vector3.up*1.12f,.03f,.03f,8);
            b.Batch(DisplayGlass()).Quad(wp+Vector3.up*.1f,wq+Vector3.up*.1f,wq+Vector3.up*1.07f,wp+Vector3.up*1.07f);
            var blocker=new GameObject("Gallery safety glass");blocker.transform.SetParent(b.Root,false);
            blocker.transform.position=(wp+wq)*.5f+Vector3.up*.6f;
            Vector3 direction=wq-wp;
            blocker.transform.rotation=Quaternion.LookRotation(direction.normalized,Vector3.up);
            blocker.AddComponent<BoxCollider>().size=new Vector3(.06f,1.2f,direction.magnitude+.03f);
        }
        Vector3 end=b.P(c.x,c.z,c.y);b.Batch(metal).Cylinder(end,end+Vector3.up*1.12f,.025f,.025f,8);
    }

    private static void DealerRing(Lot b,float x,float z,float y,float radius,Material metal,Material light)
    {
        b.Batch(metal).Cylinder(b.P(x,z,y-.03f),b.P(x,z,y+.105f),radius+.09f,radius+.09f,128);
        b.Batch(metal).Cylinder(b.P(x,z,y-.03f),b.P(x,z,y+.105f),radius-.09f,radius-.09f,128);
        b.Batch(metal).Ring(b.P(x,z,y),radius-.09f,radius+.09f,128);
        b.Batch(light).Ring(b.P(x,z,y-.035f),radius-.045f,radius+.045f,128);
        for(int i=0;i<3;i++)
        {float a=i*Mathf.PI*2/3;b.Batch(metal).Cylinder(b.P(x+Mathf.Cos(a)*radius,z+Mathf.Sin(a)*radius,y),b.P(x+Mathf.Cos(a)*radius,z+Mathf.Sin(a)*radius,10.55f),.008f,.008f,4);}
    }

    private static void DealerPlant(Lot b,float x,float z,float y,Material pot)
    {
        const string plant="SaCalaRoomDetails/potted_plant_02/potted_plant_02_1k";
        if(Resources.Load<GameObject>(plant)!=null)
        {
            PlaceDealerFurniture(b,plant,x,z,y,x*13,new Vector3(1.35f,2.5f,1.35f));
            return;
        }
        b.Batch(pot).Cylinder(b.P(x,z,y),b.P(x,z,y+.64f),.31f,.43f,24);
        var green=Finish("Gallery live foliage",new Color(.10f,.23f,.075f),0,.3f);
        var stem=Finish("Gallery plant stems",new Color(.21f,.29f,.10f),0,.2f);
        for(int k=0;k<10;k++)
        {
            float a=k*2.4f,h=1.5f+(k%3)*.42f;
            Vector3 start=b.P(x,z,y+.5f),end=b.P(x+Mathf.Cos(a)*.65f,z+Mathf.Sin(a)*.65f,y+h);
            b.Batch(stem).Cylinder(start,end,.018f,.009f,5);
            for(int j=0;j<5;j++)
            {
                Vector3 p=Vector3.Lerp(start,end,.4f+j*.13f);
                b.Batch(green).Leaf(p,new Vector3(Mathf.Cos(a),.6f,Mathf.Sin(a)),.25f+j*.035f);
                b.Batch(green).Leaf(p,new Vector3(-Mathf.Cos(a),.7f,-Mathf.Sin(a)),.24f+j*.035f);
            }
        }
    }

    private static void DealerLounge(Lot b,float x,float z,float y,Material stone,Material metal)
    {
        var rug=Finish("Gallery woven lounge rug",new Color(.38f,.34f,.28f),0,.1f);
        b.Box(rug,x,z,y+.008f,7.2f,.015f,4.8f);
        PlaceDealerFurniture(b,"VillaLuxury/sofa_03/sofa_03_2k",x,z+1.35f,y,180,new Vector3(4.1f,1.0f,1.35f));
        PlaceDealerFurniture(b,"SaCalaFurniture/modern_arm_chair_01/modern_arm_chair_01_1k",x-2.3f,z-.8f,y,45,new Vector3(1.15f,1.1f,1.15f));
        PlaceDealerFurniture(b,"SaCalaFurniture/modern_arm_chair_01/modern_arm_chair_01_1k",x+2.3f,z-.8f,y,-45,new Vector3(1.15f,1.1f,1.15f));
        PlaceDealerFurniture(b,"SaCalaFurniture/modern_coffee_table_01/modern_coffee_table_01_1k",x,z-.25f,y,90,new Vector3(1.9f,.43f,.95f));
        b.Batch(metal).Cylinder(b.P(x+.2f,z-.3f,y+.43f),b.P(x+.2f,z-.3f,y+.67f),.11f,.08f,16);
    }

    private static void PlaceDealerFurniture(Lot b,string resource,float x,float z,float y,float yaw,Vector3 size)
    {
        var asset=Resources.Load<GameObject>(resource);
        if(asset==null){Debug.LogError("Missing showroom furniture "+resource);return;}
        var instance=Object.Instantiate(asset,b.Root);instance.name="Dealer lounge / "+asset.name;
        instance.transform.SetPositionAndRotation(Vector3.zero,Quaternion.Euler(0,yaw,0));
        var renderers=instance.GetComponentsInChildren<Renderer>();
        if(renderers.Length==0)return;
        Bounds bounds=renderers[0].bounds;foreach(var r in renderers)bounds.Encapsulate(r.bounds);
        float scale=Mathf.Min(size.x/bounds.size.x,size.z/bounds.size.z);
        instance.transform.localScale*=scale;
        if(size.y>0)
        {
            var localScale=instance.transform.localScale;
            localScale.y*=size.y/(bounds.size.y*scale);
            instance.transform.localScale=localScale;
        }
        bounds=renderers[0].bounds;foreach(var r in renderers){bounds.Encapsulate(r.bounds);r.shadowCastingMode=ShadowCastingMode.On;}
        instance.transform.position+=b.P(x,z,y)-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
        foreach(var c in instance.GetComponentsInChildren<Collider>())Object.Destroy(c);
        var collision=new GameObject("Dealer furniture collision");collision.transform.SetParent(b.Root,false);
        collision.transform.position=bounds.center+instance.transform.position;
        collision.AddComponent<BoxCollider>().size=bounds.size;
    }
}

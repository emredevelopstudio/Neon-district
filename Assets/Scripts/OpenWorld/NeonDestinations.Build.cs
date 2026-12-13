using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

internal static partial class NeonDestinations
{
    private static readonly Dictionary<string, Material> Finishes = new Dictionary<string, Material>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearFinishes() => Finishes.Clear();

    private static Material Finish(string name, Color color, float metallic = 0f, float smoothness = .35f,
        bool luminous = false)
    {
        if (Finishes.TryGetValue(name, out Material cached) && cached != null) return cached;
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Destinations / " + name };
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);
        if (luminous)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * 1.65f);
        }
        Finishes[name] = material;
        return material;
    }

    private static Material DisplayGlass()
    {
        if (Finishes.TryGetValue("Showroom glass", out Material glass) && glass != null) return glass;
        var source = Resources.Load<Material>("NeonVillaOutlookGlass");
        glass = new Material(source != null ? source : Finish("Glass fallback", new Color(.23f, .39f, .44f)))
        {
            name = "Destinations / Showroom glass"
        };
        glass.SetColor("_BaseColor", new Color(.27f, .42f, .46f, .22f));
        glass.SetFloat("_Surface", 1);
        glass.SetFloat("_Smoothness", .86f);
        glass.SetFloat("_ZWrite", 0f);
        glass.SetFloat("_Cull", (float)CullMode.Off);
        glass.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        glass.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        glass.SetOverrideTag("RenderType", "Transparent");
        glass.renderQueue = (int)RenderQueue.Transparent;
        Finishes["Showroom glass"] = glass;
        return glass;
    }

    internal static void BuildChunk(Transform parent, int x, int z)
    {
        foreach (Site site in All)
        {
            if (site.Cell.x != x || site.Cell.y != z) continue;
            var build = new Lot(site, parent);
            build.Entrance();
            if (site.Use == Purpose.Drift) BuildHarbor(build);
            else if (site.Use == Purpose.Meeting) BuildMeeting(build);
            else BuildDealer(build);
            if (site == Meeting || site == EastGate) AddNightShiftCourtyard(build);
            NightRunFrontage(build);
            build.Complete();
        }
    }

    private sealed class Lot
    {
        private readonly Dictionary<Material, NeonPilotBatch> parts = new Dictionary<Material, NeonPilotBatch>();
        internal readonly Site Site;
        internal readonly Transform Root;
        internal readonly List<Light> Lights = new List<Light>();
        internal readonly List<Light> InteriorLights = new List<Light>();
        internal readonly Material Asphalt = NeonRoadSurface.Shared;
        internal readonly Material Concrete = Resources.Load<Material>("NeonAutobahn20/Concrete");
        internal readonly Material Metal = NeonCity40.Material("MetalDark");
        internal readonly Material Roof = NeonCity40.Material("Roof");
        internal readonly Material White = NeonRoadSurface.WhitePaint;
        internal readonly Material Accent, Glow;
        Vector3 contentAnchor,contentPivot;
        internal Quaternion ContentRotation {get;private set;}=Quaternion.identity;
        internal void Pose(Vector3 anchor,Vector3 pivot,float yaw){contentAnchor=anchor;contentPivot=pivot;ContentRotation=Quaternion.Euler(0,yaw,0);}
        internal void ResetPose()=>Pose(Vector3.zero,Vector3.zero,0);
        internal void GalleryPose()=>Pose(Site.GalleryOffset,Vector3.zero,0);
        internal void HallPose(){if(NeonMapRebuildMode.Enabled)Pose(new Vector3(44,0,78),new Vector3(0,0,125),90);else ResetPose();}
        internal Vector3 Local(Vector3 world)=>contentPivot+Quaternion.Inverse(ContentRotation)*(world-Site.Origin-contentAnchor);

        internal Lot(Site site, Transform parent)
        {
            Site = site;
            Root = new GameObject(site.Name).transform;
            Root.SetParent(parent, false);
            Root.position = site.Origin;
            Accent = Finish(site.Id + " enamel", site.Accent * .7f, .18f);
            Glow = Finish(site.Id + " light strip", site.Accent, .05f, .5f, true);
        }

        internal Vector3 P(float x, float z, float y = RoadY) => Site.Origin+contentAnchor+ContentRotation*(new Vector3(x,y,z)-contentPivot);
        internal NeonPilotBatch Batch(Material material)
        {
            if (!parts.TryGetValue(material, out NeonPilotBatch batch))
                parts.Add(material, batch = new NeonPilotBatch(Root, material.name, material));
            return batch;
        }

        internal void Box(Material material, float x, float z, float y, float sx, float sy, float sz, bool solid = false)
        {
            Vector3 size=new Vector3(sx,sy,sz);var rotated=ContentRotation*size;rotated=new Vector3(Mathf.Abs(rotated.x),Mathf.Abs(rotated.y),Mathf.Abs(rotated.z));
            Batch(material).Box(P(x, z, y), rotated);
            if (solid)
            {
                var go = new GameObject("Site structure collision");
                go.transform.SetParent(Root, false);
                go.transform.SetPositionAndRotation(P(x,z,y),ContentRotation);
                go.AddComponent<BoxCollider>().size = new Vector3(sx, sy, sz);
            }
        }

        internal void Slab(string name, Material material, float x0, float z0, float x1, float z1, float y = RoadY)
        {
            var batch = new NeonPilotBatch(Root, name, material);
            batch.UpQuad(P(x0,z0,y),P(x0,z1,y),P(x1,z1,y),P(x1,z0,y),.5f);
            MeshRenderer renderer = batch.Finish(false);
            renderer.gameObject.AddComponent<MeshCollider>().sharedMesh = renderer.GetComponent<MeshFilter>().sharedMesh;
        }

        internal void Entrance()
        {
            float half = Site.EntryHalfWidth, gate = Site.Yard.yMin;
            var entry = new NeonPilotBatch(Root, "Destination access asphalt", Asphalt);
            entry.UpQuad(P(-half - 3f, 6.98f), P(-half, 14), P(half, 14), P(half + 3f, 6.98f), .5f);
            entry.UpQuad(P(-half, 14), P(-half, gate), P(half, gate), P(half, 14), .5f);
            MeshRenderer renderer = entry.Finish(false);
            renderer.gameObject.AddComponent<MeshCollider>().sharedMesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            Box(Metal, -half - 3f, gate + 2, 1.7f, .28f, 3.4f, .28f, true);
            bool club=Site.Use==Purpose.Meeting;
            float width=club?4.3f:3.4f;
            Box(club?Metal:Accent,-half-3f,gate+2,2.7f,width,1.28f,.16f);
            string sign=club?"GLEIS 7   /   MOTOR CLUB":Site.Marker+"   "+(Site.Use==Purpose.Dealer?"AUTOHAUS":"DRIFTKAI");
            var front=Label(sign,-half-3f,gate+1.90f,2.71f,.24f,Color.white);
            if(club){
                FitSign(front,width-.28f,.9f);
                FitSign(Label(sign,-half-3f,gate+2.10f,2.71f,.24f,Color.white,180),width-.28f,.9f);
            }
            Strip(White, new Vector2(0f, 9f), new Vector2(0f, gate + 7f), .13f);
        }

        internal void Strip(Material material, Vector2 a, Vector2 b, float width, float height = RoadY + .005f)
        {
            Vector2 direction = (b - a).normalized;
            Vector2 normal = new Vector2(-direction.y, direction.x) * (width * .5f);
            var leftA = a + normal; var rightA = a - normal;
            var leftB = b + normal; var rightB = b - normal;
            Batch(material).UpQuad(P(leftA.x, leftA.y, height), P(leftB.x, leftB.y, height),
                P(rightB.x, rightB.y, height), P(rightA.x, rightA.y, height));
        }

        internal void Bays(float x, float z, int count, float width = 3.6f, float depth = 6f)
        {
            for (int i = 0; i <= count; i++)
                Strip(White, new Vector2(x + i * width, z), new Vector2(x + i * width, z + depth), .115f);
            Strip(White, new Vector2(x, z + depth), new Vector2(x + count * width, z + depth), .115f);
        }

        internal TextMesh Label(string words, float x, float z, float y, float size, Color color, float yaw = 0f)
        {
            var go = new GameObject("Wayfinding " + words);
            go.transform.SetParent(Root, false);
            go.transform.SetPositionAndRotation(P(x, z, y), ContentRotation*Quaternion.Euler(0f, yaw, 0f));
            var text = go.AddComponent<TextMesh>();
            text.text = words; text.anchor = TextAnchor.MiddleCenter;
            text.fontSize = 48; text.characterSize = size; text.color = color;
            go.AddComponent<NeonAutobahnDepthText>().Configure(text);
            return text;
        }

        internal static void FitSign(TextMesh text,float maxWidth,float maxHeight)
        {
            var size=text.GetComponent<MeshRenderer>().localBounds.size;
            text.transform.localScale=Vector3.one*Mathf.Min(1,maxWidth/Mathf.Max(.01f,size.x),maxHeight/Mathf.Max(.01f,size.y));
        }
        internal void Pole(float x, float z, float height, Color color)
        {
            Batch(Metal).Cylinder(P(x, z), P(x, z, height), .15f, .085f);
            Box(Concrete, x, z, .16f, .8f, .32f, .8f);
            Box(Metal, x, z, height, .88f, .20f, .55f);
            Box(Glow, x, z, height - .12f, .68f, .055f, .39f);
            Fixture(x, z, height - .14f, height * 3f, 3.4f, color);
        }

        internal void Fixture(float x, float z, float y, float range, float power, Color color, bool interior = false)
        {
            var go = new GameObject("Destination local light");
            go.transform.SetParent(Root, false);
            go.transform.SetPositionAndRotation(P(x, z, y), ContentRotation*Quaternion.Euler(90f, 0f, 0f));
            var light = go.AddComponent<Light>();
            light.type = LightType.Spot; light.spotAngle = 112f; light.innerSpotAngle = 58f;
            light.range = range; light.intensity = power; light.color = color;
            light.shadows = LightShadows.None;
            light.enabled = false;
            Lights.Add(light);
            if (interior) InteriorLights.Add(light);
        }

        internal void Fence(float x0, float z0, float x1, float z1, bool solid = true)
        {
            if(!NeonMapRebuildMode.Enabled){FenceRun(x0,z0,x1,z1,solid);return;}
            // Open only the original fence intervals that actually meet native
            // carriageway/sidewalk bands. Retained runs stay on the old fence.
            var a=P(x0,z0);var b=P(x1,z1);int count=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(a,b)/.5f));int start=-1;
            float yaw=Mathf.Atan2(b.x-a.x,b.z-a.z)*Mathf.Rad2Deg;
            void Emit(int end)
            {
                if(start<0||end<=start)return;float from=start/(float)count,to=end/(float)count;
                FenceRun(Mathf.Lerp(x0,x1,from),Mathf.Lerp(z0,z1,from),Mathf.Lerp(x0,x1,to),Mathf.Lerp(z0,z1,to),solid);
            }
            for(int i=0;i<count;i++)
            {
                var p=Vector3.Lerp(a,b,(i+.5f)/count);
                bool clear=NeonExactRoadLayout.Shared.CorridorClear(new Vector2(p.x,p.z),new Vector2(.25f,Vector3.Distance(a,b)/count+.02f),yaw,.65f,out _,true);
                if(clear){if(start<0)start=i;}else if(start>=0){Emit(i);start=-1;}
            }
            if(start>=0)Emit(count);
        }
        void FenceRun(float x0,float z0,float x1,float z1,bool solid)
        {
            Vector3 a = P(x0, z0), b = P(x1, z1);
            float length = Vector3.Distance(a, b);
            int posts = Mathf.CeilToInt(length / 3.2f);
            var metal = Batch(Metal);
            for (int i = 0; i <= posts; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / (float)posts);
                metal.Cylinder(p, p + Vector3.up * 2.25f, .061f, .052f, 4);
            }
            for (int i = 1; i <= 3; i++)
                metal.Cylinder(a + Vector3.up * (.24f + i * .55f), b + Vector3.up * (.24f + i * .55f), .023f, .023f, 4);
            int wires = Mathf.CeilToInt(length / .44f);
            for (int i = 0; i <= wires; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / (float)wires);
                metal.Cylinder(p + Vector3.up * .20f, p + Vector3.up * 2.04f, .009f, .009f, 3);
            }
            if (solid)
            {
                var go = new GameObject("Site perimeter fence");
                go.transform.SetParent(Root, false);
                go.transform.SetPositionAndRotation((a + b) * .5f + Vector3.up * 1.06f,
                    Quaternion.LookRotation((b - a).normalized));
                go.AddComponent<BoxCollider>().size = new Vector3(.19f, 2.12f, length);
            }
        }

        internal void Props(string asset, float x, float z, float y, float yaw)
        {
            var prefab = Resources.Load<GameObject>("NeonWorldLife/Prefabs/" + asset);
            if (prefab == null) return;
            Object.Instantiate(prefab, P(x, z, y), ContentRotation*Quaternion.Euler(0f, yaw, 0f), Root);
        }

        internal void Complete()
        {
            foreach (var pair in parts)
                pair.Value.Finish(pair.Key != White && pair.Key != Glow && pair.Key != DisplayGlass());
            Root.gameObject.AddComponent<NeonDestinationPresentation>().Initialize(Site, Lights, InteriorLights);
        }
    }

    private static void BuildDealer(Lot b)
    {
        if (DealerBaseline) BuildLegacyDealer(b);
        else
        {
            BuildGalleryDealer(b);
            if (NeonMapRebuildMode.Enabled && b.Site.Id == "westbogen")
                NeonQuartierArt.Place(b.Root, "Auslieferung", b.P(-35, 69), 0);
        }
    }

    private static void BuildLegacyDealer(Lot b)
    {
        Material body = b.Site.Id == "westbogen" ? NeonCity40.Material("BrickPale") :
            b.Site.Id == "osttor" ? NeonCity40.Material("StoneCool") : NeonCity40.Material("PlasterCream");
        b.Slab("Dealer forecourt asphalt", b.Asphalt, -53, 15, 53, 102);
        b.Slab("Showroom sealed floor", NeonCity40.Material("Paving"), -31, 54, 31, 91, RoadY + .025f);
        b.Bays(-47, 22, 8); b.Bays(18, 22, 8);
        b.Strip(b.White, new Vector2(-7, 20), new Vector2(-7, 47), .12f);
        b.Strip(b.White, new Vector2(7, 20), new Vector2(7, 47), .12f);
        for (int i = 0; i < 8; i++)
            b.Strip(b.White, new Vector2(-6.5f + i * 1.85f, 47), new Vector2(-6.5f + i * 1.85f, 51), .44f);
        b.Box(body, -31.3f, 72.5f, 2.7f, .6f, 5.4f, 38f, true);
        b.Box(body, 31.3f, 72.5f, 2.7f, .6f, 5.4f, 38f, true);
        b.Box(body, 0, 91.5f, 2.7f, 62.7f, 5.4f, .65f, true);
        Material acoustic = Finish("Gallery ceiling", new Color(.43f, .46f, .47f), 0, .28f);
        Material satin = Finish("Gallery wall panels", new Color(.44f, .46f, .47f), .03f, .36f);
        Material showcase = Finish("Gallery display pads", new Color(.17f, .18f, .19f), .10f, .42f);
        b.Box(b.Roof, 0, 72.5f, 5.45f, 65f, .42f, 40.2f, true);
        b.Box(acoustic, 0, 72.7f, 5.19f, 62f, .12f, 37.5f);
        b.Box(b.Metal, 0, 53.5f, 4.91f, 64.6f, .92f, 1.2f, true);
        b.Box(b.Accent, 0, 52.84f, 4.49f, 64.6f, .13f, .14f);
        b.Label(b.Site.Sign, 0f, 52.76f, 4.96f, .245f, Color.white);
        for (int side = -1; side <= 1; side += 2)
        {
            b.Box(DisplayGlass(), side * 17.8f, 54.05f, 2.23f, 26.1f, 4.4f, .095f, true);
            for (int i = 0; i < 6; i++) b.Box(b.Metal, side * (4.4f + i * 5.26f), 54, 2.26f, .17f, 4.54f, .26f);
            b.Box(b.Metal, side * 17.8f, 54, .27f, 26.1f, .44f, .18f);
            b.Box(b.Glow, side * 16f, 67f, 4.93f, 24f, .065f, .16f);
            b.Box(b.Glow, side * 16f, 82f, 4.93f, 24f, .065f, .16f);
            b.Fixture(side * 11f, 72, 4.91f, 15, 7.5f, new Color(.88f, .94f, 1f), true);
            b.Fixture(side * 21f, 81, 4.91f, 14, 5.6f, new Color(1f, .94f, .83f), true);
            b.Pole(side * 42f, 37, 6.5f, new Color(1f, .89f, .70f));
            b.Props("planter_box_02", side * 12f, 51.5f, RoadY, 0);
            b.Box(satin, side * 30.94f, 73.2f, 2.8f, .09f, 2.75f, 26f);
            b.Box(b.Accent, side * 30.88f, 73.2f, 1.37f, .08f, .14f, 26f);
        }
        b.Box(b.Glow, 0, 73f, 5.10f, .15f, .06f, 8.5f);
        b.Fixture(0f, 74f, 5.06f, 15, 7.8f, new Color(.89f, .95f, 1f), true);
        b.Box(b.Metal, 0, 52.4f, 3.66f, 9.4f, .25f, 3.8f);
        b.Box(b.Glow, 0, 51.34f, 3.51f, 7.8f, .04f, .11f);
        b.Label("AUSSTELLUNG  ›", 0, 50.49f, 3.66f, .135f, b.Site.Accent);
        b.Box(satin, 0, 91.12f, 2.55f, 39f, 4.9f, .16f);
        b.Box(b.Metal, 0, 91.0f, 3.2f, 26f, 1.45f, .08f);
        b.Box(b.Glow, 0, 90.94f, 2.41f, 26f, .07f, .075f);
        b.Label(b.Site.Sign, 0f, 90.93f, 3.25f, .245f, b.Site.Accent);
        for (int i = 0; i < b.Site.Models.Length; i++)
        {
            Vector2 slot = DisplaySlot(b.Site, i);
            b.Batch(showcase).Horizontal(b.Site.Origin.x + slot.x - 3.35f, b.Site.Origin.z + slot.y - 3.8f,
                b.Site.Origin.x + slot.x + 3.35f, b.Site.Origin.z + slot.y + 3.8f, RoadY + .027f, .5f);
            b.Strip(b.Accent, new Vector2(slot.x - 3.35f, slot.y - 3.8f), new Vector2(slot.x + 3.35f, slot.y - 3.8f), .07f, RoadY + .030f);
            b.Box(b.Metal, slot.x + 3.15f, slot.y - 3.3f, .55f, .34f, 1.05f, .38f);
            b.Box(b.Accent, slot.x + 3.15f, slot.y - 3.3f, 1.09f, .64f, .09f, .50f);
        }
        b.Box(b.Metal, 24, 83.9f, .58f, 6.2f, 1.10f, 1.25f, true);
        b.Box(b.Accent, 24, 83.22f, .74f, 6.17f, .20f, .08f);
        b.Label("BERATUNG", 24f, 83.15f, .81f, .085f, Color.white);
        b.Box(b.Metal, 24, 91.0f, 3.18f, 7.3f, 1.35f, .12f);
        b.Label("FAHRZEUGBERATUNG", 24f, 90.91f, 3.19f, .124f, b.Site.Accent);
        b.Props("painted_wooden_bench", -25f, 82f, RoadY + .025f, 90);
        b.Props("metal_trash_can", 28f, 56f, RoadY + .025f, 0);
        b.Fence(-52, 53, -52, 99);
        b.Fence(52, 53, 52, 99);
        b.Fence(-52, 99, 52, 99);
    }

    private static void BuildMeeting(Lot b)
    {
        Material brick = NeonCity40.Material("BrickRed");
        b.Slab("Motor club forecourt asphalt", b.Asphalt, -79, 16, 79, 139);
        b.Slab("Motor club photo plaza", NeonCity40.Material("Paving"), -25, 58, 25, 108, RoadY + .023f);
        b.Bays(-64, 27, 11, 4f, 7f);b.Bays(-71, 62, 7, 4f, 7f);
        if(NeonMapRebuildMode.Enabled){b.Bays(-74,105,11,4,7);b.Bays(-71,119,7,4,7);}
        else{b.Bays(20,27,11,4,7);b.Bays(43,62,7,4,7);}
        // Preserve the complete hall/canopy/props, rotating the assembly into
        // the free eastern half. The source Minor road runs through the yard.
        b.HallPose();
        b.Box(brick, 0, 131, 3.45f, 95, 6.9f, 14, true);
        b.Box(b.Roof, 0, 129, 7.08f, 96.5f, .46f, 18f);
        b.Box(b.Metal, 0, 118.2f, 4.75f, 96.5f, .36f, 13f);
        b.Box(b.Glow, 0, 111.75f, 4.63f, 95f, .16f, .09f);
        b.Box(b.Metal, 0, 111.72f, 5.40f, 25f, 1.0f, .17f);
        Lot.FitSign(b.Label(b.Site.Sign,0,111.62f,5.42f,.34f,b.Site.Accent),24.4f,.85f);
        b.Box(b.Metal, 0, 111.54f, 3.87f, 13.5f, .62f, .13f);
        Lot.FitSign(b.Label("SHOWCASE  ·  FOTOZONE  ·  KAFFEE",0,111.44f,3.87f,.14f,Color.white),13f,.49f);
        NeonQuartierArt.Place(b.Root,"Halle7",b.P(0,123.6f),b.ContentRotation.eulerAngles.y);
        NeonQuartierArt.Place(b.Root, "Bahnwerk", b.P(0, 123.6f), b.ContentRotation.eulerAngles.y);
        for (int i = -4; i <= 4; i++)
        {
            float x = i * 11f;
            if (i != 0)
                b.Box(b.Metal, x, 113, 2.4f, .24f, 4.7f, .24f, true);
            b.Box(NeonCity40.Material("ShopGlass"), x, 123.91f, 2.16f, 6.8f, 2.85f, .12f);
        }
        for (int side = -1; side <= 1; side += 2)
        {
            b.ResetPose();
            b.Fence(side * 77, 43, side * 77, 136);
            b.Pole(side * 30, 47, 7.4f, new Color(1f, .86f, .66f));
            b.Pole(side * 33, 89, 7.4f, new Color(.78f, .83f, 1f));
            b.HallPose();
            b.Fixture(side * 19, 117f, 4.48f, 15f, 3.5f, new Color(.91f, .66f, 1f));
            b.Props("CoffeeCart_01", side * 37, 118, RoadY, 180);
            b.Props("wooden_picnic_table", side * 27, 116, RoadY, 90);
            b.Props("planter_box_02", side * 18, 113, RoadY, 0);
            b.Props("painted_wooden_bench", side * 24, 96, RoadY + .023f, side * 90f);
        }
        b.ResetPose();
        NeonQuartierArt.Place(b.Root,"CafeDuRail",b.P(-31,40),180);
        b.Props("outdoor_table_chair_set_01",-24,41,RoadY,35);
        b.Props("planter_box_02",-36.6f,43,RoadY,90);
        b.Fixture(-31,42.4f,2.85f,9,3.4f,new Color(1,.78f,.52f),true);
        Material display = Finish("Motor club dark showcase paving", new Color(.16f, .19f, .22f), .06f, .43f);
        for (int i = 0; i < b.Site.Models.Length; i++)
        {
            Vector2 slot = DisplaySlot(b.Site, i);
            float side = Mathf.Sign(slot.x);
            b.Batch(display).Horizontal(b.Site.Origin.x + slot.x - 3.6f, b.Site.Origin.z + slot.y - 3.8f,
                b.Site.Origin.x + slot.x + 3.6f, b.Site.Origin.z + slot.y + 3.8f, RoadY + .026f, .5f);
            b.Strip(b.Accent, new Vector2(slot.x - 3.6f, slot.y - 3.8f), new Vector2(slot.x + 3.6f, slot.y - 3.8f), .14f, RoadY + .029f);
            b.Box(b.Metal, side * 17.5f, slot.y, 2.85f, .19f, 5.7f, .19f, true);
            b.Box(b.Metal, side * 13f, slot.y, 5.66f, 9.15f, .11f, .17f);
            b.Box(b.Glow, slot.x, slot.y, 5.57f, 1.20f, .08f, .28f);
            b.Fixture(slot.x, slot.y, 5.51f, 15f, 8f, new Color(.98f, .87f, 1f));
        }
        b.Fence(-77, 136, -49, 136); b.Fence(49, 136, 77, 136);
    }
}

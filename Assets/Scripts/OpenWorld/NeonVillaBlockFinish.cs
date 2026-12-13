using UnityEngine;

// Exterior-only, metric-scale joinery. Structural walls, glazing and doors
// remain authoritative; all planting is on private land, outside circulation.
internal static class NeonVillaBlockFinish
{
    static Material backingOak;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetBacking(){if(backingOak!=null)Object.Destroy(backingOak);backingOak=null;}
    static Material BackingOak()
    {
        if(backingOak!=null)return backingOak;
        var original=Resources.Load<Material>("VillaSurfaceRefresh/Natural oak veneer");
        if(original==null)return null;
        backingOak=new Material(original){name="Villa recessed oak, original CC0 grain"};
        if(backingOak.HasProperty("_BaseColor"))
        {var c=backingOak.GetColor("_BaseColor");c.r*=.52f;c.g*=.52f;c.b*=.52f;backingOak.SetColor("_BaseColor",c);}
        return backingOak;
    }
    internal static void Build(Transform house, bool second)
    {
        if (!NeonWorldQualityPackage.Enabled) return;
        var root = new GameObject("Villa panelled garden elevation").transform;
        root.SetParent(house, false);
        var stone = new NeonPilotBatch(root, "Villa jointed limestone rainscreen",
            Resources.Load<Material>("VillaSurfaceRefresh/Honed ivory travertine"));
        var wood = new NeonPilotBatch(root, "Villa recessed oak backing",
            BackingOak());
        var metal = new NeonPilotBatch(root, "Villa graphite coping and joints", NeonCity40.Material("MetalDark"));
        float floor = second ? NeonMeditationVilla.HouseFloor : VillaInteriorEnvironment.HouseElevation;
        float rear = second ? 41.18f : 42.18f;
        if (!second)
        {
            foreach(float side in new[]{-1f,1f})
            {
                // Panel only the confirmed solid wall strips, leaving the
                // original 12m-wide lower-storey window fully exposed.
                foreach(Vector2 strip in new[]{new Vector2(14.18f,24.32f),new Vector2(36.68f,41.96f)})
                {
                    int panels=Mathf.CeilToInt((strip.y-strip.x)/2.5f);
                    float span=(strip.y-strip.x)/panels;
                    for(int i=0;i<panels;i++)for(int row=0;row<3;row++)
                        Box(stone,new Vector3(side*12.205f,1.32f+row*2.12f,strip.x+(i+.5f)*span),new Vector3(.075f,2.095f,span-.025f),true);
                }
                Box(stone,new Vector3(side*12.25f,.20f,28f),new Vector3(.18f,.32f,28.2f));
                Box(metal,new Vector3(side*12.235f,floor-.13f,28f),new Vector3(.14f,.065f,28.1f));
                foreach(float y in new[]{1.03f,5.12f})
                    Box(stone,new Vector3(side*12.265f,y,30.5f),new Vector3(.28f,.14f,12.4f));
                foreach(float z in new[]{24.36f,36.64f})
                    Box(stone,new Vector3(side*12.245f,3.075f,z),new Vector3(.23f,4.26f,.14f));
            }
            // The rear lower storey is a solid wall: large honed panels with
            // continuous horizontal joints, backed timber fins and a plinth.
            Box(wood, new Vector3(0, 2.12f, rear + .015f), new Vector3(23.6f, 3.68f, .045f));
            Box(stone, new Vector3(0, .25f, rear + .055f), new Vector3(24.35f, .42f, .18f));
            for (int bay = 0; bay < 8; bay++)
            {
                float x = -10.5f + bay * 3f;
                Box(stone, new Vector3(x, 5.53f, rear + .025f), new Vector3(2.975f, 2.78f, .09f),true);
            }
            Box(metal, new Vector3(0, 4.10f, rear + .06f), new Vector3(24.15f, .045f, .11f));
            Box(metal, new Vector3(0, floor - .16f, rear + .09f), new Vector3(24.4f, .085f, .27f));
        }
        // Upper wall side bays are known solid parts of the private wing.
        // Keep all terrace doors and the existing large windows unobstructed.
        float privateHeight=second?4f:5.5f;
        foreach (float side in new[] { -1f, 1f })
        {
            Box(stone, new Vector3(side * 12.19f, floor + .23f, 37f), new Vector3(.12f, .4f, second ? 8f : 10f));
            Box(metal, new Vector3(side * 12.22f, floor + privateHeight - .12f, 37f), new Vector3(.16f, .085f, second ? 8f : 10f));
            // Keep the existing oak screen; adding a second dense grid here
            // would overlap its original fins.

        }
        stone.Finish(true); wood.Finish(true); metal.Finish(false);

        void Box(NeonPilotBatch batch, Vector3 local, Vector3 size, bool variedSlab=false)
        {
            Vector3 center=house.TransformPoint(local),worldSize=new Vector3(size.z,size.y,size.x);
            if(variedSlab)batch.Box(center,worldSize,new Vector2(Mathf.Repeat(local.z*.371f+local.x*.593f,1f),Mathf.Repeat(local.y*.731f+local.x*.217f,1f)));
            else batch.Box(center,worldSize);
        }
    }
}

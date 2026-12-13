using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Shared material references and bounded batches; no ownership/save changes.
internal static class NeonNeighbourhoodDetail
{
    internal static bool Enabled => Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-neighbourhood-before") < 0;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(!Enabled || SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        new GameObject("Villa district exterior finish").AddComponent<NeonVillaDistrictDetails>();
    }
}

public sealed class NeonVillaDistrictDetails : MonoBehaviour
{
    IEnumerator Start()
    {
        // Both physical houses and their saved facade overlays publish first.
        for(int i=0;i<24;i++) yield return null;
        var first=FindFirstObjectByType<VillaInteriorEnvironment>();
        var second=FindFirstObjectByType<NeonMeditationVilla>();
        if(first!=null) Build(first.transform,false);
        if(second!=null) Build(second.transform,true);
        Destroy(gameObject);
    }

    static void Build(Transform house,bool second)
    {
        var root=new GameObject("Villa district exterior details").transform;root.SetParent(house,false);
        var stone=new NeonPilotBatch(root,"Exterior limestone frames",Resources.Load<Material>("VillaSurfaceRefresh/Honed ivory travertine"));
        var wood=new NeonPilotBatch(root,"Exterior oak screens",Resources.Load<Material>("VillaSurfaceRefresh/Natural oak veneer"));
        var metal=new NeonPilotBatch(root,"Exterior graphite reveals",NeonCity40.Material("MetalDark"));
        var glass=new NeonPilotBatch(root,"Exterior recessed glazing",NeonCity40.Material("GlassSlate"));
        var lights=new NeonPilotBatch(root,"Exterior warm sconces",Resources.Load<Material>("VillaLuxury/Warm diffuser"));
        var fineRoot=new GameObject("Exterior fine fittings LOD").transform;fineRoot.SetParent(root,false);
        var fittings=new NeonPilotBatch(fineRoot,"Exterior rainwater and joinery",NeonCity40.Material("Bronze"));
        float roof=second?5.4f:5.5f;
        float floor=second?NeonMeditationVilla.HouseFloor:VillaInteriorEnvironment.HouseElevation;

        foreach(float side in new[]{-1f,1f})
        {
            // High-level opaque glass sits outside the existing garage wall.
            // It reads as clerestory glazing and does not obstruct a driveway.
            foreach(float z in new[]{-9.5f,-3.5f,3.5f,9.5f})
            {
                Window(side*16.26f,3.73f,z,2.65f,1.18f,true,side);
                Box(lights,new Vector3(side*16.37f,2.48f,z+1.94f),new Vector3(.055f,.28f,.10f));
                Box(metal,new Vector3(side*16.30f,2.48f,z+1.94f),new Vector3(.16f,.48f,.20f));
            }
            Box(stone,new Vector3(side*16.33f,.37f,0),new Vector3(.14f,.58f,27.8f));
            Box(metal,new Vector3(side*16.29f,roof-.24f,0),new Vector3(.16f,.10f,28.2f));
            Box(stone,new Vector3(side*16.26f,roof+.13f,0),new Vector3(.34f,.16f,28.4f));
            // Jointed stone panels rather than a stretched single wall texture.
            for(float z=-12.5f;z<=12.6f;z+=2.5f)
                Box(fittings,new Vector3(side*16.35f,.37f,z),new Vector3(.025f,.57f,.022f));
            foreach(float z in new[]{-12.8f,12.8f})
            {
                Box(metal,new Vector3(side*16.34f,roof*.5f,z),new Vector3(.095f,roof-.16f,.095f));
                for(float y=.55f;y<roof-.2f;y+=1.5f)
                    Box(fittings,new Vector3(side*16.39f,y,z),new Vector3(.09f,.045f,.17f));
            }
            // Side of the private wing; preserve the large living-room glazing.
            foreach(float z in new[]{35.6f,39f}) Window(side*12.23f,floor+2.06f,z,1.72f,1.85f,true,side);
            for(int i=0;i<10;i++)
                Box(wood,new Vector3(side*12.27f,floor+2.02f,33.65f+i*.115f),new Vector3(.11f,3.48f,.065f));
        }
        float rear=second?41.23f:42.23f;
        foreach(float x in new[]{-8.6f,-3f,3f,8.6f}) Window(x,floor+2.08f,rear,2.55f,1.95f,false,1f);
        Box(stone,new Vector3(0,floor+.26f,rear),new Vector3(24.22f,.44f,.16f));
        Box(metal,new Vector3(0,floor+(second?4.04f:5.48f),rear),new Vector3(24.3f,.12f,.25f));
        foreach(float x in new[]{-11.3f,11.3f})
            Box(metal,new Vector3(x,floor+1.98f,rear+.10f),new Vector3(.09f,3.95f,.09f));
        // The lower storey is solid on this elevation; a timber screen gives it
        // a deliberate garden facade without suggesting another entrance.
        if(!second)
            for(int i=0;i<47;i++)
                Box(wood,new Vector3(-11.5f+i*.5f,2.12f,42.24f),new Vector3(.095f,3.5f,.12f));

        NeonVillaBlockFinish.Build(house,second);
        var permanent=new List<Renderer>();
        foreach(var batch in new[]{stone,wood,metal,glass,lights})
        {
            var r=batch.Finish(batch==stone || batch==wood || batch==metal);if(r!=null)permanent.Add(r);
        }
        var detail=fittings.Finish(false);
        if(detail!=null)
        {
            detail.shadowCastingMode=ShadowCastingMode.Off;
            var lod=fineRoot.gameObject.AddComponent<LODGroup>();
            lod.SetLODs(new[]{new LOD(.12f,new Renderer[]{detail})});lod.RecalculateBounds();lod.size=12f;
        }
        Debug.Log("VILLA DISTRICT EXTERIOR READY "+house.name+"; material batches="+permanent.Count+"; no new collision or real-time lights");

        void Box(NeonPilotBatch batch,Vector3 local,Vector3 size)
        {
            // Both houses have orthogonal +/-90 degree world rotations.
            Vector3 world=house.TransformPoint(local);
            Vector3 worldSize=new Vector3(size.z,size.y,size.x);
            batch.Box(world,worldSize);
        }
        void Window(float x,float y,float z,float width,float height,bool side,float outward)
        {
            Vector3 c=new Vector3(x,y,z);
            Vector3 normal=side?Vector3.right*outward:Vector3.forward*outward;
            Vector3 along=side?Vector3.forward:Vector3.right;
            Vector3 Size(float w,float h,float d)=>side?new Vector3(d,h,w):new Vector3(w,h,d);
            Box(metal,c,Size(width+.22f,height+.20f,.15f));
            Box(glass,c+normal*.085f,Size(width-.12f,height-.12f,.022f));
            foreach(float edge in new[]{-1f,1f})
            {
                Box(stone,c+along*(edge*(width+.13f)*.5f)+normal*.065f,Size(.13f,height+.38f,.27f));
                Box(stone,c+Vector3.up*(edge*(height+.12f)*.5f)+normal*.085f,Size(width+.4f,.13f,.31f));
            }
            Box(metal,c+normal*.12f,Size(.055f,height-.08f,.06f));
            Box(fittings,c+normal*.12f-Vector3.up*(height*.5f+.1f),Size(width+.44f,.035f,.39f));
        }
    }
}

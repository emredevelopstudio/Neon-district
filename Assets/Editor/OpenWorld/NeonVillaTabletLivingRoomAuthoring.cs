#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

// Explicit one-time relocation. Later authored device positions are preserved.
public static class NeonVillaTabletLivingRoomAuthoring
{
    public static void Run()
    {
        const string path="Assets/Resources/VillaVehicleTablet/VehicleTablet.prefab";
        AssetDatabase.Refresh();var root=PrefabUtility.LoadPrefabContents(path);
        try
        {
            if(root.transform.Find("Wohnzimmer-Fahrzeugwahl")!=null)return;
            root.transform.localPosition=new Vector3(2.5f,VillaInteriorEnvironment.HouseElevation+1.55f,31.65f);
            root.transform.localRotation=Quaternion.identity;
            var sign=new GameObject("Wohnzimmer-Fahrzeugwahl");sign.transform.SetParent(root.transform,false);
            sign.transform.localPosition=new Vector3(0,.53f,-.06f);
            var text=sign.AddComponent<TextMesh>();text.text="FAHRZEUGE";text.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize=64;text.characterSize=.014f;text.anchor=TextAnchor.MiddleCenter;text.alignment=TextAlignment.Center;
            text.color=new Color(.32f,.94f,1f);text.GetComponent<Renderer>().sharedMaterial=text.font.material;
            PrefabUtility.SaveAsPrefabAsset(root,path);AssetDatabase.SaveAssets();
            Debug.Log("LIVING ROOM TABLET AUTHORING PASS: beside private hallway, separate from leaderboard; subsequent Editor placement preserved.");
        }
        finally{PrefabUtility.UnloadPrefabContents(root);}
    }
    public static void Build(){Run();NeonVillaSevenBayBuild.Run();}
}
#endif

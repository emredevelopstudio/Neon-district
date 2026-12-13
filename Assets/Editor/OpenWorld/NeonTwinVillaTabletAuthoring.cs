#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
public static class NeonTwinVillaTabletAuthoring
{
    public static void Run()
    {
        const string first="Assets/Resources/VillaVehicleTablet/VehicleTablet.prefab",second="Assets/Resources/VillaVehicleTablet/VehicleTabletMeditation.prefab";
        if(!File.Exists(second))
        {
            var clone=PrefabUtility.LoadPrefabContents(first);
            try{clone.transform.localPosition=new Vector3(2.5f,NeonMeditationVilla.HouseFloor+1.55f,32.72f);PrefabUtility.SaveAsPrefabAsset(clone,second);}
            finally{PrefabUtility.UnloadPrefabContents(clone);}
        }
        foreach(string path in new[]{first,second})
        {
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                if(root.transform.Find("Twin villa display size")!=null)continue;
                root.transform.localScale=Vector3.one*1.3f;
                var marker=new GameObject("Twin villa display size");marker.transform.SetParent(root.transform,false);
                PrefabUtility.SaveAsPrefabAsset(root,path);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }
        AssetDatabase.SaveAssets();Debug.Log("TWIN VILLA TABLETS PASS: enlarged labelled wall devices saved in both living rooms.");
    }
}
#endif

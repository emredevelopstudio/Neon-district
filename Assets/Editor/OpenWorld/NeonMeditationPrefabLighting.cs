#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// One-time local improvement. Existing user-authored probes are never replaced.
public static class NeonMeditationPrefabLighting
{
    public static void Run()
    {
        const string path="Assets/Resources/MeditationVillaV2/MeditationVilla.prefab";
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if(prefab==null)throw new InvalidOperationException("Meditation villa prefab missing");
        var root=PrefabUtility.LoadPrefabContents(path);
        try
        {
            AddIfMissing(root.transform,"Garage reflection probe",new Vector3(0,2.8f,0),new Vector3(31,6,27));
            AddIfMissing(root.transform,"Living reflection probe",new Vector3(0,8f,24),new Vector3(23,8,18));
            if(PrefabUtility.SaveAsPrefabAsset(root,path)==null)throw new InvalidOperationException("Could not save villa lighting");
            AssetDatabase.SaveAssets();Debug.Log("MEDITATION REFLECTION PASS: two editable realtime probes saved to authored prefab.");
        }
        finally{PrefabUtility.UnloadPrefabContents(root);}
    }
    private static void AddIfMissing(Transform root,string name,Vector3 position,Vector3 size)
    {
        if(root.Find(name)!=null)return;
        var go=new GameObject(name);go.transform.SetParent(root,false);go.transform.localPosition=position;
        var probe=go.AddComponent<ReflectionProbe>();probe.mode=ReflectionProbeMode.Realtime;
        probe.refreshMode=ReflectionProbeRefreshMode.OnAwake;probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
        probe.resolution=128;probe.size=size;probe.boxProjection=true;probe.importance=1;
    }
}
#endif

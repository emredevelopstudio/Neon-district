#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// One-time authoring command; deliberately never replaces an existing prefab.
[InitializeOnLoad]
public static class NeonMeditationPrefabAuthoring
{
    private const string Flag="NeonMeditationPrefabAuthoring.Running";
    private const string Folder="Assets/Resources/MeditationVillaV2";
    private const string Target=Folder+"/MeditationVilla.prefab";
    static NeonMeditationPrefabAuthoring(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run()
    {
        if(AssetDatabase.LoadAssetAtPath<GameObject>(Target)!=null)throw new InvalidOperationException("Existing authored villa will not be overwritten: "+Target);
        try{NeonPhase5AIsolatedPrefs.Begin(Flag);EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;}
        catch(Exception e){Debug.LogError("MEDITATION PREFAB NOT STARTED: "+e);if(SessionState.GetBool(Flag,false))NeonPhase5AIsolatedPrefs.End(Flag);if(Application.isBatchMode)EditorApplication.Exit(1);}
    }
    private static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Flag,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("TEMP meditation authoring").AddComponent<NeonMeditationPrefabAuthoringRunner>();
        else if(state==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool success){NeonPhase5AIsolatedPrefs.Complete(Flag,success);}
}
public sealed class NeonMeditationPrefabAuthoringRunner:MonoBehaviour
{
    private IEnumerator Start()
    {
        for(int i=0;i<8;i++)yield return null;
        try
        {
            const string folder="Assets/Resources/MeditationVillaV2", mats=folder+"/Materials", target=folder+"/MeditationVilla.prefab";
            if(AssetDatabase.LoadAssetAtPath<GameObject>(target)!=null)throw new InvalidOperationException("Existing authored villa cannot be overwritten");
            var villa=FindFirstObjectByType<NeonMeditationVilla>();if(villa==null || villa.GarageFloor==null)throw new InvalidOperationException("Built villa is unavailable");
            if(!AssetDatabase.IsValidFolder(folder))AssetDatabase.CreateFolder("Assets/Resources","MeditationVillaV2");
            if(!AssetDatabase.IsValidFolder(mats))AssetDatabase.CreateFolder(folder,"Materials");
            var cloned=new Dictionary<Material,Material>();int index=0;
            foreach(var renderer in villa.GetComponentsInChildren<Renderer>(true))
            {
                var source=renderer.sharedMaterials;
                for(int i=0;i<source.Length;i++)
                {
                    var material=source[i];if(material==null || AssetDatabase.Contains(material))continue;
                    if(!cloned.TryGetValue(material,out var persistent))
                    {
                        persistent=new Material(material){name=material.name};
                        string path=AssetDatabase.GenerateUniqueAssetPath(mats+"/Material_"+(++index).ToString("D3")+".mat");
                        AssetDatabase.CreateAsset(persistent,path);cloned.Add(material,persistent);
                    }
                    source[i]=persistent;
                }
                renderer.sharedMaterials=source;
            }
            AssetDatabase.SaveAssets();
            if(PrefabUtility.SaveAsPrefabAsset(villa.gameObject,target)==null)throw new InvalidOperationException("Villa prefab save failed");
            AssetDatabase.SaveAssets();AssetDatabase.Refresh();
            Debug.Log("MEDITATION PREFAB PASS: editable authored villa saved once at "+target+"; existing prefab protected against regeneration.");
            NeonMeditationPrefabAuthoring.Finish(true);
        }
        catch(Exception e){Debug.LogError("MEDITATION PREFAB FAIL: "+e);NeonMeditationPrefabAuthoring.Finish(false);}
    }
}
#endif

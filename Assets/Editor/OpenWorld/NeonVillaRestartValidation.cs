#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Uses the supported isolated UI-save path, never the user's registry or save.
[InitializeOnLoad]
public static class NeonVillaRestartValidation
{
    private const string Flag="NeonVillaRestartValidation.Running";
    private const string PathKey="NeonDistrict.MapUi.SavePath";
    static NeonVillaRestartValidation(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-ui-isolated")<0)throw new InvalidOperationException("isolated UI-save switch required");
        var path=Path.GetFullPath("Projektmaterial/.villa-restart-"+Guid.NewGuid().ToString("N")+".json");
        NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);
        SessionState.SetBool("NeonDistrict.MapUi.Isolated",true);SessionState.SetString(PathKey,path);SessionState.SetBool(Flag,true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Flag,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("TEMP villa restart validation").AddComponent<NeonVillaRestartValidationRunner>();
    }
    public static void Finish(bool success)
    {
        string path=SessionState.GetString(PathKey,"");
        if(!string.IsNullOrEmpty(path)){if(File.Exists(path))File.Delete(path);if(File.Exists(path+".bak"))File.Delete(path+".bak");}
        SessionState.SetBool(Flag,false);SessionState.SetBool("NeonDistrict.MapUi.Isolated",false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);SessionState.EraseString(PathKey);
        NeonEditorTestPlayerPrefs.ClearMemory();EditorApplication.Exit(success?0:1);
    }
}
public sealed class NeonVillaRestartValidationRunner:MonoBehaviour
{
    private IEnumerator Start()
    {
        var test=RunTest();
        while(true)
        {
            bool more=false;Exception failure=null;try{more=test.MoveNext();}catch(Exception e){failure=e;}
            if(failure!=null){Debug.LogError("VILLA RESTART FAIL: "+failure);NeonVillaRestartValidation.Finish(false);yield break;}
            if(!more)yield break;yield return test.Current;
        }
    }
    private static void Check(bool c,string message){if(!c)throw new InvalidOperationException(message);}
    private IEnumerator RunTest()
    {
        yield return null;yield return null;yield return new WaitForFixedUpdate();
        var isolated=typeof(NeonSaveSystem).GetProperty("IsIsolatedUiTest",BindingFlags.Static|BindingFlags.NonPublic);
        Check(isolated!=null && (bool)isolated.GetValue(null) && !NeonSaveSystem.IsDiagnosticRun,"isolated save protection unavailable");
        var save=NeonSaveSystem.Instance;var car=FindFirstObjectByType<PrototypeCarController>();
        var villa=car!=null?car.GetComponent<VillaGarageTransition>():null;
        var walker=car!=null?car.GetComponent<GarageFirstPerson>():null;
        var auto=FindFirstObjectByType<NeonVillaLocationAutosave>();
        Check(save!=null && villa!=null && walker!=null && auto!=null,"missing save, villa, walker or autosave");
        save.BeginSession();Check(villa.EnterVilla(),"first villa entry failed");yield return null;yield return new WaitForFixedUpdate();
        Vector3 garage=VillaInteriorEnvironment.LocalToWorld(new Vector3(0,.10f,6f));
        Check(walker.TryTransferFoot(garage,VillaInteriorEnvironment.WorldRotation),"garage foot placement failed");
        var update=typeof(NeonVillaLocationAutosave).GetMethod("Update",BindingFlags.Instance|BindingFlags.NonPublic);
        var quit=typeof(NeonVillaLocationAutosave).GetMethod("OnApplicationQuit",BindingFlags.Instance|BindingFlags.NonPublic);
        var dirty=typeof(NeonSaveSystem).GetField("dirty",BindingFlags.Instance|BindingFlags.NonPublic);
        Check(update!=null && quit!=null && dirty!=null,"autosave instrumentation unavailable");
        var nextSample=typeof(NeonVillaLocationAutosave).GetField("nextSample",BindingFlags.Instance|BindingFlags.NonPublic);
        var havePosition=typeof(NeonVillaLocationAutosave).GetField("havePosition",BindingFlags.Instance|BindingFlags.NonPublic);
        Check(nextSample!=null && havePosition!=null,"autosave sampling state unavailable");
        nextSample.SetValue(auto,0f);havePosition.SetValue(auto,false);
        update.Invoke(auto,null);Check((bool)dirty.GetValue(save),"garage movement did not queue central autosave");
        quit.Invoke(auto,null);Check(save.LastSaveSucceeded && save.HasValidSave,"safe quit did not save");
        Check(save.TryLoad(out string message),"saved garage state did not load: "+message);
        var consume=typeof(NeonSaveSystem).GetMethod("TryConsumeInteriorState",BindingFlags.Static|BindingFlags.NonPublic);
        object[] consumed={null};
        Check(consume!=null && (bool)consume.Invoke(null,consumed),"no saved interior state");
        var state=consumed[0] as VillaGarageTransition.SavedInteriorState;
        Check(state!=null && state.onFoot && string.IsNullOrEmpty(state.homeId),"first villa saved wrong state");
        Check(walker.TryTransferFoot(VillaInteriorEnvironment.HouseSpawn,VillaInteriorEnvironment.WorldRotation),"return-to-house setup failed");
        Check(villa.TryRestoreInteriorState(state) && Vector3.Distance(walker.PlayerTransform.position,garage)<.15f,"garage position was not restored");
        var body=car.GetComponent<Rigidbody>();
        Vector3 near=body.position+body.rotation*new Vector3(0,-.7f,2.75f);
        Check(walker.TryTransferFoot(near,body.rotation) && walker.TryEnterNearbyVehicle(),"could not enter first villa car");
        Check(villa.LeaveVilla(),"could not leave first villa");yield return new WaitForSeconds(.4f);
        Check(villa.EnterMeditation(),"second villa entry failed");yield return null;yield return new WaitForFixedUpdate();
        var second=FindFirstObjectByType<NeonMeditationVilla>();
        Vector3 secondGarage=NeonMeditationVilla.Point(new Vector3(0,.10f,6f));
        Check(second!=null && walker.TryTransferFoot(secondGarage,NeonMeditationVilla.Rotation),"second garage placement failed");
        quit.Invoke(auto,null);Check(save.LastSaveSucceeded && save.HasValidSave,"second garage quit save failed");
        Check(save.TryLoad(out message),"second garage save did not load: "+message);
        consumed=new object[]{null};Check((bool)consume.Invoke(null,consumed),"second home state missing");
        var secondState=consumed[0] as VillaGarageTransition.SavedInteriorState;
        Check(secondState!=null && secondState.homeId==NeonMeditationVilla.PropertyId,"wrong saved home identity");
        Check(walker.TryTransferFoot(second.HouseSpawn,NeonMeditationVilla.Rotation),"second living-room setup failed");
        Check(villa.TryRestoreInteriorState(secondState) && Vector3.Distance(walker.PlayerTransform.position,secondGarage)<.15f,"second garage foot position not restored");
        Debug.Log("VILLA RESTART PASS: isolated central save on quit, queued movement autosave, load and foot-position restore in both garages. Simulated quit/load APIs, not a physical application restart.");
        NeonVillaRestartValidation.Finish(true);
    }
}
#endif

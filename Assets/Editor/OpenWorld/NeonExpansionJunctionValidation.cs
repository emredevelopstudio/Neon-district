#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Text;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

public static class NeonExpansionJunctionValidation
{
    public static void Run()
    {
        try { Validate(); EditorApplication.Exit(0); }
        catch(Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }
    public static void Validate()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var root=new GameObject("Expansion junction reservation acceptance");
        var csv=new StringBuilder("case;expectedReservation;actualReservation\n");
        try
        {
            var world=root.AddComponent<CityWorldTraffic>();world.AutomaticPopulation=false;
            var leaderObject=new GameObject("Leading NPC");leaderObject.transform.SetParent(root.transform);
            leaderObject.transform.SetPositionAndRotation(new Vector3(-4,.75f,0),Quaternion.LookRotation(Vector3.right));
            var leader=leaderObject.AddComponent<CityWorldTrafficDriver>();var motor=leaderObject.AddComponent<CityNpcMotor>();
            Set(motor,"Configuration",new CityVehicleConfiguration());Set(leader,"Motor",motor);Set(leader,"Progress",26f);
            var points=new[]{new Vector3(-30,.025f,0),new Vector3(0,.025f,0)};
            Set(leader,"Route",new CityWorldTraffic.Lane("infill-loop:acceptance",points,false));
            var peer=new GameObject("Following player");peer.transform.SetParent(root.transform);
            var body=peer.AddComponent<Rigidbody>();body.isKinematic=true;
            peer.AddComponent<BoxCollider>().size=new Vector3(1.9f,1.5f,4.6f);
            var playerMarker=peer.AddComponent<PrototypeCarController>();
            void Place(Vector3 position,Vector3 forward){peer.transform.SetPositionAndRotation(position,Quaternion.LookRotation(forward));Physics.SyncTransforms();}
            void Check(string name,bool expected)
            {
                world.Release(leader);Physics.SyncTransforms();bool actual=world.TryReserve(leader,new Vector3(0,.025f,0));
                csv.AppendLine($"{name};{expected};{actual}");
                if(actual!=expected)throw new InvalidOperationException("Expansion junction "+name+": "+actual);
            }
            Place(new Vector3(-9,.75f,0),Vector3.right);Check("Following player clears leader",true);
            Place(new Vector3(0,.75f,-4),Vector3.forward);Check("Cross traffic holds junction",false);
            Place(new Vector3(-9,.75f,0),Vector3.left);Check("Oncoming vehicle holds junction",false);
            Place(new Vector3(-3,.75f,0),Vector3.right);Check("Vehicle ahead holds junction",false);
            Place(new Vector3(-9,.75f,0),Vector3.right);
            Set(leader,"Route",new CityWorldTraffic.Lane("original-road-acceptance",points,false));
            Check("Original-road reservation unchanged",false);
            Set(leader,"Route",new CityWorldTraffic.Lane("infill-loop:acceptance",points,false));
            Object.DestroyImmediate(playerMarker);Check("Unidentified rigid obstacle still blocks",false);
            peer.AddComponent<CityWorldTrafficDriver>();Check("Following NPC clears leader",true);
            peer.SetActive(false);
            var pedestrian=new GameObject("Crossing pedestrian");pedestrian.transform.SetParent(root.transform);
            var controller=pedestrian.AddComponent<CharacterController>();controller.height=1.8f;controller.radius=.35f;controller.center=Vector3.up*.9f;
            Check("Pedestrian holds junction",false);
            Debug.Log("EXPANSION JUNCTION RESERVATION PASS: eight actual PhysX occupancy cases");
        }
        finally
        {
            Directory.CreateDirectory(NeonDistrictExpansionBuild.Output);
            File.WriteAllText(NeonDistrictExpansionBuild.Output+"/KI-Kreuzungsreservierung.csv",csv.ToString());
            Object.DestroyImmediate(root);Physics.SyncTransforms();
        }
    }
    static void Set(object target,string property,object value)=>target.GetType().GetProperty(property,BindingFlags.Public|BindingFlags.Instance).SetValue(target,value);
    public static void ValidateAndExport()
    {
        try
        {
            Validate();
            string[] args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-neon-script-output");
            if(at<0||at+1>=args.Length)throw new InvalidOperationException("Missing existing player output");
            var result=BuildPipeline.BuildPlayer(new UnityEditor.BuildPlayerOptions{
                scenes=new[]{NeonOpenWorldEditor.ScenePath},locationPathName=Path.GetFullPath(args[at+1]),
                target=BuildTarget.StandaloneWindows64,options=BuildOptions.BuildScriptsOnly});
            if(result.summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded||result.summary.totalErrors!=0)
                throw new InvalidOperationException("Junction review scripts export failed");
            Debug.Log("EXPANSION JUNCTION WINDOWS EXPORT PASS");EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    public static void ExportBothPlayers()
    {
        try
        {
            var note=new StringBuilder();
            foreach(string folder in new[]{"WeltausbauKollision","WeltausbauTest"})
            {
                string path=Path.GetFullPath("Builds/"+folder+"/NeonDistrictOpenWorld.exe");
                if(!File.Exists(path))throw new FileNotFoundException("Completed base player required",path);
                var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{
                    scenes=new[]{NeonOpenWorldEditor.ScenePath},locationPathName=path,
                    target=BuildTarget.StandaloneWindows64,options=BuildOptions.BuildScriptsOnly});
                note.AppendLine($"{folder}: {result.summary.result}, errors={result.summary.totalErrors}");
                if(result.summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded||result.summary.totalErrors!=0)
                    throw new InvalidOperationException("Junction scripts export failed: "+folder);
            }
            File.WriteAllText(NeonDistrictExpansionBuild.Output+"/KI-Windows-Export.txt",note.ToString());
            Debug.Log("EXPANSION BOTH WINDOWS PLAYERS EXPORT PASS");EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
#endif

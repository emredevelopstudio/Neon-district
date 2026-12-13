#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

[InitializeOnLoad]
public static class M8ReverseOffsetProbe
{
    const string Key="M8ReverseOffsetProbe.Running";
    static M8ReverseOffsetProbe(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run(){try{NeonPhase5AIsolatedPrefs.Begin(Key);EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;}catch(Exception e){Debug.LogError("M8 REVERSE PROBE START FAIL "+e);NeonPhase5AIsolatedPrefs.End(Key);EditorApplication.Exit(1);}}
    static void Changed(PlayModeStateChange s){if(!SessionState.GetBool(Key,false))return;if(s==PlayModeStateChange.EnteredPlayMode)new GameObject("M8 reverse offset probe").AddComponent<M8ReverseOffsetProbeRunner>();else if(s==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);}
    public static void Finish(bool ok){NeonPhase5AIsolatedPrefs.Complete(Key,ok);}
}
public sealed class M8ReverseOffsetProbeRunner:MonoBehaviour
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    IEnumerator Start(){var test=Run();while(true){bool more=false;Exception error=null;try{more=test.MoveNext();}catch(Exception e){error=e;}if(error!=null){Debug.LogError("M8 REVERSE PROBE FAIL "+error);M8ReverseOffsetProbe.Finish(false);yield break;}if(!more)yield break;yield return test.Current;}}
    IEnumerator Run()
    {
        yield return null;yield return null;yield return new WaitForFixedUpdate();
        var car=FindFirstObjectByType<PrototypeCarController>();var selection=car.GetComponent<VillaVehicleSelection>();var lighting=car.GetComponent<NeonVehicleLightingSystem>();var body=car.GetComponent<Rigidbody>();
        body.isKinematic=true;car.EngineRunning=true;
        if(!(bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden).Invoke(selection,new object[]{"bmw_m8_f92",false}))throw new Exception("vehicle missing");
        yield return null;
        foreach(var t in car.GetComponentsInChildren<Transform>(true))t.gameObject.layer=30;
        var sun=new GameObject("probe sun").AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=.9f;sun.cullingMask=1<<30;sun.transform.rotation=Quaternion.Euler(50,-35,0);
        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.22f,.22f,.22f);
        var camera=new GameObject("probe camera").AddComponent<Camera>();camera.enabled=false;camera.cullingMask=1<<30;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.06f,.25f,.20f);camera.allowHDR=false;camera.fieldOfView=32;
        car.enabled=true;lighting.ResetForVehicleSelection();lighting.SetControls(false,false,false,true,false);
        typeof(PrototypeCarController).GetField("displayReverse",Hidden).SetValue(car,true);lighting.RefreshLights();
        var renderers=(Renderer[])typeof(NeonVehicleLightingSystem).GetField("reverses",Hidden).GetValue(lighting);
        var meshes=new Mesh[2];var original=new Vector3[2][];
        for(int i=0;i<2;i++){meshes[i]=renderers[i].GetComponent<MeshFilter>().mesh;original[i]=meshes[i].vertices;Debug.Log("M8 REVERSE PROBE VERTICES "+i+" "+original[i].Length+" enabled="+renderers[i].enabled+" active="+renderers[i].gameObject.activeInHierarchy+" mat="+renderers[i].sharedMaterial.name+" materialColor="+renderers[i].sharedMaterial.color+" bounds="+meshes[i].bounds+" gear="+car.GearLabel+" reverse="+lighting.ReverseLightsOn);}
        string dir="Projektmaterial/M8-GT2-Lichtpruefung/M8-Reverse-Abstand";Directory.CreateDirectory(dir);
        foreach(float distance in new[]{0f,.015f,.03f,.05f,.075f,.10f})
        {
            for(int i=0;i<2;i++){var vertices=(Vector3[])original[i].Clone();for(int j=0;j<vertices.Length;j++)vertices[j]+=Vector3.back*distance;meshes[i].vertices=vertices;meshes[i].RecalculateBounds();}
            Capture(camera,car.transform,dir,$"reverse-extra-{distance:F3}-rear",new Vector3(0,.55f,-5));
            Capture(camera,car.transform,dir,$"reverse-extra-{distance:F3}-angle",new Vector3(2.4f,1,-5));
        }
        foreach(float height in new[]{0f,.01f,.02f,.03f,.04f,.05f,.06f})
        {
            for(int i=0;i<2;i++){var vertices=(Vector3[])original[i].Clone();for(int j=0;j<vertices.Length;j++)vertices[j]+=Vector3.back*.03f+Vector3.up*height;meshes[i].vertices=vertices;meshes[i].RecalculateBounds();}
            Capture(camera,car.transform,dir,$"reverse-height-{height:F3}-rear",new Vector3(0,.55f,-5));
        }
        var marker=new Material(Resources.Load<Material>("NeonVillaCityWindow"));
        if(marker.HasProperty("_BaseColor"))marker.SetColor("_BaseColor",Color.green);else marker.color=Color.green;
        for(int i=0;i<2;i++)renderers[i].sharedMaterial=marker;
        foreach(float height in new[]{0f,.02f,.04f})
        {
            for(int i=0;i<2;i++){var vertices=(Vector3[])original[i].Clone();for(int j=0;j<vertices.Length;j++)vertices[j]+=Vector3.back*.03f+Vector3.up*height;meshes[i].vertices=vertices;meshes[i].RecalculateBounds();}
            Capture(camera,car.transform,dir,$"probe-green-height-{height:F3}-rear",new Vector3(0,.55f,-5));
        }
        lighting.RefreshLights();
        var selected=car.transform.Find("Selected car - bmw_m8_f92");
        var cases=new[]{new Vector4(.37f,.49f,.120f,.130f),new Vector4(.37f,.49f,.116f,.130f),new Vector4(.38f,.50f,.120f,.135f),new Vector4(.40f,.52f,.120f,.130f)};
        for(int c=0;c<cases.Length;c++)
        {
            for(int side=0;side<2;side++)BuildCandidate(meshes[side],selected,car.transform,side==0?-1f:1f,cases[c],-.055f);
            Capture(camera,car.transform,dir,$"candidate-{c}-rear",new Vector3(0,.55f,-5));
            Capture(camera,car.transform,dir,$"candidate-{c}-angle",new Vector3(2.4f,1,-5));
        }
        Debug.Log("M8 REVERSE PROBE PASS "+dir);M8ReverseOffsetProbe.Finish(true);
    }
    static void BuildCandidate(Mesh output,Transform selected,Transform car,float side,Vector4 bounds,float depth)
    {
        var verts=new List<Vector3>();var normals=new List<Vector3>();var triangles=new List<int>();
        foreach(var filter in selected.GetComponentsInChildren<MeshFilter>())
        {
            var renderer=filter.GetComponent<Renderer>();var mesh=filter.sharedMesh;
            if(renderer==null||!renderer.enabled||mesh==null||!mesh.isReadable)continue;
            var mats=renderer.sharedMaterials;var src=mesh.vertices;var transform=car.worldToLocalMatrix*filter.transform.localToWorldMatrix;
            for(int sub=0;sub<mesh.subMeshCount&&sub<mats.Length;sub++)
            {
                if(mats[sub]==null||!mats[sub].name.ToLowerInvariant().Contains("2020lighta_material"))continue;
                var indices=mesh.GetTriangles(sub);
                for(int k=0;k+2<indices.Length;k+=3)
                {
                    var a=transform.MultiplyPoint3x4(src[indices[k]]);var b=transform.MultiplyPoint3x4(src[indices[k+1]]);var c=transform.MultiplyPoint3x4(src[indices[k+2]]);var center=(a+b+c)/3;
                    if(center.z>=-1.55f||center.z<=-2.5f||center.x*side<.34f||center.x*side>1.02f)continue;
                    var n=Vector3.Cross(b-a,c-a).normalized;if(Mathf.Abs(n.z)<.2f)continue;
                    var poly=new List<Vector3>{a,b,c};Clip(poly,v=>v.x*side-bounds.x);Clip(poly,v=>bounds.y-v.x*side);Clip(poly,v=>v.y-bounds.z);Clip(poly,v=>bounds.w-v.y);
                    for(int z=1;z+1<poly.Count;z++)foreach(var p in new[]{poly[0],poly[z],poly[z+1]}){triangles.Add(verts.Count);verts.Add(p+Vector3.forward*depth);normals.Add(n);}
                }
            }
        }
        output.Clear();output.SetVertices(verts);output.SetNormals(normals);output.SetTriangles(triangles,0);output.RecalculateBounds();
        Debug.Log("M8 REVERSE CANDIDATE "+bounds+" side="+side+" vertices="+verts.Count+" bounds="+output.bounds);
    }
    static void Clip(List<Vector3> poly,Func<Vector3,float> distance)
    {
        if(poly.Count==0)return;var input=new List<Vector3>(poly);poly.Clear();var prev=input[input.Count-1];float pd=distance(prev);
        foreach(var cur in input){float cd=distance(cur);if((cd>=0)!=(pd>=0))poly.Add(Vector3.Lerp(prev,cur,pd/(pd-cd)));if(cd>=0)poly.Add(cur);prev=cur;pd=cd;}
    }
    static void Capture(Camera camera,Transform target,string dir,string name,Vector3 eye)
    {
        camera.transform.position=target.TransformPoint(eye);camera.transform.LookAt(target.TransformPoint(Vector3.zero));
        var old=RenderTexture.active;var rt=new RenderTexture(1280,720,24);var tex=new Texture2D(1280,720,TextureFormat.RGB24,false);
        try{camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();File.WriteAllBytes(Path.Combine(dir,name+".png"),tex.EncodeToPNG());}
        finally{RenderTexture.active=old;camera.targetTexture=null;Destroy(tex);Destroy(rt);}
    }
}
#endif

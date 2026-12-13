#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Actual native-GPU review of the prepared shaders, not an emission formula
// simulation. Separate from a Windows FPS and normal driving-camera review.
public static class NeonMapFacadePixelReview
{
    const string Folder="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Fassaden-Nacht";
    [Serializable] public sealed class Pair{public string material,shader;public float baselineNightLuminance,treatedNightLuminance,treatedDayLuminance;public bool nightBrighter,nonBlack,finite;}
    [Serializable] public sealed class Report{public string utc,bankPolicyHash;public bool actualGpuPixelsPass,performanceMeasured=false,positiveControlPass;public float positiveControlLuminance;public int pixelsPerSample=512*256;public List<Pair> pairs=new List<Pair>();}
    public static void Run(){try{var r=Export();if(Application.isBatchMode)EditorApplication.Exit(r.actualGpuPixelsPass?0:1);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static Report Export()
    {
        var bank=Resources.Load<NeonMapFacadeBank>(NeonMapFacadeBank.ResourcePath);if(bank==null||!bank.reviewed)throw new InvalidOperationException("Reviewed facade bank required");
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)throw new InvalidOperationException("Real graphics device required for facade pixel review; do not pass -nographics");
        Directory.CreateDirectory(Folder);var result=new Report{utc=DateTime.UtcNow.ToString("o"),bankPolicyHash=bank.policyHash};
        float night=Shader.GetGlobalFloat("_NeonOutdoorNight");var ambient=RenderSettings.ambientLight;var mode=RenderSettings.ambientMode;var scene=EditorSceneManager.NewPreviewScene();var root=new GameObject("TEMP native GPU facade fixtures");SceneManager.MoveGameObjectToScene(root,scene);Mesh mesh=null;Material control=null;
        try
        {
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=Color.black;
            var body=new GameObject("Actual textured facade panes");body.transform.SetParent(root.transform,false);mesh=Panes();body.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=body.AddComponent<MeshRenderer>();renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            var cameraObject=new GameObject("TEMP facade GPU camera");cameraObject.transform.SetParent(root.transform,false);var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;camera.scene=scene;camera.overrideSceneCullingMask=EditorSceneManager.GetSceneCullingMask(scene);camera.cameraType=CameraType.Preview;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.orthographic=true;camera.orthographicSize=4.5f;camera.aspect=2;camera.nearClipPlane=.1f;camera.farClipPlane=100;camera.transform.SetPositionAndRotation(new Vector3(8,4,16),Quaternion.Euler(0,180,0));camera.GetUniversalAdditionalCameraData().renderPostProcessing=false;
            var controlShader=Shader.Find("Universal Render Pipeline/Unlit");
            if(controlShader==null||!controlShader.isSupported)throw new InvalidOperationException("Supported positive-control shader required");
            control=new Material(controlShader);control.SetColor("_BaseColor",Color.white);renderer.sharedMaterial=control;
            result.positiveControlLuminance=Capture(camera,Folder+"/GPU-Positive-Control.png");
            result.positiveControlPass=Finite(result.positiveControlLuminance)&&result.positiveControlLuminance>.05f;
            if(!result.positiveControlPass)throw new InvalidOperationException("GPU preview scene failed known white geometry control");
            var roles=new HashSet<string>();int index=0;
            foreach(var binding in bank.bindings)
            {
                if(binding.role=="original opaque PBR"||!roles.Add(binding.role))continue;
                var pair=new Pair{material=binding.source.name,shader=binding.replacement.shader.name};
                renderer.sharedMaterial=binding.source;Shader.SetGlobalFloat("_NeonOutdoorNight",1);pair.baselineNightLuminance=Capture(camera,Folder+"/"+index+"-Quelle-Nacht.png");
                renderer.sharedMaterial=binding.replacement;pair.treatedNightLuminance=Capture(camera,Folder+"/"+index+"-Behandelt-Nacht.png");Shader.SetGlobalFloat("_NeonOutdoorNight",0);pair.treatedDayLuminance=Capture(camera,Folder+"/"+index+"-Behandelt-Tag.png");
                pair.finite=Finite(pair.baselineNightLuminance)&&Finite(pair.treatedNightLuminance)&&Finite(pair.treatedDayLuminance);pair.nonBlack=pair.treatedNightLuminance>.002f;pair.nightBrighter=pair.treatedNightLuminance>pair.baselineNightLuminance*1.025f;result.pairs.Add(pair);index++;
            }
            result.actualGpuPixelsPass=result.positiveControlPass&&result.pairs.Count>=2;foreach(var pair in result.pairs)result.actualGpuPixelsPass&=pair.finite&&pair.nonBlack&&pair.nightBrighter;
        }
        finally
        {
            Shader.SetGlobalFloat("_NeonOutdoorNight",night);RenderSettings.ambientLight=ambient;RenderSettings.ambientMode=mode;UnityEngine.Object.DestroyImmediate(root);if(control!=null)UnityEngine.Object.DestroyImmediate(control);if(mesh!=null)UnityEngine.Object.DestroyImmediate(mesh);EditorSceneManager.ClosePreviewScene(scene);File.WriteAllText(Folder+"/Native-Fassaden-Pixelpruefung.json",JsonUtility.ToJson(result,true));
        }
        Debug.Log("NATIVE FACADE actual GPU pixels="+result.actualGpuPixelsPass+"; normal driving view, night review and FPS remain pending");return result;
    }
    static bool Finite(float v)=>!float.IsNaN(v)&&!float.IsInfinity(v);
    static float Capture(Camera camera,string file)
    {
        var rt=RenderTexture.GetTemporary(512,256,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);var texture=new Texture2D(512,256,TextureFormat.RGBAFloat,false,true);var old=RenderTexture.active;
        try
        {
            RenderPipeline.SubmitRenderRequest(camera,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});RenderTexture.active=rt;texture.ReadPixels(new Rect(0,0,512,256),0,0,false);texture.Apply();var colors=texture.GetPixels();double total=0;foreach(var c in colors)total+=c.r*.2126+c.g*.7152+c.b*.0722;
            var png=new Texture2D(512,256,TextureFormat.RGBA32,false,true);try{png.SetPixels(colors);png.Apply();File.WriteAllBytes(file,png.EncodeToPNG());}finally{UnityEngine.Object.DestroyImmediate(png);}return(float)(total/colors.Length);
        }
        finally{RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);UnityEngine.Object.DestroyImmediate(texture);}
    }
    static Mesh Panes()
    {
        var positions=new List<Vector3>();var uv=new List<Vector2>();var normals=new List<Vector3>();var tangent=new List<Vector4>();var indices=new List<int>();
        for(int y=0;y<2;y++)for(int x=0;x<8;x++)
        {
            int n=positions.Count;positions.Add(new Vector3(x*2+.12f,y*4+.25f,0));positions.Add(new Vector3(x*2+1.88f,y*4+.25f,0));positions.Add(new Vector3(x*2+1.88f,y*4+3.75f,0));positions.Add(new Vector3(x*2+.12f,y*4+3.75f,0));uv.AddRange(new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up});for(int k=0;k<4;k++){normals.Add(Vector3.forward);tangent.Add(new Vector4(1,0,0,1));}indices.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});
        }
        var mesh=new Mesh{name="Actual pane shader GPU fixture"};mesh.SetVertices(positions);mesh.SetUVs(0,uv);mesh.SetNormals(normals);mesh.SetTangents(tangent);mesh.SetTriangles(indices,0);mesh.RecalculateBounds();return mesh;
    }
}
#endif

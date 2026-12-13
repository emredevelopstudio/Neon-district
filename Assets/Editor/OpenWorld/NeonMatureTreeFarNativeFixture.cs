#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Real GPU/DrawMeshInstanced projection cases. No world/user player is used.
public static class NeonMatureTreeFarNativeFixture
{
    [Serializable] sealed class Frame
    {public bool passed;public string sourceId,lod,path,sha256,shader;public float distance,scale,yaw;public int view,apiCalls,foregroundPixels;public long submittedTriangles;public Vector3 eye,target;public int width=1920,height=1080;}
    [Serializable] sealed class Report
    {public string utc,scope,bankGeometrySha256,sourceInputsSha256;public bool passed;public int expandedVertexCases;public float maximumExpandedRadius;public List<Frame> cases=new List<Frame>();}
    static void Need(bool ok,string text){if(!ok)throw new InvalidOperationException(text);}
    public static string[] Validate(NeonMatureTreeBank bank,NeonMatureTreeBake.Model[] models)
    {
        Need(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null&&SystemInfo.supportsInstancing,"Actual GPU/instancing required for far source approval");
        var pipeline=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;Need(pipeline!=null,"Actual URP required");
        string output="Tools/CityCompletion20261113/Green/MatureNativeFixture/FarGPU";Directory.CreateDirectory(output);
        var report=new Report{utc=DateTime.UtcNow.ToString("o"),scope="Actual nativeGPU1920x1080/FOV62 source near/far instanced draws at90/150m,scale1/1.25,yaw0/137, four matching source views. Structural source/pixel nonvacuity and expanded bounds only; subjective temporal/Windows quality remains pending.",bankGeometrySha256=bank.geometrySha256,sourceInputsSha256=bank.sourceInputsSha256};
        var scene=EditorSceneManager.NewPreviewScene();var root=new GameObject("TEMP real mature GPU source cases");SceneManager.MoveGameObjectToScene(root,scene);root.layer=31;
        var cameraObject=new GameObject("Actual mature source GPU camera");SceneManager.MoveGameObjectToScene(cameraObject,scene);cameraObject.layer=31;var camera=cameraObject.AddComponent<Camera>();camera.cullingMask=1<<31;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.8f,0,.8f,1);camera.fieldOfView=62;camera.aspect=1920f/1080;camera.nearClipPlane=.1f;camera.farClipPlane=500;cameraObject.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing=false;
        var lightObject=new GameObject("Actual source case directional light");SceneManager.MoveGameObjectToScene(lightObject,scene);var light=lightObject.AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.5f;light.cullingMask=1<<31;lightObject.transform.rotation=Quaternion.Euler(45,-35,0);
        var targetTexture=new RenderTexture(1920,1080,24,RenderTextureFormat.ARGB32){antiAliasing=1};targetTexture.Create();camera.targetTexture=targetTexture;var oldActive=RenderTexture.active;
        NeonMapNaturalAssetBank.Part[] drawParts=null;Matrix4x4[] matrices={Matrix4x4.identity};int apiCalls=0;long submitted=0;
        Action<ScriptableRenderContext,Camera> draw=(context,actualCamera)=>
        {
            if(actualCamera!=camera||drawParts==null)return;
            foreach(var part in drawParts)for(int sub=0;sub<part.mesh.subMeshCount;sub++)
            {Graphics.DrawMeshInstanced(part.mesh,sub,part.materials[sub],matrices,1,null,ShadowCastingMode.Off,true,31,camera,LightProbeUsage.Off);apiCalls++;submitted+=(long)part.mesh.GetIndexCount(sub)/3;}
        };
        RenderPipelineManager.beginCameraRendering+=draw;
        try
        {
            for(int index=0;index<models.Length;index++)
            {
                var model=models[index];var species=bank.species[index];Need(model.farStartMetres>=90&&species.triangles[2]==model.farTriangles,"Actual far source/quality policy differs");
                if(model.farMode=="OBJECT_NORMAL_IMPOSTOR")
                {
                    foreach(var projection in model.projections)
                    {
                        string path=NeonMatureTreeBake.Source+"/"+model.path+"/"+projection.normalFile;var importer=AssetImporter.GetAtPath(path) as TextureImporter;Need(importer!=null&&!importer.sRGBTexture&&importer.textureType==TextureImporterType.Default,"Object normals/roughness must be actual linear data");
                        var material=species.far[projection.view].materials[0];Need(material.shader.name=="Neon/MatureTreeFarSourceProjection"&&material.GetTexture("_BaseMap")!=null&&material.GetTexture("_NormalMap")!=null&&material.enableInstancing,"Actual relit owned material bindings missing");
                        foreach(var message in ShaderUtil.GetShaderMessages(material.shader))Need(message.severity.ToString()!="Error","Actual projection shader compiler error: "+message.message);
                        foreach(float scale in new[]{.85f,1f,1.25f})for(int angle=0;angle<360;angle+=2)
                        {
                            float a=angle*Mathf.Deg2Rad;var facing=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));var right=Vector3.Cross(facing,Vector3.up).normalized;
                            foreach(float x in new[]{projection.rect.x,projection.rect.y})foreach(float y in new[]{projection.rect.z,projection.rect.w})
                            {Vector3 p=(projection.offset+right*x+Vector3.up*y)*scale;float radius=new Vector2(p.x,p.z).magnitude;report.maximumExpandedRadius=Mathf.Max(report.maximumExpandedRadius,radius/scale);Need(radius<=model.radius*scale+.00001f,"Rotated shader vertex crossed actual3.8m source road envelope");Need(new Bounds(new Vector3(0,8,0),new Vector3(7.6f,16.6f,7.6f)).Contains(p/scale),"Actual expanded vertex escaped DrawMeshInstanced culling AABB");report.expandedVertexCases++;}
                        }
                    }
                }
                foreach(float scale in new[]{1f,1.25f})foreach(float distance in new[]{90f,150f})for(int view=0;view<4;view++)
                {
                    float yaw=scale==1?0:137;matrices[0]=Matrix4x4.TRS(Vector3.zero,Quaternion.Euler(0,yaw,0),Vector3.one*scale);float angle=(45+view*90+yaw)*Mathf.Deg2Rad;var target=matrices[0].MultiplyPoint3x4(species.bounds.center);var eye=target+new Vector3(-Mathf.Cos(angle)*distance,1.65f-target.y,-Mathf.Sin(angle)*distance);camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                    foreach(bool far in new[]{false,true})
                    {
                        drawParts=far?species.far:species.near;apiCalls=0;submitted=0;var request=new UniversalRenderPipeline.SingleCameraRequest{destination=targetTexture};Need(RenderPipeline.SupportsRenderRequest(camera,request),"Native single-camera GPU render request unavailable");RenderPipeline.SubmitRenderRequest(camera,request);Need(apiCalls>0&&submitted>0,"Actual instanced source API was not called");
                        RenderTexture.active=targetTexture;var pixels=new Texture2D(1920,1080,TextureFormat.RGBA32,false);try
                        {
                            pixels.ReadPixels(new Rect(0,0,1920,1080),0,0);pixels.Apply();var rgba=pixels.GetPixels32();var background=rgba[0];int foreground=0;foreach(var c in rgba)if(Math.Abs(c.r-background.r)+Math.Abs(c.g-background.g)+Math.Abs(c.b-background.b)>30)foreground++;Need(foreground>=40,"Actual far/native source framebuffer empty or culled");
                            string file=output+"/"+model.label+"-"+(far?"Far":"Near")+"-"+distance+"m-scale"+scale.ToString(System.Globalization.CultureInfo.InvariantCulture)+"-View"+view+".png";File.WriteAllBytes(file,pixels.EncodeToPNG());report.cases.Add(new Frame{passed=true,sourceId=model.id,lod=far?"Far":"Near",path=Path.GetFullPath(file),sha256=NeonMatureTreeBank.Hash(File.ReadAllBytes(file)),shader=drawParts[0].materials[0].shader.name,distance=distance,scale=scale,yaw=yaw,view=view,apiCalls=apiCalls,submittedTriangles=submitted,foregroundPixels=foreground,eye=eye,target=target});
                        }finally{UnityEngine.Object.DestroyImmediate(pixels);}
                    }
                }
            }
            report.passed=true;File.WriteAllText(Path.GetDirectoryName(output)+"/Far-GPU-Cases.json",JsonUtility.ToJson(report,true)+"\n");return report.cases.Select(f=>f.path).ToArray();
        }
        finally{RenderPipelineManager.beginCameraRendering-=draw;camera.targetTexture=null;RenderTexture.active=oldActive;targetTexture.Release();UnityEngine.Object.DestroyImmediate(targetTexture);EditorSceneManager.ClosePreviewScene(scene);}
    }
}
#endif

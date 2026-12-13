using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Opt-in diagnosis in the real Windows player. No saved preferences/assets changed.
public sealed class NeonAsphaltRendererAudit:MonoBehaviour
{
 static string output;Camera camera;UniversalAdditionalCameraData data;RenderTexture rt;Texture2D pixels;
 Vector3 sample=new Vector3(3.5f,.025f,182),drivePosition;Quaternion driveRotation;float driveFov;
 readonly List<MeshRenderer> roads=new List<MeshRenderer>();readonly Dictionary<MeshRenderer,Material[]> originals=new Dictionary<MeshRenderer,Material[]>();
 readonly Dictionary<MeshFilter,Mesh> originalMeshes=new Dictionary<MeshFilter,Mesh>();readonly Dictionary<MeshFilter,Mesh> uvMeshes=new Dictionary<MeshFilter,Mesh>();
 MeshRenderer plane;StringBuilder log=new StringBuilder();Material common,before,lit,unlit,probe;bool done;
 [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]static void Install(){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,"-neon-asphalt-renderer-qa");if(i<0||i+1>=a.Length)return;output=Path.GetFullPath(a[i+1]);new GameObject("Asphalt renderer controlled audit").AddComponent<NeonAsphaltRendererAudit>();}
 IEnumerator Start(){Directory.CreateDirectory(output);yield return Guard(Run());}
 IEnumerator Guard(IEnumerator task){while(!done){object next=null;bool more=false;Exception error=null;try{more=task.MoveNext();if(more)next=task.Current;}catch(Exception e){error=e;}if(error!=null){File.WriteAllText(output+"/FAILED.txt",error.ToString());Debug.LogException(error);Application.Quit(2);yield break;}if(!more)yield break;yield return next;}}
 IEnumerator Run()
 {
  Application.runInBackground=true;AudioListener.volume=0;Time.timeScale=1;Application.targetFrameRate=60;QualitySettings.vSyncCount=0;
  for(int i=0;i<60;i++)yield return null;
  if(!NeonSaveSystem.IsDiagnosticRun||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)throw new Exception("Real graphics and protected diagnostic session required");
  var car=FindAnyObjectByType<PrototypeCarController>();var body=car.GetComponent<Rigidbody>();car.ClearDriverInput();car.enabled=false;body.isKinematic=true;body.position=new Vector3(3.5f,.85f,170);body.rotation=Quaternion.identity;Physics.SyncTransforms();
  foreach(var p in FindObjectsByType<NeonPauseMenu>())p.enabled=false;
  var streamer=FindAnyObjectByType<NeonWorldStreamer>();streamer.player=car.transform;
  var follow=FindAnyObjectByType<PrototypeFollowCamera>();follow.SetShowroomActive(false);follow.target=car.transform;
  var lighting=FindAnyObjectByType<NeonCityLighting>();lighting.SetNight(false);
  for(int i=0;i<420;i++)yield return null;
  lighting.SetNight(false);lighting.enabled=false;
  var live=follow.GetComponent<Camera>();drivePosition=live.transform.position;driveRotation=live.transform.rotation;driveFov=live.fieldOfView;
  follow.enabled=false;foreach(var c in FindObjectsByType<Camera>())c.enabled=false;
  camera=new GameObject("Asphalt audit camera").AddComponent<Camera>();camera.CopyFrom(live);camera.enabled=false;camera.nearClipPlane=.025f;data=camera.GetUniversalAdditionalCameraData();data.renderPostProcessing=false;data.antialiasing=AntialiasingMode.None;
  rt=new RenderTexture(1920,1080,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=4};camera.targetTexture=rt;pixels=new Texture2D(1920,1080,TextureFormat.RGB24,false,false);
  common=NeonRoadSurface.Shared;before=Resources.Load<Material>("NeonAsphaltAudit/Before");lit=Resources.Load<Material>("NeonAsphaltAudit/OriginalLit");unlit=Resources.Load<Material>("NeonAsphaltAudit/OriginalUnlit");probe=new Material(Resources.Load<Material>("NeonAsphaltAudit/Probe"));
  foreach(var r in FindObjectsByType<MeshRenderer>())if(r.sharedMaterials.Contains(common)&&r.GetComponent<MeshFilter>()!=null){roads.Add(r);originals[r]=r.sharedMaterials;var f=r.GetComponent<MeshFilter>();originalMeshes[f]=f.sharedMesh;var m=Instantiate(f.sharedMesh);Vector3[] v=m.vertices;Vector2[] uv=new Vector2[v.Length];Vector4[] tangents=new Vector4[v.Length];for(int n=0;n<v.Length;n++){Vector3 w=f.transform.TransformPoint(v[n]);uv[n]=new Vector2(w.x,w.z)/NeonRoadSurface.MetresPerTile;Vector3 t=f.transform.InverseTransformDirection(Vector3.right);tangents[n]=new Vector4(t.x,t.y,t.z,-1);}m.uv=uv;m.tangents=tangents;uvMeshes[f]=m;}
  if(roads.Count==0)throw new Exception("No canonical actual road mesh found");
  // Independent quad occupies precisely the same surface coordinates and UV phase.
  var go=new GameObject("30m controlled road test plane");var mesh=new Mesh();float x=sample.x,z=sample.z,y=sample.y;mesh.vertices=new[]{new Vector3(x-15,y,z-15),new Vector3(x-15,y,z+15),new Vector3(x+15,y,z+15),new Vector3(x+15,y,z-15)};mesh.triangles=new[]{0,1,2,0,2,3};mesh.normals=Enumerable.Repeat(Vector3.up,4).ToArray();mesh.tangents=Enumerable.Repeat(new Vector4(1,0,0,-1),4).ToArray();mesh.uv=mesh.vertices.Select(v=>new Vector2(v.x,v.z)/NeonRoadSurface.MetresPerTile).ToArray();go.AddComponent<MeshFilter>().sharedMesh=mesh;plane=go.AddComponent<MeshRenderer>();plane.enabled=false;
  log.AppendLine($"Unity={Application.unityVersion}; build={Application.buildGUID}; GPU={SystemInfo.graphicsDeviceName}; API={SystemInfo.graphicsDeviceType}; colorSpace={QualitySettings.activeColorSpace}; protected={NeonSaveSystem.IsDiagnosticRun}; quality={QualitySettings.names[QualitySettings.GetQualityLevel()]}; globalMipLimit={QualitySettings.globalTextureMipmapLimit}; aniso={QualitySettings.anisotropicFiltering}; renderScale={(GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset)?.renderScale}; size=1920x1080; MSAA=4; post=off");
  log.AppendLine($"Production driving camera {live.name}: eye={drivePosition:F6}; rotation={driveRotation:F6}; FOV={driveFov}; sample={sample:F6}; 1m means vertical distance to surface, camera directly downward; physical tile={NeonRoadSurface.MetresPerTile}m.");
  foreach(var l in FindObjectsByType<Light>())if(l.enabled)log.AppendLine($"Light {l.name}: type={l.type}; intensity={l.intensity}; color={l.color}; rotation={l.transform.rotation:F6}");
  foreach(var v in FindObjectsByType<Volume>())log.AppendLine($"Volume {v.name}: active={v.isActiveAndEnabled}; weight={v.weight}; priority={v.priority}; components={string.Join(",",v.profile.components.Select(c=>c.GetType().Name+":"+c.active))}");
  foreach(string slot in new[]{"_BaseMap","_BumpMap","_MetallicGlossMap","_AggregateMap","_AggregateNormal","_WearMap"}){var t=common.GetTexture(slot) as Texture2D;log.AppendLine($"BOUND {slot}={t.name}; {t.width}x{t.height}; format={t.format}; graphics={t.graphicsFormat}; mips={t.mipmapCount}; aniso={t.anisoLevel}; filter={t.filterMode}; bias={t.mipMapBias}; bytes={UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t)}");}
  foreach(var r in roads){var b=new MaterialPropertyBlock();r.GetPropertyBlock(b);log.AppendLine($"ROAD {r.name}; mesh={r.GetComponent<MeshFilter>().sharedMesh.name}; vertices={r.GetComponent<MeshFilter>().sharedMesh.vertexCount}; bounds={r.bounds}; propertyBlockEmpty={b.isEmpty}");}
  CapturePair("01-Before",before,false);
  CapturePair("02-Original-URPLit",lit,true);
  SetRoad(lit,true);plane.sharedMaterial=lit;foreach(var r in roads)r.enabled=false;plane.enabled=true;SetNear();Capture("03-Original-Testplane-1m");plane.enabled=false;foreach(var r in roads)r.enabled=true;
  CapturePair("04-Original-Custom",probe,false);
  CapturePair("05-Original-Unlit",unlit,true);
  probe.SetFloat("_AuditMode",1);CapturePair("06-Debug-Normal",probe,false);
  probe.SetFloat("_AuditMode",2);CapturePair("07-Debug-Roughness",probe,false);
  probe.SetFloat("_AuditMode",3);CapturePair("08-Debug-Mip",probe,false);probe.SetFloat("_AuditMode",0);
  CapturePair("09-Production",common,false);
  // Isolate post-processing using the same source material and the same live volume stack.
  SetRoad(lit,true);data.renderPostProcessing=true;SetDrive();Capture("10-Original-PostOn-Drive");data.renderPostProcessing=false;
  // Isolate sampler filtering without disabling mipmaps or changing the source asset.
  var maps=new[]{lit.GetTexture("_BaseMap"),lit.GetTexture("_BumpMap"),lit.GetTexture("_MetallicGlossMap")};int[] anis=maps.Select(t=>t.anisoLevel).ToArray();var af=QualitySettings.anisotropicFiltering;
  QualitySettings.anisotropicFiltering=AnisotropicFiltering.ForceEnable;foreach(var t in maps)t.anisoLevel=16;CapturePair("11-Original-Aniso16",lit,true);
  for(int i=0;i<maps.Length;i++)maps[i].anisoLevel=anis[i];QualitySettings.anisotropicFiltering=af;
  var macroFix=Resources.Load<Material>("NeonAsphaltAudit/MacroFixOnly");var pit=Resources.Load<Material>("NeonAsphaltAudit/PitLaneOriginal");var candidate=Resources.Load<Material>("NeonAsphaltAudit/Candidate");
  if(candidate!=null){
   CapturePair("12-MacroFix-SameAsset",macroFix,false);CapturePair("13-PitLane-Original",pit,true);CapturePair("14-Candidate",candidate,false);
   SetRoad(candidate,false);camera.transform.SetPositionAndRotation(sample+new Vector3(0,.7071068f,-.7071068f),Quaternion.Euler(45,0,0));camera.fieldOfView=60;Capture("14-Candidate-1m-Oblique");
   SetRoad(before,false);Capture("01-Before-1m-Oblique");
   SetRoad(pit,true);plane.sharedMaterial=pit;foreach(var r in roads)r.enabled=false;plane.enabled=true;SetNear();Capture("13-PitLane-Testplane-1m");plane.enabled=false;foreach(var r in roads)r.enabled=true;
   SetRoad(candidate,false);camera.transform.SetPositionAndRotation(new Vector3(-3.5f,1.5f,82),Quaternion.LookRotation(new Vector3(20,3,130)-new Vector3(-3.5f,1.5f,82)));camera.fieldOfView=60;Capture("14-Candidate-Intersection");SetRoad(before,false);Capture("01-Before-Intersection");
  }
  File.WriteAllText(output+"/conditions.txt",log.ToString());File.WriteAllText(output+"/complete.txt","Controlled Windows player captures complete. Images are original Camera.Render output. Source material and lighting are identical across Gamma/Linear builds. Visual judgment required.\n");done=true;Application.Quit(0);yield break;
 }
 void SetRoad(Material material,bool remap){foreach(var r in roads){var ms=(Material[])originals[r].Clone();for(int i=0;i<ms.Length;i++)if(ms[i]==common)ms[i]=material;r.sharedMaterials=ms;var f=r.GetComponent<MeshFilter>();f.sharedMesh=remap?uvMeshes[f]:originalMeshes[f];}}
 void SetNear(){camera.transform.SetPositionAndRotation(sample+Vector3.up,Quaternion.Euler(90,0,0));camera.fieldOfView=60;}
 void SetDrive(){camera.transform.SetPositionAndRotation(drivePosition,driveRotation);camera.fieldOfView=driveFov;}
 void CapturePair(string name,Material material,bool uv){SetRoad(material,uv);SetNear();Capture(name+"-1m");SetDrive();Capture(name+"-Drive");}
 void Capture(string name){camera.Render();var previous=RenderTexture.active;RenderTexture.active=rt;pixels.ReadPixels(new Rect(0,0,1920,1080),0,0);pixels.Apply();RenderTexture.active=previous;File.WriteAllBytes(output+"/"+name+".png",pixels.EncodeToPNG());log.AppendLine($"CAPTURE {name}; eye={camera.transform.position:F6}; rotation={camera.transform.rotation:F6}; FOV={camera.fieldOfView}; post={data.renderPostProcessing}");Debug.Log("ASPHALT AUDIT "+name);}
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Visual-only original-asset pilot. Existing physics/navigation remain authoritative.
public sealed class NeonOriginalAssetPilot:MonoBehaviour
{
 public static readonly Vector2[] Centres={new Vector2(-17.1f,130),new Vector2(17.1f,130),new Vector2(30.4f,125),new Vector2(45.4f,125),new Vector2(60.7f,125)};
 static readonly Vector2[] Sizes={new Vector2(11.8f,15),new Vector2(11.8f,15),new Vector2(14.4f,11.8f),new Vector2(15.6f,11.8f),new Vector2(15,11.8f)};
 readonly HashSet<MeshFilter> checkedMeshes=new HashSet<MeshFilter>();readonly List<Mesh> owned=new List<Mesh>();
 Transform pilot;NeonWorldStreamer streamer;
 [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]static void Install(){if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-neon-original-facade-pilot")>=0&&SceneManager.GetActiveScene().path=="Assets/OpenWorld/NeonDistrictOpenWorld.unity"&&Resources.Load<GameObject>("NeonNaturePilot/Building0")!=null)new GameObject("Original CC0 crossing pilot").AddComponent<NeonOriginalAssetPilot>();}
 IEnumerator Start()
 {
  streamer=FindAnyObjectByType<NeonWorldStreamer>();
  while(true){
   var owner=streamer!=null?streamer.transform.Find("Chunk 05-05"):null;
   if(owner!=null&&pilot==null){
    pilot=new GameObject("Original CC0 architecture pilot").transform;pilot.SetParent(owner,false);pilot.position=Vector3.zero;
    for(int i=0;i<Centres.Length;i++){var prefab=Resources.Load<GameObject>("NeonNaturePilot/Building"+i);var instance=Instantiate(prefab,pilot,false);instance.transform.position=new Vector3(Centres[i].x,0,Centres[i].y);}
    for(int f=0;f<30;f++)yield return null;
    FilterLegacy();
    var probe=new GameObject("Original facade reflection probe").AddComponent<ReflectionProbe>();probe.transform.SetParent(pilot,false);probe.transform.position=new Vector3(20,5,118);probe.size=new Vector3(125,35,90);probe.boxProjection=true;probe.importance=3;probe.resolution=128;probe.hdr=true;probe.mode=ReflectionProbeMode.Realtime;probe.refreshMode=ReflectionProbeRefreshMode.ViaScripting;probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.AllFacesAtOnce;probe.RenderProbe();
    Debug.Log("ORIGINAL CC0 PILOT: five authored facade assemblies installed on existing lots; original triangles and UVs retained; no new colliders.");
   }
   if(pilot!=null)FilterLegacy();checkedMeshes.RemoveWhere(x=>x==null);
   for(int i=owned.Count-1;i>=0;i--)if(owned[i]==null)owned.RemoveAt(i);
   yield return new WaitForSeconds(1);
  }
 }
 static readonly float[] Heights={12,12,9,12,9};
 static bool KeepRoof(Vector3 p){for(int i=0;i<Centres.Length;i++)if(Mathf.Abs(p.x-Centres[i].x)<Sizes[i].x*.5f+.5f&&Mathf.Abs(p.z-Centres[i].y)<Sizes[i].y*.5f+.5f)return p.y>=Heights[i]-.15f;return false;}
 static bool InLot(Vector3 p){for(int i=0;i<Centres.Length;i++)if(Mathf.Abs(p.x-Centres[i].x)<Sizes[i].x*.5f+.5f&&Mathf.Abs(p.z-Centres[i].y)<Sizes[i].y*.5f+.5f&&p.y>-.03f&&p.y<14)return true;return false;}
 void FilterLegacy()
 {
  foreach(var f in FindObjectsByType<MeshFilter>()){
   if(f==null||checkedMeshes.Contains(f)||f.transform.IsChildOf(pilot))continue;var r=f.GetComponent<MeshRenderer>();if(r==null||!r.enabled)continue;
   bool legacy=f.name.StartsWith("City40 Envelope ");
   for(var p=f.transform.parent;p!=null&&!legacy;p=p.parent)if(p.name.StartsWith("City 4.0 "))legacy=true;
   if(!legacy)continue;checkedMeshes.Add(f);Mesh source=f.sharedMesh;if(source==null||!source.isReadable)continue;
   var vertices=source.vertices;for(int i=0;i<vertices.Length;i++)vertices[i]=f.transform.TransformPoint(vertices[i]);var indices=new List<int>[source.subMeshCount];bool changed=false;
   for(int s=0;s<indices.Length;s++){indices[s]=new List<int>();var t=source.GetTriangles(s);for(int i=0;i<t.Length;i+=3){Vector3 p=(vertices[t[i]]+vertices[t[i+1]]+vertices[t[i+2]])/3;
     // Retain roof surfaces to cap the existing volumes. Remove only old facade
     // triangles on the replaced lots, even when several buildings share a batch.
     bool horizontal=Mathf.Abs(Vector3.Cross(vertices[t[i+1]]-vertices[t[i]],vertices[t[i+2]]-vertices[t[i]]).normalized.y)>.95f;
     if(InLot(p)&&!(horizontal&&KeepRoof(p))){changed=true;continue;}indices[s].Add(t[i]);indices[s].Add(t[i+1]);indices[s].Add(t[i+2]);}}
   if(changed){var mesh=Instantiate(source);mesh.name=source.name+" (original-asset pilot cutout)";for(int s=0;s<indices.Length;s++)mesh.SetTriangles(indices[s],s);f.sharedMesh=mesh;var lifetime=f.gameObject.AddComponent<NeonPilotMeshLifetime>();lifetime.mesh=mesh;}
  }
 }
 void OnDestroy(){foreach(var mesh in owned)if(mesh!=null)Destroy(mesh);}
}

public sealed class NeonPilotMeshLifetime:MonoBehaviour{public Mesh mesh;void OnDestroy(){if(mesh!=null)Destroy(mesh);}}

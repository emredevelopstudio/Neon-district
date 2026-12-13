using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Native far silhouettes only. Near facades, authored prefabs, LOD ownership,
// every source transform and all physical colliders retain their own objects.
public static class NeonUrbanSpatialStaticBatching
{
    const int VertexLimit=24000;
    const float CellSize=128;
    static bool? commandEnabled;
    public static bool Enabled
    {
        get
        {
            if(!Application.isPlaying||!NeonMapRebuildMode.Enabled)return false;
            if(!commandEnabled.HasValue)
            {
                var args=Environment.GetCommandLineArgs();
                // Diagnostic opt-in until a real rendered A/B establishes gain.
                commandEnabled=Array.IndexOf(args,"-neon-urban-far-batching")>=0&&Array.IndexOf(args,"-neon-urban-far-batching-off")<0;
            }
            return commandEnabled.Value;
        }
    }
    public static int BatchedGroups {get;private set;}
    public static int BatchedRenderers {get;private set;}
    public static long BatchedVertices {get;private set;}
    public static double MaximumAtomicCombineMilliseconds {get;private set;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){commandEnabled=null;BatchedGroups=BatchedRenderers=0;BatchedVertices=0;MaximumAtomicCombineMilliseconds=0;}
    sealed class Entry {public MeshRenderer Renderer;public Mesh Mesh;public string Path;}
    sealed class Cell {public Vector2Int Key;public readonly List<Entry> Items=new List<Entry>();}

    // Explicit entry is also used by the editor equivalence fixture. No feature
    // flag is consulted here, so tests exercise the actual production operation.
    public static IEnumerator Build(Transform urbanRoot)
    {
        if(urbanRoot==null)yield break;
        var cells=new Dictionary<Vector2Int,Cell>();
        long collectionStarted=System.Diagnostics.Stopwatch.GetTimestamp();
        foreach(Transform holder in urbanRoot)
        {
            if(holder.Find("Map-native existing district architecture collision")==null)continue;
            var key=new Vector2Int(Mathf.FloorToInt(holder.position.x/CellSize),Mathf.FloorToInt(holder.position.z/CellSize));
            if(!cells.TryGetValue(key,out var cell))cells.Add(key,cell=new Cell{Key=key});
            foreach(var group in holder.GetComponentsInChildren<LODGroup>(true))
            {
                var lods=group.GetLODs();if(lods.Length<3)continue;
                var nearer=new HashSet<Renderer>();for(int l=0;l<lods.Length-1;l++)foreach(var r in lods[l].renderers)if(r!=null)nearer.Add(r);
                foreach(var r in lods[lods.Length-1].renderers)
                {
                    var renderer=r as MeshRenderer;if(renderer==null||nearer.Contains(renderer)||renderer.isPartOfStaticBatch||renderer.HasPropertyBlock())continue;
                    if(renderer.GetComponent<Collider>()!=null||renderer.GetComponent<Animation>()!=null||renderer.GetComponent<Animator>()!=null)continue;
                    var filter=renderer.GetComponent<MeshFilter>();var mesh=filter!=null?filter.sharedMesh:null;
                    if(mesh==null||!mesh.isReadable||mesh.vertexCount==0||mesh.vertexCount>VertexLimit)continue;
                    var materials=renderer.sharedMaterials;bool allowed=materials.Length==1&&materials[0]!=null;
                    if(allowed&&string.Equals(materials[0].GetTag("DisableBatching",false,"False"),"True",StringComparison.OrdinalIgnoreCase))allowed=false;
                    if(!allowed)continue;
                    cell.Items.Add(new Entry{Renderer=renderer,Mesh=mesh,Path=Path(renderer.transform,urbanRoot)});
                }
            }
            if((System.Diagnostics.Stopwatch.GetTimestamp()-collectionStarted)*1000.0/System.Diagnostics.Stopwatch.Frequency>=2.0)
            {yield return "Native far building batch candidates";if(urbanRoot==null)yield break;collectionStarted=System.Diagnostics.Stopwatch.GetTimestamp();}
        }
        var ordered=new List<Cell>(cells.Values);ordered.Sort((a,b)=>{int c=a.Key.x.CompareTo(b.Key.x);return c!=0?c:a.Key.y.CompareTo(b.Key.y);});
        NeonUrbanStaticBatchLifetime lifetime=null;
        foreach(var cell in ordered)
        {
            cell.Items.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Path,b.Path));
            int first=0;
            while(first<cell.Items.Count)
            {
                if(urbanRoot==null)yield break;
                int end=first,vertices=0;
                while(end<cell.Items.Count&&vertices+cell.Items[end].Mesh.vertexCount<=VertexLimit){vertices+=cell.Items[end].Mesh.vertexCount;end++;}
                if(end==first){first++;continue;}
                var materialUse=new Dictionary<Material,int>();
                for(int i=first;i<end;i++){var material=cell.Items[i].Renderer.sharedMaterial;materialUse.TryGetValue(material,out int uses);materialUse[material]=uses+1;}
                bool shared=false;foreach(int uses in materialUse.Values)if(uses>1){shared=true;break;}
                if(shared)
                {
                    var objects=new GameObject[end-first];var original=new HashSet<Mesh>();
                    for(int i=first;i<end;i++){objects[i-first]=cell.Items[i].Renderer.gameObject;original.Add(cell.Items[i].Mesh);}
                    long start=System.Diagnostics.Stopwatch.GetTimestamp();
                    StaticBatchingUtility.Combine(objects,urbanRoot.gameObject);
                    double elapsed=(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency;
                    MaximumAtomicCombineMilliseconds=Math.Max(MaximumAtomicCombineMilliseconds,elapsed);
                    int count=0;
                    foreach(var go in objects)
                    {
                        var renderer=go.GetComponent<MeshRenderer>();if(!renderer.isPartOfStaticBatch)continue;
                        count++;var mesh=go.GetComponent<MeshFilter>().sharedMesh;
                        if(mesh!=null&&!original.Contains(mesh))
                        {
                            if(lifetime==null)lifetime=urbanRoot.gameObject.AddComponent<NeonUrbanStaticBatchLifetime>();
                            lifetime.Own(mesh);
                        }
                    }
                    if(count>0){BatchedGroups++;BatchedRenderers+=count;BatchedVertices+=vertices;}
                    // Combining uploads native buffers atomically. Never hide
                    // that cost inside the next building's generation slice.
                    yield return "Native far building spatial batch";
                }
                first=end;
            }
        }
    }
    static string Path(Transform node,Transform root)
    {string value=node.name;for(var p=node.parent;p!=null&&p!=root;p=p.parent)value=p.name+"/"+value;return value;}
}

public sealed class NeonUrbanStaticBatchLifetime:MonoBehaviour
{
    readonly HashSet<Mesh> owned=new HashSet<Mesh>();
    public void Own(Mesh mesh){if(mesh!=null)owned.Add(mesh);}
    void OnDestroy()
    {
        foreach(var mesh in owned)if(mesh!=null){if(Application.isPlaying)Destroy(mesh);else DestroyImmediate(mesh);}
        owned.Clear();
    }
}

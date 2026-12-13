using UnityEngine;

// Registered by the exact road builder. A tracked chunk owns the support
// geometry's complete lifetime; unloading never leaves colliders behind.
public sealed class NeonExactRoadEdgeOwner : MonoBehaviour
{
    internal NeonExactRoadEdgeService Service;
    internal Transform ChunkRoot;
    internal Vector2Int Cell;
    internal bool Captured;
    internal readonly System.Collections.Generic.List<Collider> PrivateSurfaces=new System.Collections.Generic.List<Collider>();
    internal GameObject Published;
    public int BuiltAtChunkRevision {get;internal set;}=-1;
    public static void Register(Transform roadRoot,int x,int z)
    {
        if(!Application.isPlaying||!NeonMapRebuildMode.Enabled||roadRoot.GetComponent<NeonExactRoadEdgeOwner>()!=null)return;
        var streamer=roadRoot.GetComponentInParent<NeonWorldStreamer>();if(streamer==null)return;
        var chunk=roadRoot;while(chunk.parent!=null&&chunk.parent!=streamer.transform)chunk=chunk.parent;
        if(chunk.parent!=streamer.transform)return;
        var service=streamer.GetComponent<NeonExactRoadEdgeService>();if(service==null)service=streamer.gameObject.AddComponent<NeonExactRoadEdgeService>();
        var owner=roadRoot.gameObject.AddComponent<NeonExactRoadEdgeOwner>();owner.ChunkRoot=chunk;owner.Cell=new Vector2Int(x,z);owner.Service=service;service.Register(owner);
    }
    void OnDestroy(){if(Service!=null)Service.Remove(this);}
}

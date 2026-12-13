using System;
using UnityEngine;

/// <summary>Editor-baked civil geometry; loaded with its kilometre chunk, never reshaped while driving.</summary>
public sealed class NeonLandscapeTile:ScriptableObject
{
    public const int Format=1;
    public int version=Format,x,z;
    public string roadSignature;
    public Mesh terrain;
    public Vector2Int[] heightKeys,refinedCells;
    public float[] heights;
    public string[] edgeOwners;
    public Mesh[] edges;
    public bool[] paving;
    public static NeonLandscapeTile Load(int x,int z)
    {
        var tile=Resources.Load<NeonLandscapeTile>($"NeonLandscapeCache/Chunk{x}_{z}");
        return tile!=null&&tile.version==Format&&tile.x==x&&tile.z==z?tile:null;
    }
    public static bool TryMesh(float x0,float z0,out Mesh mesh)
    {
        mesh=null;if(!Application.isPlaying)return false;
        var tile=Load(Mathf.RoundToInt((x0+5000)/1000),Mathf.RoundToInt((z0+5000)/1000));
        if(tile==null||tile.terrain==null)return false;
        mesh=UnityEngine.Object.Instantiate(tile.terrain);mesh.name="Baked road-graded ground";return true;
    }
    public static string Signature(Transform root)
    {
        // A new/edited road in an already baked chunk must never inherit stale
        // grading. This cheap mesh fingerprint runs once per chunk, not per frame.
        ulong hash=14695981039346656037UL;
        void Add(int value){unchecked{hash^=(uint)value;hash*=1099511628211UL;}}
        foreach(var filter in root.GetComponentsInChildren<MeshFilter>())
        {
            if(filter.sharedMesh==null||(!NeonLandscapeSurface.IsRoad(filter.name)&&!NeonLandscapeSurface.IsPavement(filter.name)))continue;
            foreach(char ch in filter.name)Add(ch);
            foreach(var vertex in filter.sharedMesh.vertices)
            {var p=filter.transform.TransformPoint(vertex);Add(Mathf.RoundToInt(p.x*1000));Add(Mathf.RoundToInt(p.y*1000));Add(Mathf.RoundToInt(p.z*1000));}
            foreach(int i in filter.sharedMesh.triangles)Add(i);
        }
        return hash.ToString("x16",System.Globalization.CultureInfo.InvariantCulture);
    }
    public void Bind(Transform root)
    {
        if(edges==null)return;
        for(int i=0;i<edges.Length;i++)
        {
            Transform parent=root.Find(edgeOwners[i]);if(parent==null||parent.Find("Constructed verge")!=null)continue;
            var go=new GameObject("Constructed verge");go.transform.SetParent(parent,false);
            go.AddComponent<MeshFilter>().sharedMesh=edges[i];
            go.AddComponent<MeshRenderer>().sharedMaterial=paving[i]?NeonLandscapeSurface.Paving:NeonLandscapeSurface.Gravel;
        }
    }
}

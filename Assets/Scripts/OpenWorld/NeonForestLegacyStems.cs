using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Solid lower boles for the pre-existing roadside/shelterbelt render bank.</summary>
public static class NeonForestLegacyStems
{
    public static void Attach(Transform owner,IReadOnlyList<Matrix4x4> trees)
    {
        if(owner.Find("Solid roadside tree stems")!=null||trees.Count==0)return;
        var vertices=new List<Vector3>(trees.Count*24);var indices=new List<int>(trees.Count*96);
        Matrix4x4 local=owner.worldToLocalMatrix;
        foreach(var tree in trees)
        {
            int first=vertices.Count;Matrix4x4 matrix=local*tree;
            for(int level=0;level<3;level++)for(int side=0;side<8;side++)
            {
                float angle=side*Mathf.PI/4,radius=.25f-level*.035f,y=level==0?-.08f:level==1?1.2f:3.5f;
                vertices.Add(matrix.MultiplyPoint3x4(new Vector3(Mathf.Cos(angle)*radius,y,Mathf.Sin(angle)*radius)));
            }
            for(int level=0;level<2;level++)for(int side=0;side<8;side++)
            {
                int a=first+level*8+side,b=first+level*8+(side+1)%8;
                indices.Add(a);indices.Add(a+8);indices.Add(b);indices.Add(b);indices.Add(a+8);indices.Add(b+8);
            }
        }
        var mesh=new Mesh {name="Shared solid roadside boles",indexFormat=IndexFormat.UInt32};
        mesh.SetVertices(vertices);mesh.SetTriangles(indices,0);mesh.RecalculateBounds();
        var holder=new GameObject("Solid roadside tree stems");holder.transform.SetParent(owner,false);
        holder.AddComponent<MeshCollider>().sharedMesh=mesh;holder.AddComponent<OpenWorldGeneratedMesh>().mesh=mesh;
    }
}

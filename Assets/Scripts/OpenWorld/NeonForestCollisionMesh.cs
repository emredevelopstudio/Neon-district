using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>The same curved, tapered lower stems are used by baking and changed-road filtering.</summary>
public static class NeonForestCollisionMesh
{
    public static Mesh Build(IReadOnlyList<NeonForestLayout.Tree> trees,NeonForestBank bank)
    {
        var points=new List<Vector3>();var triangles=new List<int>();
        foreach(var tree in trees)
        {
            var source=bank.species[tree.species];var matrix=tree.Matrix;int first=points.Count;
            for(int level=0;level<source.stem.Length;level++)for(int side=0;side<8;side++)
            {
                float a=side*Mathf.PI/4;Vector3 p=source.stem[level]+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*source.stemRadius[level];
                if(level==0)p.y=-.08f/tree.height;points.Add(matrix.MultiplyPoint3x4(p));
            }
            for(int level=0;level<source.stem.Length-1;level++)for(int side=0;side<8;side++)
            {
                int a=first+level*8+side,b=first+level*8+(side+1)%8,c=a+8,d=b+8;
                triangles.Add(a);triangles.Add(c);triangles.Add(b);triangles.Add(b);triangles.Add(c);triangles.Add(d);
            }
            int top=first+(source.stem.Length-1)*8;
            for(int side=1;side<7;side++){triangles.Add(top);triangles.Add(top+side+1);triangles.Add(top+side);}
        }
        var mesh=new Mesh {name="Solid forest stems",indexFormat=IndexFormat.UInt32};mesh.SetVertices(points);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();return mesh;
    }
}

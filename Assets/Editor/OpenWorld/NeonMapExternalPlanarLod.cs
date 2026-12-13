#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Conservative re-triangulation, not an edge-collapse decimator. Only an
// existing planar, UV-affine connected patch with one simple boundary may
// change. Every retained corner is an original source vertex. Holes, seams,
// curved shading, non-manifold adjacency and ambiguous patches retain LOD0.
public static class NeonMapExternalPlanarLod
{
    [Serializable] public sealed class Review
    {public int sourceTriangles,resultTriangles,replacedPatches,retainedMultiLoopPatches;public double maximumAreaError,maximumUvError;}
    sealed class Tri {public int A,B,C;public Vector3 N;public int this[int i]=>i==0?A:i==1?B:C;}
    sealed class Region {public readonly List<Tri> Triangles=new List<Tri>();}
    readonly struct PointKey:IEquatable<PointKey>,IComparable<PointKey>
    {
        readonly long X,Y,Z;public PointKey(Vector3 p){X=(long)Math.Round(p.x*100000);Y=(long)Math.Round(p.y*100000);Z=(long)Math.Round(p.z*100000);}
        public bool Equals(PointKey p)=>X==p.X&&Y==p.Y&&Z==p.Z;public override bool Equals(object p)=>p is PointKey q&&Equals(q);
        public override int GetHashCode(){unchecked{return (X.GetHashCode()*397^Y.GetHashCode())*397^Z.GetHashCode();}}
        public int CompareTo(PointKey p){int c=X.CompareTo(p.X);if(c!=0)return c;c=Y.CompareTo(p.Y);return c!=0?c:Z.CompareTo(p.Z);}
    }
    readonly struct Edge:IEquatable<Edge>
    {public readonly PointKey A,B;public Edge(PointKey a,PointKey b){if(a.CompareTo(b)<=0){A=a;B=b;}else{A=b;B=a;}}public bool Equals(Edge e)=>A.Equals(e.A)&&B.Equals(e.B);public override bool Equals(object e)=>e is Edge q&&Equals(q);public override int GetHashCode()=>A.GetHashCode()*397^B.GetHashCode();}
    public static Mesh Build(Mesh source,out Review report)
    {
        report=new Review();var v=source.vertices;var n=source.normals;var uv=source.uv;var tangents=source.tangents;var colors=source.colors32;var keys=new PointKey[v.Length];for(int i=0;i<v.Length;i++)keys[i]=new PointKey(v[i]);var result=UnityEngine.Object.Instantiate(source);result.name=source.name+" conservative planar LOD";
        for(int sub=0;sub<source.subMeshCount;sub++)
        {
            var original=source.GetIndices(sub);report.sourceTriangles+=original.Length/3;var groups=new Dictionary<string,Region>(StringComparer.Ordinal);var output=new List<int>();
            for(int i=0;i+2<original.Length;i+=3)
            {
                var t=new Tri{A=original[i],B=original[i+1],C=original[i+2]};string key=Key(t,v,n,uv,tangents,colors);
                if(key==null){Add(output,t);continue;}if(!groups.TryGetValue(key,out var g))groups.Add(key,g=new Region());g.Triangles.Add(t);
            }
            foreach(var region in groups.Values)Reduce(region,keys,v,n,uv,output,report);
            result.SetTriangles(output,sub);report.resultTriangles+=output.Count/3;
        }
        result.RecalculateBounds();if(result.bounds!=source.bounds)throw new InvalidOperationException("Conservative planar LOD changed the original bounds");return result;
    }
    static string Key(Tri t,Vector3[] v,Vector3[] n,Vector2[] uv,Vector4[] tangent,Color32[] color)
    {
        Vector3 p=v[t.A],e1=v[t.B]-p,e2=v[t.C]-p;var cross=Vector3.Cross(e1,e2);double len=cross.magnitude;if(len<1e-8||n.Length!=v.Length||uv.Length!=v.Length)return null;t.N=cross/(float)len;
        for(int j=0;j<3;j++)if(Vector3.Dot(t.N,n[t[j]])<.99999f)return null;
        if(color.Length==v.Length&&(!color[t.A].Equals(color[t.B])||!color[t.A].Equals(color[t.C])))return null;
        if(tangent.Length==v.Length&&(Vector4.Distance(tangent[t.A],tangent[t.B])>.00001f||Vector4.Distance(tangent[t.A],tangent[t.C])>.00001f))return null;
        double g11=Vector3.Dot(e1,e1),g12=Vector3.Dot(e1,e2),g22=Vector3.Dot(e2,e2),det=g11*g22-g12*g12;if(det<1e-10)return null;
        var key=new StringBuilder();void Q(double value)=>key.Append(Math.Round(value*10000)).Append(',');Q(t.N.x);Q(t.N.y);Q(t.N.z);Q(Vector3.Dot(t.N,p));
        for(int axis=0;axis<2;axis++)
        {
            double d1=uv[t.B][axis]-uv[t.A][axis],d2=uv[t.C][axis]-uv[t.A][axis],a=(d1*g22-d2*g12)/det,b=(d2*g11-d1*g12)/det;
            var g=e1*(float)a+e2*(float)b;Q(g.x);Q(g.y);Q(g.z);Q(uv[t.A][axis]-Vector3.Dot(g,p));
        }
        if(color.Length==v.Length)key.Append(color[t.A].r).Append(',').Append(color[t.A].g).Append(',').Append(color[t.A].b).Append(',').Append(color[t.A].a);
        if(tangent.Length==v.Length){var q=tangent[t.A];Q(q.x);Q(q.y);Q(q.z);Q(q.w);}return key.ToString();
    }
    static void Reduce(Region region,PointKey[] keys,Vector3[] v,Vector3[] n,Vector2[] uv,List<int> output,Review report)
    {
        var ts=region.Triangles;var edges=new Dictionary<Edge,List<int>>();
        for(int i=0;i<ts.Count;i++)for(int j=0;j<3;j++){var e=new Edge(keys[ts[i][j]],keys[ts[i][(j+1)%3]]);if(!edges.TryGetValue(e,out var list))edges.Add(e,list=new List<int>());list.Add(i);}
        var seen=new bool[ts.Count];var stack=new Stack<int>();var component=new List<int>();
        for(int start=0;start<ts.Count;start++)
        {
            if(seen[start])continue;seen[start]=true;stack.Push(start);component.Clear();while(stack.Count>0){int i=stack.Pop();component.Add(i);var t=ts[i];for(int j=0;j<3;j++)foreach(int next in edges[new Edge(keys[t[j]],keys[t[(j+1)%3]])])if(!seen[next]){seen[next]=true;stack.Push(next);}}
            if(component.Count<3){foreach(int i in component)Add(output,ts[i]);continue;}
            if(!TryPatch(component,ts,edges,keys,v,n,uv,out var replacement,out bool multi,out double area,out double uvError)){if(multi)report.retainedMultiLoopPatches++;foreach(int i in component)Add(output,ts[i]);continue;}
            output.AddRange(replacement);report.replacedPatches++;report.maximumAreaError=Math.Max(report.maximumAreaError,area);report.maximumUvError=Math.Max(report.maximumUvError,uvError);
        }
    }
    static bool TryPatch(List<int> component,List<Tri> ts,Dictionary<Edge,List<int>> edges,PointKey[] keys,Vector3[] v,Vector3[] n,Vector2[] uv,out List<int> replacement,out bool multi,out double areaError,out double uvError)
    {
        replacement=null;multi=false;areaError=uvError=0;var boundary=new Dictionary<PointKey,int>();var nextMap=new Dictionary<PointKey,PointKey>();double area=0;
        foreach(int index in component){var t=ts[index];area+=Vector3.Cross(v[t.B]-v[t.A],v[t.C]-v[t.A]).magnitude*.5;for(int j=0;j<3;j++){var a=keys[t[j]];var b=keys[t[(j+1)%3]];int count=edges[new Edge(a,b)].Count;if(count>2)return false;if(count==1){if(nextMap.ContainsKey(a))return false;nextMap.Add(a,b);boundary.Add(a,t[j]);}}}
        if(nextMap.Count<3)return false;PointKey first=default;foreach(var key in nextMap.Keys){first=key;break;}var loop=new List<int>();var current=first;
        do{if(!nextMap.TryGetValue(current,out var next)||loop.Count>nextMap.Count)return false;loop.Add(boundary[current]);current=next;}while(!current.Equals(first));
        if(loop.Count!=nextMap.Count){multi=true;return false;}
        // A source corner may disappear only when the replacement edge has
        // the same position, UV and shading normal at that exact point.
        bool changed=true;while(changed&&loop.Count>3){changed=false;for(int i=0;i<loop.Count;i++){int a=loop[(i+loop.Count-1)%loop.Count],b=loop[i],c=loop[(i+1)%loop.Count];var edge=v[c]-v[a];float d=edge.sqrMagnitude;if(d<1e-12f)continue;float t=Vector3.Dot(v[b]-v[a],edge)/d;if(t<=0||t>=1||Vector3.Distance(v[b],Vector3.LerpUnclamped(v[a],v[c],t))>.00001f||Vector2.Distance(uv[b],Vector2.LerpUnclamped(uv[a],uv[c],t))>.00001f||Vector3.Distance(n[b],Vector3.LerpUnclamped(n[a],n[c],t))>.00001f)continue;loop.RemoveAt(i);changed=true;break;}}
        if(loop.Count-2>=component.Count)return false;var normal=ts[component[0]].N;var indices=EarClip(loop,v,normal);if(indices==null)return false;
        double after=0;for(int i=0;i<indices.Count;i+=3){var a=v[indices[i]];var b=v[indices[i+1]];var c=v[indices[i+2]];var cross=Vector3.Cross(b-a,c-a);if(Vector3.Dot(cross,normal)<=1e-9)return false;after+=cross.magnitude*.5;}
        areaError=Math.Abs(area-after);if(areaError>Math.Max(.00001,area*.000002))return false;
        // Every old vertex must be covered, with its original affine UV.
        foreach(int index in component)for(int j=0;j<3;j++)
        {
            int id=ts[index][j];bool found=false;for(int at=0;at<indices.Count;at+=3){int ia=indices[at],ib=indices[at+1],ic=indices[at+2];if(Mathf.Abs(Vector3.Dot(v[id]-v[ia],normal))>.00001f||!Bary(v[id],v[ia],v[ib],v[ic],out var b))continue;var tex=uv[ia]*b.x+uv[ib]*b.y+uv[ic]*b.z;double error=Vector2.Distance(uv[id],tex);uvError=Math.Max(uvError,error);if(error>.00003||Vector3.Distance(n[id],n[ia]*b.x+n[ib]*b.y+n[ic]*b.z)>.00001f)return false;found=true;break;}if(!found)return false;
        }
        replacement=indices;return true;
    }
    static List<int> EarClip(List<int> polygon,Vector3[] v,Vector3 normal)
    {
        var active=new List<int>(polygon);var result=new List<int>();int guard=active.Count*active.Count;
        while(active.Count>3&&guard-->0){bool clipped=false;for(int i=0;i<active.Count;i++){int a=active[(i+active.Count-1)%active.Count],b=active[i],c=active[(i+1)%active.Count];if(Vector3.Dot(Vector3.Cross(v[b]-v[a],v[c]-v[b]),normal)<=1e-9)continue;bool contains=false;foreach(int q in active)if(q!=a&&q!=b&&q!=c&&Bary(v[q],v[a],v[b],v[c],out var bary)&&bary.x>1e-6&&bary.y>1e-6&&bary.z>1e-6){contains=true;break;}if(contains)continue;result.Add(a);result.Add(b);result.Add(c);active.RemoveAt(i);clipped=true;break;}if(!clipped)return null;}
        if(active.Count!=3)return null;result.AddRange(active);return result;
    }
    static bool Bary(Vector3 p,Vector3 a,Vector3 b,Vector3 c,out Vector3 weights)
    {var e=b-a;var f=c-a;var d=p-a;double ee=Vector3.Dot(e,e),ef=Vector3.Dot(e,f),ff=Vector3.Dot(f,f),de=Vector3.Dot(d,e),df=Vector3.Dot(d,f),den=ee*ff-ef*ef;if(den<1e-12){weights=default;return false;}double y=(de*ff-df*ef)/den,z=(df*ee-de*ef)/den,x=1-y-z;weights=new Vector3((float)x,(float)y,(float)z);return x>=-.00001&&y>=-.00001&&z>=-.00001;}
    static void Add(List<int> list,Tri t){list.Add(t.A);list.Add(t.B);list.Add(t.C);}
}
#endif

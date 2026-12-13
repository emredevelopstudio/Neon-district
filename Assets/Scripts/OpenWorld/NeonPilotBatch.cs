using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Metric UVs and tangents on every batch. One material/renderer per detail type.
public sealed class NeonPilotBatch
{
    readonly Transform parent; readonly string name; readonly Material material;
    readonly List<Vector3> v=new List<Vector3>(); readonly List<Vector2> uv=new List<Vector2>(); readonly List<int> t=new List<int>();
    public NeonPilotBatch(Transform parent,string name,Material material) { this.parent=parent;this.name=name;this.material=material; }
    public void Triangle(Vector3 a,Vector3 b,Vector3 c,float scale=1f)
    { int n=v.Count; v.Add(a);v.Add(b);v.Add(c);uv.Add(new Vector2(a.x,a.z)*scale);uv.Add(new Vector2(b.x,b.z)*scale);uv.Add(new Vector2(c.x,c.z)*scale);t.Add(n);t.Add(n+1);t.Add(n+2); }
    public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float uvScale=1f)
    {
        int n=v.Count;v.Add(a);v.Add(b);v.Add(c);v.Add(d);
        uv.Add(Vector2.zero);uv.Add(new Vector2(0,Vector3.Distance(a,b))*uvScale);uv.Add(new Vector2(Vector3.Distance(b,c),Vector3.Distance(a,b))*uvScale);uv.Add(new Vector2(Vector3.Distance(a,d),0)*uvScale);
        t.Add(n);t.Add(n+1);t.Add(n+2);t.Add(n);t.Add(n+2);t.Add(n+3);
    }
    public void QuadUV01(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
    {
        int n=v.Count;v.Add(a);v.Add(b);v.Add(c);v.Add(d);
        uv.Add(Vector2.zero);uv.Add(Vector2.up);uv.Add(Vector2.one);uv.Add(Vector2.right);
        t.Add(n);t.Add(n+1);t.Add(n+2);t.Add(n);t.Add(n+2);t.Add(n+3);
    }
    public void UpQuad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float scale=1f) { if(Vector3.Cross(b-a,c-a).y<0) { var q=b;b=d;d=q; } Triangle(a,b,c,scale);Triangle(a,c,d,scale); }
    public void Horizontal(float x0,float z0,float x1,float z1,float y,float scale=1f)=>UpQuad(new Vector3(x0,y,z0),new Vector3(x0,y,z1),new Vector3(x1,y,z1),new Vector3(x1,y,z0),scale);
    public void Box(Vector3 c,Vector3 size)
    {
        Vector3 h=size*.5f;
        Vector3 a=c+new Vector3(-h.x,-h.y,-h.z),b=c+new Vector3(h.x,-h.y,-h.z),d=c+new Vector3(-h.x,-h.y,h.z),e=c+new Vector3(h.x,-h.y,h.z);
        Vector3 up=Vector3.up*size.y;
        Quad(a,b,e,d);Quad(a+up,d+up,e+up,b+up);Quad(a,a+up,b+up,b);Quad(b,b+up,e+up,e);Quad(e,e+up,d+up,d);Quad(d,d+up,a+up,a);
    }
    // Preserve metric density while allowing independent cuts from a stone slab.
    public void Box(Vector3 c,Vector3 size,Vector2 uvOffset)
    {
        int first=uv.Count;Box(c,size);
        for(int i=first;i<uv.Count;i++)uv[i]+=uvOffset;
    }
    public void Cylinder(Vector3 a,Vector3 b,float r0,float r1,int sides=8)
    {
        Vector3 axis=(b-a).normalized,u=Vector3.Cross(axis,Vector3.forward).normalized;if(u.sqrMagnitude<.1f)u=Vector3.right;Vector3 w=Vector3.Cross(u,axis);
        for(int i=0;i<sides;i++) {float x=i*Mathf.PI*2/sides,y=(i+1)*Mathf.PI*2/sides;Vector3 q=u*Mathf.Cos(x)+w*Mathf.Sin(x),r=u*Mathf.Cos(y)+w*Mathf.Sin(y);Quad(a+q*r0,b+q*r1,b+r*r1,a+r*r0);}
    }
    public void Disc(Vector3 center,float radius,int sides)
    { for(int i=0;i<sides;i++){float a=i*Mathf.PI*2/sides,b=(i+1)*Mathf.PI*2/sides;Triangle(center,center+new Vector3(Mathf.Cos(b),0,Mathf.Sin(b))*radius,center+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*radius);} }
    public void Ring(Vector3 center,float inner,float outer,int sides)
    {for(int i=0;i<sides;i++){float a=i*Mathf.PI*2/sides,b=(i+1)*Mathf.PI*2/sides;Vector3 p=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a)),q=new Vector3(Mathf.Cos(b),0,Mathf.Sin(b));UpQuad(center+p*inner,center+p*outer,center+q*outer,center+q*inner);}}
    public void Leaf(Vector3 p,Vector3 normal,float size)
    {
        normal.Normalize();Vector3 u=Vector3.Cross(normal,Vector3.up).normalized;if(u.sqrMagnitude<.1f)u=Vector3.right;Vector3 w=Vector3.Cross(normal,u);
        Vector2[] outline={new Vector2(0,1),new Vector2(.32f,.55f),new Vector2(.45f,0),new Vector2(.30f,-.55f),new Vector2(0,-.85f),new Vector2(-.30f,-.55f),new Vector2(-.45f,0),new Vector2(-.32f,.55f)};
        for(int side=0;side<2;side++)
        {
            int n=v.Count;v.Add(p+normal*size*.055f);uv.Add(new Vector2(.5f,.5f));
            foreach(var q in outline){v.Add(p+(u*q.x+w*q.y)*size);uv.Add(new Vector2(.5f+q.x/.9f,.5f+q.y*.5f));}
            for(int i=0;i<8;i++){int a=n+1+i,b=n+1+(i+1)%8;t.Add(n);t.Add(side==0?a:b);t.Add(side==0?b:a);}
        }
    }
    public void Blade(Vector3 p,Vector3 tip,float width)
    {
        Vector3 across=Vector3.Cross(tip,Vector3.forward).normalized*width;
        Vector3 a=p-across,b=p+tip,c=p+across;
        Triangle(a,b,c);Triangle(c,b,a);
    }
    public MeshRenderer Finish(bool shadows=true)
    {
        if(v.Count==0||material==null)return null;
        for(int i=0;i<v.Count;i++)v[i]=parent.InverseTransformPoint(v[i]);
        var mesh=new Mesh{name=name,indexFormat=v.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(t,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
        var go=new GameObject(name);go.transform.SetParent(parent,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;
        var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=material;r.shadowCastingMode=shadows?ShadowCastingMode.On:ShadowCastingMode.Off;
        go.AddComponent<OpenWorldGeneratedMesh>().mesh=mesh;return r;
    }
}







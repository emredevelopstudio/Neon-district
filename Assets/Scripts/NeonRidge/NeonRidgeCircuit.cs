using System;
using UnityEngine;

/// <summary>Standalone circuit geometry. The supplied origin must be outside the streamed world.</summary>
public sealed class NeonRidgeCircuit : MonoBehaviour
{
    public const int Samples = 720;
    public const float RoadWidth = 11f;
    public const float TargetLength = 4200f;
    public Vector3[] Centre { get; private set; }
    public float Length { get; private set; }
    public float ElevationRange { get; private set; }
    private readonly System.Collections.Generic.List<Mesh> meshes = new System.Collections.Generic.List<Mesh>();
    private readonly System.Collections.Generic.List<Material> materials = new System.Collections.Generic.List<Material>();

    public void Build(Material asphalt, Vector3 origin)
    {
        if (Centre != null) throw new InvalidOperationException("Circuit already built");
        transform.position = origin;
        Centre = new Vector3[Samples];
        // Surveyed control points form a closed undulating circuit with an
        // infield return and a distinct 180-degree hairpin. Catmull-Rom keeps
        // the centreline and its tangent continuous through the joins.
        Vector2[] points = {
            new Vector2(-450,-360), new Vector2(-200,-430), new Vector2(100,-410),
            new Vector2(350,-370), new Vector2(480,-250), new Vector2(500,-40),
            new Vector2(460,160), new Vector2(420,350), new Vector2(300,440),
            new Vector2(150,400), new Vector2(60,280), new Vector2(25,100),
            new Vector2(-20,-100), new Vector2(-80,-145), new Vector2(-140,-100),
            new Vector2(-160,100), new Vector2(-190,300), new Vector2(-300,400),
            new Vector2(-430,300), new Vector2(-490,120), new Vector2(-460,-100),
            new Vector2(-480,-250)
        };
        for (int i = 0; i < Samples; i++)
        {
            float u = (float)i * points.Length / Samples;
            int segment = Mathf.FloorToInt(u); float t = u - segment;
            Vector2 a = points[(segment + points.Length - 1) % points.Length];
            Vector2 b = points[segment % points.Length];
            Vector2 c = points[(segment + 1) % points.Length];
            Vector2 d = points[(segment + 2) % points.Length];
            Vector2 q = .5f * (2f*b + (-a+c)*t + (2f*a-5f*b+4f*c-d)*t*t + (-a+3f*b-3f*c+d)*t*t*t);
            float angle = 2f * Mathf.PI * i / Samples;
            // Long continuous wavelengths replace the former 23% short crests.
            // The same plan-view layout now stays below 4% surveyed grade.
            float height = 8f * Mathf.Sin(angle + .4f) + 3f * Mathf.Sin(3f * angle - .2f);
            Centre[i] = new Vector3(q.x, height, q.y);
        }
        float horizontal = 0f;
        for (int i = 0; i < Samples; i++)
        {
            Vector3 d = Centre[(i + 1) % Samples] - Centre[i]; d.y = 0f;
            horizontal += d.magnitude;
        }
        float scale = TargetLength / horizontal;
        for (int i = 0; i < Samples; i++) Centre[i] = new Vector3(Centre[i].x * scale, Centre[i].y, Centre[i].z * scale);
        float low = float.PositiveInfinity, high = float.NegativeInfinity;
        double measuredLength=0;
        for (int i = 0; i < Samples; i++)
        {
            Vector3 a=Centre[i],b=Centre[(i+1)%Samples];double dx=(double)b.x-a.x,dy=(double)b.y-a.y,dz=(double)b.z-a.z;
            measuredLength+=Math.Sqrt(dx*dx+dy*dy+dz*dz);
            low = Mathf.Min(low, Centre[i].y); high = Mathf.Max(high, Centre[i].y);
        }
        Length=(float)measuredLength;ElevationRange = high - low;
        var dark = NeonCircuitSurface.Asphalt;
        var red = NeonCircuitSurface.Red;
        var white = NeonCircuitSurface.White;
        var rail = NewMaterial(new Color(.5f,.53f,.55f));
        var shoulder = NewMaterial(new Color(.26f,.29f,.23f));
        BuildContinuousRoad(dark,shoulder);
        BuildCurbPaint("Left curb paint", -6.1f, -5.5f, red, white);
        BuildCurbPaint("Right curb paint", 5.5f, 6.1f, red, white);
        BuildWall("Left barrier", -8f, rail);
        BuildWall("Right barrier", 8f, rail);
        BuildPitLane(dark, rail);
        BuildPaddock(dark, rail, white);
    }

    public Vector3 Point(int index) => transform.position + Centre[(index % Samples + Samples) % Samples];
    public Vector3 Forward(int index) => (Point(index + 1) - Point(index - 1)).normalized;
    private Vector3 Side(int i)
    {
        Vector3 direction = Centre[(i + 1) % Samples] - Centre[(i + Samples - 1) % Samples];
        direction.y = 0; direction.Normalize();
        return new Vector3(-direction.z, 0, direction.x);
    }
    private Material NewMaterial(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var m = new Material(shader);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        materials.Add(m); return m;
    }
    public static float CurbHeight(float lateral)
    {
        float a=Mathf.Abs(lateral);return a>=5.5f&&a<=6.1f?.025f*(1f-Mathf.Abs(a-5.8f)/.3f):0f;
    }
    private void BuildContinuousRoad(Material asphalt,Material shoulder)
    {
        float[] lateral={-8.4f,-6.1f,-5.8f,-5.5f,5.5f,5.8f,6.1f,8.4f};int columns=lateral.Length;
        var v=new Vector3[(Samples+1)*columns];var uv=new Vector2[v.Length];
        var road=new System.Collections.Generic.List<int>();var edges=new System.Collections.Generic.List<int>();double distance=0;
        for(int i=0;i<=Samples;i++)
        {
            int n=i%Samples;if(i>0)distance+=Vector3.Distance(Centre[(i-1)%Samples],Centre[n]);
            for(int c=0;c<columns;c++){int k=i*columns+c;v[k]=Centre[n]+Side(n)*lateral[c]+Vector3.up*CurbHeight(lateral[c]);uv[k]=new Vector2(lateral[c]*.5f,(float)distance*.5f);}
            if(i==Samples)continue;
            for(int c=0;c<columns-1;c++)
            {var t=c==0||c==columns-2?edges:road;int a=i*columns+c,b=a+1,d=a+columns;
             t.Add(a);t.Add(b);t.Add(d);t.Add(b);t.Add(d+1);t.Add(d);}
        }
        var mesh=new Mesh{name="Neon Ridge welded asphalt curbs shoulders"};meshes.Add(mesh);
        mesh.vertices=v;mesh.uv=uv;mesh.subMeshCount=2;mesh.SetTriangles(road,0);mesh.SetTriangles(edges,1);mesh.RecalculateNormals();
        var normals=mesh.normals;for(int c=0;c<columns;c++){Vector3 n=(normals[c]+normals[Samples*columns+c]).normalized;normals[c]=normals[Samples*columns+c]=n;}mesh.normals=normals;
        mesh.RecalculateTangents();mesh.RecalculateBounds();
        var go=new GameObject("Road");go.transform.SetParent(transform,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials=new[]{asphalt,shoulder};go.AddComponent<MeshCollider>().sharedMesh=mesh;
    }
    private void BuildStrip(string name, float left, float right, float height, Material material, bool collider)
    {
        var v = new Vector3[(Samples + 1) * 2]; var uv = new Vector2[v.Length]; var triangles = new int[Samples * 6];
        float distance = 0;
        for (int i = 0; i <= Samples; i++)
        {
            int n = i % Samples; Vector3 side = Side(n); Vector3 p = Centre[n] + Vector3.up * height;
            if (i > 0) distance += Vector3.Distance(Centre[(i - 1) % Samples], Centre[n]);
            v[i * 2] = p + side * left; v[i * 2 + 1] = p + side * right;
            uv[i * 2] = new Vector2(0, distance / 8f); uv[i * 2 + 1] = new Vector2(1, distance / 8f);
            if (i == Samples) continue;
            int a = i * 2, t = i * 6;
            triangles[t] = a; triangles[t + 1] = a + 1; triangles[t + 2] = a + 2;
            triangles[t + 3] = a + 1; triangles[t + 4] = a + 3; triangles[t + 5] = a + 2;
        }
        MakeMesh(name, v, uv, triangles, material, collider);
    }
    // Radius estimate based on an approximately 50 m span of the existing
    // sampled centreline. It controls paint only, never physical geometry.
    private bool CurvedAt(int index)
    {
        int n=(index%Samples+Samples)%Samples;
        Vector3 a=Centre[(n+Samples-4)%Samples], b=Centre[n], c=Centre[(n+4)%Samples];
        Vector2 u=new Vector2(b.x-a.x,b.z-a.z),v=new Vector2(c.x-b.x,c.z-b.z);
        float cross=Mathf.Abs(u.x*v.y-u.y*v.x), chord=new Vector2(c.x-a.x,c.z-a.z).magnitude;
        return cross > .0001f && chord*u.magnitude*v.magnitude < 400f*cross; // radius below 200 m
    }
    public bool HasCurbsAt(int index)
    {
        int n=(index%Samples+Samples)%Samples;
        if(n>=655 || n<=55) return false; // keep pit entries and start clear
        return CurvedAt(n-1) || CurvedAt(n) || CurvedAt(n+1);
    }
    private void BuildCurbPaint(string name,float left,float right,Material red,Material white)
    {
        var vertices=new System.Collections.Generic.List<Vector3>();var uv=new System.Collections.Generic.List<Vector2>();
        var redTriangles=new System.Collections.Generic.List<int>();var whiteTriangles=new System.Collections.Generic.List<int>();
        int stripe=0;
        for(int i=0;i<Samples;i++)
        {
            int j=(i+1)%Samples;
            Vector3 p=Centre[i],q=Centre[j],side0=Side(i),side1=Side(j);
            int pieces=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(p,q)/1.8f));
            bool painted=HasCurbsAt(i);
            for(int k=0;k<pieces;k++,stripe++)
            {
                if(!painted) continue;
                float t0=(float)k/pieces,t1=(float)(k+1)/pieces;
                Vector3 c0=Vector3.Lerp(p,q,t0),c1=Vector3.Lerp(p,q,t1);
                Vector3 s0=Vector3.Lerp(side0,side1,t0),s1=Vector3.Lerp(side0,side1,t1);
                float mid=(left+right)*.5f;
                for(int half=0;half<2;half++)
                {
                    float l=half==0?left:mid,r=half==0?mid:right;int a=vertices.Count;
                    vertices.Add(c0+s0*l+Vector3.up*(CurbHeight(l)+.0015f));vertices.Add(c0+s0*r+Vector3.up*(CurbHeight(r)+.0015f));
                    vertices.Add(c1+s1*l+Vector3.up*(CurbHeight(l)+.0015f));vertices.Add(c1+s1*r+Vector3.up*(CurbHeight(r)+.0015f));
                    uv.Add(Vector2.zero);uv.Add(Vector2.right);uv.Add(Vector2.up);uv.Add(Vector2.one);
                    var triangles=(stripe%2)==0?redTriangles:whiteTriangles;
                    triangles.Add(a);triangles.Add(a+1);triangles.Add(a+2);triangles.Add(a+1);triangles.Add(a+3);triangles.Add(a+2);
                }
            }
        }
        MakeMesh(name+" red",vertices.ToArray(),uv.ToArray(),redTriangles.ToArray(),red,false);
        MakeMesh(name+" white",vertices.ToArray(),uv.ToArray(),whiteTriangles.ToArray(),white,false);
    }
    private void BuildWall(string name, float offset, Material material)
    {
        var v = new Vector3[(Samples + 1) * 4]; var uv = new Vector2[v.Length]; var tris = new System.Collections.Generic.List<int>(Samples * 36);
        for (int i = 0; i <= Samples; i++)
        {
            int n = i % Samples; Vector3 p = Centre[n] + Side(n) * offset;
            Vector3 side=Side(n)*.11f;int a=i*4;
            v[a]=p-side;v[a+1]=p-side+Vector3.up*1.05f;
            v[a+2]=p+side;v[a+3]=p+side+Vector3.up*1.05f;
            for(int j=0;j<4;j++)uv[a+j]=new Vector2(i,j%2);
            if (i == Samples) continue;
            // Two openings connect the pit road to the main course.
            if (offset < 0f && (i >= 655 && i < 690 || i >= 20 && i < 55)) continue;
            AddWallQuad(tris,a,a+1,a+4,a+5);AddWallQuad(tris,a+2,a+3,a+6,a+7);
            AddWallQuad(tris,a+1,a+3,a+5,a+7);
            Vector3 q=Centre[(n+1)%Samples]+Side(n+1)*offset;
            AddSolidWall(name,p,q);
        }
        MakeMesh(name, v, uv, tris.ToArray(), material, false, true);
    }
    private void AddSolidWall(string name,Vector3 a,Vector3 b)
    {
        int layer=LayerMask.NameToLayer(NeonSuzukaScenery.BarrierLayerName);
        if(layer<0)throw new InvalidOperationException("Missing circuit safety collision layer");
        var wall=new GameObject(name+" solid section"){layer=layer};wall.transform.SetParent(transform,false);
        wall.transform.localPosition=a;wall.transform.localRotation=Quaternion.LookRotation(b-a,Vector3.up);
        var box=wall.AddComponent<BoxCollider>();box.center=new Vector3(0,.35f,(b-a).magnitude*.5f);
        box.size=new Vector3(.22f,1.4f,(b-a).magnitude+.36f);
    }
    private static void AddWallQuad(System.Collections.Generic.List<int> tris, int a, int b, int c, int d)
    {
        tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(b); tris.Add(d); tris.Add(c);
        tris.Add(c); tris.Add(b); tris.Add(a); tris.Add(c); tris.Add(d); tris.Add(b);
    }
    private const int PitStart = 655, PitCount = 120;
    private static float PitOffset(int step)
    {
        float entry = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, 35, step));
        float exit = 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(85, 120, step));
        return Mathf.Lerp(-8.4f, -20f, Mathf.Min(entry, exit));
    }
    public Vector3 PitPoint(int index)
    {
        int n = (index % Samples + Samples) % Samples;
        int step = (n - PitStart + Samples) % Samples;
        if (step > PitCount) throw new ArgumentOutOfRangeException(nameof(index));
        return Point(n) + Side(n) * PitOffset(step) + Vector3.up * .01f;
    }
    public Vector3 PitSpawn => PitPoint(0) + Vector3.up * .9f;
    public Quaternion PitRotation => Quaternion.LookRotation(Vector3.ProjectOnPlane(Forward(0), Vector3.up).normalized, Vector3.up);
    private void BuildPitLane(Material asphalt, Material barrier)
    {
        var verts = new Vector3[(PitCount + 1)*2]; var uv = new Vector2[verts.Length]; var tri = new int[PitCount*6];
        var wall = new Vector3[(PitCount + 1)*2]; var wallUv = new Vector2[wall.Length]; var wallTri = new System.Collections.Generic.List<int>();
        for (int k=0;k<=PitCount;k++)
        {
            int n=(PitStart+k)%Samples; Vector3 side=Side(n); Vector3 center=Centre[n]+side*PitOffset(k)+Vector3.up*.01f;
            verts[k*2]=center-side*5f; verts[k*2+1]=center+side*5f;
            uv[k*2]=new Vector2(0,k); uv[k*2+1]=new Vector2(1,k);
            Vector3 outer=center-side*5.1f; wall[k*2]=outer;wall[k*2+1]=outer+Vector3.up*1.05f;
            wallUv[k*2]=new Vector2(k,0);wallUv[k*2+1]=new Vector2(k,1);
            if(k==PitCount)continue;
            int a=k*2,t=k*6;
            tri[t]=a;tri[t+1]=a+1;tri[t+2]=a+2;tri[t+3]=a+1;tri[t+4]=a+3;tri[t+5]=a+2;
            // Opening beside the paddock, with a continuous outer enclosure.
            if (k < 61 || k >= 69) AddWallQuad(wallTri,a,a+1,a+2,a+3);
        }
        MakeMesh("Pit lane",verts,uv,tri,asphalt,true);
        MakeMesh("Pit outside barrier",wall,wallUv,wallTri.ToArray(),barrier,false,true);
        for(int k=0;k<PitCount;k++)if(k<61||k>=69)AddSolidWall("Pit outside barrier",wall[k*2],wall[(k+1)*2]);
        // Seal the short outer ends without blocking the main-road openings.
        BuildPitEnd(PitStart, PitOffset(0), barrier);
        BuildPitEnd((PitStart+PitCount)%Samples, PitOffset(PitCount), barrier);
    }
    private void BuildPitEnd(int n, float offset, Material material)
    {
        Vector3 side=Side(n), a=Centre[n]+side*(offset-5.1f), b=Centre[n]+side*(-8f);
        var verts=new[]{a,a+Vector3.up*1.05f,b,b+Vector3.up*1.05f};
        var tri=new System.Collections.Generic.List<int>(); AddWallQuad(tri,0,1,2,3);
        MakeMesh("Pit barrier end",verts,new Vector2[4],tri.ToArray(),material,false,true);AddSolidWall("Pit barrier end",a,b);
    }
    // The paddock follows the pit's sampled height and side direction. A flat
    // platform at the start-line height produced a step of almost two metres
    // at the actual opening, despite a successful longitudinal pit test.
    private void BuildPaddockSurface(Material asphalt, Material barrier)
    {
        const int half = 7, segments = half * 2;
        var vertices = new Vector3[(segments+1)*2]; var uv = new Vector2[vertices.Length];
        var triangles = new int[segments*6]; var wall = new Vector3[vertices.Length];
        var wallUv = new Vector2[vertices.Length]; var wallTriangles = new System.Collections.Generic.List<int>();
        for (int k=0; k<=segments; k++)
        {
            int n=(Samples-half+k)%Samples; Vector3 p=Centre[n]+Vector3.up*.01f, side=Side(n);
            vertices[k*2]=p+side*-38f; vertices[k*2+1]=p+side*-24.7f;
            uv[k*2]=new Vector2(0,k);uv[k*2+1]=new Vector2(1,k);
            wall[k*2]=p+side*-38f;wall[k*2+1]=wall[k*2]+Vector3.up*1.1f;
            wallUv[k*2]=new Vector2(k,0);wallUv[k*2+1]=new Vector2(k,1);
            if (k==segments) continue;
            int a=k*2,t=k*6;
            triangles[t]=a;triangles[t+1]=a+1;triangles[t+2]=a+2;
            triangles[t+3]=a+1;triangles[t+4]=a+3;triangles[t+5]=a+2;
            AddWallQuad(wallTriangles,a,a+1,a+2,a+3);
        }
        MakeMesh("Paddock floor",vertices,uv,triangles,asphalt,true);
        MakeMesh("Paddock outer barrier",wall,wallUv,wallTriangles.ToArray(),barrier,false,true);
        for(int k=0;k<segments;k++)AddSolidWall("Paddock outer barrier",wall[k*2],wall[(k+1)*2]);
        BuildPaddockEnd(Samples-half, barrier);
        BuildPaddockEnd(half, barrier);
    }
    private void BuildPaddockEnd(int n, Material barrier)
    {
        Vector3 p=Centre[n]+Vector3.up*.01f, side=Side(n);
        Vector3 a=p+side*-38f,b=p+side*-24.7f;
        var vertices=new[]{a,a+Vector3.up*1.1f,b,b+Vector3.up*1.1f};
        var triangles=new System.Collections.Generic.List<int>();AddWallQuad(triangles,0,1,2,3);
        MakeMesh("Paddock end barrier",vertices,new Vector2[4],triangles.ToArray(),barrier,false,true);AddSolidWall("Paddock end barrier",a,b);
    }
    public Vector3 PaddockPoint(int n) => Point(n)+Side((n%Samples+Samples)%Samples)*-29f+Vector3.up*.9f;
    private void BuildPaddock(Material asphalt, Material barrier, Material marking)
    {
        BuildPaddockSurface(asphalt, barrier);
        Material door=NewMaterial(new Color(.10f,.12f,.13f)); Material trim=NewMaterial(new Color(.75f,.78f,.76f));
        for(int i=-1;i<=1;i++)
        {
            int n=(i*4+Samples)%Samples;Vector3 side=Side(n);Vector3 forward=Vector3.ProjectOnPlane(Forward(n),Vector3.up).normalized;
            Quaternion rotation=Quaternion.LookRotation(forward,Vector3.up);Vector3 bay=Point(n)+side*-34f;
            Box("Pit garage " + (i+2),bay+Vector3.up*2f,new Vector3(7f,4f,17f),rotation,barrier,true);
            Box("Garage door " + (i+2),bay+side*3.54f+Vector3.up*1.55f,new Vector3(.08f,3f,11.5f),rotation,door,false);
            Box("Garage lintel " + (i+2),bay+side*3.60f+Vector3.up*3.3f,new Vector3(.08f,.16f,12f),rotation,trim,false);
            Box("Garage upper window " + (i+2),bay+side*3.61f+Vector3.up*3.62f,new Vector3(.08f,.35f,7f),rotation,door,false);
        }
        Vector3 startSide=Side(0), startForward=Vector3.ProjectOnPlane(Forward(0),Vector3.up).normalized;
        Quaternion startRotation=Quaternion.LookRotation(startForward,Vector3.up);Vector3 start=Point(0);
        Box("Start finish stripe",start+Vector3.up*.045f,new Vector3(11f,.02f,.6f),startRotation,marking,false);
        Box("Start gantry left",start+startSide*-9f+Vector3.up*2.5f,new Vector3(.3f,5f,.3f),startRotation,barrier,true);
        Box("Start gantry right",start+startSide*9f+Vector3.up*2.5f,new Vector3(.3f,5f,.3f),startRotation,barrier,true);
        Box("Start gantry beam",start+Vector3.up*5f,new Vector3(18f,.4f,.5f),startRotation,barrier,true);
    }
    private void Box(string name,Vector3 worldPosition,Vector3 size,Quaternion rotation,Material material,bool collision)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(transform,false);
        go.transform.SetPositionAndRotation(worldPosition,rotation);go.transform.localScale=size;go.GetComponent<Renderer>().sharedMaterial=material;
        if(!collision) { var c=go.GetComponent<Collider>(); if(Application.isPlaying) Destroy(c); else DestroyImmediate(c); }
    }
    private void MakeMesh(string name, Vector3[] vertices, Vector2[] uv, int[] triangles, Material mat, bool collision, bool splitWallNormals = false)
    {
        var go = new GameObject(name); go.transform.SetParent(transform, false);
        var mesh = new Mesh { name = "Neon Ridge " + name }; meshes.Add(mesh);
        mesh.vertices = vertices; mesh.uv = uv; mesh.triangles = triangles; mesh.RecalculateNormals(); mesh.RecalculateBounds();
        if (!splitWallNormals && triangles.Length > 0 && mat != null) mesh.RecalculateTangents();
        Mesh renderMesh = mesh;
        if (splitWallNormals)
        {
            // Wall triangles have a reversed copy for collision on either side.
            // Reusing the same vertices for both windings cancels their render
            // normals. Keep the collider mesh intact and split only its visual
            // front/back vertices, preserving every triangle and opening.
            if (triangles.Length % 12 != 0) throw new ArgumentException("Wall triangle groups must contain 12 indices", nameof(triangles));
            int count = vertices.Length;
            var visualVertices = new Vector3[count * 2]; var visualUv = new Vector2[uv.Length * 2];
            Array.Copy(vertices, 0, visualVertices, 0, count); Array.Copy(vertices, 0, visualVertices, count, count);
            Array.Copy(uv, 0, visualUv, 0, uv.Length); Array.Copy(uv, 0, visualUv, uv.Length, uv.Length);
            var visualTriangles = new int[triangles.Length];
            for (int i = 0; i < triangles.Length; i++)
                visualTriangles[i] = triangles[i] + (i % 12 >= 6 ? count : 0);
            renderMesh = new Mesh { name = "Neon Ridge " + name + " visual" }; meshes.Add(renderMesh);
            renderMesh.vertices = visualVertices; renderMesh.uv = visualUv; renderMesh.triangles = visualTriangles;
            renderMesh.RecalculateNormals(); renderMesh.RecalculateBounds();
        }
        go.AddComponent<MeshFilter>().sharedMesh = renderMesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        if (collision) go.AddComponent<MeshCollider>().sharedMesh = mesh;
    }
    private void OnDestroy()
    {
        foreach (var mesh in meshes) if (mesh != null) { if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); }
        foreach (var mat in materials) if (mat != null) { if (Application.isPlaying) Destroy(mat); else DestroyImmediate(mat); }
    }
}

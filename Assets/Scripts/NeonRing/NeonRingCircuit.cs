using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>A surveyed, continuous in-world circuit. Distances are metres; positive lateral is left.</summary>
public sealed class NeonRingCircuit : MonoBehaviour
{
    public const float RoadWidth = 13f;
    public const float ShoulderWidth = 14f;
    public const float AccessWidth = 10f;
    public const float PitStart = 0f, PitEnd = 1000f;
    private static Vector3[] points;
    private static Vector3[] access;
    private static float[] banks, corners;
    private static float length, spacing;
    private static readonly Dictionary<Vector2Int, List<int>> index = new Dictionary<Vector2Int, List<int>>();
    private readonly List<Mesh> meshes = new List<Mesh>();
    private readonly List<Material> materials = new List<Material>();
    public static float Length { get { EnsureSurvey(); return length; } }
    public static IReadOnlyList<Vector3> Centerline { get { EnsureSurvey(); return points; } }
    public static IReadOnlyList<Vector3> WorldPoints => Centerline;
    public static IReadOnlyList<Vector3> AccessLine { get { EnsureSurvey(); return access; } }
    public static IReadOnlyList<float> CornerDistances { get { EnsureSurvey(); return corners; } }
    public static Vector3 Entrance { get { EnsureSurvey(); return AccessAt(75f); } }
    public static Vector3 Spawn => Surface(120f, 23f) + Vector3.up * .8f;
    public static Quaternion SpawnRotation => Quaternion.LookRotation(Forward(120f), Vector3.up);
    public static Vector3 Start => Point(0f);
    public bool Built { get; private set; }

    private static float Smooth(float t) { t = Mathf.Clamp01(t); return t*t*t*(t*(t*6f-15f)+10f); }
    private static Vector2 Spline(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
    {
        float t2=t*t,t3=t2*t;
        return ((1f-t)*(1f-t)*(1f-t)*a+(3f*t3-6f*t2+4f)*b+(-3f*t3+3f*t2+3f*t+1f)*c+t3*d)/6f;
    }
    private static void EnsureSurvey()
    {
        if (points != null) return;
        // An original GP layout fitted between the existing, unchanged buildings.
        // The first four control spans form the long, truly straight pit straight.
        Vector2[] control = {
            new Vector2(4450,-4550),new Vector2(4450,-4250),new Vector2(4450,-3900),
            new Vector2(4450,-3550),new Vector2(4450,-3300),new Vector2(4400,-3130),
            new Vector2(4190,-3090),new Vector2(4180,-2900),new Vector2(4190,-2730),
            new Vector2(4230,-2500),new Vector2(4230,-2260),new Vector2(4300,-2100),
            new Vector2(4510,-2110),new Vector2(4690,-2230),new Vector2(4770,-2560),
            new Vector2(4760,-2810),new Vector2(4820,-3000),new Vector2(4690,-3080),
            new Vector2(4480,-3170),new Vector2(4500,-3400),new Vector2(4660,-3480),
            new Vector2(4540,-3700),new Vector2(4600,-3860),new Vector2(4810,-3950),
            new Vector2(4770,-4200),new Vector2(4840,-4410),new Vector2(4780,-4670),
            new Vector2(4590,-4790),new Vector2(4450,-4700)
        };
        const int subdivisions=256;
        int denseCount=control.Length*subdivisions;
        var dense=new Vector2[denseCount+1]; var cumulative=new float[denseCount+1];
        for(int i=0;i<denseCount;i++)
        {
            int n=i/subdivisions; float t=(i%subdivisions)/(float)subdivisions;
            dense[i]=Spline(control[(n+control.Length-1)%control.Length],control[n],control[(n+1)%control.Length],control[(n+2)%control.Length],t);
            if(i>0)cumulative[i]=cumulative[i-1]+Vector2.Distance(dense[i-1],dense[i]);
        }
        dense[denseCount]=dense[0]; cumulative[denseCount]=cumulative[denseCount-1]+Vector2.Distance(dense[denseCount-1],dense[0]);
        length=cumulative[denseCount]; int count=Mathf.CeilToInt(length/1.8f); spacing=length/count;
        points=new Vector3[count+1];banks=new float[count];
        int cursor=0;
        for(int i=0;i<count;i++)
        {
            float distance=i*spacing;
            while(cursor+1<denseCount && cumulative[cursor+1]<distance)cursor++;
            float t=Mathf.InverseLerp(cumulative[cursor],cumulative[cursor+1],distance);
            Vector2 p=Vector2.Lerp(dense[cursor],dense[cursor+1],t);
            float theta=distance/length*Mathf.PI*2f;
            // No short crests: only wavelengths of a full lap and half a lap.
            points[i]=new Vector3(p.x,8f+1.2f*Mathf.Cos(theta)+.5f*Mathf.Sin(2f*theta),p.y);
        }
        points[count]=points[0];
        for(int i=0;i<count;i++)
        {
            Vector3 a=points[(i+count-11)%count],b=points[i],c=points[(i+11)%count];
            Vector2 u=new Vector2(b.x-a.x,b.z-a.z),v=new Vector2(c.x-b.x,c.z-b.z);
            float curvature=2f*(u.x*v.y-u.y*v.x)/Mathf.Max(.001f,u.magnitude*v.magnitude*(u+v).magnitude);
            banks[i]=Mathf.Clamp(-curvature*2.3f,-Mathf.Tan(2f*Mathf.Deg2Rad),Mathf.Tan(2f*Mathf.Deg2Rad));
            var cell=new Vector2Int(Mathf.FloorToInt(b.x/100f),Mathf.FloorToInt(b.z/100f));
            if(!index.TryGetValue(cell,out var list)){list=new List<int>();index.Add(cell,list);}list.Add(i);
        }
        int[] cornerControl={5,6,10,11,12,13,16,18,19,20,21,22,23,24,25,26,27,28};
        corners=new float[cornerControl.Length];for(int i=0;i<corners.Length;i++)corners[i]=cumulative[cornerControl[i]*subdivisions];
        BuildAccessSurvey();
    }
    public static Vector3 Point(float distance)
    {
        EnsureSurvey(); float u=Mathf.Repeat(distance,length)/spacing;int i=Mathf.FloorToInt(u);
        return Vector3.Lerp(points[i],points[i+1],u-i);
    }
    public static Vector3 Forward(float distance)
    {
        Vector3 d=Point(distance+2f)-Point(distance-2f); return d.normalized;
    }
    public static Vector3 Side(float distance)
    {
        Vector3 f=Forward(distance); return new Vector3(-f.z,0f,f.x).normalized;
    }
    public static float Bank(float distance)
    {
        EnsureSurvey();float u=Mathf.Repeat(distance,length)/spacing;int i=Mathf.FloorToInt(u);
        return Mathf.Lerp(banks[i],banks[(i+1)%banks.Length],u-i);
    }
    public static float PitOffset(float distance)
    {
        float s=Mathf.Repeat(distance,Length);
        return s<=PitEnd ? 23f*Smooth(s/100f)*Smooth((PitEnd-s)/100f):0f;
    }
    public static float OuterWidth(float distance) => Mathf.Max(ShoulderWidth, PitOffset(distance)+4f);
    public static Vector3 PitPoint(float distance) => Surface(distance,PitOffset(distance));
    public static Vector3 Surface(float distance,float lateral)
    {
        Vector3 p=Point(distance)+Side(distance)*lateral;
        // Entire cross section is welded into one collision mesh, including the
        // 25 mm rounded curb crown. The edge and shoulder return to zero height.
        float a=Mathf.Abs(lateral);float curb=0f;
        if(a>6.5f && a<7.3f)
        {
            float station=Mathf.Repeat(distance,Length);
            float fade=Smooth((station-PitEnd)/100f)*Smooth((Length-station)/100f);
            fade*=Smooth((Mathf.Abs(Bank(distance))-.003f)/.006f);
            curb=.025f*fade*Mathf.Sin(Mathf.PI*(a-6.5f)/.8f)*Mathf.Sin(Mathf.PI*(a-6.5f)/.8f);
        }
        p.y+=Mathf.Clamp(lateral,-7.3f,7.3f)*Bank(distance)+curb;
        return p;
    }
    public static float NearestStation(Vector3 position){Nearest(position,out float station,out _);return station;}
    public static float NearestDistance(Vector3 position){Nearest(position,out float station,out _);return Mathf.Sqrt(HorizontalSquared(position-Point(station)));}
    public static void Nearest(Vector3 position,out float distance,out float lateral)
    {
        EnsureSurvey();int count=points.Length-1;float best=float.PositiveInfinity;distance=0f;
        var cell=new Vector2Int(Mathf.FloorToInt(position.x/100f),Mathf.FloorToInt(position.z/100f));
        bool exact=false;
        // Expand only as far as necessary. This remains exact even in the
        // infield, without rescanning thousands of segments for each terrain
        // vertex. Road-adjacent queries finish in the first 3x3 cells.
        for(int radius=1;radius<=8;radius++)
        {
            for(int x=-radius;x<=radius;x++)for(int z=-radius;z<=radius;z++)
            {
                if(radius>1 && Mathf.Abs(x)<radius && Mathf.Abs(z)<radius)continue;
                if(index.TryGetValue(cell+new Vector2Int(x,z),out var list))
                    foreach(int i in list)Consider(position,i,ref best,ref distance);
            }
            float boundary=Mathf.Min(Mathf.Min(position.x-(cell.x-radius)*100f,(cell.x+radius+1)*100f-position.x),
                Mathf.Min(position.z-(cell.y-radius)*100f,(cell.y+radius+1)*100f-position.z))-2f;
            if(best<=boundary*boundary){exact=true;break;}
        }
        if(!exact)for(int i=0;i<count;i++)Consider(position,i,ref best,ref distance);
        lateral=Vector3.Dot(position-Point(distance),Side(distance));
    }
    private static void Consider(Vector3 p,int i,ref float best,ref float distance)
    {
        Vector3 a=points[i],d=points[i+1]-a;d.y=0;Vector3 v=p-a;v.y=0;
        float t=Mathf.Clamp01(Vector3.Dot(v,d)/Mathf.Max(.001f,d.sqrMagnitude));float sq=(v-d*t).sqrMagnitude;
        if(sq<best){best=sq;distance=(i+t)*spacing;}
    }
    private static float HorizontalSquared(Vector3 p)=>p.x*p.x+p.z*p.z;
    private static void BuildAccessSurvey()
    {
        // Quintic Bezier approach preserves the original x=4000 road and
        // reaches the pit at exactly its existing surface height and tangent.
        Vector3 start=new Vector3(4000,.025f,-4650),end=Surface(100f,23f);
        Vector3[] control={start,start+Vector3.right*130f,new Vector3(4300,0,-4650),new Vector3(end.x,0,end.z-230f),end-Vector3.forward*100f,end};
        const int count=320;access=new Vector3[count+1];
        for(int i=0;i<=count;i++)
        {
            float t=i/(float)count,u=1f-t;
            Vector3 p=control[0]*(u*u*u*u*u)+control[1]*(5*u*u*u*u*t)+control[2]*(10*u*u*u*t*t)+control[3]*(10*u*u*t*t*t)+control[4]*(5*u*t*t*t*t)+control[5]*(t*t*t*t*t);
            p.y=Mathf.Lerp(start.y,end.y,Smooth(t));access[i]=p;
        }
        access[count]=end;
    }
    private static Vector3 AccessAt(float distance)
    {
        for(int i=0;i<access.Length-1;i++){float d=Vector3.Distance(access[i],access[i+1]);if(distance<=d)return Vector3.Lerp(access[i],access[i+1],distance/d);distance-=d;}return access[access.Length-1];
    }
    public void Build(Material asphalt)
    {
        if(Built)return;EnsureSurvey();Built=true;
        Material road=CreateRoadMaterial(asphalt);
        Material white=NeonCircuitSurface.White;
        Material red=NeonCircuitSurface.Red;
        var physicalVertices=new List<Vector3>();var physicalTriangles=new List<int>();
        // Both curb crowns are sampled. A separate fixed 14 m column followed
        // by OuterWidth (also 14 m outside the pit) created zero-area faces.
        int count=points.Length-1;const int columns=8;
        for(int i=0;i<count;i++) for(int c=0;c<columns;c++)physicalVertices.Add(Surface(i*spacing,Lateral(c,i*spacing)));
        for(int i=0;i<count;i++)for(int c=0;c<columns-1;c++)
        {
            int a=i*columns+c,b=((i+1)%count)*columns+c;
            Quad(physicalTriangles,a,a+1,b,b+1);
        }
        var mesh=new Mesh{name="Ring welded road, curb and pit collision",indexFormat=IndexFormat.UInt32};
        mesh.SetVertices(physicalVertices);mesh.SetTriangles(physicalTriangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();meshes.Add(mesh);
        var collision=new GameObject("Continuous Ring road collider");collision.transform.SetParent(transform,false);
        collision.AddComponent<MeshCollider>().sharedMesh=mesh;
        Vector3[] continuousNormals=mesh.normals;
        for(int start=0;start<count;start+=128)
        {
            int rows=Mathf.Min(128,count-start);var v=new List<Vector3>();var uv=new List<Vector2>();var normals=new List<Vector3>();
            var asphaltTriangles=new List<int>();var whiteTriangles=new List<int>();var redTriangles=new List<int>();
            for(int r=0;r<=rows;r++)for(int c=0;c<columns;c++)
            {float s=(start+r)*spacing;float lateral=Lateral(c,s);v.Add(Surface(s,lateral));uv.Add(new Vector2(lateral*.25f,s*.25f));normals.Add(continuousNormals[((start+r)%count)*columns+c]);}
            for(int r=0;r<rows;r++)for(int c=0;c<columns-1;c++)
            {
                float s=(start+r)*spacing;bool curb=(c==1||c==2||c==4||c==5)&&s>PitEnd&&Mathf.Abs(Bank(s))>.0035f;
                var tris=curb?((Mathf.FloorToInt(s/4f)%2==0)?whiteTriangles:redTriangles):asphaltTriangles;
                int a=r*columns+c,b=(r+1)*columns+c;Quad(tris,a,a+1,b,b+1);
            }
            MakeRenderMesh("Ring surface sector "+(start/128),v,uv,new[]{asphaltTriangles,whiteTriangles,redTriangles},new[]{road,white,red},normals);
            BuildEdgeLines(start,rows,white);
        }
        BuildAccessMesh(road,white);BuildStartMarkings(white);
    }
    private static float Lateral(int column,float s)
    {
        switch(column){case 0:return -14f;case 1:return -7.3f;case 2:return -6.9f;case 3:return -6.5f;case 4:return 6.5f;case 5:return 6.9f;case 6:return 7.3f;default:return OuterWidth(s);}
    }
    private void BuildEdgeLines(int start,int rows,Material white)
    {
        var v=new List<Vector3>();var uv=new List<Vector2>();var t=new List<int>();
        for(int side=-1;side<=1;side+=2)
        {
            int offset=v.Count;
            for(int i=0;i<=rows;i++){float s=(start+i)*spacing;v.Add(Surface(s,side*6.25f)+Vector3.up*.008f);v.Add(Surface(s,side*6.40f)+Vector3.up*.008f);uv.Add(Vector2.zero);uv.Add(Vector2.one);}
            for(int i=0;i<rows;i++){int a=offset+i*2; if(side>0)Quad(t,a,a+1,a+2,a+3);else Quad(t,a+1,a,a+3,a+2);}
        }
        MakeRenderMesh("Ring continuous edge paint "+start,v,uv,new[]{t},new[]{white});
    }
    private void BuildAccessMesh(Material road,Material white)
    {
        var v=new List<Vector3>();var uv=new List<Vector2>();var t=new List<int>();float distance=0;
        for(int i=0;i<access.Length;i++)
        {
            Vector3 forward=(access[Mathf.Min(i+1,access.Length-1)]-access[Mathf.Max(0,i-1)]).normalized;
            Vector3 side=new Vector3(-forward.z,0,forward.x).normalized;
            if(i>0)distance+=Vector3.Distance(access[i-1],access[i]);
            float halfWidth=5f-Smooth((i/(float)(access.Length-1)-.8f)/.2f);
            v.Add(access[i]-side*halfWidth);v.Add(access[i]+side*halfWidth);uv.Add(new Vector2(0,distance*.25f));uv.Add(new Vector2(2.5f,distance*.25f));
            if(i<access.Length-1)Quad(t,i*2,i*2+1,i*2+2,i*2+3);
        }
        var obj=MakeRenderMesh("Ring access road",v,uv,new[]{t},new[]{road});
        obj.AddComponent<MeshCollider>().sharedMesh=obj.GetComponent<MeshFilter>().sharedMesh;
    }
    private void BuildStartMarkings(Material white)
    {
        var v=new List<Vector3>();var uv=new List<Vector2>();var t=new List<int>();
        for(int z=0;z<2;z++)for(int x=0;x<16;x++)
        {
            if((z+x)%2!=0)continue;float a=-6.4f+x*.8f;int n=v.Count;
            v.Add(Surface(z*.8f,a)+Vector3.up*.012f);v.Add(Surface(z*.8f,a+.8f)+Vector3.up*.012f);
            v.Add(Surface((z+1)*.8f,a)+Vector3.up*.012f);v.Add(Surface((z+1)*.8f,a+.8f)+Vector3.up*.012f);
            uv.Add(Vector2.zero);uv.Add(Vector2.right);uv.Add(Vector2.up);uv.Add(Vector2.one);Quad(t,n,n+1,n+2,n+3);
        }
        for(int grid=0;grid<20;grid++)
        {
            float s=Length-25f-grid*8f;float side=(grid%2==0?-1f:1f);float lateral=side*3.3f;int n=v.Count;
            v.Add(Surface(s,lateral-1.15f)+Vector3.up*.012f);v.Add(Surface(s,lateral+1.15f)+Vector3.up*.012f);
            v.Add(Surface(s+.13f,lateral-1.15f)+Vector3.up*.012f);v.Add(Surface(s+.13f,lateral+1.15f)+Vector3.up*.012f);
            uv.Add(Vector2.zero);uv.Add(Vector2.right);uv.Add(Vector2.up);uv.Add(Vector2.one);Quad(t,n,n+1,n+2,n+3);
        }
        MakeRenderMesh("Ring chequered start and starting grid",v,uv,new[]{t},new[]{white});
    }
    private static void Quad(List<int> t,int a,int b,int c,int d){t.Add(a);t.Add(b);t.Add(c);t.Add(b);t.Add(d);t.Add(c);}
    private GameObject MakeRenderMesh(string name,List<Vector3> v,List<Vector2> uv,List<int>[] triangles,Material[] mats,List<Vector3> normals=null)
    {
        var mesh=new Mesh{name=name,indexFormat=v.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};meshes.Add(mesh);
        mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.subMeshCount=triangles.Length;
        for(int i=0;i<triangles.Length;i++)mesh.SetTriangles(triangles[i],i);if(normals!=null)mesh.SetNormals(normals);else mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
        var obj=new GameObject(name);obj.transform.SetParent(transform,false);obj.AddComponent<MeshFilter>().sharedMesh=mesh;
        obj.AddComponent<MeshRenderer>().sharedMaterials=mats;return obj;
    }
    private Material CreateRoadMaterial(Material fallback)
    {
        // The same world-projected PBR asset as the streets: mesh UVs must not
        // change the aggregate scale on banking, sector joins or the pit lane.
        // This is a borrowed shared asset; never add it to owned materials.
        return NeonCircuitSurface.Asphalt;
    }
    private Material MakeMaterial(string name,Color color)
    {
        var m=new Material(Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard")){name=name};materials.Add(m);
        if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",color);if(m.HasProperty("_Color"))m.SetColor("_Color",color);
        if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",.24f);return m;
    }
    private void OnDestroy(){foreach(var mesh in meshes)Release(mesh);foreach(var material in materials)Release(material);}
    private static void Release(UnityEngine.Object obj){if(obj==null)return;if(Application.isPlaying)Destroy(obj);else DestroyImmediate(obj);}
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Measured private POI access ribbons. Shared points also feed GPS
/// and AI; these are driveways, never deviations of an authored public road.</summary>
public static class NeonExactPrivateAccess
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void First()=>Loaded(SceneManager.GetActiveScene(),LoadSceneMode.Single);
    static void Loaded(Scene scene,LoadSceneMode mode)
    {
        if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity"||!NeonExactPoiLayout.Enabled)return;
        foreach(var root in scene.GetRootGameObjects())if(root.name=="Exact POI private access")return;
        var owner=new GameObject("Exact POI private access");SceneManager.MoveGameObjectToScene(owner,scene);Build(owner.transform);
    }
    public static void Build(Transform owner)
    {
        BuildRibbon(owner,"Home private access",NeonExactPoiLayout.HomeAccessPoints,8f);
        BuildRibbon(owner,"Workshop private access",NeonExactPoiLayout.WorkshopAccessPoints,9f);
        BuildRibbon(owner,"Fontanelles private access",NeonExactPoiLayout.FontanellesAccessPoints,8f);
        BuildRibbon(owner,"Meditation private access",NeonExactPoiLayout.MeditationAccessPoints,7.8f);
    }
    static void BuildRibbon(Transform owner,string name,IReadOnlyList<Vector3> points,float width)
    {
        var vertices=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();
        Vector3 origin=points[0];
        foreach(var face in RibbonFaces(points,width))
        {
            int start=vertices.Count;foreach(var p in face){vertices.Add(p-origin);uv.Add(new Vector2(p.x/6f,p.z/6f));}
            for(int k=1;k+1<face.Length;k++)
            {
                float up=Vector3.Cross(face[k]-face[0],face[k+1]-face[0]).y;
                if(Mathf.Abs(up)<.000001f)continue;
                triangles.Add(start);triangles.Add(start+(up>0?k:k+1));triangles.Add(start+(up>0?k+1:k));
            }
        }
        var mesh=new Mesh{name=name};mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
        var road=new GameObject(name);road.transform.SetParent(owner,false);road.transform.position=origin;
        road.AddComponent<MeshFilter>().sharedMesh=mesh;road.AddComponent<MeshRenderer>().sharedMaterial=NeonRoadSurface.Shared;
        road.AddComponent<MeshCollider>().sharedMesh=mesh;road.AddComponent<NeonExpansionSurface>().AccessibleDriveway=true;
        road.AddComponent<OpenWorldGeneratedMesh>().mesh=mesh;
    }
    public static void AppendMapTriangles(List<Vector2> output)
    {
        void Add(IReadOnlyList<Vector3> points,float width)
        {
            foreach(var face in RibbonFaces(points,width))for(int k=1;k+1<face.Length;k++)
            {output.Add(new Vector2(face[0].x,face[0].z));output.Add(new Vector2(face[k].x,face[k].z));output.Add(new Vector2(face[k+1].x,face[k+1].z));}
        }
        Add(NeonExactPoiLayout.HomeAccessPoints,8);Add(NeonExactPoiLayout.WorkshopAccessPoints,9);
        Add(NeonExactPoiLayout.FontanellesAccessPoints,8);Add(NeonExactPoiLayout.MeditationAccessPoints,7.8f);
    }
    static IEnumerable<Vector3[]> RibbonFaces(IReadOnlyList<Vector3> points,float width)
    {
        var sampled=new List<Vector3>{points[0]};
        for(int i=1;i<points.Count;i++)
        {
            int steps=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(points[i-1],points[i])/3f));
            for(int k=1;k<=steps;k++)sampled.Add(k==steps?points[i]:Vector3.Lerp(points[i-1],points[i],k/(float)steps));
        }
        var right=new Vector3[sampled.Count];
        for(int i=0;i<sampled.Count;i++)
        {
            Vector3 before=sampled[i]-sampled[Mathf.Max(0,i-1)],after=sampled[Mathf.Min(sampled.Count-1,i+1)]-sampled[i];
            if(before.sqrMagnitude<.000001f)before=after;if(after.sqrMagnitude<.000001f)after=before;
            before.y=0;after.y=0;before.Normalize();after.Normalize();
            Vector3 n=NeonEuropeanRoadNetwork.Right(before+after);
            float miter=Mathf.Min(2f,1f/Mathf.Max(.5f,Vector3.Dot(n,NeonEuropeanRoadNetwork.Right(after))));
            right[i]=n*(width*.5f*miter);
        }
        for(int i=1;i<sampled.Count;i++)
        {
            Vector3[] corners={sampled[i-1]-right[i-1],sampled[i]-right[i],sampled[i]+right[i],sampled[i-1]+right[i-1]};
            foreach(var face in NeonExactRoadWorld.ClipPrivateAccess(corners))
                yield return face;
        }
    }
}

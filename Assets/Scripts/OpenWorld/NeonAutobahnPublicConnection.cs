using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Completes only the public metre between the actual workshop apron and existing road.
/// An already connected street surface is retained. Private objects are never modified.</summary>
public sealed class NeonAutobahnPublicConnection : MonoBehaviour
{
    const string Name="Motorway public workshop connection";
    Transform checkedRoad;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(SceneManager.GetActiveScene().path=="Assets/OpenWorld/NeonDistrictOpenWorld.unity"&&Object.FindAnyObjectByType<NeonAutobahnPublicConnection>()==null)
            new GameObject("Autobahn public access survey").AddComponent<NeonAutobahnPublicConnection>();
    }
    void Update()
    {
        // Accepted exact roads use the relocated private access geometry and
        // its native map anchor, rather than the old x=0 apron completion.
        if(NeonExactPoiLayout.Enabled)return;
        var road=GameObject.Find("Roads 4,4");if(road==null||road.transform==checkedRoad)return;
        var workshop=Object.FindAnyObjectByType<NeonTuningWorkshop>();if(workshop==null)return;
        BoxCollider apron=null;foreach(var c in workshop.GetComponentsInChildren<BoxCollider>())if(c.name=="Driveway apron"){apron=c;break;}
        if(apron==null)return;var world=Object.FindAnyObjectByType<NeonWorldStreamer>();if(world==null||world.roadMaterial==null)return;
        if(Ensure(road.transform,apron,world.roadMaterial))checkedRoad=road.transform;
    }
    static bool Surface(Vector3 p)
    {
        foreach(var h in Physics.RaycastAll(p+Vector3.up*.3f,Vector3.down,.5f))
            if(h.collider.attachedRigidbody==null&&!h.collider.isTrigger&&h.normal.y>.95f&&Mathf.Abs(h.point.y-p.y)<.012f)return true;
        return false;
    }
    public static bool Ensure(Transform road,BoxCollider apron,Material material)
    {
        Bounds b=apron.bounds;float inside=b.max.x,outside=-NeonOpenWorldRoads.RoadWidth*.5f;
        if(Mathf.Abs(inside+8f)>.025f||Mathf.Abs(b.center.z+75f)>.025f||outside-inside<.1f||outside-inside>2f)return false;
        bool connected=true;
        foreach(float t in new[]{.1f,.5f,.9f})foreach(float z in new[]{b.min.z+.1f,b.center.z,b.max.z-.1f})
            connected&=Surface(new Vector3(Mathf.Lerp(inside,outside,t),Mathf.Lerp(b.max.y,NeonOpenWorldRoads.RoadHeight,t),z));
        if(connected)return true;
        if(road.Find(Name)!=null)return false;
        // Validate the public road at both sides before adding any geometry.
        foreach(float z in new[]{b.min.z+.1f,b.center.z,b.max.z-.1f})
            if(!Surface(new Vector3(outside+.2f,NeonOpenWorldRoads.RoadHeight,z)))return false;
        Vector3 origin=road.position;float y=NeonOpenWorldRoads.RoadHeight;
        var mesh=new Mesh{name=Name};mesh.vertices=new[]{new Vector3(inside,b.max.y,b.min.z)-origin,new Vector3(outside,y,b.min.z)-origin,new Vector3(inside,b.max.y,b.max.z)-origin,new Vector3(outside,y,b.max.z)-origin};
        mesh.uv=new[]{new Vector2(inside/3,b.min.z/3),new Vector2(outside/3,b.min.z/3),new Vector2(inside/3,b.max.z/3),new Vector2(outside/3,b.max.z/3)};
        mesh.triangles=new[]{0,2,1,1,2,3};mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
        var go=new GameObject(Name);go.transform.SetParent(road,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=material;go.AddComponent<MeshCollider>().sharedMesh=mesh;go.AddComponent<NeonPhase5A3HighwayOwner>().Own(mesh);
        Physics.SyncTransforms();Debug.Log("AUTOBAHN PUBLIC CONNECTION: actual apron edge="+inside+" height="+b.max.y+" to public road="+outside+" height="+y+"; private geometry retained");return true;
    }
}

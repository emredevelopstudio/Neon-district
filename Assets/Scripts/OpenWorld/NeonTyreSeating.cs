using System.Collections.Generic;
using UnityEngine;

// Positions exterior display geometry against the visible support plane. Neither
// the chassis transform nor any wheel collider participates in the adjustment.
public sealed class NeonTyreSeating : MonoBehaviour
{
    readonly Vector3[][] tread=new Vector3[4][];
    readonly float[] lift=new float[4];
    readonly Vector3[] applied=new Vector3[4];
    readonly Vector3[] originalPivots=new Vector3[4];
    readonly RaycastHit[] hits=new RaycastHit[32];
    Transform[] hubs;
    Rigidbody chassis;
    PrototypeCarController vehicle;
    Vector3 bodyOffset,originalBody;
    Transform[] parked;
    readonly Vector3[][] parkedFeet=new Vector3[2][];
    static readonly Dictionary<Mesh,Vector3[]> cornerCache=new();
    readonly Vector3[] targets=new Vector3[4];
    readonly RaycastHit[] clubSupport=new RaycastHit[4];
    Transform contact;
    Vector3 authoredShadow;
    Vector3[] authored;
    float nextCheck;
    bool wasDay;
    Transform[] clubWheels;
    Vector3 clubPosition;
    Quaternion clubRotation;

    public static NeonTyreSeating Bind(Transform holder,Transform[] rolling,PrototypeCarController vehicle)
    {
        var seat=holder.gameObject.AddComponent<NeonTyreSeating>();
        seat.hubs=rolling;seat.vehicle=vehicle;seat.chassis=vehicle.GetComponent<Rigidbody>();
        for(int i=0;i<4;i++)seat.tread[i]=ReadTread(rolling[i]);
        return seat;
    }
    // Split wheels can have vertices belonging to the entire car in the
    // source buffer. Only the indexed tyre triangles belong to this corner.
    static Vector3[] ReadTread(Transform wheel)
    {
        var points=new List<Vector3>();
        foreach(var f in wheel.GetComponentsInChildren<MeshFilter>())
        {
            var mesh=f.sharedMesh;
            if(!mesh || !mesh.isReadable)continue;
            var vertices=mesh.vertices;
            var matrix=wheel.worldToLocalMatrix*f.transform.localToWorldMatrix;
            foreach(int i in new HashSet<int>(mesh.triangles))points.Add(matrix.MultiplyPoint3x4(vertices[i]));
        }
        if(points.Count==0)return System.Array.Empty<Vector3>();
        // Support points on both tyre shoulders retain the cambered contact on slopes.
        var outline=new HashSet<Vector3>();
        for(int i=0;i<96;i++)
        for(int side=-1;side<=1;side+=2)
        {
            float a=i*(Mathf.PI*2/96);
            var direction=new Vector3(.16f*side,Mathf.Cos(a),Mathf.Sin(a));
            float best=float.NegativeInfinity;Vector3 point=default;
            foreach(var v in points){float d=Vector3.Dot(v,direction);if(d>best){best=d;point=v;}}
            outline.Add(point);
        }
        var result=new Vector3[outline.Count];outline.CopyTo(result);return result;
    }
    public void RestoreRig()
    {
        if(bodyOffset.sqrMagnitude>0)
        {
            var current=transform.localPosition;
            transform.localPosition=current.Equals(originalBody+bodyOffset)?originalBody:current-bodyOffset;
            bodyOffset=Vector3.zero;
        }
        for(int i=0;i<4;i++)if(applied[i].sqrMagnitude>0 && hubs[i] && hubs[i].parent)
        {
            var pivot=hubs[i].parent;
            var current=pivot.localPosition;
            pivot.localPosition=current.Equals(originalPivots[i]+applied[i])?originalPivots[i]:current-applied[i];
            applied[i]=Vector3.zero;
        }
    }
    bool StaticFloor(Vector3 origin,out RaycastHit floor)
    {
        int count=Physics.RaycastNonAlloc(origin+Vector3.up*.56f,Vector3.down,hits,1.8f,~0,QueryTriggerInteraction.Ignore);
        float best=float.PositiveInfinity;floor=default;
        for(int i=0;i<count;i++)
        {
            var h=hits[i];
            if(h.collider.attachedRigidbody || h.normal.y<.72f || h.distance>=best)continue;
            floor=h;best=h.distance;
        }
        return best<float.PositiveInfinity;
    }
    public void SeatRig()
    {
        if(NeonCityLighting.NightActive || !chassis)return;
        float mean=0;
        for(int i=0;i<4;i++)
        {
            if(tread[i].Length==0)return;
            Vector3 point,normal;
            if(chassis.isKinematic)
            {
                if(!StaticFloor(hubs[i].position,out var floor))return;
                point=floor.point;normal=floor.normal;
            }
            else
            {
                // Read the existing simulation contact, including on banked roads.
                // Leave the authored suspension pose in charge while airborne.
                if(!vehicle.wheels[i].collider.GetGroundHit(out var hit) || hit.normal.y<.72f)return;
                point=hit.point;normal=hit.normal;
            }
            var matrix=hubs[i].localToWorldMatrix;
            float support=float.PositiveInfinity;
            foreach(var v in tread[i])support=Mathf.Min(support,Vector3.Dot(matrix.MultiplyPoint3x4(v)-point,normal));
            lift[i]=-support/normal.y;
            if(Mathf.Abs(lift[i])>.46f)return;
            mean+=lift[i]*.25f;
        }
        bodyOffset=transform.parent.InverseTransformVector(Vector3.up*mean);
        originalBody=transform.localPosition;
        transform.localPosition=originalBody+bodyOffset;
        for(int i=0;i<4;i++)
        {
            var pivot=hubs[i].parent;
            applied[i]=pivot.parent.InverseTransformVector(Vector3.up*(lift[i]-mean));
            originalPivots[i]=pivot.localPosition;
            pivot.localPosition=originalPivots[i]+applied[i];
        }
    }
    public static void BindParked(Transform root,LOD[] lods,Mesh near,Mesh far,Transform shadow)
    {
        var seat=root.gameObject.AddComponent<NeonTyreSeating>();
        seat.parked=new[]{lods[0].renderers[0].transform,lods[1].renderers[0].transform};
        seat.authored=new[]{seat.parked[0].localPosition,seat.parked[1].localPosition};
        seat.parkedFeet[0]=DisplayFeet(near);seat.parkedFeet[1]=DisplayFeet(far);
        seat.contact=shadow;seat.authoredShadow=shadow.localPosition;
    }
    static Vector3[] DisplayFeet(Mesh mesh)
    {
        if(cornerCache.TryGetValue(mesh,out var feet))return feet;
        feet=new Vector3[4];for(int i=0;i<4;i++)feet[i].y=float.PositiveInfinity;
        var vertices=mesh.vertices;var b=mesh.bounds;
        foreach(int k in new HashSet<int>(mesh.triangles))
        {
            var pos=vertices[k];var v=pos-b.center;
            if(Mathf.Abs(v.x)<b.extents.x*.52f || Mathf.Abs(v.z)<b.extents.z*.25f)continue;
            int i=(v.x<0?0:1)+(v.z<0?0:2);
            if(pos.y<feet[i].y)feet[i]=pos;
        }
        cornerCache.Add(mesh,feet);return feet;
    }
    static Vector3 ContactNormal(Vector3[] p)=>Vector3.Cross(p[2]+p[3]-p[0]-p[1],p[1]+p[3]-p[0]-p[2]).normalized;
    float SeatDisplay(int lod)
    {
        var feet=parkedFeet[lod];
        var model=parked[lod];float height=0;
        for(int i=0;i<4;i++)
        {
            var point=transform.TransformPoint(authored[lod]+feet[i]);
            float y=NeonExactMapTerrain.SurfaceHeight(point.x,point.z)+.084f;
            if(StaticFloor(point,out var solid))y=Mathf.Max(y,solid.point.y);
            point.y=y;targets[i]=transform.InverseTransformPoint(point);height+=targets[i].y*.25f;
        }
        model.localRotation=Quaternion.FromToRotation(ContactNormal(feet),ContactNormal(targets));
        float lift=0;
        for(int i=0;i<4;i++)lift+=.25f*(targets[i].y-(model.localRotation*feet[i]).y);
        model.localPosition=new Vector3(authored[lod].x,lift,authored[lod].z);
        return height;
    }
    public static void BindClub(Transform model,string[] paths)
    {
        if(paths==null || paths.Length!=4)return;
        var wheels=System.Array.ConvertAll(paths,p=>model.Find(p));
        if(System.Array.Exists(wheels,w=>!w))return;
        var seat=model.gameObject.AddComponent<NeonTyreSeating>();
        seat.clubWheels=wheels;seat.clubPosition=model.localPosition;seat.clubRotation=model.localRotation;
        for(int i=0;i<4;i++)seat.tread[i]=ReadTread(wheels[i]);
    }
    void ClubPose(bool day)
    {
        transform.SetLocalPositionAndRotation(clubPosition,clubRotation);
        if(!day)return;
        Vector3 normal=Vector3.zero;
        for(int i=0;i<4;i++)
        {
            if(tread[i].Length==0 || !StaticFloor(clubWheels[i].position,out clubSupport[i]))return;
            normal+=clubSupport[i].normal;
        }
        transform.rotation=Quaternion.FromToRotation(transform.up,normal.normalized)*transform.rotation;
        float rise=0;
        for(int i=0;i<4;i++)
        {
            var plane=clubSupport[i];
            var world=clubWheels[i].localToWorldMatrix;
            float gap=float.PositiveInfinity;
            foreach(var v in tread[i])gap=Mathf.Min(gap,Vector3.Dot(world.MultiplyPoint3x4(v)-plane.point,plane.normal));
            rise-=.25f*gap/plane.normal.y;
        }
        transform.position+=Vector3.up*rise;
    }
    void LateUpdate()
    {
        bool day=!NeonCityLighting.NightActive;
        if(clubWheels!=null){
            if(day!=wasDay || day && Time.unscaledTime>=nextCheck){ClubPose(day);wasDay=day;nextCheck=Time.unscaledTime+2;}
            return;
        }
        if(parked==null)return;
        if(!day)
        {
            if(wasDay){for(int i=0;i<2;i++)parked[i].SetLocalPositionAndRotation(authored[i],Quaternion.identity);contact.localPosition=authoredShadow;}
            wasDay=false;return;
        }
        if(wasDay && Time.unscaledTime<nextCheck)return;
        nextCheck=Time.unscaledTime+1;wasDay=true;
        // All three street models were baked with the near tyre tangent at zero.
        // The placed car is 2 mm above its parking slab (86 vs 84 mm). Prefer a
        // higher solid surface when a stall overlaps a raised road or pavement.
        float slab=SeatDisplay(0);SeatDisplay(1);
        contact.localPosition=new Vector3(authoredShadow.x,slab+.0025f,authoredShadow.z);
    }
    void OnDisable()
    {
        if(clubWheels!=null && wasDay){ClubPose(false);wasDay=false;}
        if(hubs!=null)RestoreRig();
        if(parked==null || !contact)return;
        for(int i=0;i<2;i++)if(parked[i])parked[i].SetLocalPositionAndRotation(authored[i],Quaternion.identity);
        contact.localPosition=authoredShadow;wasDay=false;
    }
}

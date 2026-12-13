using System;
using System.Collections.Generic;
using UnityEngine;

// Preserves the supplied R34 surfaces: the export combines steering, rims,
// tyres and wipers into material meshes, so only complete welded islands move.
public sealed class SkylineRB26Visuals : MonoBehaviour
{
    sealed class Wheel { public WheelCollider collider; public Transform steer, roll; public NeonWheelVisualPose pose; }
    readonly List<Wheel> wheels = new List<Wheel>();
    readonly List<Mesh> meshes = new List<Mesh>();
    readonly Transform[] wipers = new Transform[2];
    readonly Transform[] needles = new Transform[2];
    PrototypeCarController car;
    Transform steering;
    float steeringAngle;
    internal NeonVehicleWeather.OriginalWiper[] WeatherWipers { get; private set; }
    public int ConnectedWheelCount => wheels.Count;
    public bool SteeringConnected => steering != null;
    public bool WipersConnected => wipers[0] != null && wipers[1] != null;
    public bool GaugesConnected => needles[0] != null && needles[1] != null;

    public void Configure(PrototypeCarController controller)
    {
        car=controller;
        if (car == null || car.wheels == null || car.wheels.Length != 4) return;
        BindLeather(); BindWipers();
        Debug.Log("Skyline original model: wheels="+ConnectedWheelCount+" steering="+SteeringConnected+" wipers="+WipersConnected);
    }

    MeshFilter Find(string name)
    {
        MeshFilter result=null;
        foreach(var f in GetComponentsInChildren<MeshFilter>()) if(f.name==name) { if(result!=null)return null; result=f; }
        return result;
    }
    sealed class ComponentData
    {
        public int[] root; public Vector3[] points; public Dictionary<int,Bounds> bounds;
    }
    ComponentData Components(MeshFilter f)
    {
        var mesh=f.sharedMesh; if(mesh==null||!mesh.isReadable||mesh.subMeshCount!=1)return null;
        var vertices=mesh.vertices; var triangles=mesh.GetTriangles(0); var parent=new int[vertices.Length];
        var points=new Vector3[vertices.Length]; var weld=new Dictionary<Vector3Int,int>();
        var matrix=transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
        for(int i=0;i<vertices.Length;i++)
        {
            parent[i]=i; points[i]=matrix.MultiplyPoint3x4(vertices[i]); var p=points[i];
            var k=new Vector3Int(Mathf.RoundToInt(p.x*10000),Mathf.RoundToInt(p.y*10000),Mathf.RoundToInt(p.z*10000));
            if(weld.TryGetValue(k,out int other))Union(parent,i,other);else weld.Add(k,i);
        }
        for(int i=0;i+2<triangles.Length;i+=3){Union(parent,triangles[i],triangles[i+1]);Union(parent,triangles[i],triangles[i+2]);}
        var boxes=new Dictionary<int,Bounds>();
        foreach(int i in triangles){int r=Root(parent,i);if(boxes.TryGetValue(r,out var b)){b.Encapsulate(points[i]);boxes[r]=b;}else boxes.Add(r,new Bounds(points[i],Vector3.zero));}
        for(int i=0;i<parent.Length;i++)parent[i]=Root(parent,i);
        return new ComponentData{root=parent,points=points,bounds=boxes};
    }
    static int Root(int[] p,int i){while(p[i]!=i){p[i]=p[p[i]];i=p[i];}return i;}
    static void Union(int[] p,int a,int b){a=Root(p,a);b=Root(p,b);if(a!=b)p[b]=a;}

    void BindLeather()
    {
        var f=Find("Main_Leather_0");if(f==null)return;var data=Components(f);if(data==null)return;
        // 0..3: front left/right and rear left/right. 4: steering wheel.
        var groups=new Dictionary<int,int>(); bool rim=false; int[] tyre=new int[4];
        foreach(var item in data.bounds)
        {
            var b=item.Value; var c=b.center; var s=b.size;
            if(c.x>.12f && c.x<.53f && c.y>-.12f && c.y<.30f && c.z>.20f && c.z<.40f &&
               b.min.x>.10f && b.max.x<.54f && b.min.y>-.13f && b.max.y<.31f && b.min.z>.20f && b.max.z<.40f)
            {groups[item.Key]=4;if(s.x>.32f&&s.y>.32f)rim=true;continue;}
            float axle=c.z>0?1.38f:-1.30f;
            if(Mathf.Abs(c.x)>.56f && Mathf.Abs(c.x)<.90f && Mathf.Abs(c.y+.38f)<.035f &&
               Mathf.Abs(c.z-axle)<.035f && s.x<.33f && s.y<.67f && s.z<.67f && s.y>.20f)
            {int index=(c.z>0?0:2)+(c.x>0?1:0);groups[item.Key]=index;if(s.y>.60f && s.z>.60f)tyre[index]++;}
        }
        bool all=true;foreach(int n in tyre)if(n==0)all=false;
        if(!all){Debug.LogWarning("Skyline tyres could not be isolated safely");return;}
        if(!rim)foreach(var key in new List<int>(groups.Keys))if(groups[key]==4)groups.Remove(key);
        var pivots=new Transform[5];
        for(int i=0;i<4;i++)
        {
            Vector3 p=new Vector3((i%2==0?-.725f:.725f),-.38f,i<2?1.38f:-1.30f);
            var steer=new GameObject("Skyline wheel steering "+i).transform;steer.SetParent(transform,false);steer.localPosition=p;
            var roll=new GameObject("Skyline wheel rolling "+i).transform;roll.SetParent(steer,false);pivots[i]=roll;
        }
        if(rim){steering=new GameObject("Skyline original steering wheel").transform;steering.SetParent(transform,false);steering.localPosition=new Vector3(.323f,.096f,.307f);pivots[4]=steering;}
        Split(f,data,groups,pivots);
        var remaining=new List<int>{0,1,2,3};
        for(int i=0;i<4;i++)
        {
            var wc=car.wheels[i]?.collider;if(wc==null)continue;
            var pos=transform.InverseTransformPoint(wc.transform.TransformPoint(wc.center));float best=float.PositiveInfinity;int match=-1;
            foreach(int n in remaining){Vector3 d=pivots[n].localPosition;d=pivots[n].parent.localPosition-pos;d.y=0;float dist=d.sqrMagnitude;if(dist<best){best=dist;match=n;}}
            if(match<0)continue;remaining.Remove(match);wheels.Add(new Wheel{collider=wc,steer=pivots[match].parent,roll=pivots[match]});
        }
    }
    void BindWipers()
    {
        var f=Find("Main_Plastic_0");if(f==null)return;var data=Components(f);if(data==null)return;
        var groups=new Dictionary<int,int>();int[] count=new int[2];int[] gaugeCount=new int[2];
        var bladeBounds = new Bounds[2];
        foreach(var item in data.bounds)
        {
            var b=item.Value;var c=b.center;var s=b.size;
            if(c.y>.20f&&c.y<.27f&&c.z>.84f&&c.z<.94f&&s.x>.54f&&s.x<.59f&&s.y<.075f&&s.z<.15f)
            {
                int side=c.x<0?0:1;
                groups[item.Key]=side;
                if (count[side]++ == 0) bladeBounds[side] = b;
                else bladeBounds[side].Encapsulate(b);
                continue;
            }
            // Small disconnected red needles and their hubs, not the
            // surrounding printed gauge texture.
            if(c.y>.105f && c.y<.155f && c.z>.52f && c.z<.55f && s.x<.05f && s.y<.04f && s.z<.02f)
            {
                int gauge = c.x>.23f && c.x<.27f ? 0 : c.x>.36f && c.x<.40f ? 1 : -1;
                if(gauge>=0){groups[item.Key]=3+gauge;gaugeCount[gauge]++;continue;}
            }
            // Buttons and centre pad belong to the original leather rim.
            if(steering!=null && b.min.x>.11f && b.max.x<.54f && b.min.y>-.13f && b.max.y<.31f && b.min.z>.20f && b.max.z<.40f)
                groups[item.Key]=2;
        }
        if(count[0]<2||count[1]<2){Debug.LogWarning("Skyline wiper islands unavailable");return;}
        WeatherWipers = new NeonVehicleWeather.OriginalWiper[2];
        // Both original blades point inwards from their outer mounting points.
        for(int i=0;i<2;i++)
        {
            wipers[i]=new GameObject("Skyline original wiper pivot "+i).transform;wipers[i].SetParent(transform,false);
            wipers[i].localPosition=i==0?new Vector3(-.67f,.22f,.87f):new Vector3(.53f,.23f,.90f);
            WeatherWipers[i] = new NeonVehicleWeather.OriginalWiper(wipers[i], bladeBounds[i], (i == 0 ? 1 : -1) * 102 * .72f, .27f);
        }
        for(int i=0;i<2;i++)
        {
            if(gaugeCount[i]<2)
            {
                foreach(var key in new List<int>(groups.Keys))if(groups[key]==i+3)groups.Remove(key);
                continue;
            }
            needles[i]=new GameObject(i==0?"Skyline original tachometer needle":"Skyline original speedometer needle").transform;
            needles[i].SetParent(transform,false);
            needles[i].localPosition=new Vector3(i==0?.259f:.388f,.144f,.539f);
        }
        Split(f,data,groups,new Transform[]{wipers[0],wipers[1],steering,needles[0],needles[1]});
    }
    void Split(MeshFilter f,ComponentData data,Dictionary<int,int> groups,Transform[] pivots)
    {
        var renderer=f.GetComponent<MeshRenderer>();if(renderer==null)return;
        var source=f.sharedMesh;var triangles=source.GetTriangles(0);var lists=new List<int>[pivots.Length+1];
        for(int i=0;i<lists.Length;i++)lists[i]=new List<int>();
        for(int i=0;i+2<triangles.Length;i+=3){int target=groups.TryGetValue(data.root[triangles[i]],out int group)?group+1:0;lists[target].Add(triangles[i]);lists[target].Add(triangles[i+1]);lists[target].Add(triangles[i+2]);}
        var fixedMesh=Instantiate(source);fixedMesh.name=source.name+" stationary";fixedMesh.SetTriangles(lists[0],0);fixedMesh.RecalculateBounds();meshes.Add(fixedMesh);f.sharedMesh=fixedMesh;
        for(int i=0;i<pivots.Length;i++)
        {
            if(pivots[i]==null||lists[i+1].Count==0)continue;
            var mesh=Instantiate(source);mesh.name=source.name+" moving "+i;mesh.SetTriangles(lists[i+1],0);mesh.RecalculateBounds();meshes.Add(mesh);
            var part=new GameObject("Original Skyline moving surface").transform;part.SetParent(f.transform.parent,false);
            part.localPosition=f.transform.localPosition;part.localRotation=f.transform.localRotation;part.localScale=f.transform.localScale;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;var r=part.gameObject.AddComponent<MeshRenderer>();r.sharedMaterials=renderer.sharedMaterials;r.shadowCastingMode=renderer.shadowCastingMode;r.receiveShadows=renderer.receiveShadows;part.SetParent(pivots[i],true);
        }
    }
    void LateUpdate()
    {
        foreach(var w in wheels){if(w.pose==null)w.pose=new NeonWheelVisualPose(w.collider,w.steer,w.roll);w.pose.Update();}
        if(steering!=null&&car!=null){steeringAngle=Mathf.Lerp(steeringAngle,car.SteeringAngle*14f,1f-Mathf.Exp(-20f*Time.deltaTime));steering.localRotation=Quaternion.AngleAxis(steeringAngle,new Vector3(0,.35f,-.94f).normalized);}
        if(car!=null)
        {
            // The tach needle is authored pointing at 1,000 rpm; speed is at zero.
            var axis=new Vector3(0,.45f,-.89f).normalized;
            if(needles[0]!=null)needles[0].localRotation=Quaternion.AngleAxis(Mathf.Clamp((car.EngineRpm-1000f)/9000f,-.12f,1f)*225f,axis);
            if(needles[1]!=null)needles[1].localRotation=Quaternion.AngleAxis(Mathf.Clamp01(car.SpeedKmh/220f)*225f,axis);
        }
    }
    void OnDestroy(){foreach(var m in meshes)if(m!=null)Destroy(m);}
}

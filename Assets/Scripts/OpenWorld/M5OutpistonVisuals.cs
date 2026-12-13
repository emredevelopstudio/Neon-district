using System.Collections.Generic;
using UnityEngine;

// Visual adapter for OUTPISTON's F90. All visible geometry belongs to the supplied model.
public sealed class M5OutpistonVisuals : MonoBehaviour
{
    sealed class Wheel { public WheelCollider collider; public Transform steer, roll; public NeonWheelVisualPose pose; }
    enum Kind { Front, Tail, LeftSignal, RightSignal, Reverse, CenterBrake }
    sealed class Lamp { public Material material; public Kind kind; public Renderer overlay; public Color originalBaseColor; public bool hasBaseColor; }
    readonly List<Material> materials=new List<Material>();
    readonly List<Mesh> meshes=new List<Mesh>();
    readonly List<Wheel> wheels=new List<Wheel>();
    readonly List<Lamp> lamps=new List<Lamp>();
    PrototypeCarController car; NeonVehicleLightingSystem lights; Transform steering;
    Quaternion steeringRest; float steerAngle; int lastState=-1;
    public int ConnectedWheelCount => wheels.Count;
    public bool SteeringConnected => steering!=null;
    public int LampCount => lamps.Count;

    public void ConfigureAppearance()
    {
        // Keep all four original wheel groups at their authored positions while
        // lowering only the body, cabin and lights to close the wheel-arch gap.
        var groups=new List<Transform>();
        foreach(var t in GetComponentsInChildren<Transform>(true))
            if(t.name.StartsWith("LOD_A_BRAKE_CALIPER_FRONT_LEFT_mm_misc") && t.GetComponentsInChildren<MeshRenderer>(true).Length==4)groups.Add(t);
        if(groups.Count==4 && transform.childCount>0)
        {
            var body=transform.GetChild(0);
            foreach(var group in groups)group.SetParent(transform,true);
            body.localPosition+=Vector3.down*.09f;
        }
        else Debug.LogWarning("M5 OUTPISTON body height not adjusted: wheel groups unavailable");
        var template=Resources.Load<Material>("NeonVillaOutlookGlass");
        if(template==null){Debug.LogWarning("M5 OUTPISTON transparent glass template missing");return;}
        Material windows=Glass(template,"M5 original window glass",new Color(.26f,.32f,.36f,.12f));
        Material lenses=Glass(template,"M5 original lamp glass",new Color(.8f,.85f,.9f,.10f));
        // Enlarged and gently sharpened copy of the source cockpit atlas.
        // It retains the original artwork and cannot invent missing details.
        var cockpitTexture=Resources.Load<Texture2D>("GarageVehicles/M5OutpistonCockpitEnhanced");
        Material cockpit=null;
        if(cockpitTexture!=null){cockpitTexture.filterMode=FilterMode.Trilinear;cockpitTexture.anisoLevel=8;cockpitTexture.mipMapBias=-.45f;}
        foreach(var r in GetComponentsInChildren<MeshRenderer>(true))
        {
            var mat=r.sharedMaterial;
            if(mat==null)continue;
            if(cockpitTexture!=null && mat.name.Equals("Vehicle_Exterior_mm_cab",System.StringComparison.Ordinal))
            {
                if(cockpit==null){cockpit=new Material(mat){name=mat.name+" enhanced original"};if(cockpit.HasProperty("baseColorTexture"))cockpit.SetTexture("baseColorTexture",cockpitTexture);else cockpit.mainTexture=cockpitTexture;materials.Add(cockpit);}
                r.sharedMaterial=cockpit;continue;
            }
            if(!mat.name.Equals("Vehicle_Exterior_mm_windows",System.StringComparison.Ordinal))continue;
            string n=r.transform.parent.name;
            r.sharedMaterial=n.Contains("LIGHT")||n.Contains("BOOT")?lenses:windows;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
    Material Glass(Material template,string name,Color color)
    {
        var m=new Material(template){name=name,renderQueue=3000};
        m.SetFloat("_Surface",1);m.SetFloat("_Blend",0);m.SetFloat("_SrcBlend",5);m.SetFloat("_DstBlend",10);m.SetFloat("_ZWrite",0);
        m.SetFloat("_Cull",0);m.SetFloat("_Metallic",0);m.SetFloat("_Smoothness",.7f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");m.SetOverrideTag("RenderType","Transparent");m.SetColor("_BaseColor",color);materials.Add(m);return m;
    }
    public void Configure(PrototypeCarController controller,NeonVehicleLightingSystem lightController)
    {
        car=controller;lights=lightController;if(car==null||car.wheels==null||car.wheels.Length!=4)return;
        var groups=new List<Transform>();
        foreach(var t in GetComponentsInChildren<Transform>(true))
            if(t.name.StartsWith("LOD_A_BRAKE_CALIPER_FRONT_LEFT_mm_misc") && t.GetComponentsInChildren<MeshRenderer>(true).Length==4)groups.Add(t);
        if(groups.Count!=4){Debug.LogWarning("M5 OUTPISTON four original wheel groups unavailable");return;}
        var assigned=new bool[4];
        foreach(var group in groups)
        {
            var renderers=group.GetComponentsInChildren<MeshRenderer>(true);Renderer tyre=null;
            foreach(var r in renderers)if(r.sharedMaterial!=null && r.sharedMaterial.name.Contains("mm_tyre"))tyre=r;
            if(tyre==null){Debug.LogWarning("M5 OUTPISTON original tyre missing");return;}
            int best=-1;float dist=float.PositiveInfinity;
            for(int i=0;i<4;i++)
            {
                if(car.wheels[i]?.collider==null||assigned[i])continue;
                var wc=car.wheels[i].collider;Vector3 delta=tyre.bounds.center-wc.transform.TransformPoint(wc.center);delta.y=0;
                if(delta.sqrMagnitude<dist){best=i;dist=delta.sqrMagnitude;}
            }
            if(best<0||dist>.3f*.3f){Debug.LogWarning("M5 OUTPISTON wheel does not match collider");return;}
            assigned[best]=true;
            var steer=new GameObject("M5 original wheel steer "+best).transform;steer.SetParent(transform,false);steer.position=tyre.bounds.center;
            var roll=new GameObject("M5 original wheel roll "+best).transform;roll.SetParent(steer,false);
            foreach(var r in renderers)
            {
                bool caliper=r.sharedMaterial!=null&&r.sharedMaterial.name.Contains("mm_misc");
                r.transform.SetParent(caliper?steer:roll,true);
            }
            wheels.Add(new Wheel{collider=car.wheels[best].collider,steer=steer,roll=roll});
        }
        foreach(var t in GetComponentsInChildren<Transform>(true))
            if(t.name.StartsWith("LOD_A_STEERING_WHEEL_mm_cab_")){steering=t;steeringRest=t.localRotation;break;}
        foreach(var r in GetComponentsInChildren<MeshRenderer>(true))
        {
            if(r.sharedMaterial==null||!r.sharedMaterial.name.Equals("Vehicle_Exterior_mm_lights",System.StringComparison.Ordinal))continue;
            string n=r.transform.parent.name;
            bool front=n.StartsWith("LOD_A_HEADLIGHT_LENS_");
            bool rear=n.StartsWith("LOD_A_BOOT_mm_lights")||n.StartsWith("LOD_A_BRAKES_mm_lights");
            bool left=n.StartsWith("LOD_A_MIRROR_LEFT_mm_lights");
            bool right=n.StartsWith("LOD_A_MIRROR_RIGHT_mm_lights");
            if(!front&&!rear&&!left&&!right)continue;
            var mat=new Material(r.sharedMaterial){name=r.sharedMaterial.name+" M5 controlled"};
            Texture tex=mat.HasProperty("baseColorTexture")?mat.GetTexture("baseColorTexture"):mat.mainTexture;
            if(tex!=null&&mat.HasProperty("emissiveTexture"))mat.SetTexture("emissiveTexture",tex);
            mat.EnableKeyword("_EMISSIVE");mat.EnableKeyword("_EMISSION");r.sharedMaterial=mat;materials.Add(mat);
            lamps.Add(new Lamp{material=mat,kind=front?Kind.Front:rear?(r.name=="Object_126"?Kind.CenterBrake:Kind.Tail):left?Kind.LeftSignal:Kind.RightSignal,hasBaseColor=mat.HasProperty("baseColorFactor"),originalBaseColor=mat.HasProperty("baseColorFactor")?mat.GetColor("baseColorFactor"):Color.white});
        }
        AddOriginalOuterTailSurfaces();
        AddOriginalSignalAndReverseSurfaces();
        ApplyLights();
    }
    // The exporter merged both outer rear lamps into a larger lights mesh.
    // Keep its original UVs and texture and select only rear lamp triangles.
    void AddOriginalOuterTailSurfaces()
    {
        MeshFilter source=null;
        foreach(var f in GetComponentsInChildren<MeshFilter>(true))
            if(f.name=="Object_68" && f.transform.parent.name.StartsWith("LOD_A_CHASSIS_mm_lights_")){source=f;break;}
        var original=source!=null?source.GetComponent<MeshRenderer>():null;
        if(original==null||original.sharedMaterial==null||source.sharedMesh==null||!source.sharedMesh.isReadable)return;
        var src=source.sharedMesh;var positions=src.vertices;var tris=src.GetTriangles(0);var chosen=new List<int>();
        var matrix=transform.worldToLocalMatrix*source.transform.localToWorldMatrix;
        for(int i=0;i+2<tris.Length;i+=3)
        {
            Vector3 p=matrix.MultiplyPoint3x4((positions[tris[i]]+positions[tris[i+1]]+positions[tris[i+2]])/3f);
            if(p.z> -1.98f || p.z< -2.48f || Mathf.Abs(p.x)<.43f || Mathf.Abs(p.x)>.92f || p.y<-.07f || p.y>.23f)continue;
            chosen.Add(tris[i]);chosen.Add(tris[i+1]);chosen.Add(tris[i+2]);
        }
        if(chosen.Count<6){Debug.LogWarning("M5 OUTPISTON original outer tail surfaces unavailable");return;}
        var mesh=Instantiate(src);mesh.name="M5 original outer tail surfaces";mesh.SetTriangles(chosen,0);mesh.RecalculateBounds();meshes.Add(mesh);
        var part=new GameObject(mesh.name).transform;part.SetParent(source.transform.parent,false);
        part.localPosition=source.transform.localPosition;part.localRotation=source.transform.localRotation;part.localScale=source.transform.localScale;
        part.position-=transform.forward*.002f;part.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
        var renderer=part.gameObject.AddComponent<MeshRenderer>();
        var mat=new Material(original.sharedMaterial){name="M5 original outer tail controlled"};
        Texture tex=mat.HasProperty("baseColorTexture")?mat.GetTexture("baseColorTexture"):mat.mainTexture;
        if(tex!=null&&mat.HasProperty("emissiveTexture"))mat.SetTexture("emissiveTexture",tex);
        mat.EnableKeyword("_EMISSIVE");mat.EnableKeyword("_EMISSION");renderer.sharedMaterial=mat;renderer.enabled=false;materials.Add(mat);
        lamps.Add(new Lamp{material=mat,kind=Kind.Tail,overlay=renderer});Debug.Log("M5 OUTPISTON outer tail original triangles "+chosen.Count/3);
    }
    void AddOriginalSignalAndReverseSurfaces()
    {
        foreach(var f in GetComponentsInChildren<MeshFilter>(true))
        {
            string n=f.transform.parent.name;
            if(f.name=="Object_68" && n.StartsWith("LOD_A_CHASSIS_mm_lights_"))
            { AddSection(f,Kind.LeftSignal);AddSection(f,Kind.RightSignal); }
            else if(f.name=="Object_35" && n.StartsWith("LOD_A_BOOT_mm_lights_"))
                AddSection(f,Kind.Reverse);
        }
    }
    void AddSection(MeshFilter source,Kind kind)
    {
        if(kind!=Kind.Reverse){AddSignalSection(source,kind);return;}
        var src=source.sharedMesh;if(src==null||!src.isReadable||src.subMeshCount!=1)return;
        var vertices=src.vertices;var uv=src.uv;var tris=src.GetTriangles(0);var chosen=new List<int>();
        if(kind==Kind.Reverse&&(uv==null||uv.Length!=vertices.Length))return;
        var matrix=transform.worldToLocalMatrix*source.transform.localToWorldMatrix;
        for(int i=0;i+2<tris.Length;i+=3)
        {
            int a=tris[i],b=tris[i+1],c=tris[i+2];
            Vector3 p=matrix.MultiplyPoint3x4((vertices[a]+vertices[b]+vertices[c])/3f);
            if(p.z> -1.98f || p.z< -2.48f)continue;
            bool match;
            if(kind==Kind.Reverse)
            {
                Vector2 t=(uv[a]+uv[b]+uv[c])/3f;
                match=Mathf.Abs(p.x)>.30f&&Mathf.Abs(p.x)<.55f&&t.x>.78f&&t.x<.86f&&
                    ((t.y>.26f&&t.y<.31f)||(t.y>.69f&&t.y<.74f));
            }
            else match=(kind==Kind.LeftSignal?p.x<-.43f:p.x>.43f)&&Mathf.Abs(p.x)<.92f&&p.y>.20f&&p.y<.27f;
            if(match){chosen.Add(a);chosen.Add(b);chosen.Add(c);}
        }
        if(chosen.Count<3){Debug.LogWarning("M5 OUTPISTON source section missing "+kind);return;}
        var shader=Shader.Find("Universal Render Pipeline/Unlit");if(shader==null)return;
        var mesh=Instantiate(src);mesh.name="M5 original "+kind+" surface";mesh.SetTriangles(chosen,0);mesh.RecalculateBounds();meshes.Add(mesh);
        var part=new GameObject(mesh.name).transform;part.SetParent(source.transform.parent,false);
        part.localPosition=source.transform.localPosition;part.localRotation=source.transform.localRotation;part.localScale=source.transform.localScale;
        part.position-=transform.forward*.004f;part.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
        var mat=new Material(shader){name=mesh.name+" material"};mat.SetFloat("_Cull",0);
        mat.SetColor("_BaseColor",kind==Kind.Reverse?Color.white:new Color(1f,.31f,.015f,1));
        var renderer=part.gameObject.AddComponent<MeshRenderer>();renderer.sharedMaterial=mat;renderer.enabled=false;
        materials.Add(mat);lamps.Add(new Lamp{material=mat,kind=kind,overlay=renderer});
        Debug.Log("M5 OUTPISTON original "+kind+" triangles "+chosen.Count/3);
    }
    void AddSignalSection(MeshFilter source,Kind kind)
    {
        var src=source.sharedMesh;if(src==null||!src.isReadable||src.subMeshCount!=1)return;
        var vertices=src.vertices;var tris=src.GetTriangles(0);var points=new List<Vector3>();
        var matrix=transform.worldToLocalMatrix*source.transform.localToWorldMatrix;
        float x0=kind==Kind.LeftSignal?-.83f:.48f,x1=kind==Kind.LeftSignal?-.48f:.83f;
        for(int i=0;i+2<tris.Length;i+=3)
        {
            var a=matrix.MultiplyPoint3x4(vertices[tris[i]]);var b=matrix.MultiplyPoint3x4(vertices[tris[i+1]]);var c=matrix.MultiplyPoint3x4(vertices[tris[i+2]]);
            if((a.z+b.z+c.z)/3f> -1.98f || (a.z+b.z+c.z)/3f< -2.48f)continue;
            var poly=new List<Vector3>{a,b,c};poly=Clip(poly,0,x0,true);poly=Clip(poly,0,x1,false);poly=Clip(poly,1,.11f,true);poly=Clip(poly,1,.135f,false);
            for(int k=1;k+1<poly.Count;k++){points.Add(poly[0]+Vector3.back*.004f);points.Add(poly[k]+Vector3.back*.004f);points.Add(poly[k+1]+Vector3.back*.004f);}
        }
        if(points.Count<3){Debug.LogWarning("M5 OUTPISTON source section missing "+kind);return;}
        var shader=Shader.Find("Universal Render Pipeline/Unlit");if(shader==null)return;
        var mesh=new Mesh{name="M5 original "+kind+" surface"};mesh.SetVertices(points);var indices=new int[points.Count];for(int i=0;i<indices.Length;i++)indices[i]=i;mesh.SetTriangles(indices,0);mesh.RecalculateNormals();mesh.RecalculateBounds();meshes.Add(mesh);
        var part=new GameObject(mesh.name).transform;part.SetParent(transform,false);part.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
        var mat=new Material(shader){name=mesh.name+" material"};mat.SetFloat("_Cull",0);mat.SetColor("_BaseColor",new Color(1f,.31f,.015f,1));
        var renderer=part.gameObject.AddComponent<MeshRenderer>();renderer.sharedMaterial=mat;renderer.enabled=false;materials.Add(mat);lamps.Add(new Lamp{material=mat,kind=kind,overlay=renderer});
        Debug.Log("M5 OUTPISTON original "+kind+" clipped triangles "+points.Count/3);
    }
    static List<Vector3> Clip(List<Vector3> input,int axis,float edge,bool greater)
    {
        var result=new List<Vector3>();if(input.Count==0)return result;Vector3 a=input[input.Count-1];float av=axis==0?a.x:a.y;bool ain=greater?av>=edge:av<=edge;
        foreach(var b in input){float bv=axis==0?b.x:b.y;bool bin=greater?bv>=edge:bv<=edge;if(ain!=bin){float den=bv-av;float t=Mathf.Abs(den)<.000001f?0f:(edge-av)/den;result.Add(Vector3.Lerp(a,b,t));}if(bin)result.Add(b);a=b;av=bv;ain=bin;}return result;
    }
    void LateUpdate()
    {
        foreach(var w in wheels){if(w.collider==null)continue;if(w.pose==null)w.pose=new NeonWheelVisualPose(w.collider,w.steer,w.roll,default,true);w.pose.Update();}
        if(steering!=null&&car!=null){steerAngle=Mathf.Lerp(steerAngle,car.SteeringAngle*14f,Time.deltaTime*12f);steering.localRotation=steeringRest*Quaternion.AngleAxis(-steerAngle,Vector3.forward);}
        ApplyLights();
    }
    void ApplyLights()
    {
        if(lights==null)return;
        bool blink=NeonVehicleLightProfile.BlinkOn;
        int state=(lights.DaytimeRunningLightsOn||lights.ParkingLightsOn?1:0)|(lights.HeadlightsOn?2:0)|(lights.PositionLightsOn?128:0)|(lights.HighBeamOn?4:0)|(lights.BrakeLightsOn?8:0)|
            (blink&&lights.LeftIndicatorOn?16:0)|(blink&&lights.RightIndicatorOn?32:0)|(lights.ReverseLightsOn?64:0);
        if(state==lastState)return;lastState=state;
        foreach(var lamp in lamps)
        {
            float power=lamp.kind==Kind.Front?((state&4)!=0?1.7f:(state&2)!=0?1.1f:(state&1)!=0?(lights.ParkingLightsOn?.16f:.45f):0):
                lamp.kind==Kind.Tail?((state&8)!=0?2.6f:(state&128)!=0?.8f:0):
                lamp.kind==Kind.CenterBrake?((state&8)!=0?2.4f:0):
                lamp.kind==Kind.LeftSignal?((state&16)!=0?1:0):lamp.kind==Kind.RightSignal?((state&32)!=0?1:0):((state&64)!=0?1:0);
            if(lamp.material.HasProperty("emissiveFactor"))lamp.material.SetColor("emissiveFactor",lamp.kind==Kind.LeftSignal||lamp.kind==Kind.RightSignal?new Color(power,power*.25f,0,1):lamp.kind==Kind.Front?new Color(power*.98f,power*.98f,power*.96f,1):lamp.kind==Kind.Tail?new Color(power,power*.012f,power*.005f,1):new Color(power,power,power,1));
            if(lamp.kind==Kind.Front&&lamp.hasBaseColor)lamp.material.SetColor("baseColorFactor",power>0?new Color(.96f,.98f,1f,lamp.originalBaseColor.a):lamp.originalBaseColor);
            if(lamp.overlay!=null)lamp.overlay.enabled=power>0;
        }
    }
    void OnDestroy(){foreach(var m in materials)if(m!=null)Destroy(m);foreach(var m in meshes)if(m!=null)Destroy(m);}
}

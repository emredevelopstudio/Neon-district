using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Batched imported W-beams, German signs, acoustic screens and existing CC0 planting.</summary>
public static class NeonAutobahn20Furniture
{
    static void Cube(Transform root,Vector3 origin,string name,Vector3 p,Vector3 size,Material m)
    {var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(root,false);go.transform.localPosition=p-origin;go.transform.localScale=size;go.GetComponent<Renderer>().sharedMaterial=m;if(Application.isPlaying)Object.Destroy(go.GetComponent<Collider>());else Object.DestroyImmediate(go.GetComponent<Collider>());}
    static void Label(Transform root,Vector3 origin,Vector3 p,int side,string text,NeonPhase5A3HighwayOwner owner)
    {
        var go=new GameObject("A7 direction label");go.transform.SetParent(root,false);go.transform.localPosition=p-origin;go.transform.localRotation=Quaternion.Euler(0,side<0?90:-90,0);
        var t=go.AddComponent<TextMesh>();t.text=text;t.anchor=TextAnchor.MiddleCenter;t.alignment=TextAlignment.Center;t.fontSize=64;t.characterSize=.16f;t.color=Color.white;go.AddComponent<NeonAutobahnDepthText>().Configure(t,owner);
    }
    public static void Build(Transform root,Vector3 origin,float start,float end,NeonPhase5A3HighwayOwner owner)
    {
        IEnumerator work=BuildIncremental(root,origin,start,end,owner);
        try{while(work.MoveNext()){}}
        finally{(work as System.IDisposable)?.Dispose();}
    }
    public static IEnumerator BuildIncremental(Transform root,Vector3 origin,float start,float end,NeonPhase5A3HighwayOwner owner)
    {
        var beam=Resources.Load<Mesh>("NeonAutobahn20/WBeam");var steel=Resources.Load<Material>("NeonAutobahn20/Steel");var blue=Resources.Load<Material>("NeonAutobahn20/SignBlue");var screen=Resources.Load<Material>("NeonAutobahn20/NoiseBarrier");
        if(beam==null||steel==null)yield break;
        yield return "Motorway imported furniture resources";
        for(float from=start;from<end;)
        {
            float to=Mathf.Min(end,(Mathf.Floor(from/125f)+1f)*125f);
            var combine=new List<CombineInstance>();
            // Match the collision deck's cuts, including its partial terminal
            // pieces. Rounding the first beam up left gaps at 125 m sections.
            for(float a=from;a<to;)
            {
                float b=Mathf.Min(to,(Mathf.Floor(a/5f)+1f)*5f);
                if (NeonPhase5A3Highway.HasOuterRail((a+b)*.5f))
                {
                    var p=new Vector3(a,NeonPhase5A3Highway.HighwayY(a),NeonPhase5A3Highway.CenterZ(a));
                    var q=new Vector3(b,NeonPhase5A3Highway.HighwayY(b),NeonPhase5A3Highway.CenterZ(b));
                    Vector3 middle=(p+q)*.5f, delta=q-p;
                    foreach(int side in new[]{-1,1})
                    {
                        Vector3 forward=Vector3.Cross(delta*side,Vector3.up);
                        var rotation=Quaternion.LookRotation(forward,Vector3.Cross(forward,delta*side));
                        combine.Add(new CombineInstance{mesh=beam,transform=Matrix4x4.TRS(middle+Vector3.forward*(side*12f)-origin,
                            rotation,new Vector3(delta.magnitude/4f,1,1))});
                    }
                }
                a=b;
            }
            float sectionStart=from;
            from=to;
            if(combine.Count==0)continue;var mesh=new Mesh{name="A7 W-beams "+sectionStart,indexFormat=IndexFormat.UInt32};mesh.CombineMeshes(combine.ToArray());owner.Own(mesh);
            var go=new GameObject(mesh.name);go.transform.SetParent(root,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=steel;
            yield return "Motorway 125m imported W-beams";
        }
        foreach(float axis in NeonPhase5A3Highway.Junctions)foreach(int side in new[]{-1,1})
        {
            float x=axis+(side<0?-850:850);if(x<start||x>=end)continue;float y=NeonPhase5A3Highway.HighwayY(x),z=NeonPhase5A3Highway.CenterZ(x);
            Cube(root,origin,"A7 gantry",new Vector3(x,y+8.5f,z),new Vector3(.45f,.45f,29),steel);
            foreach(float edge in new[]{-14f,14f})Cube(root,origin,"A7 gantry upright",new Vector3(x,y+4.25f,z+edge),new Vector3(.5f,8.5f,.5f),steel);
            Cube(root,origin,"A7 exit board",new Vector3(x,y+7.2f,z+side*6.1f),new Vector3(.15f,2.5f,10.3f),blue);
            Label(root,origin,new Vector3(x+(side<0?-.09f:.09f),y+7.2f,z+side*6.1f),side,NeonEastLink.MotorwayBoard(axis),owner); // Named exits shared with GPS and the world map.
            yield return "Motorway direction gantry";
        }
        // Screens sit outside the motorway corridor; no collider or extra lights.
        for(float x=Mathf.Ceil(start/20)*20;x<end;x+=20)
        {
            if(x< -1200||x> -1040)continue;float z=NeonPhase5A3Highway.CenterZ(x),y=NeonPhase5A3Highway.HighwayY(x);
            Cube(root,origin,"A7 acoustic screen",new Vector3(x,y+2,z+22),new Vector3(19.6f,3.4f,.18f),screen);
            Cube(root,origin,"A7 screen frame",new Vector3(x-9.9f,y+2,z+22),new Vector3(.2f,4,.25f),steel);
            yield return "Motorway acoustic screen";
        }
        var shrub=Resources.Load<GameObject>("NeonAutobahn20/Shrub");if(shrub==null)yield break;
        yield return "Motorway shrub resource";
        for(float x=Mathf.Ceil(start/70)*70;x<end;x+=70)foreach(int side in new[]{-1,1})
        {
            float z=NeonPhase5A3Highway.CenterZ(x)+side*95;if(NeonPhase5A3Highway.Clearance(x,z)<25)continue;
            var plant=Object.Instantiate(shrub,root);plant.name="A7 shrub CC0";plant.transform.localPosition=new Vector3(x,OpenWorldLandscape.GroundSurfaceHeight(x,z)-.05f,z)-origin;plant.transform.localRotation=Quaternion.Euler(0,Mathf.Repeat(x*13,360),0);plant.transform.localScale=Vector3.one*1.6f;
            yield return "Motorway shrub placement";
        }
    }
}

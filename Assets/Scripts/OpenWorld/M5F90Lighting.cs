using System.Collections.Generic;
using UnityEngine;

// Operates on the lamp surfaces supplied by the F90 model; no replacement
// rectangles or invented rings are added to the bodywork.
public sealed class M5F90Lighting : MonoBehaviour
{
    enum Kind { Front, Tail, Brake, SignalLeft, SignalRight, RearLeft, RearRight, Reverse, LowBeam, HighBeam }
    sealed class Slot { public Kind kind; public Material material; public MeshRenderer overlay; }
    readonly List<Slot> slots = new List<Slot>();
    readonly List<Mesh> meshes = new List<Mesh>();
    NeonVehicleLightingSystem lights;
    int lastState = -1;
    public bool Ready => slots.Count > 0;
    public int SlotCount => slots.Count;

    public void Configure(NeonVehicleLightingSystem controller)
    {
        if (controller == null || lights != null) return;
        lights = controller;
        MeshFilter front = null, rear = null;
        foreach (var filter in GetComponentsInChildren<MeshFilter>(true))
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null || !renderer.enabled) continue;
            if (filter.name.Contains("_384_BMW_M5CompetitionReward_2019LightEmissiveA_")) { front=filter; Add(renderer, Kind.Front); }
            else if (filter.name.Contains("_017_redg_")) rear=filter;
            else if (filter.name.Contains("_013_reartail_")) Add(renderer, Kind.Tail);
            else if (filter.name.Contains("_024_reargfs_")) Add(renderer, Kind.Brake);
            else if (filter.name.Contains("_030_blinkerfront_")) SplitSignals(filter, renderer);
        }
        if (front != null) BuildProjectors(front);
        if (rear != null) BuildRearZones(rear);
        Apply();
    }
    void Add(MeshRenderer renderer, Kind kind)
    {
        var materials = renderer.sharedMaterials;
        if (materials.Length != 1 || materials[0] == null) return;
        var material = new Material(materials[0]) { name = materials[0].name + " M5 controlled" };
        material.EnableKeyword("_EMISSION"); material.EnableKeyword("_EMISSIVE");
        materials[0] = material; renderer.sharedMaterials = materials;
        slots.Add(new Slot { kind = kind, material = material });
    }
    void SplitSignals(MeshFilter source, MeshRenderer original)
    {
        var mesh = source.sharedMesh;
        if (mesh == null || !mesh.isReadable || mesh.subMeshCount != 1) return;
        var triangles = mesh.GetTriangles(0); var vertices = mesh.vertices;
        var groups = new[] { new List<int>(), new List<int>() };
        var matrix = transform.worldToLocalMatrix * source.transform.localToWorldMatrix;
        for (int i = 0; i + 2 < triangles.Length; i += 3)
        {
            Vector3 p = matrix.MultiplyPoint3x4((vertices[triangles[i]] + vertices[triangles[i + 1]] + vertices[triangles[i + 2]]) / 3f);
            var list = groups[p.x < 0f ? 0 : 1]; list.Add(triangles[i]); list.Add(triangles[i + 1]); list.Add(triangles[i + 2]);
        }
        if (groups[0].Count == 0 || groups[1].Count == 0) return;
        for (int i = 0; i < 2; i++)
        {
            var copy = Instantiate(mesh); copy.name = "M5 original indicator " + i;
            copy.SetTriangles(groups[i], 0); copy.RecalculateBounds(); meshes.Add(copy);
            var part = new GameObject(copy.name).transform; part.SetParent(source.transform.parent, false);
            part.localPosition = source.transform.localPosition; part.localRotation = source.transform.localRotation; part.localScale = source.transform.localScale;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = copy;
            var r = part.gameObject.AddComponent<MeshRenderer>(); r.sharedMaterials = original.sharedMaterials;
            r.shadowCastingMode = original.shadowCastingMode; r.receiveShadows = original.receiveShadows;
            Add(r, i == 0 ? Kind.SignalLeft : Kind.SignalRight);
        }
        original.enabled = false;
    }
    // The four original projector lenses are disconnected pieces of the
    // supplied headlight mesh. Identify the complete little lens islands and
    // illuminate them individually; never place an invented light shape.
    void BuildProjectors(MeshFilter source)
    {
        var mesh=source.sharedMesh;
        if(mesh==null || !mesh.isReadable || mesh.subMeshCount!=1)return;
        var vertices=mesh.vertices; var triangles=mesh.GetTriangles(0);
        var matrix=transform.worldToLocalMatrix*source.transform.localToWorldMatrix;
        var points=new Vector3[vertices.Length]; var parent=new int[vertices.Length];
        var welded=new Dictionary<Vector3Int,int>();
        for(int i=0;i<vertices.Length;i++)
        {
            points[i]=matrix.MultiplyPoint3x4(vertices[i]); parent[i]=i;
            var p=points[i]; var key=new Vector3Int(Mathf.RoundToInt(p.x*10000f),Mathf.RoundToInt(p.y*10000f),Mathf.RoundToInt(p.z*10000f));
            if(welded.TryGetValue(key,out int previous))Join(parent,i,previous);else welded.Add(key,i);
        }
        for(int i=0;i+2<triangles.Length;i+=3){Join(parent,triangles[i],triangles[i+1]);Join(parent,triangles[i],triangles[i+2]);}
        var groups=new Dictionary<int,List<int>>();
        for(int i=0;i+2<triangles.Length;i+=3)
        {
            int key=Root(parent,triangles[i]);if(!groups.TryGetValue(key,out var list)){list=new List<int>();groups.Add(key,list);}
            list.Add(triangles[i]);list.Add(triangles[i+1]);list.Add(triangles[i+2]);
        }
        var low=new List<Vector3>();var high=new List<Vector3>();int lowCount=0,highCount=0;
        foreach(var group in groups.Values)
        {
            if(group.Count<240 || group.Count>540)continue;
            var box=new Bounds(points[group[0]],Vector3.zero);foreach(int i in group)box.Encapsulate(points[i]);
            Vector3 s=box.size,c=box.center;
            if(s.x<.04f || s.x>.075f || s.y<.025f || s.y>.05f || s.z<.01f || s.z>.04f || c.z<1.85f || Mathf.Abs(c.x)<.45f || Mathf.Abs(c.x)>.85f)continue;
            bool inner=Mathf.Abs(c.x)<.66f;var target=inner?high:low;
            foreach(int i in group)target.Add(points[i]+Vector3.forward*.003f);
            if(inner)highCount++;else lowCount++;
        }
        // Require the symmetrical pair, otherwise preserve the stock mesh.
        if(lowCount==2)AddOverlay("M5 original low beam projectors",low,Kind.LowBeam);
        if(highCount==2)AddOverlay("M5 original high beam projectors",high,Kind.HighBeam);
        Debug.Log("M5 F90 projector lens pairs low="+lowCount+" high="+highCount);
    }
    static int Root(int[] parent,int x){while(parent[x]!=x){parent[x]=parent[parent[x]];x=parent[x];}return x;}
    static void Join(int[] parent,int a,int b){a=Root(parent,a);b=Root(parent,b);if(a!=b)parent[b]=a;}

    // The exporter merged the rear optical cover. Subdivide that original
    // lens itself in the zones shown by BMW's G30 pre-facelift training
    // diagram: indicators above, reversing bulb in the inner section.
    // These are surface-based approximations, not separate authored bulbs.
    void BuildRearZones(MeshFilter source)
    {
        var mesh=source.sharedMesh;if(mesh==null || !mesh.isReadable || mesh.subMeshCount!=1)return;
        var vertices=mesh.vertices;var triangles=mesh.GetTriangles(0);
        var matrix=transform.worldToLocalMatrix*source.transform.localToWorldMatrix;
        var points=new Vector3[vertices.Length];var b=new Bounds(matrix.MultiplyPoint3x4(vertices[0]),Vector3.zero);
        for(int i=0;i<vertices.Length;i++){points[i]=matrix.MultiplyPoint3x4(vertices[i]);b.Encapsulate(points[i]);}
        float centre=b.center.x;float y0=b.min.y+b.size.y*.60f,y1=b.min.y+b.size.y*.82f;
        float ry0=b.min.y+b.size.y*.35f,ry1=b.min.y+b.size.y*.57f;
        AddRearZone(points,triangles,centre-.83f,centre-.29f,y0,y1,Kind.RearLeft);
        AddRearZone(points,triangles,centre+.29f,centre+.83f,y0,y1,Kind.RearRight);
        AddRearZone(points,triangles,centre-.55f,centre-.29f,ry0,ry1,Kind.Reverse);
        AddRearZone(points,triangles,centre+.29f,centre+.55f,ry0,ry1,Kind.Reverse);
    }
    void AddRearZone(Vector3[] points,int[] triangles,float x0,float x1,float y0,float y1,Kind kind)
    {
        var output=new List<Vector3>();
        for(int i=0;i+2<triangles.Length;i+=3)
        {
            var a=points[triangles[i]];var b=points[triangles[i+1]];var c=points[triangles[i+2]];
            if((a.z+b.z+c.z)/3f > -2.15f)continue;
            var poly=new List<Vector3>{a,b,c};
            poly=Clip(poly,0,x0,true);poly=Clip(poly,0,x1,false);poly=Clip(poly,1,y0,true);poly=Clip(poly,1,y1,false);
            for(int k=1;k+1<poly.Count;k++)
            { output.Add(poly[0]+Vector3.back*.004f);output.Add(poly[k]+Vector3.back*.004f);output.Add(poly[k+1]+Vector3.back*.004f); }
        }
        AddOverlay("M5 original rear lens "+kind,output,kind);
    }
    static List<Vector3> Clip(List<Vector3> input,int axis,float edge,bool greater)
    {
        var output=new List<Vector3>();if(input.Count==0)return output;
        Vector3 a=input[input.Count-1];float av=axis==0?a.x:a.y;bool ain=greater?av>=edge:av<=edge;
        foreach(var b in input)
        {
            float bv=axis==0?b.x:b.y;bool bin=greater?bv>=edge:bv<=edge;
            if(ain!=bin){float den=bv-av;float t=Mathf.Abs(den)<.000001f?0f:(edge-av)/den;output.Add(Vector3.Lerp(a,b,t));}
            if(bin)output.Add(b);a=b;av=bv;ain=bin;
        }return output;
    }
    void AddOverlay(string label,List<Vector3> points,Kind kind)
    {
        if(points.Count<3)return;
        var shader=Shader.Find("Universal Render Pipeline/Lit");if(shader==null)shader=Shader.Find("Standard");if(shader==null)return;
        var mesh=new Mesh{name=label};if(points.Count>65535)mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(points);var indices=new int[points.Count];for(int i=0;i<indices.Length;i++)indices[i]=i;
        mesh.SetTriangles(indices,0);mesh.RecalculateNormals();mesh.RecalculateBounds();meshes.Add(mesh);
        var obj=new GameObject(label);obj.transform.SetParent(transform,false);
        obj.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=obj.AddComponent<MeshRenderer>();
        var material=new Material(shader){name=label+" material"};material.EnableKeyword("_EMISSION");
        if(material.HasProperty("_Cull"))material.SetFloat("_Cull",0);
        if(material.HasProperty("_Metallic"))material.SetFloat("_Metallic",0f);
        if(material.HasProperty("_Smoothness"))material.SetFloat("_Smoothness",.15f);
        renderer.sharedMaterial=material;renderer.enabled=false;renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
        slots.Add(new Slot{kind=kind,material=material,overlay=renderer});
    }
    void LateUpdate() { if (lights != null) Apply(); }
    void Apply()
    {
        bool blink = NeonVehicleLightProfile.BlinkOn;
        int state = (lights.DaytimeRunningLightsOn || lights.ParkingLightsOn ? 1 : 0) | (lights.HeadlightsOn ? 2 : 0) | (lights.PositionLightsOn ? 128 : 0) |
            (lights.HighBeamOn ? 4 : 0) | (lights.BrakeLightsOn ? 8 : 0) |
            (blink && lights.LeftIndicatorOn ? 16 : 0) | (blink && lights.RightIndicatorOn ? 32 : 0) |
            (lights.ReverseLightsOn ? 64 : 0);
        if (state == lastState) return; lastState = state;
        foreach (var slot in slots)
        {
            Color color = Color.black;
            switch (slot.kind)
            {
                // The model combines the housings and LEDs into one mesh;
                // leave its original texture visible and keep ambient glow low.
                case Kind.Front: if ((state & 7) != 0) color = new Color(.75f, .85f, 1f) * .13f; break;
                case Kind.Tail: if ((state & 128) != 0) color = new Color(.38f, .004f, .001f); break;
                case Kind.Brake: if ((state & 8) != 0) color = new Color(1f, .012f, .004f) * .85f; break;
                case Kind.SignalLeft: if ((state & 16) != 0) color = new Color(1f, .18f, .005f); break;
                case Kind.SignalRight: if ((state & 32) != 0) color = new Color(1f, .18f, .005f); break;
                case Kind.RearLeft: if ((state & 16) != 0) color = new Color(1f, .24f, .012f) * 1.15f; break;
                case Kind.RearRight: if ((state & 32) != 0) color = new Color(1f, .24f, .012f) * 1.15f; break;
                case Kind.Reverse: if ((state & 64) != 0) color = new Color(.88f, .94f, 1f) * 1.25f; break;
                case Kind.LowBeam: if ((state & 2) != 0) color = new Color(.84f, .92f, 1f) * 1.3f; break;
                case Kind.HighBeam: if ((state & 4) != 0) color = new Color(.84f, .92f, 1f) * 1.5f; break;
            }
            var mat = slot.material; if (mat == null) continue;
            if (slot.overlay != null)
            {
                slot.overlay.enabled = color.maxColorComponent > 0f;
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color.maxColorComponent > 0f ? color / color.maxColorComponent : Color.black);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", color.maxColorComponent > 0f ? color / color.maxColorComponent : Color.black);
            }
            if (mat.HasProperty("emissiveFactor")) mat.SetColor("emissiveFactor", color);
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", color);
        }
    }
    void OnDestroy()
    {
        foreach (var slot in slots) if (slot.material != null) Destroy(slot.material);
        foreach (var mesh in meshes) if (mesh != null) Destroy(mesh);
    }
}

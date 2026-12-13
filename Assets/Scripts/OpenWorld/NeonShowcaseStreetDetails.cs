using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Small, deterministic 500 m showcase around (0..500,0..500). All details
// are merged by material; collidable paving is placed outside carriageways.
public static class NeonShowcaseStreetDetails
{
    private static Material signalRed, signalAmber, signalGreen;
    public static void Generate(Transform parent, Material asphalt, Material pavement, Material steel)
    {
        if(NeonMapRebuildMode.Enabled)return;
        if (parent == null || asphalt == null || pavement == null || steel == null) return;
        var foot = new MeshParts(); var curbs = new MeshParts(); var props = new MeshParts();
        var red = new MeshParts(); var amber = new MeshParts(); var green = new MeshParts(); var lamps = new MeshParts();
        var repair = new MeshParts();
        // Fill missing intersection-side pavement, without covering the cross
        // street. At the existing pavements we only add a vertical curb face.
        foreach (float axis in new[] {250f, 500f})
        {
            float half = axis == 500f ? 10f : 5f;
            foreach (bool vertical in new[] {true, false})
                for (float a = 0f; a < 500f; a += 1f)
                {
                    float mid = a + .5f;
                    float distance = Mathf.Min(Mathf.Abs(mid), Mathf.Abs(mid - 250f), Mathf.Abs(mid - 500f));
                    if (!vertical && (axis == 250f || axis == 500f)) distance = Mathf.Min(distance, Mathf.Abs(mid - 375f));
                    bool crossing = Mathf.Abs(mid) < 8f || Mathf.Abs(mid - 250f) < 6f || Mathf.Abs(mid - 500f) < 11f ||
                        (!vertical && Mathf.Abs(mid - 375f) < 6f);
                    if (crossing) continue;
                    foreach (float side in new[] {-1f, 1f})
                    {
                        float inner = axis + side * (half + .1f), outer = axis + side * (half + 2f);
                        if (Mathf.Min(inner,outer) < 0f || Mathf.Max(inner,outer) > 500f) continue;
                        float lo = Mathf.Min(inner,outer), hi = Mathf.Max(inner,outer);
                        if (distance < 20f)
                        {
                            if (vertical) foot.Quad(lo,a,hi,a+1f,.09f); else foot.Quad(a,lo,a+1f,hi,.09f);
                        }
                        if (vertical) curbs.Wall(new Vector3(inner,.025f,a), new Vector3(inner,.025f,a+1f), .065f);
                        else curbs.Wall(new Vector3(a,.025f,inner), new Vector3(a+1f,.025f,inner), .065f);
                    }
                }
        }
        // Signal heads sit on the outside of junctions, never in a traffic lane.
        foreach (float x in new[] {250f,500f}) foreach (float z in new[] {250f,500f})
        {
            float hx=x==500f?10f:5f, hz=z==500f?10f:5f;
            foreach (float sx in new[] {-1f,1f}) foreach (float sz in new[] {-1f,1f})
            {
                float px=x+sx*(hx+3.2f), pz=z+sz*(hz+3.2f);
                if(px < 12f || px > 498f || pz < 12f || pz > 498f) continue;
                props.Box(new Vector3(px,2.4f,pz),new Vector3(.18f,4.8f,.18f));
                props.Box(new Vector3(px,4.3f,pz),new Vector3(.62f,1.25f,.25f));
                float face=pz-sz*.14f;
                red.Box(new Vector3(px,4.72f,face),new Vector3(.28f,.22f,.05f));
                amber.Box(new Vector3(px,4.31f,face),new Vector3(.28f,.22f,.05f));
                green.Box(new Vector3(px,3.90f,face),new Vector3(.28f,.22f,.05f));
                // Small roadside signs provide shape and contrast without lane colliders.
                props.Box(new Vector3(px+sx*.85f,2.2f,pz),new Vector3(.10f,4.4f,.10f));
                props.Box(new Vector3(px+sx*.85f,4.1f,pz),new Vector3(.8f,.55f,.10f));
                if (sx < 0f && sz < 0f) AddSpeedSign(parent, px + sx * .85f, pz - .061f);
            }
        }
        // Subtle resurfaced asphalt strips. A property block reuses the actual
        // asphalt texture/normal map and changes only its tint.
        foreach(float z in new[] {70f,145f,310f,425f})
            repair.Quad(247.1f,z,248.4f,z+8f,.030f);
        foreach(float x in new[] {70f,145f,310f,425f})
            repair.Quad(x,247.1f,x+8f,248.4f,.030f);
        // Small shared emissive lamp heads coincide with existing streetlight
        // poles. They stay visual-only and use one batched renderer.
        foreach (float axis in new[] {250f, 500f})
            foreach (float t in new[] {40f,120f,200f,280f,360f,440f})
                foreach (float side in new[] {-1f,1f})
                {
                    float p = axis + side * (axis == 500f ? 13f : 8f);
                    if (p < 0f || p > 500f) continue;
                    lamps.Box(new Vector3(p,5.05f,t), new Vector3(.65f,.10f,.9f));
                    // Horizontal poles omit the nearby T-junction at x=375.
                    if (!Mathf.Approximately(t, 360f))
                        lamps.Box(new Vector3(t,5.05f,p), new Vector3(.9f,.10f,.65f));
                }
        Create(parent,"Showcase curb and pavement",foot.Build("Showcase pavement"),pavement,true);
        Create(parent,"Showcase curb faces",curbs.Build("Showcase curb faces"),pavement,false);
        Create(parent,"Showcase signals and signs",props.Build("Showcase street furniture"),steel,false);
        Create(parent,"Signal red lenses",red.Build("Signal red"),Signal(ref signalRed,new Color(.22f,.025f,.020f)),false);
        Create(parent,"Signal amber lenses",amber.Build("Signal amber"),Signal(ref signalAmber,new Color(.23f,.12f,.015f)),false);
        Create(parent,"Signal green lenses",green.Build("Signal green"),Signal(ref signalGreen,new Color(.035f,.40f,.11f)),false);
        var lampRenderer = Create(parent,"Showcase streetlamp heads",lamps.Build("Showcase lamp heads"),steel,false);
        if (lampRenderer != null) NeonCityLighting.RegisterEmissive(lampRenderer, new Color(.3f,.3f,.28f), new Color(.85f,.60f,.32f));
        var patch=Create(parent,"Subtle asphalt repairs",repair.Build("Asphalt repair"),asphalt,false);
        if(patch!=null) { var block=new MaterialPropertyBlock(); block.SetColor("_BaseColor",asphalt.GetColor("_BaseColor")*new Color(.94f,.94f,.94f,1f)); patch.SetPropertyBlock(block); }
    }
    private static void AddSpeedSign(Transform parent, float x, float z)
    {
        var obj = new GameObject("Speed sign 30");
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = new Vector3(x, 4.1f, z);
        obj.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        var text = obj.AddComponent<TextMesh>();
        text.text = "30"; text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center;
        text.fontSize = 48; text.characterSize = .007f; text.color = Color.white;
        var renderer = obj.GetComponent<MeshRenderer>();
        if (renderer != null) renderer.shadowCastingMode = ShadowCastingMode.Off;
    }
    private static Material Signal(ref Material material, Color colour)
    {
        if(material!=null) return material;
        var shader=Shader.Find("Universal Render Pipeline/Lit"); if(shader==null) shader=Shader.Find("Standard");
        material=new Material(shader) { name="Showcase signal lens", color=colour };
        return material;
    }
    private static MeshRenderer Create(Transform parent,string name,Mesh mesh,Material material,bool collider)
    {
        if(mesh.vertexCount==0) { if(Application.isPlaying) UnityEngine.Object.Destroy(mesh); else UnityEngine.Object.DestroyImmediate(mesh); return null; }
        var obj=new GameObject(name); obj.transform.SetParent(parent,false);
        obj.AddComponent<MeshFilter>().sharedMesh=mesh;
        var renderer=obj.AddComponent<MeshRenderer>(); renderer.sharedMaterial=material; renderer.shadowCastingMode=ShadowCastingMode.Off;
        if(collider) obj.AddComponent<MeshCollider>().sharedMesh=mesh;
        obj.AddComponent<NeonRoadMeshLifetime>().surface=mesh;
        return renderer;
    }
    private sealed class MeshParts
    {
        readonly List<Vector3> vertices=new List<Vector3>(); readonly List<int> triangles=new List<int>(); readonly List<Vector2> uv=new List<Vector2>();
        public void Quad(float x0,float z0,float x1,float z1,float y)
        {
            int i=vertices.Count; vertices.Add(new Vector3(x0,y,z0)); vertices.Add(new Vector3(x0,y,z1)); vertices.Add(new Vector3(x1,y,z1)); vertices.Add(new Vector3(x1,y,z0));
            uv.Add(new Vector2(x0/3f,z0/3f)); uv.Add(new Vector2(x0/3f,z1/3f)); uv.Add(new Vector2(x1/3f,z1/3f)); uv.Add(new Vector2(x1/3f,z0/3f));
            triangles.Add(i); triangles.Add(i+1); triangles.Add(i+2); triangles.Add(i); triangles.Add(i+2); triangles.Add(i+3);
        }
        public void Wall(Vector3 a,Vector3 b,float h)
        {
            int i=vertices.Count; vertices.Add(a); vertices.Add(a+Vector3.up*h); vertices.Add(b+Vector3.up*h); vertices.Add(b);
            uv.Add(Vector2.zero); uv.Add(Vector2.up); uv.Add(Vector2.one); uv.Add(Vector2.right);
            triangles.Add(i); triangles.Add(i+1); triangles.Add(i+2); triangles.Add(i); triangles.Add(i+2); triangles.Add(i+3);
            // Both sides make curb faces visible regardless of direction.
            triangles.Add(i+2); triangles.Add(i+1); triangles.Add(i); triangles.Add(i+3); triangles.Add(i+2); triangles.Add(i);
        }
        public void Box(Vector3 center,Vector3 size)
        {
            Vector3 h=size*.5f; Vector3[] p={new Vector3(-h.x,-h.y,-h.z),new Vector3(h.x,-h.y,-h.z),new Vector3(h.x,-h.y,h.z),new Vector3(-h.x,-h.y,h.z),new Vector3(-h.x,h.y,-h.z),new Vector3(h.x,h.y,-h.z),new Vector3(h.x,h.y,h.z),new Vector3(-h.x,h.y,h.z)};
            int[,] faces={{0,3,2,1},{4,5,6,7},{0,1,5,4},{1,2,6,5},{2,3,7,6},{3,0,4,7}};
            for(int f=0;f<6;f++) {int i=vertices.Count; for(int n=0;n<4;n++) vertices.Add(center+p[faces[f,n]]); uv.Add(Vector2.zero); uv.Add(Vector2.up); uv.Add(Vector2.one); uv.Add(Vector2.right); triangles.Add(i); triangles.Add(i+2); triangles.Add(i+1); triangles.Add(i); triangles.Add(i+3); triangles.Add(i+2);}
        }
        public Mesh Build(string name)
        {
            var mesh=new Mesh {name=name,indexFormat=vertices.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16}; mesh.SetVertices(vertices); mesh.SetUVs(0,uv); mesh.SetTriangles(triangles,0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.Rendering;

// Display integration for the converted SVJ KN5; not a generic Aventador display.
// Original `display` mesh/art remains intact.  Only two transparent quads are
// placed at reference positions from the supplied mod's instrument INI.
// Compile and inspect screenshots at 0/120/300 km/h and N/R/1..7 before use.
public sealed class SVJDashboard : MonoBehaviour
{
    private const int GlyphWidth = 1024, GlyphHeight = 96, CellWidth = 64;
    private const string GlyphCharacters = "0123456789NRD-";
    // Source INI SPEED=(.305,.720,.523), ALIGN=RIGHT, SIZE=.0105;
    // GEAR=(.368,.748,.523), ALIGN=CENTER, SIZE=.030. Those points were
    // projected onto the original 64-vertex display mesh, yielding these UVs.
    // Widths assume 64:96 font aspect; projection uses measured UV-to-world
    // derivatives of .31165m/U and .15667m/V. Baseline still requires QA.
    private static readonly Vector2 SpeedAnchor = new Vector2(.71302733f, -.35986980f);
    private static readonly Vector2 GearAnchor = new Vector2(.49374512f, -.54668567f);
    private const float SpeedWidth = .06738f, SpeedHeight = .06702f;
    private const float GearWidth = .06417f, GearHeight = .19149f;
    private PrototypeCarController car;
    private Texture2D speedTexture, gearTexture;
    private Material speedMaterial, gearMaterial;
    private Mesh speedMesh, gearMesh;
    private GameObject speedObject, gearObject;
    private Color32[] glyphs;
    private int previousSpeed = -1;
    private string previousGear;
    private float nextRefresh;
    public bool Ready => car != null && speedObject != null && gearObject != null;
    public int DisplayedSpeed { get; private set; }
    public string DisplayedGear { get; private set; }

    public void Configure(PrototypeCarController controller)
    {
        if (controller == null || Ready) return;
        MeshFilter screen = null;
        foreach (var item in GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = item.sharedMesh; var renderer = item.GetComponent<Renderer>();
            if (mesh == null || mesh.vertexCount != 64 || renderer == null) continue;
            bool display = false;
            foreach (var m in renderer.sharedMaterials)
                if (m != null && string.Equals(m.name, "display", StringComparison.OrdinalIgnoreCase)) display = true;
            if (!display) continue;
            if (screen != null) { Debug.LogWarning("SVJ dash: ambiguous display meshes"); return; }
            screen = item;
        }
        if (screen == null || !screen.sharedMesh.isReadable)
        { Debug.LogWarning("SVJ dash: expected readable 64-vertex display not found"); return; }
        TextAsset glyphAsset = Resources.Load<TextAsset>("G82Cockpit/cluster_glyphs");
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (glyphAsset == null || shader == null) { Debug.LogWarning("SVJ dash: glyph atlas or URP shader missing"); return; }
        var loaded = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
        if (!ImageConversion.LoadImage(loaded, glyphAsset.bytes, false) || loaded.width != GlyphWidth || loaded.height != GlyphHeight)
        { Destroy(loaded); Debug.LogWarning("SVJ dash: invalid glyph atlas"); return; }
        glyphs = loaded.GetPixels32(); Destroy(loaded);

        // glTF importers can preserve V or use 1-V. Require all eight corners
        // to lie on actual display triangles before changing anything.
        Vector2[] speedUV = Rectangle(SpeedAnchor.x - SpeedWidth, SpeedAnchor.x,
            SpeedAnchor.y - SpeedHeight * .5f, SpeedAnchor.y + SpeedHeight * .5f);
        Vector2[] gearUV = Rectangle(GearAnchor.x - GearWidth * .5f, GearAnchor.x + GearWidth * .5f,
            GearAnchor.y - GearHeight * .5f, GearAnchor.y + GearHeight * .5f);
        Vector3[] speedCorners = null, gearCorners = null;
        for (int flip = 0; flip < 2; flip++)
        {
            if (TryProject(screen.sharedMesh, speedUV, flip != 0, out speedCorners) &&
                TryProject(screen.sharedMesh, gearUV, flip != 0, out gearCorners)) break;
            speedCorners = gearCorners = null;
        }
        if (speedCorners == null || gearCorners == null)
        { Debug.LogWarning("SVJ dash: original display UV coordinates changed"); glyphs = null; return; }
        Vector3 eye = controller.transform.TransformPoint(new Vector3(-.40f, .31f, .02f));
        OffsetTowardEye(screen.transform, speedCorners, eye);
        OffsetTowardEye(screen.transform, gearCorners, eye);
        speedTexture = MakeTexture(192, 96, "SVJ live speed");
        gearTexture = MakeTexture(64, 96, "SVJ live gear");
        speedMaterial = MakeMaterial(shader, speedTexture, "SVJ speed overlay");
        gearMaterial = MakeMaterial(shader, gearTexture, "SVJ gear overlay");
        speedObject = MakeQuad(screen.transform, speedCorners, speedMaterial, "SVJ speed", out speedMesh);
        gearObject = MakeQuad(screen.transform, gearCorners, gearMaterial, "SVJ gear", out gearMesh);
        car = controller;
        UpdateReadings(car.SpeedKmh, car.GearLabel);
    }

    private void LateUpdate()
    {
        if (!Ready || Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + .05f;
        UpdateReadings(car.SpeedKmh, car.GearLabel);
    }
    // Public to support controlled validation. Normal play uses controller data.
    public void UpdateReadings(float kmh, string gear)
    {
        if (!Ready) return;
        if (float.IsNaN(kmh) || float.IsInfinity(kmh)) kmh = 0;
        int speed = Mathf.Clamp(Mathf.RoundToInt(Mathf.Abs(kmh)), 0, 999);
        string value = string.IsNullOrEmpty(gear) ? "N" : gear.ToUpperInvariant();
        if (value.Length != 1 || GlyphCharacters.IndexOf(value[0]) < 0) value = "N";
        DisplayedSpeed = speed; DisplayedGear = value;
        if (previousSpeed != speed) { Draw(speedTexture, speed.ToString(), true, new Color32(255, 255, 255, 255)); previousSpeed = speed; }
        if (previousGear != value) { Draw(gearTexture, value, false, new Color32(235, 31, 54, 255)); previousGear = value; }
    }

    // Output order: bottom-left, top-left, top-right, bottom-right.
    private static Vector2[] Rectangle(float left, float right, float top, float bottom) => new[] {
        new Vector2(left,bottom), new Vector2(left,top), new Vector2(right,top), new Vector2(right,bottom) };
    private static bool TryProject(Mesh source, Vector2[] uvTargets, bool flipV, out Vector3[] result)
    {
        result = new Vector3[4]; var uv = source.uv; var verts = source.vertices;
        if (uv == null || uv.Length != verts.Length) return false;
        var tris = source.triangles;
        for (int t = 0; t < 4; t++)
        {
            Vector2 p = uvTargets[t]; if (flipV) p.y = 1f - p.y;
            bool found = false;
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int ia=tris[i], ib=tris[i+1], ic=tris[i+2];
                Vector2 a=uv[ia], ab=uv[ib]-a, ac=uv[ic]-a, ap=p-a;
                float den=ab.x*ac.y-ab.y*ac.x; if (Mathf.Abs(den)<1e-8f) continue;
                float u=(ap.x*ac.y-ap.y*ac.x)/den, v=(ab.x*ap.y-ab.y*ap.x)/den;
                if (u < -.0001f || v < -.0001f || u+v > 1.0001f) continue;
                result[t]=verts[ia]+u*(verts[ib]-verts[ia])+v*(verts[ic]-verts[ia]); found=true; break;
            }
            if (!found) { result=null; return false; }
        }
        return true;
    }
    private static void OffsetTowardEye(Transform basis, Vector3[] corners, Vector3 eye)
    {
        Vector3 a=basis.TransformPoint(corners[0]), b=basis.TransformPoint(corners[1]), c=basis.TransformPoint(corners[2]);
        Vector3 n=Vector3.Cross(b-a,c-a).normalized;
        if (Vector3.Dot(n, eye-a)<0f) n=-n;
        Vector3 localOffset=basis.InverseTransformVector(n*.001f);
        for(int i=0;i<4;i++) corners[i]+=localOffset;
    }
    private static Texture2D MakeTexture(int width,int height,string name) => new Texture2D(width,height,TextureFormat.RGBA32,false,false)
        { name=name, filterMode=FilterMode.Bilinear, wrapMode=TextureWrapMode.Clamp };
    private static Material MakeMaterial(Shader shader,Texture2D texture,string name)
    {
        var m=new Material(shader){name=name,renderQueue=3000};
        if(m.HasProperty("_BaseMap"))m.SetTexture("_BaseMap",texture); else m.mainTexture=texture;
        if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",Color.white);
        if(m.HasProperty("_Surface"))m.SetFloat("_Surface",1);
        if(m.HasProperty("_Blend"))m.SetFloat("_Blend",0);
        if(m.HasProperty("_SrcBlend"))m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);
        if(m.HasProperty("_DstBlend"))m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
        if(m.HasProperty("_ZWrite"))m.SetFloat("_ZWrite",0);
        if(m.HasProperty("_Cull"))m.SetFloat("_Cull",0);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        return m;
    }
    private static GameObject MakeQuad(Transform parent,Vector3[] vertices,Material material,string name,out Mesh mesh)
    {
        var obj=new GameObject(name); obj.transform.SetParent(parent,false);
        mesh=new Mesh{name=name+" mesh",vertices=vertices,uv=new[]{new Vector2(0,0),new Vector2(0,1),new Vector2(1,1),new Vector2(1,0)},triangles=new[]{0,1,2,0,2,3}};
        mesh.RecalculateBounds(); mesh.RecalculateNormals();
        obj.AddComponent<MeshFilter>().sharedMesh=mesh; obj.AddComponent<MeshRenderer>().sharedMaterial=material; return obj;
    }
    private void Draw(Texture2D target,string text,bool rightAlign,Color32 color)
    {
        int width=target.width, height=target.height;
        var pixels=new Color32[width*height];
        int offset=rightAlign ? width-text.Length*CellWidth : (width-text.Length*CellWidth)/2;
        for(int n=0;n<text.Length;n++)
        {
            int g=GlyphCharacters.IndexOf(text[n]); if(g<0)continue;
            for(int y=0;y<height;y++)for(int x=0;x<CellWidth;x++)
            {
                int dstX=offset+n*CellWidth+x; if((uint)dstX>=width)continue;
                Color32 src=glyphs[(GlyphHeight-1-y)*GlyphWidth+g*CellWidth+x];
                pixels[(height-1-y)*width+dstX]=new Color32(color.r,color.g,color.b,src.a);
            }
        }
        target.SetPixels32(pixels); target.Apply(false,false);
    }
    private void OnDestroy()
    {
        if(speedObject!=null)Destroy(speedObject); if(gearObject!=null)Destroy(gearObject);
        if(speedMesh!=null)Destroy(speedMesh); if(gearMesh!=null)Destroy(gearMesh);
        if(speedMaterial!=null)Destroy(speedMaterial); if(gearMaterial!=null)Destroy(gearMaterial);
        if(speedTexture!=null)Destroy(speedTexture); if(gearTexture!=null)Destroy(gearTexture);
    }
}

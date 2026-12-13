using UnityEngine;

// The supplied GT2 RS has a three-aperture binnacle and a blank PCM surface.
// Use those original openings; their live readings come from the shared car.
[DisallowMultipleComponent]
public sealed class PorscheGt2CockpitDisplay : MonoBehaviour
{
    private const string GlyphCharacters = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-:%/. ";
    private const int GlyphWidth = 48, GlyphHeight = 96;
    private static readonly Color32 White = new Color32(226, 231, 230, 255);
    private static readonly Color32 Muted = new Color32(123, 135, 139, 255);
    private static readonly Color32 Orange = new Color32(255, 112, 31, 255);
    private static readonly Color32 Green = new Color32(83, 192, 129, 255);
    private PrototypeCarController car;
    private NeonVehicleLightingSystem lights;
    private Texture2D[] textures;
    private Material[] materials;
    private Mesh[] meshes;
    private Color32[][] dialBackgrounds;
    private Color32[][] pixels;
    private Color32[] glyphs;
    private int glyphAtlasWidth, lastSpeed = -1, lastRpm = -1, lastStatus = -1, lastPage = -1;
    private string lastGear;
    private float nextUpdate;
    public bool Ready => car != null && glyphs != null && textures != null && textures[3] != null;
    public int Page { get; private set; }
    public int DisplaySpeed { get; private set; }
    public int DisplayRpm { get; private set; }
    public string DisplayGear { get; private set; }

    public void Configure(PrototypeCarController controller)
    {
        if (controller == null || textures != null) return;
        var template = Resources.Load<Material>("NeonVillaCityWindow");
        var shader = template != null ? template.shader : Shader.Find("Universal Render Pipeline/Unlit");
        var font = LoadImage("GT2Cockpit/glyphs");
        var speedFace = LoadImage("GT2Cockpit/speedometer");
        var tachFace = LoadImage("GT2Cockpit/tachometer");
        if (shader == null || font == null || speedFace == null || tachFace == null ||
            font.width != GlyphCharacters.Length * GlyphWidth || font.height != GlyphHeight ||
            speedFace.width != 512 || speedFace.height != 512 || tachFace.width != 512 || tachFace.height != 512)
        {
            if (font != null) Destroy(font); if (speedFace != null) Destroy(speedFace); if (tachFace != null) Destroy(tachFace);
            Debug.LogWarning("GT2 RS instrument artwork unavailable"); return;
        }
        car = controller; lights = controller.GetComponent<NeonVehicleLightingSystem>();
        glyphAtlasWidth = font.width; glyphs = font.GetPixels32(); Destroy(font);
        dialBackgrounds = new[] { speedFace.GetPixels32(), tachFace.GetPixels32() };
        Destroy(speedFace); Destroy(tachFace);
        textures = new Texture2D[4]; materials = new Material[4]; meshes = new Mesh[4];
        pixels = new Color32[4][];
        for (int i = 0; i < 4; i++)
        {
            int width = 512, height = i == 3 ? 320 : 512;
            pixels[i] = new Color32[width * height];
            textures[i] = new Texture2D(width, height, TextureFormat.RGBA32, false, false)
                { name = "GT2 RS live display " + i, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        }
        Circle(0, new Vector3(-.43f,.12f,.431f), .041f, template, shader);
        Circle(1, new Vector3(-.34f,.15f,.435f), .047f, template, shader);
        Circle(2, new Vector3(-.24f,.12f,.431f), .041f, template, shader);
        // The four corners follow the existing original center-screen polygon.
        Quad(3, new[] { new Vector3(-.109f,.025f,.327f), new Vector3(-.109f,.111f,.356f),
                        new Vector3(.039f,.111f,.356f), new Vector3(.039f,.025f,.327f) }, template, shader);
        UpdateReadings();
    }

    public void SetPage(int page)
    {
        int value = Mathf.Clamp(page, 0, 1);
        if (Page == value) return;
        Page = value; lastPage = -1;
        if (Ready) UpdateReadings();
    }

    private static Texture2D LoadImage(string path)
    {
        TextAsset asset = Resources.Load<TextAsset>(path);
        if (asset == null) return null;
        var image = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
        if (ImageConversion.LoadImage(image, asset.bytes, false)) return image;
        Destroy(image); return null;
    }

    private void Circle(int index, Vector3 center, float radius, Material template, Shader shader)
    {
        const int segments = 64;
        var vertices = new Vector3[segments + 1]; var uv = new Vector2[segments + 1]; var indices = new int[segments * 3];
        vertices[0] = center; uv[0] = new Vector2(.5f,.5f);
        for (int i = 0; i < segments; i++)
        {
            float a = i * Mathf.PI * 2f / segments, x = Mathf.Cos(a), y = Mathf.Sin(a);
            vertices[i+1] = center + new Vector3(x*radius,y*radius,0); uv[i+1] = new Vector2(.5f+.5f*x,.5f+.5f*y);
            indices[i*3] = 0; indices[i*3+1] = i+1; indices[i*3+2] = (i+1)%segments+1;
        }
        MakeSurface(index, vertices, uv, indices, template, shader);
    }

    private void Quad(int index, Vector3[] vertices, Material template, Shader shader)
    {
        MakeSurface(index, vertices, new[] { new Vector2(0,0),new Vector2(0,1),new Vector2(1,1),new Vector2(1,0) },
            new[] {0,1,2,0,2,3}, template, shader);
    }

    private void MakeSurface(int index, Vector3[] vertices, Vector2[] uv, int[] indices, Material template, Shader shader)
    {
        var obj = new GameObject(index == 3 ? "GT2 RS PCM touchscreen" : "GT2 RS instrument " + index);
        obj.transform.SetParent(transform,false);
        var mesh = new Mesh { name = obj.name, vertices = vertices, uv = uv, triangles = indices };
        mesh.RecalculateNormals(); mesh.RecalculateBounds(); meshes[index] = mesh;
        var mat = template != null ? new Material(template) : new Material(shader); mat.name = obj.name;
        mat.mainTexture = textures[index];
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap",textures[index]);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor",Color.white);
        if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull",0);
        if (mat.HasProperty("_EmissionMap")) mat.SetTexture("_EmissionMap",textures[index]);
        if (mat.HasProperty("_EmissionColor")) { mat.EnableKeyword("_EMISSION"); mat.SetColor("_EmissionColor",Color.white*.8f); }
        materials[index] = mat; obj.AddComponent<MeshFilter>().sharedMesh = mesh; obj.AddComponent<MeshRenderer>().sharedMaterial = mat;
    }

    private void LateUpdate()
    {
        if (!Ready || Time.unscaledTime < nextUpdate) return;
        nextUpdate = Time.unscaledTime + .1f; UpdateReadings();
    }

    private void UpdateReadings()
    {
        if (!Ready) return;
        int speed = Mathf.Clamp(Mathf.RoundToInt(car.SpeedKmh),0,999);
        int rpm = Mathf.Clamp(Mathf.RoundToInt(car.EngineRpm/100f)*100,0,9000);
        string gear = car.GearLabel ?? "N";
        if (lights == null) lights = car.GetComponent<NeonVehicleLightingSystem>();
        int status = (car.EngineRunning?1:0) | (lights != null && lights.HeadlightsOn?2:0) |
            (lights != null && lights.HighBeamOn?4:0) | (lights != null && lights.LeftIndicatorOn?8:0) |
            (lights != null && lights.RightIndicatorOn?16:0) | (car.HandbrakeInput?32:0);
        DisplaySpeed=speed; DisplayRpm=rpm; DisplayGear=gear;
        if(speed==lastSpeed && rpm==lastRpm && gear==lastGear && status==lastStatus && Page==lastPage)return;
        lastSpeed=speed;lastRpm=rpm;lastGear=gear;lastStatus=status;lastPage=Page;
        for(int i=0;i<2;i++)
        {
            var px=pixels[i];System.Array.Copy(dialBackgrounds[i],px,px.Length);
            float fraction=i==0 ? speed/400f : rpm/8000f;
            float angle=(135f+270f*Mathf.Clamp01(fraction))*Mathf.Deg2Rad;
            Line(px,512,512,new Vector2(256-Mathf.Cos(angle)*24,256-Mathf.Sin(angle)*24),
                new Vector2(256+Mathf.Cos(angle)*185,256+Mathf.Sin(angle)*185),Orange,6);
            Disc(px,512,512,256,256,13,new Color32(38,38,38,255));
            Disc(px,512,512,256,256,6,new Color32(160,160,152,255));
            if(i==0) DrawText(px,512,512,speed.ToString()+" KM/H",185,347,14,25,White);
            else DrawText(px,512,512,speed.ToString()+" KM/H",193,337,14,25,White);
            if(i==1) DrawText(px,512,512,gear,242,365,22,27,White);
            textures[i].SetPixels32(px);textures[i].Apply(false,false);
        }
        var info=pixels[2]; Fill(info,512,512,0,0,512,512,new Color32(5,8,10,255));
        for(int r=238;r>225;r-=2) CircleOutline(info,512,512,256,256,r,new Color32(40,47,49,255));
        DrawText(info,512,512,"911 GT2 RS",132,95,23,31,White);
        Fill(info,512,512,128,156,384,158,new Color32(78,86,87,255));
        DrawText(info,512,512,speed.ToString(),176,183,48,65,White);
        DrawText(info,512,512,"KM/H",211,252,18,24,Muted);
        DrawText(info,512,512,"GEAR "+gear,155,326,21,28,White);
        textures[2].SetPixels32(info);textures[2].Apply(false,false);
        var pcm=pixels[3];Fill(pcm,512,320,0,0,512,320,new Color32(9,14,17,255));
        Fill(pcm,512,320,0,0,512,46,new Color32(29,37,40,255));
        DrawText(pcm,512,320,"PORSCHE",23,9,21,28,White);
        DrawText(pcm,512,320,Page==0?"CAR":"STATUS",350,11,17,25,White);
        if(Page==0)
        {
            DrawText(pcm,512,320,"SPEED",28,72,17,24,Muted);DrawText(pcm,512,320,speed+" KM/H",28,104,26,38,White);
            DrawText(pcm,512,320,"ENGINE",28,173,17,24,Muted);DrawText(pcm,512,320,rpm+" RPM",28,205,23,34,White);
            DrawText(pcm,512,320,"GEAR",351,73,16,23,Muted);DrawText(pcm,512,320,gear,382,113,35,49,White);
        }
        else
        {
            Row(pcm,0,"ENGINE",(status&1)!=0);
            Row(pcm,1,"LIGHTS",(status&2)!=0);
            Row(pcm,2,"HIGH BEAM",(status&4)!=0);
            Row(pcm,3,"INDICATORS",(status&24)!=0);
        }
        Fill(pcm,512,320,0,280,512,320,new Color32(29,37,40,255));
        DrawText(pcm,512,320,"CAR",73,288,15,21,Page==0?Green:Muted);
        DrawText(pcm,512,320,"STATUS",293,288,15,21,Page==1?Green:Muted);
        textures[3].SetPixels32(pcm);textures[3].Apply(false,false);
    }
    private void Row(Color32[] p,int row,string label,bool enabled)
    {
        int y=62+row*50;DrawText(p,512,320,label,28,y,16,22,White);
        DrawText(p,512,320,enabled?"ON":"OFF",409,y,16,22,enabled?Green:Muted);
        Fill(p,512,320,25,y+32,485,y+34,new Color32(45,54,55,255));
    }
    private static void Fill(Color32[] p,int w,int h,int x0,int y0,int x1,int y1,Color32 c)
    {
        for(int y=Mathf.Max(0,y0);y<Mathf.Min(h,y1);y++)for(int x=Mathf.Max(0,x0);x<Mathf.Min(w,x1);x++)p[(h-1-y)*w+x]=c;
    }
    private static void Line(Color32[] p,int w,int h,Vector2 a,Vector2 b,Color32 c,int size)
    {
        int steps=Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(a,b)*2));
        for(int i=0;i<=steps;i++){Vector2 v=Vector2.Lerp(a,b,i/(float)steps);int x=Mathf.RoundToInt(v.x),y=Mathf.RoundToInt(v.y);Fill(p,w,h,x-size/2,y-size/2,x+size/2+1,y+size/2+1,c);}
    }
    private static void Disc(Color32[] p,int w,int h,int cx,int cy,int radius,Color32 color)
    {
        for(int y=-radius;y<=radius;y++){int dx=Mathf.FloorToInt(Mathf.Sqrt(radius*radius-y*y));Fill(p,w,h,cx-dx,cy+y,cx+dx+1,cy+y+1,color);}
    }
    private static void CircleOutline(Color32[] p,int w,int h,int cx,int cy,int radius,Color32 color)
    {
        for(int i=0;i<720;i++){float a=i*Mathf.PI/360f;int x=cx+Mathf.RoundToInt(Mathf.Cos(a)*radius),y=cy+Mathf.RoundToInt(Mathf.Sin(a)*radius);Fill(p,w,h,x,y,x+1,y+1,color);}
    }
    private void DrawText(Color32[] p,int w,int h,string value,int x,int y,int width,int height,Color32 color)
    {
        for(int n=0;n<value.Length;n++)
        {
            int glyph=GlyphCharacters.IndexOf(value[n]);if(glyph<0)continue;
            for(int dy=0;dy<height;dy++)for(int dx=0;dx<width;dx++)
            {
                int xx=x+n*width+dx,yy=y+dy;if((uint)xx>=w||(uint)yy>=h)continue;
                int sx=dx*GlyphWidth/width,sy=dy*GlyphHeight/height;
                Color32 mask=glyphs[(GlyphHeight-1-sy)*glyphAtlasWidth+glyph*GlyphWidth+sx];if(mask.a==0)continue;
                int index=(h-1-yy)*w+xx;p[index]=Color32.Lerp(p[index],color,mask.a/255f);
            }
        }
    }
    private void OnDestroy()
    {
        if(materials!=null)foreach(var value in materials)if(value!=null)Destroy(value);
        if(textures!=null)foreach(var value in textures)if(value!=null)Destroy(value);
        if(meshes!=null)foreach(var value in meshes)if(value!=null)Destroy(value);
    }
}

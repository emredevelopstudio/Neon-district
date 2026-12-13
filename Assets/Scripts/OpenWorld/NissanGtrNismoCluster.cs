using System;
using UnityEngine;

// The supplied model has no instrument geometry. This is a compact game-made
// approximation, based on Nissan's 2015 layout, with real live values.
public sealed class NissanGtrNismoCluster : MonoBehaviour
{
    const int Width = 1024, Height = 384;
    PrototypeCarController car;
    Texture2D texture;
    Color32[] original, pixels;
    Material material;
    Mesh mesh;
    float nextUpdate;
    public bool Ready => texture != null && car != null;

    public void Configure(PrototypeCarController controller)
    {
        var bytes = Resources.Load<TextAsset>("VehicleCockpits/NismoR35/cluster");
        var template = Resources.Load<Material>("NeonVillaCityWindow");
        if (controller == null || bytes == null || template == null) return;
        texture = new Texture2D(2,2,TextureFormat.RGBA32,false);
        if (!ImageConversion.LoadImage(texture, bytes.bytes, false) || texture.width != Width || texture.height != Height) { Destroy(texture); texture = null; return; }
        texture.name = "Nismo live instruments"; texture.filterMode = FilterMode.Bilinear;
        original = texture.GetPixels32(); pixels = new Color32[original.Length];
        material = new Material(template) { name = "Nismo instrument face" };
        material.mainTexture = texture;
        if(material.HasProperty("_BaseMap"))material.SetTexture("_BaseMap",texture);
        if(material.HasProperty("_BaseColor"))material.SetColor("_BaseColor",Color.white);
        if(material.HasProperty("_Cull"))material.SetFloat("_Cull",0f);
        if(material.HasProperty("_AlphaClip")) { material.SetFloat("_AlphaClip",1f); material.SetFloat("_Cutoff",.5f); material.EnableKeyword("_ALPHATEST_ON"); }
        if(material.HasProperty("_EmissionMap"))material.SetTexture("_EmissionMap",texture);
        if(material.HasProperty("_EmissionColor")){material.EnableKeyword("_EMISSION");material.SetColor("_EmissionColor",Color.white*.45f);}
        var panel = new GameObject("Nismo instrument panel approximation"); panel.transform.SetParent(controller.transform,false);
        panel.transform.localPosition = new Vector3(-.36f,.22f,.19f);
        panel.transform.SetParent(transform,true);
        mesh = new Mesh { name = "Nismo instrument panel" };
        mesh.vertices = new[] {new Vector3(-.20f,-.075f,0),new Vector3(.20f,-.075f,0),new Vector3(.20f,.075f,0),new Vector3(-.20f,.075f,0)};
        mesh.uv = new[] {new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)};
        mesh.triangles = new[] {0,2,1,0,3,2}; mesh.RecalculateNormals();
        panel.AddComponent<MeshFilter>().sharedMesh=mesh; panel.AddComponent<MeshRenderer>().sharedMaterial=material;
        car=controller; Render();
    }
    void LateUpdate() { if (!Ready || Time.unscaledTime < nextUpdate) return; nextUpdate=Time.unscaledTime+.125f; Render(); }
    void Render()
    {
        Array.Copy(original,pixels,original.Length);
        Needle(230,196,112,Mathf.Clamp01(car.SpeedKmh/340f));
        Needle(550,196,130,Mathf.Clamp01(car.EngineRpm/8000f));
        string gear=car.GearLabel ?? "N"; Digit(830,196,gear.Length>0?gear[0]:'N');
        texture.SetPixels32(pixels); texture.Apply(false,false);
    }
    void Needle(int x,int y,int length,float fraction)
    {
        float angle=(225f-270f*fraction)*Mathf.Deg2Rad;
        int ex=Mathf.RoundToInt(x+Mathf.Cos(angle)*length), ey=Mathf.RoundToInt(y-Mathf.Sin(angle)*length);
        DrawLine(x,y,ex,ey,new Color32(248,74,34,255),3);
    }
    void Digit(int x,int y,char digit)
    {
        // Seven-segment gear indicator on the original-style display.
        string[] patterns={"abcdef","bc","abged","abgcd","fgbc","afgcd","afgecd","abc","abcdefg","abfgcd"};
        string p=digit>='0'&&digit<='9'?patterns[digit-'0']:digit=='R'?"efg":"efc";
        var c=new Color32(240,240,230,255);
        if(p.Contains("a"))DrawLine(x,y,x+36,y,c,4); if(p.Contains("b"))DrawLine(x+36,y,x+36,y+30,c,4);
        if(p.Contains("c"))DrawLine(x+36,y+30,x+36,y+60,c,4); if(p.Contains("d"))DrawLine(x,y+60,x+36,y+60,c,4);
        if(p.Contains("e"))DrawLine(x,y+30,x,y+60,c,4); if(p.Contains("f"))DrawLine(x,y,x,y+30,c,4);
        if(p.Contains("g"))DrawLine(x,y+30,x+36,y+30,c,4);
    }
    void DrawLine(int x0,int y0,int x1,int y1,Color32 color,int width)
    {
        int steps=Mathf.Max(Mathf.Abs(x1-x0),Mathf.Abs(y1-y0));
        for(int i=0;i<=steps;i++)
        {
            float f=steps==0?0:(float)i/steps;int x=Mathf.RoundToInt(Mathf.Lerp(x0,x1,f)),y=Mathf.RoundToInt(Mathf.Lerp(y0,y1,f));
            for(int dy=-width;dy<=width;dy++)for(int dx=-width;dx<=width;dx++)
            {int px=x+dx,py=y+dy;if((uint)px<Width&&(uint)py<Height)pixels[(Height-1-py)*Width+px]=color;}
        }
    }
    void OnDestroy() { if(texture!=null)Destroy(texture);if(material!=null)Destroy(material);if(mesh!=null)Destroy(mesh); }
}

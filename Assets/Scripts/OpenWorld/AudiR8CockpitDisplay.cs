using UnityEngine;

// Update the numbers and tach needle on the R8's original instrument atlas.
// The supplied artwork and original instrument mesh are retained.
[DisallowMultipleComponent]
public sealed class AudiR8CockpitDisplay : MonoBehaviour
{
    const int W=512,H=512;PrototypeCarController car;Texture2D texture;Material material;Color32[] background,pixels;float nextUpdate;int lastSpeed=-1,lastRpm=-1;string lastGear;
    public bool Ready=>texture!=null&&material!=null&&background!=null;
    public void Configure(PrototypeCarController controller)
    {
        if(controller==null||texture!=null)return;
        MeshRenderer display=null;
        foreach(var r in GetComponentsInChildren<MeshRenderer>(true))if(r.sharedMaterial!=null&&r.sharedMaterial.name=="phong2"){if(display!=null){Debug.LogWarning("Audi R8 display surface not unique");return;}display=r;}
        var data=Resources.Load<TextAsset>("AudiR8CockpitAtlas");if(display==null||data==null)return;
        var loaded=new Texture2D(2,2,TextureFormat.RGBA32,false,false);if(!ImageConversion.LoadImage(loaded,data.bytes,false)||loaded.width!=W||loaded.height!=H){Destroy(loaded);return;}
        texture=loaded;texture.name="Audi R8 original live instrument atlas";texture.filterMode=FilterMode.Trilinear;
        background=texture.GetPixels32();pixels=new Color32[background.Length];
        // Erase only the baked red needle on its low-RPM segment. Adjacent
        // dark dial pixels provide a close background without touching labels.
        for(int y=360;y<=389;y++)for(int x=184;x<=219;x++)
        {
            var c=Get(background,x,y);if(c.r>70&&c.r>c.g*1.55f&&c.r>c.b*1.20f)
                Set(background,x,y,Get(background,Mathf.Min(x+3,W-1),Mathf.Min(y+5,H-1)));
        }
        material=new Material(display.sharedMaterial){name="R8 original active instrument atlas"};
        if(material.HasProperty("baseColorTexture"))material.SetTexture("baseColorTexture",texture);
        if(material.HasProperty("emissiveTexture"))material.SetTexture("emissiveTexture",texture);
        if(material.HasProperty("_BaseMap"))material.SetTexture("_BaseMap",texture);
        if(material.HasProperty("_EmissionMap"))material.SetTexture("_EmissionMap",texture);
        material.mainTexture=texture;display.sharedMaterial=material;car=controller;Render();
    }
    void LateUpdate(){if(!Ready||Time.unscaledTime<nextUpdate)return;nextUpdate=Time.unscaledTime+.1f;Render();}
    void Render()
    {
        if(car==null||!Ready)return;int speed=Mathf.Clamp(Mathf.RoundToInt(car.SpeedKmh),0,999);int rpm=Mathf.Clamp(Mathf.RoundToInt(car.EngineRpm/100f)*100,0,10000);string gear=car.GearLabel??"N";
        if(speed==lastSpeed&&rpm==lastRpm&&gear==lastGear)return;lastSpeed=speed;lastRpm=rpm;lastGear=gear;System.Array.Copy(background,pixels,background.Length);
        // These two small rectangles are entirely within the original black
        // centre of the virtual cockpit. Image is vertically inverted by UVs.
        Fill(238,395,36,24,new Color32(0,0,0,255));DrawText(speed.ToString(),256,400,2,new Color32(235,238,236,255));
        Fill(247,380,18,13,new Color32(0,0,0,255));DrawText(gear,256,382,1,new Color32(235,238,236,255));
        float angle=(-150f-240f*Mathf.Clamp01(rpm/10000f))*Mathf.Deg2Rad;
        for(float r=43f;r<70f;r+=.5f){int x=Mathf.RoundToInt(256+Mathf.Cos(angle)*r),y=Mathf.RoundToInt(407+Mathf.Sin(angle)*r);Fill(x,y,2,2,new Color32(222,35,52,255));}
        texture.SetPixels32(pixels);texture.Apply(false,false);
    }
    static Color32 Get(Color32[] p,int x,int y)=>p[(H-1-y)*W+x];
    static void Set(Color32[] p,int x,int y,Color32 c){if(x>=0&&x<W&&y>=0&&y<H)p[(H-1-y)*W+x]=c;}
    void Fill(int x,int y,int w,int h,Color32 c){for(int yy=y;yy<y+h;yy++)for(int xx=x;xx<x+w;xx++)Set(pixels,xx,yy,c);}
    void DrawText(string text,int center,int y,int scale,Color32 c)
    {
        int x=center-text.Length*3*scale;
        // Flip characters vertically to match the original glTF atlas UVs.
        foreach(char ch in text){string bits=Glyph(ch);for(int row=0;row<7;row++)for(int col=0;col<5;col++)if(bits[row*5+col]=='1')Fill(x+col*scale,y+(6-row)*scale,scale,scale,c);x+=6*scale;}
    }
    static string Glyph(char c)
    {
        switch(c){case '0':return "01110100011001110101110011000101110";case '1':return "00100011000010000100001000010001110";case '2':return "01110100010000100010001000100011111";case '3':return "11110000010000101110000010000111110";
        case '4':return "00010001100101010010111110001000010";case '5':return "11111100001111000001000011000101110";case '6':return "00110010001000011110100011000101110";case '7':return "11111000010001000100010000100001000";case '8':return "01110100011000101110100011000101110";case '9':return "01110100011000101111000010001001100";
        case 'P':return "11110100011000111110100001000010000";case 'R':return "11110100011000111110101001001010001";case 'N':return "10001110011010110011100011000110001";case 'D':return "11110100011000110001100011000111110";default:return "00000000000000000000000000000000000";}
    }
    void OnDestroy(){if(texture!=null)Destroy(texture);if(material!=null)Destroy(material);}
}

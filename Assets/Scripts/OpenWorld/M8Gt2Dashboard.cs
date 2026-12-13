using System;
using UnityEngine;

// The delivered interiors have blank gauge faces. Fit live displays to those
// existing apertures and drive them from the selected car's actual telemetry.
public sealed class M8Gt2Dashboard : MonoBehaviour
{
    private const int GlyphWidth=1024, GlyphHeight=96, CellWidth=64;
    private const string Characters="0123456789NRD-";
    private static readonly Vector2[] DigitalScale={new Vector2(341,414),new Vector2(250,414),new Vector2(207,399),new Vector2(174,357),new Vector2(143,303),new Vector2(117,250),new Vector2(121,213),new Vector2(145,178),new Vector2(184,139),new Vector2(235,109),new Vector2(284,96),new Vector2(335,88),new Vector2(404,84)};
    private PrototypeCarController car;
    private bool m8;
    private Texture2D[] textures;
    private Material[] materials;
    private Material screenTemplate;
    private Mesh[] meshes;
    private Color32[] glyphs, m8Background;
    private Color32[][] pixels;
    private int lastSpeed=-1,lastRpm=-1;
    private string lastGear;
    private float nextUpdate;
    public bool Ready => textures != null && textures.Length > 0 && textures[0] != null && glyphs != null;
    public int DisplaySpeed { get; private set; }
    public int DisplayRpm { get; private set; }
    public string DisplayGear { get; private set; }

    public void Configure(PrototypeCarController controller,bool isM8)
    {
        if(controller==null||Ready)return;
        var font=Resources.Load<TextAsset>("G82Cockpit/cluster_glyphs");
        screenTemplate=Resources.Load<Material>("NeonVillaCityWindow");
        Shader shader=screenTemplate!=null?screenTemplate.shader:Shader.Find("Universal Render Pipeline/Unlit");
        if(font==null||shader==null)return;
        var glyphTexture=new Texture2D(2,2,TextureFormat.RGBA32,false,false);
        if(!ImageConversion.LoadImage(glyphTexture,font.bytes,false)||glyphTexture.width!=GlyphWidth||glyphTexture.height!=GlyphHeight){Destroy(glyphTexture);return;}
        glyphs=glyphTexture.GetPixels32();Destroy(glyphTexture); car=controller;m8=isM8;
        int count=m8?1:3;textures=new Texture2D[count];materials=new Material[count];meshes=new Mesh[count];pixels=new Color32[count][];
        if(m8)
        {
            var background=Resources.Load<TextAsset>("G82Cockpit/cluster_background");
            if(background==null)return;
            textures[0]=new Texture2D(2,2,TextureFormat.RGBA32,false,false){name="M8 live digital cluster",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            if(!ImageConversion.LoadImage(textures[0],background.bytes,false)||textures[0].width!=1024||textures[0].height!=512){Destroy(textures[0]);textures[0]=null;return;}
            m8Background=textures[0].GetPixels32();
            pixels[0]=new Color32[m8Background.Length];
            // Fine white graduations in the supplied instrument artwork were
            // barely visible in the dark cockpit. Preserve the black background
            // and original layout while increasing contrast on its markings.
            for(int p=0;p<m8Background.Length;p++)
            {
                Color32 c=m8Background[p];if(Mathf.Max(c.r,Mathf.Max(c.g,c.b))<36)continue;
                c.r=(byte)Mathf.Min(255,Mathf.RoundToInt(c.r*1.4f));c.g=(byte)Mathf.Min(255,Mathf.RoundToInt(c.g*1.4f));c.b=(byte)Mathf.Min(255,Mathf.RoundToInt(c.b*1.4f));m8Background[p]=c;
            }
            // The shared BMW display artwork names another model. Leave its
            // center neutral, preserving the surrounding original scale.
            Fill(m8Background,1024,512,468,78,560,128,new Color32(1,6,10,255));
            MakeScreen(0,shader,new[]{new Vector3(-.555f,.14f,.486f),new Vector3(-.54f,.28f,.515f),new Vector3(-.24f,.28f,.515f),new Vector3(-.225f,.14f,.486f)},false);
        }
        else
        {
            Vector3[] centers={new Vector3(-.43f,.12f,.431f),new Vector3(-.34f,.15f,.435f),new Vector3(-.24f,.12f,.431f)};
            for(int i=0;i<count;i++)
            {
                textures[i]=new Texture2D(256,256,TextureFormat.RGBA32,false,false){name="GT2 live dial "+i,filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
                pixels[i]=new Color32[256*256];
                float radius=i==1?.047f:.041f;MakeScreen(i,shader,new[]{centers[i],new Vector3(radius,radius,0)},true);
            }
        }
        UpdateReadings();
    }
    private void MakeScreen(int index,Shader shader,Vector3[] points,bool circle)
    {
        var obj=new GameObject(m8?"M8 live instruments":"GT2 live dial "+index);obj.transform.SetParent(transform,false);
        var mesh=new Mesh{name=obj.name};meshes[index]=mesh;
        if(!circle)
        {
            mesh.vertices=points;mesh.uv=new[]{new Vector2(0,0),new Vector2(0,1),new Vector2(1,1),new Vector2(1,0)};mesh.triangles=new[]{0,1,2,0,2,3};
        }
        else
        {
            const int segments=64;var verts=new Vector3[segments+1];var uv=new Vector2[segments+1];var tris=new int[segments*3];
            verts[0]=points[0];uv[0]=new Vector2(.5f,.5f);
            for(int i=0;i<segments;i++)
            {
                float a=i*Mathf.PI*2f/segments;float x=Mathf.Cos(a),y=Mathf.Sin(a);
                verts[i+1]=points[0]+new Vector3(x*points[1].x,y*points[1].y,0);uv[i+1]=new Vector2(.5f+.5f*x,.5f+.5f*y);
                tris[i*3]=0;tris[i*3+1]=i+1;tris[i*3+2]=(i+1)%segments+1;
            }
            mesh.vertices=verts;mesh.uv=uv;mesh.triangles=tris;
        }
        mesh.RecalculateNormals();mesh.RecalculateBounds();
        var material=screenTemplate!=null?new Material(screenTemplate):new Material(shader);material.name=obj.name;material.mainTexture=textures[index];materials[index]=material;
        if(material.HasProperty("_BaseMap"))material.SetTexture("_BaseMap",textures[index]);
        if(material.HasProperty("_BaseColor"))material.SetColor("_BaseColor",Color.white);
        if(material.HasProperty("_Cull"))material.SetFloat("_Cull",0);
        if(material.HasProperty("_EmissionMap"))material.SetTexture("_EmissionMap",textures[index]);
        if(material.HasProperty("_EmissionColor")){material.EnableKeyword("_EMISSION");material.SetColor("_EmissionColor",Color.white*.8f);}
        obj.AddComponent<MeshFilter>().sharedMesh=mesh;obj.AddComponent<MeshRenderer>().sharedMaterial=material;
    }
    private void LateUpdate(){if(!Ready||car==null||Time.unscaledTime<nextUpdate)return;nextUpdate=Time.unscaledTime+.1f;UpdateReadings();}
    private void UpdateReadings()
    {
        if(!Ready)return;
        int speed=Mathf.Clamp(Mathf.RoundToInt(car.SpeedKmh),0,999),rpm=Mathf.Clamp(Mathf.RoundToInt(car.EngineRpm/100f)*100,0,9000);string gear=car.GearLabel??"N";
        DisplaySpeed=speed;DisplayRpm=rpm;DisplayGear=gear;
        if(speed==lastSpeed&&rpm==lastRpm&&gear==lastGear)return;lastSpeed=speed;lastRpm=rpm;lastGear=gear;
        if(m8)
        {
            var px=pixels[0];Array.Copy(m8Background,px,px.Length);
            // Large live speed and gear remain legible behind the wheel; RPM
            // is also numeric in addition to its moving scale marker.
            DrawText(px,1024,512,speed.ToString(),220,205,48,70);
            DrawText(px,1024,512,gear,720,195,48,70);
            DrawText(px,1024,512,rpm.ToString(),684,292,22,34);
            DrawMarker(px,speed/330f,false);DrawMarker(px,rpm/8000f,true);
            textures[0].SetPixels32(px);textures[0].Apply(false,false);
        }
        else
        {
            for(int i=0;i<3;i++)
            {
                var px=pixels[i];for(int p=0;p<px.Length;p++)px[p]=new Color32(10,12,15,255);
                int divisions=i==0?8:8;
                for(int k=0;k<=divisions*2;k++)
                {
                    float a=(135f+270f*k/(divisions*2f))*Mathf.Deg2Rad;float cs=Mathf.Cos(a),sn=Mathf.Sin(a);float inside=k%2==0?92f:99f;
                    DrawLine(px,256,256,new Vector2(128+cs*inside,128+sn*inside),new Vector2(128+cs*108,128+sn*108),new Color32(210,210,205,255),2);
                }
                float value=i==0?speed/340f:i==1?rpm/8000f:0f;
                if(i<2)
                {
                    float a=(135f+270f*Mathf.Clamp01(value))*Mathf.Deg2Rad;
                    DrawLine(px,256,256,new Vector2(128,128),new Vector2(128+Mathf.Cos(a)*92,128+Mathf.Sin(a)*92),new Color32(240,38,24,255),3);
                }
                DrawText(px,256,256,i==0?speed.ToString():i==1?(rpm/1000).ToString():gear,100,160,19,28);
                textures[i].SetPixels32(px);textures[i].Apply(false,false);
            }
        }
    }
    private static void Fill(Color32[] p,int w,int h,int x0,int y0,int x1,int y1,Color32 c)
    {for(int y=Mathf.Max(0,y0);y<Mathf.Min(h,y1);y++)for(int x=Mathf.Max(0,x0);x<Mathf.Min(w,x1);x++)p[(h-1-y)*w+x]=c;}
    private static void DrawMarker(Color32[] p,float value,bool right)
    {
        float total=0;for(int i=1;i<DigitalScale.Length;i++)total+=Vector2.Distance(DigitalScale[i-1],DigitalScale[i]);
        float remaining=Mathf.Clamp01(value)*total;int segment=0;
        for(;segment<DigitalScale.Length-2;segment++){float length=Vector2.Distance(DigitalScale[segment],DigitalScale[segment+1]);if(remaining<=length)break;remaining-=length;}
        Vector2 a=DigitalScale[segment],b=DigitalScale[segment+1],tangent=(b-a).normalized;
        Vector2 pos=Vector2.Lerp(a,b,remaining/Vector2.Distance(a,b));Vector2 normal=new Vector2(-tangent.y,tangent.x);if(normal.x<0)normal=-normal;
        if(right){pos.x=1024-pos.x;normal.x=-normal.x;}
        DrawLine(p,1024,512,pos,pos+normal*13,new Color32(240,56,42,255),3);
    }
    private static void DrawLine(Color32[] p,int w,int h,Vector2 a,Vector2 b,Color32 color,int size)
    {
        int steps=Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(a,b)*2));
        for(int i=0;i<=steps;i++) {Vector2 v=Vector2.Lerp(a,b,i/(float)steps);int x=Mathf.RoundToInt(v.x),y=Mathf.RoundToInt(v.y);Fill(p,w,h,x-size/2,y-size/2,x+size/2+1,y+size/2+1,color);}
    }
    private void DrawText(Color32[] p,int w,int h,string value,int x,int y,int width,int height)
    {
        for(int n=0;n<value.Length;n++)
        {
            int glyph=Characters.IndexOf(value[n]);if(glyph<0)continue;
            for(int dy=0;dy<height;dy++)for(int dx=0;dx<width;dx++)
            {
                int xx=x+n*width+dx,yy=y+dy;if((uint)xx>=w||(uint)yy>=h)continue;
                int sx=dx*CellWidth/width,sy=dy*GlyphHeight/height;Color32 c=glyphs[(GlyphHeight-1-sy)*GlyphWidth+glyph*CellWidth+sx];
                if(c.a==0)continue;int index=(h-1-yy)*w+xx;Color32 old=p[index];float alpha=c.a/255f;p[index]=Color32.Lerp(old,c,alpha);
            }
        }
    }
    private void OnDestroy()
    {
        if(materials!=null)foreach(var m in materials)if(m!=null)Destroy(m);
        if(textures!=null)foreach(var t in textures)if(t!=null)Destroy(t);
        if(meshes!=null)foreach(var mesh in meshes)if(mesh!=null)Destroy(mesh);
    }
}

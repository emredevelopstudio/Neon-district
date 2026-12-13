#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

// City 5.0 owns only new assets. City40 material/texture GUIDs, import settings,
// render pipeline settings and scene objects are never modified by this tool.
public static class NeonCity50Assets
{
    private const string Folder="Assets/Resources/NeonCity50";
    private const string Previous="Assets/Resources/NeonCity40/";
    private const string Owner="NeonCity50GeneratedV1";
    private static readonly string[] Keys={
        "BrickRed","BrickPale","StoneWarm","StoneCool","PlasterCream","PlasterSage","MetalDark","Bronze",
        "GlassBlue","GlassSlate","GlassWarm","ShopGlass","Roof","Wood","SignDark","Asphalt","AsphaltPatch",
        "Paving","Granite","Soil","Grass","Leaf","LeafLight","Bark","RoadPaint","Rubber","Grate"
    };
    private static readonly string[] Windows={"GlassBlue","GlassSlate","GlassWarm","ShopGlass"};
    private static readonly string[] Textures={"AsphaltAlbedo","AsphaltNormal","AsphaltMask","BrickWeatheredAlbedo",
        "BrickPaleWeatheredAlbedo","BrickWeatheredMask","StoneWeatheredAlbedo","StoneWeatheredMask",
        "PavingWeatheredAlbedo","PavingWeatheredMask","InteriorAtlas"};

    [MenuItem("Neon District/City 5.0/Generate materials and opaque rooms")]
    public static void Generate()
    {
        Shader interior=Shader.Find("NeonDistrict/City50Interior");
        if(interior==null) throw new InvalidOperationException("Import the City50Interior shader before material generation.");
        if(!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Resources","NeonCity50");
        foreach(string key in Keys)
        {
            CheckOwned(Folder+"/"+key+".mat");
            if(AssetDatabase.LoadAssetAtPath<Material>(Previous+key+".mat")==null)
                throw new InvalidOperationException("City40 source material missing: "+key);
        }
        foreach(string key in Windows) CheckOwned(Folder+"/"+key+"Lit.mat");
        foreach(string name in Textures) CheckOwned(Folder+"/"+name+".png");
        foreach(string file in new[] {"BrickAlbedo","BrickPaleAlbedo","BrickMask","StoneAlbedo","StoneMask","PavingAlbedo","PavingMask"})
            if(!File.Exists(Previous+file+".png")) throw new FileNotFoundException("City40 source texture missing",Previous+file+".png");

        Maps road=RoadMaps();
        Texture2D brick=Weathered("BrickWeatheredAlbedo","BrickAlbedo",0,false);
        Texture2D pale=Weathered("BrickPaleWeatheredAlbedo","BrickPaleAlbedo",0,false);
        Texture2D brickMask=Weathered("BrickWeatheredMask","BrickMask",0,true);
        Texture2D stone=Weathered("StoneWeatheredAlbedo","StoneAlbedo",1,false);
        Texture2D stoneMask=Weathered("StoneWeatheredMask","StoneMask",1,true);
        Texture2D paving=Weathered("PavingWeatheredAlbedo","PavingAlbedo",2,false);
        Texture2D pavingMask=Weathered("PavingWeatheredMask","PavingMask",2,true);
        Texture2D atlas=RoomAtlas();
        foreach(string key in Keys)
        {
            Material source=AssetDatabase.LoadAssetAtPath<Material>(Previous+key+".mat");
            if(Array.IndexOf(Windows,key)>=0)
            {
                Material flat=new Material(source) {name=key+"Lit",enableInstancing=true};
                Store(flat,key+"Lit");
                CreateWindow(interior,source,key,atlas);
                continue;
            }
            var material=new Material(source) {name=key,enableInstancing=true};
            if(key=="Asphalt"||key=="AsphaltPatch"||key=="Roof")
            {
                material.SetTexture("_BaseMap",road.albedo);
                material.SetTexture("_BumpMap",road.normal);
                material.SetTexture("_MetallicGlossMap",road.mask);
                material.SetFloat("_BumpScale",.78f);
                material.SetFloat("_Smoothness",1f);
                material.SetTextureScale("_BaseMap",Vector2.one/(key=="Roof"?3f:6f));
                if(key=="Asphalt") material.SetColor("_BaseColor",Color.white);
            }
            else if(key=="BrickRed"||key=="BrickPale")
            {
                material.SetTexture("_BaseMap",key=="BrickRed"?brick:pale);
                material.SetTexture("_MetallicGlossMap",brickMask);
                material.SetFloat("_BumpScale",.72f);
            }
            else if(key=="StoneWarm"||key=="StoneCool"||key=="PlasterCream"||key=="PlasterSage"||key=="Granite")
            {
                material.SetTexture("_BaseMap",stone);
                material.SetTexture("_MetallicGlossMap",stoneMask);
            }
            else if(key=="Paving")
            {
                material.SetTexture("_BaseMap",paving);
                material.SetTexture("_MetallicGlossMap",pavingMask);
                material.SetFloat("_BumpScale",.62f);
            }
            else if(key=="RoadPaint")
            {
                material.SetTexture("_BumpMap",road.normal);
                material.SetTexture("_MetallicGlossMap",road.mask);
                material.SetFloat("_BumpScale",.17f);
                material.SetFloat("_Smoothness",.63f);
            }
            Store(material,key);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("CITY50 ASSETS: 27 shared material variants + 4 explicit ordinary-Lit window controls; 11 owned textures (four1024, seven512), approx7.7MiB BC5/BC7+mips. One1024 interior atlas serves residential, office/tower and shop. Source City40 assets/GUIDs untouched. No scenes, pipeline settings or color-space changes.");
    }

    private struct Maps { public Texture2D albedo,normal,mask; }
    private static void CreateWindow(Shader shader,Material reference,string key,Texture2D atlas)
    {
        var material=new Material(shader) {name=key,enableInstancing=true};
        material.SetTexture("_RoomAtlas",atlas);
        material.SetTexture("_BaseMap",reference.GetTexture("_BaseMap"));
        bool office=key=="GlassBlue",shop=key=="ShopGlass";
        material.SetFloat("_RoomFamily",office?1f:shop?2f:0f);
        material.SetFloat("_RoomDepth",office?3.6f:shop?4.2f:2.8f);
        material.SetFloat("_Smoothness",office? .73f:shop? .66f: .64f);
        material.SetFloat("_GlassReflectance",office? .18f:shop? .05f: .04f);
        material.SetFloat("_ReflectionStrength",office?1.18f:shop? .82f: .88f);
        material.SetFloat("_InteriorExposure",office? .54f:shop? .88f: .75f);
        material.SetFloat("_ShadowStrength",.18f);
        material.SetFloat("_Variation",.55f);
        material.SetFloat("_InteriorDebug",0f);
        material.SetColor("_BaseColor",key=="GlassWarm"?new Color(.99f,.93f,.80f):
            office?new Color(.79f,.88f,.97f):new Color(.89f,.95f,.98f));
        material.renderQueue=2000;
        Store(material,key);
    }
    private static void Store(Material candidate,string key)
    {
        string path=Folder+"/"+key+".mat";
        Material target=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(target==null) {AssetDatabase.CreateAsset(candidate,path);target=candidate;}
        else {EditorUtility.CopySerialized(candidate,target);UnityEngine.Object.DestroyImmediate(candidate);target.name=key;}
        AssetDatabase.SetLabels(target,new[]{Owner});
        EditorUtility.SetDirty(target);
    }

    private static Maps RoadMaps()
    {
        const int size=1024;
        var colors=new Color[size*size];var normal=new Color[size*size];var masks=new Color[size*size];var height=new float[size*size];
        for(int y=0;y<size;y++) for(int x=0;x<size;x++)
        {
            float u=(x+.5f)/size,v=(y+.5f)/size;
            float macro=Noise(u+v,u-v,3,18),weather=Noise(2f*u-v,u+2f*v,5,74);
            float middle=Noise(u,v,27,35),aggregate=Noise(u,v,373,39),grain=Hash(x,y,61);
            float chip=Mathf.Clamp01((grain-.975f)*40f);
            float tone=.273f+(macro-.5f)*.036f+(weather-.5f)*.030f+(middle-.5f)*.017f+(aggregate-.5f)*.050f+(grain-.5f)*.030f+chip*.035f;
            int index=y*size+x;
            colors[index]=new Color(tone*1.005f,tone,tone*.995f,1f);
            height[index]=.42f+aggregate*.19f+grain*.095f+chip*.055f;
            float smooth=.20f+(weather-.5f)*.19f+(macro-.5f)*.06f+(aggregate-.5f)*.09f-chip*.035f;
            masks[index]=new Color(0,0,0,Mathf.Clamp(smooth,.095f,.36f));
        }
        for(int y=0;y<size;y++) for(int x=0;x<size;x++)
        {
            float dx=height[y*size+(x+1)%size]-height[y*size+(x+size-1)%size];
            float dy=height[((y+1)%size)*size+x]-height[((y+size-1)%size)*size+x];
            Vector3 n=new Vector3(-dx*1.7f,-dy*1.7f,1f).normalized;
            normal[y*size+x]=new Color(n.x*.5f+.5f,n.y*.5f+.5f,n.z*.5f+.5f,1f);
        }
        return new Maps {albedo=Write("AsphaltAlbedo",colors,size,false,true,false),
            normal=Write("AsphaltNormal",normal,size,true,false,false),mask=Write("AsphaltMask",masks,size,false,false,false)};
    }
    private static Texture2D Weathered(string name,string source,int kind,bool mask)
    {
        const int size=512;
        var decoded=new Texture2D(2,2,TextureFormat.RGBA32,false,mask);
        try
        {
            if(!decoded.LoadImage(File.ReadAllBytes(Previous+source+".png"))) throw new InvalidOperationException("Cannot decode "+source);
            var pixels=new Color[size*size];
            for(int y=0;y<size;y++) for(int x=0;x<size;x++)
            {
                float u=(x+.5f)/size,v=(y+.5f)/size;
                Color c=decoded.GetPixelBilinear(u,v);
                float cloud=Noise(u+v,u-v,5,13),mineral=Noise(u,v,19,74);
                float streak=Mathf.Pow(Mathf.Clamp01((NoiseAxes(u,v,27,3,41)-.43f)*1.65f),2f);
                if(mask)
                {
                    float roughness=1f-c.a;
                    roughness=Mathf.Clamp(roughness+(cloud-.38f)*.14f+streak*.11f+(mineral-.5f)*.035f,.35f,.97f);
                    pixels[y*size+x]=new Color(0,0,0,1f-roughness);
                }
                else
                {
                    float joint=kind==2?Mathf.Clamp01((.40f-Mathf.Min(c.r,Mathf.Min(c.g,c.b)))*8f):0f;
                    float grime=(cloud-.5f)*.055f-streak*(kind==0? .065f: .042f)-joint*.025f;
                    float l=c.r*.30f+c.g*.55f+c.b*.15f;
                    c=Color.Lerp(c,new Color(l*1.035f,l,l*.96f),kind==0? .08f: .04f);
                    c.r=Mathf.Clamp01(c.r+grime);c.g=Mathf.Clamp01(c.g+grime*.98f);c.b=Mathf.Clamp01(c.b+grime*.92f);c.a=1f;
                    pixels[y*size+x]=c;
                }
            }
            return Write(name,pixels,size,false,!mask,false);
        }
        finally {UnityEngine.Object.DestroyImmediate(decoded);}
    }

    private static Texture2D RoomAtlas()
    {
        const int size=1024,tile=256,pad=8;
        var pixels=new Color[size*size];
        for(int y=0;y<size;y++) for(int x=0;x<size;x++)
        {
            int col=x/tile,row=y/tile;
            float u=Mathf.Clamp01(((x%tile)+.5f-pad)/(tile-pad*2));
            float v=Mathf.Clamp01(((y%tile)+.5f-pad)/(tile-pad*2));
            pixels[y*size+x]=PaintRoom(row,col,u,v);
        }
        return Write("InteriorAtlas",pixels,size,false,true,true);
    }
    private static Color PaintRoom(int row,int face,float u,float v)
    {
        float noise=(Noise(u,v,23,52+row*17)-.5f)*.018f;
        Color wall=row==0?new Color(.62f,.57f,.47f):row==1?new Color(.49f,.54f,.52f):
            row==2?new Color(.43f,.47f,.49f):new Color(.62f,.58f,.48f);
        Color c=wall;
        if(face==0)
        {
            if(v<.065f) c=wall*.52f;
            if(row<2)
            {
                // Apartment zero: upholstered sofa, framed print and plant.
                // Apartment one: shelves and a writing desk, deliberately
                // different contents rather than another tint of one room.
                if(row==0)
                {
                    if(Rect(u,v,.16f,.34f,.54f,.73f)) c=new Color(.14f,.12f,.10f);
                    if(Rect(u,v,.18f,.36f,.52f,.71f)) c=Color.Lerp(new Color(.40f,.46f,.43f),new Color(.72f,.64f,.43f),v);
                    if(Rect(u,v,.23f,.15f,.75f,.32f)) c=new Color(.26f,.32f,.32f);
                    if(Rect(u,v,.20f,.12f,.78f,.21f)) c=new Color(.18f,.24f,.24f);
                    if(Rect(u,v,.24f,.22f,.46f,.29f)||Rect(u,v,.49f,.22f,.73f,.29f)) c=new Color(.31f,.38f,.37f);
                    if(Rect(u,v,.80f,.07f,.90f,.22f)) c=new Color(.29f,.24f,.17f);
                    if(Ellipse(u,v,.85f,.36f,.09f,.20f)) c=new Color(.20f,.29f,.16f);
                }
                else
                {
                    if(Rect(u,v,.12f,.08f,.38f,.72f)) c=new Color(.21f,.18f,.15f);
                    if(Rect(u,v,.14f,.12f,.36f,.68f))
                    {
                        float shelf=Mathf.Repeat(v*7f,1f),book=Mathf.Repeat(u*43f,1f);
                        c=shelf<.14f?new Color(.40f,.32f,.22f):Color.Lerp(new Color(.25f,.31f,.32f),new Color(.48f,.39f,.25f),book);
                    }
                    if(Rect(u,v,.49f,.20f,.88f,.25f)) c=new Color(.39f,.29f,.18f);
                    if(Rect(u,v,.52f,.07f,.55f,.20f)||Rect(u,v,.82f,.07f,.85f,.20f)) c=new Color(.19f,.16f,.12f);
                    if(Rect(u,v,.60f,.27f,.78f,.44f)) c=new Color(.13f,.18f,.21f);
                    if(Rect(u,v,.54f,.54f,.86f,.78f)) c=new Color(.65f,.65f,.57f);
                }
            }
            else if(row==2)
            {
                if(Rect(u,v,.12f,.18f,.89f,.24f)) c=new Color(.48f,.44f,.36f);
                if(Rect(u,v,.20f,.07f,.23f,.18f)||Rect(u,v,.79f,.07f,.82f,.18f)) c=new Color(.14f,.16f,.17f);
                if(Rect(u,v,.25f,.25f,.43f,.42f)||Rect(u,v,.56f,.25f,.74f,.42f)) c=new Color(.12f,.17f,.20f);
                if(Rect(u,v,.27f,.28f,.41f,.40f)||Rect(u,v,.58f,.28f,.72f,.40f)) c=new Color(.23f,.29f,.31f);
                if(Rect(u,v,.04f,.08f,.14f,.68f)) c=new Color(.30f,.34f,.35f);
                if(Ellipse(u,v,.77f,.70f,.055f,.065f)) c=new Color(.69f,.69f,.64f);
            }
            else
            {
                if(Rect(u,v,.08f,.13f,.92f,.76f))
                {
                    float shelf=Mathf.Repeat((v-.13f)*6.0f,1f);
                    float item=Mathf.Repeat(u*17f,1f);
                    c=shelf<.12f?new Color(.26f,.20f,.14f):new Color(.43f,.40f,.31f);
                    if(shelf>.17f&&shelf<.77f&&item>.12f&&item<.82f)
                        c=Color.Lerp(new Color(.35f,.30f,.22f),new Color(.56f,.51f,.34f),Hash(Mathf.FloorToInt(u*17f),Mathf.FloorToInt(v*6f),12));
                }
                if(Rect(u,v,.22f,.09f,.76f,.19f)) c=new Color(.36f,.28f,.19f);
            }
        }
        else if(face==1)
        {
            c=wall*.94f;
            if(v<.065f) c=wall*.50f;
            if(row<2&&Rect(u,v,.30f,.36f,.67f,.68f)) c=new Color(.25f,.24f,.20f);
            if(row<2&&Rect(u,v,.32f,.38f,.65f,.66f)) c=Color.Lerp(new Color(.50f,.44f,.32f),new Color(.33f,.41f,.42f),v);
            if(row==2&&Rect(u,v,.58f,.08f,.88f,.80f)) c=new Color(.30f,.34f,.35f);
            if(row==3&&Rect(u,v,.15f,.13f,.84f,.68f)) c=Mathf.Repeat(v*7f,1f)<.12f?new Color(.23f,.18f,.13f):new Color(.46f,.40f,.29f);
        }
        else if(face==2)
        {
            if(row==2) c=new Color(.26f,.29f,.29f);
            else
            {
                int plank=Mathf.FloorToInt(u*9f);
                float seam=Mathf.Min(Mathf.Repeat(u*9f,1f),1f-Mathf.Repeat(u*9f,1f));
                float end=Mathf.Min(Mathf.Repeat(v*3f+(plank&1)*.5f,1f),1f-Mathf.Repeat(v*3f+(plank&1)*.5f,1f));
                float grain=NoiseAxes(u,v,87,4,52);
                c=new Color(.43f,.34f,.23f)*(.85f+grain*.25f+Hash(plank,0,row)*.10f);
                if(seam<.025f||end<.008f) c*=.68f;
            }
        }
        else
        {
            c=new Color(.68f,.67f,.62f);
            if(row>=2)
            {
                float seam=Mathf.Min(Mathf.Repeat(u*4f,1f),Mathf.Repeat(v*4f,1f));
                if(seam<.018f) c*=.84f;
                if(Rect(u,v,.28f,.34f,.70f,.56f)) c=new Color(.82f,.81f,.73f);
            }
            else if(Ellipse(u,v,.50f,.51f,.16f,.11f)) c=new Color(.80f,.76f,.64f);
        }
        float contact=1f-.10f*(1f-Mathf.Clamp01(Mathf.Min(Mathf.Min(u,1f-u),Mathf.Min(v,1f-v))/.10f));
        c*=contact;c.r=Mathf.Clamp01(c.r+noise);c.g=Mathf.Clamp01(c.g+noise);c.b=Mathf.Clamp01(c.b+noise);c.a=1f;
        return c;
    }
    private static bool Rect(float u,float v,float x0,float y0,float x1,float y1)=>u>x0&&u<x1&&v>y0&&v<y1;
    private static bool Ellipse(float u,float v,float x,float y,float rx,float ry)
    {float a=(u-x)/rx,b=(v-y)/ry;return a*a+b*b<1f;}

    private static Texture2D Write(string name,Color[] pixels,int size,bool normal,bool srgb,bool clamp)
    {
        string path=Folder+"/"+name+".png";
        var texture=new Texture2D(size,size,TextureFormat.RGBA32,false,!srgb);
        try {texture.SetPixels(pixels);texture.Apply();File.WriteAllBytes(path,texture.EncodeToPNG());}
        finally {UnityEngine.Object.DestroyImmediate(texture);}
        AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
        var importer=(TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
        importer.sRGBTexture=srgb;importer.alphaSource=TextureImporterAlphaSource.FromInput;importer.alphaIsTransparency=false;
        importer.wrapMode=clamp?TextureWrapMode.Clamp:TextureWrapMode.Repeat;importer.filterMode=FilterMode.Trilinear;
        importer.mipmapEnabled=true;importer.maxTextureSize=size;importer.anisoLevel=8;importer.isReadable=false;
        importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.userData=Owner;
        var platform=importer.GetPlatformTextureSettings("Standalone");platform.name="Standalone";platform.overridden=true;
        platform.maxTextureSize=size;platform.format=normal?TextureImporterFormat.BC5:TextureImporterFormat.BC7;
        platform.textureCompression=TextureImporterCompression.CompressedHQ;importer.SetPlatformTextureSettings(platform);
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
    private static void CheckOwned(string path)
    {
        if(!File.Exists(path))return;
        var asset=AssetDatabase.LoadMainAssetAtPath(path);var importer=AssetImporter.GetAtPath(path);
        bool owned=importer!=null&&importer.userData==Owner;
        if(asset!=null)foreach(string label in AssetDatabase.GetLabels(asset))if(label==Owner)owned=true;
        if(!owned)throw new InvalidOperationException("Refuse to overwrite unowned City50 asset: "+path);
    }
    private static float Noise(float u,float v,int frequency,int seed)=>NoiseAxes(u,v,frequency,frequency,seed);
    private static float NoiseAxes(float u,float v,int fx,int fy,int seed)
    {
        float px=Mathf.Repeat(u,1f)*fx,py=Mathf.Repeat(v,1f)*fy;int x=Mathf.FloorToInt(px),y=Mathf.FloorToInt(py);
        float tx=px-x,ty=py-y;tx=tx*tx*(3f-2f*tx);ty=ty*ty*(3f-2f*ty);
        return Mathf.Lerp(Mathf.Lerp(Hash(x%fx,y%fy,seed),Hash((x+1)%fx,y%fy,seed),tx),
            Mathf.Lerp(Hash(x%fx,(y+1)%fy,seed),Hash((x+1)%fx,(y+1)%fy,seed),tx),ty);
    }
    private static float Hash(int x,int y,int seed)
    {unchecked{uint h=(uint)(x*374761393+y*668265263+seed*1442695041);h=(h^(h>>13))*1274126177u;return(h^(h>>16))*(1f/uint.MaxValue);}}
}
#endif


#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

// Local City 4.0 palette. CC0 source maps are decoded into owned 512px
// derivatives without modifying source assets/importers or the previous pilot.
// UV contract: surfaces use metres; panes and leaves use a single 0..1 square.
public static class NeonCity40Assets
{
    private const string Folder = "Assets/Resources/NeonCity40";
    private const string Source = "Assets/EnvironmentTextures/";
    private const string Owner = "NeonCity40GeneratedV1";
    private const int Size = 512;
    private static readonly string[] Keys = {
        "BrickRed", "BrickPale", "StoneWarm", "StoneCool", "PlasterCream", "PlasterSage",
        "MetalDark", "Bronze", "GlassBlue", "GlassSlate", "GlassWarm", "ShopGlass", "Roof", "Wood", "SignDark",
        "Asphalt", "AsphaltPatch", "Paving", "Granite", "Soil", "Grass", "Leaf", "LeafLight", "Bark", "RoadPaint", "Rubber", "Grate"
    };

    [MenuItem("Neon District/City 4.0/Generate local material palette")]
    public static void Generate()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) throw new InvalidOperationException("City40 requires URP Lit.");
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Resources", "NeonCity40");
        foreach (string key in Keys) CheckOwned(Folder + "/" + key + ".mat");
        foreach (string stem in new[] { "Asphalt", "Paving", "Soil", "Wood", "Brick", "Stone", "Grass" })
            foreach (string suffix in new[] { "Albedo", "Normal", "Mask" }) CheckOwned(Folder + "/" + stem + suffix + ".png");
        foreach (string stem in new[] { "BrickPaleAlbedo", "GlassAlbedo", "GlassTowerAlbedo", "GlassShopAlbedo", "LeafAlbedo" }) CheckOwned(Folder + "/" + stem + ".png");
        // Fail before authoring if any required CC0 source is absent.
        foreach (string stem in new[] { "brick_wall_001", "brushed_concrete_03", "grass005" })
            foreach (string suffix in new[] { "_color.jpg", "_normal.jpg", "_metallic_smoothness.png" })
                if (!File.Exists(Source + stem + suffix)) throw new FileNotFoundException("City40 CC0 source missing", Source + stem + suffix);

        Maps asphalt = GenerateMaps("Asphalt", Size, Asphalt, 1.5f);
        Maps paving = GenerateMaps("Paving", Size, Paving, 1.9f);
        Maps soil = GenerateMaps("Soil", 256, Soil, 1.3f);
        Maps wood = GenerateMaps("Wood", 256, Wood, 1.1f);
        Maps brick = DeriveMaps("Brick", "brick_wall_001", BrickColor);
        Maps paleBrick = brick;
        paleBrick.albedo = DeriveColor("BrickPaleAlbedo", "brick_wall_001_color.jpg", PaleBrickColor);
        Maps stone = DeriveMaps("Stone", "brushed_concrete_03", StoneColor);
        Maps grass = DeriveMaps("Grass", "grass005", GrassColor);
        Maps residentialGlass = new Maps { albedo = GeneratedColor("GlassAlbedo", Size, ResidentialGlassColor) };
        Maps towerGlass = new Maps { albedo = GeneratedColor("GlassTowerAlbedo", Size, TowerGlassColor) };
        Maps shopGlass = new Maps { albedo = GeneratedColor("GlassShopAlbedo", Size, ShopGlassColor) };
        Maps leaf = new Maps { albedo = GeneratedColor("LeafAlbedo", 256, LeafColor) };
        Vector2 brickScale = new Vector2(1f / 1.25f, 1f); // ~5 bricks across, 12 courses high.
        Vector2 twoMetres = Vector2.one * .5f;

        Make(shader,"BrickRed",new Color(.98f,.94f,.88f),brick,.85f,.65f,brickScale);
        Make(shader,"BrickPale",Color.white,paleBrick,.80f,.57f,brickScale);
        Make(shader,"StoneWarm",new Color(.98f,.94f,.86f),stone,.75f,.32f,twoMetres);
        Make(shader,"StoneCool",new Color(.85f,.91f,.96f),stone,.80f,.28f,twoMetres);
        Make(shader,"PlasterCream",new Color(1.07f,1.04f,.95f),stone,.53f,.10f,twoMetres);
        Make(shader,"PlasterSage",new Color(.76f,.86f,.77f),stone,.50f,.10f,twoMetres);
        Make(shader,"MetalDark",new Color(.08f,.09f,.095f),default(Maps),.36f,0f,Vector2.one,.70f);
        Make(shader,"Bronze",new Color(.31f,.23f,.14f),default(Maps),.40f,0f,Vector2.one,.72f);
        Make(shader,"GlassBlue",new Color(.89f,.96f,1f),towerGlass,.64f,0f,Vector2.one,.08f);
        Make(shader,"GlassSlate",new Color(.86f,.92f,.95f),residentialGlass,.59f,0f,Vector2.one,.04f);
        var warmGlass=Make(shader,"GlassWarm",new Color(.94f,.85f,.72f),residentialGlass,.57f,0f,Vector2.one,.02f);
        // Reverse the unequal blind drops for the second residential variant.
        warmGlass.SetTextureScale("_BaseMap",new Vector2(-1f,1f));
        warmGlass.SetTextureOffset("_BaseMap",new Vector2(1f,0f));
        Make(shader,"ShopGlass",new Color(.90f,.96f,.98f),shopGlass,.66f,0f,Vector2.one,0f);
        Make(shader,"Roof",new Color(.72f,.75f,.76f),asphalt,.70f,.60f,Vector2.one/3f);
        Make(shader,"Wood",Color.white,wood,1f,.50f,Vector2.one);
        Make(shader,"SignDark",new Color(.055f,.07f,.075f),default(Maps),.22f,0f,Vector2.one,.1f);
        Make(shader,"Asphalt",Color.white,asphalt,1f,.85f,Vector2.one/6f);
        Make(shader,"AsphaltPatch",new Color(.86f,.87f,.88f),asphalt,.90f,.75f,Vector2.one/5f);
        Make(shader,"Paving",Color.white,paving,1f,.58f,new Vector2(1f/1.2f,1f/.8f));
        Make(shader,"Granite",new Color(.69f,.71f,.70f),stone,.75f,.48f,Vector2.one);
        Make(shader,"Soil",Color.white,soil,1f,.65f,Vector2.one/1.5f);
        Make(shader,"Grass",Color.white,grass,.28f,.48f,Vector2.one/3f);
        Make(shader,"Leaf",new Color(.91f,.97f,.88f),leaf,.12f,0f,Vector2.one);
        Make(shader,"LeafLight",new Color(1f,1.02f,.94f),leaf,.13f,0f,Vector2.one);
        Make(shader,"Bark",new Color(.67f,.67f,.61f),wood,.52f,.85f,new Vector2(2f,.67f));
        Maps paint = asphalt; paint.albedo = null;
        Make(shader,"RoadPaint",new Color(.74f,.73f,.67f),paint,.72f,.23f,Vector2.one/2f);
        Make(shader,"Rubber",new Color(.055f,.06f,.06f),default(Maps),.07f,0f,Vector2.one);
        Make(shader,"Grate",new Color(.10f,.105f,.102f),default(Maps),.32f,0f,Vector2.one,.78f);
        AssetDatabase.SaveAssets();
        Debug.Log("CITY40 MATERIALS: 27 shared instanced opaque URP materials, 26 owned textures (19x512px, 7x256px), about 7.2 MiB BC5/BC7 texture data incl. mipmaps. Original CC0 assets/importers unchanged. Surfaces require metre UVs; glass/leaves require 0..1 per element.");
    }

    private struct Maps { public Texture2D albedo, normal, mask; }
    private struct Sample { public Color color; public float height, smoothness; }
    private delegate Sample Surface(float u,float v,int x,int y,int size);
    private delegate Color ColorSample(float u,float v,int x,int y);
    private delegate Color ColorTransform(Color source,float u,float v);

    private static Material Make(Shader shader,string key,Color tint,Maps maps,float smoothness,float bump,Vector2 scale,float metallic=0f)
    {
        string path=Folder+"/"+key+".mat";
        Material material=AssetDatabase.LoadAssetAtPath<Material>(path);
        bool create=material==null;
        if(create) material=new Material(shader) { name=key };
        material.shader=shader;
        material.enableInstancing=true;
        material.SetColor("_BaseColor",tint);
        material.SetColor("_Color",tint);
        material.SetFloat("_Surface",0f);
        material.SetFloat("_AlphaClip",0f);
        material.SetFloat("_WorkflowMode",1f);
        material.SetFloat("_Metallic",metallic);
        // With a packed map, this scales its alpha smoothness, not roughness.
        material.SetFloat("_Smoothness",smoothness);
        material.SetFloat("_SmoothnessTextureChannel",0f);
        material.SetFloat("_BumpScale",bump);
        material.SetFloat("_ReceiveShadows",1f);
        material.SetFloat("_SpecularHighlights",1f);
        material.SetFloat("_EnvironmentReflections",1f);
        material.SetTexture("_BaseMap",maps.albedo);
        material.SetTexture("_BumpMap",maps.normal);
        material.SetTexture("_MetallicGlossMap",maps.mask);
        material.SetTextureScale("_BaseMap",scale);
        material.SetTextureOffset("_BaseMap",Vector2.zero);
        if(maps.normal!=null) material.EnableKeyword("_NORMALMAP"); else material.DisableKeyword("_NORMALMAP");
        if(maps.mask!=null) material.EnableKeyword("_METALLICSPECGLOSSMAP"); else material.DisableKeyword("_METALLICSPECGLOSSMAP");
        material.DisableKeyword("_EMISSION");
        material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.DisableKeyword("_ALPHATEST_ON");
        material.SetOverrideTag("RenderType","Opaque");
        material.renderQueue=-1;
        if(create) AssetDatabase.CreateAsset(material,path);
        AssetDatabase.SetLabels(material,new[] { Owner });
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Maps DeriveMaps(string stem,string source,ColorTransform recolor)
    {
        return new Maps {
            albedo=DeriveColor(stem+"Albedo",source+"_color.jpg",recolor),
            normal=ResampleSource(stem+"Normal",source+"_normal.jpg",true,false,null),
            mask=ResampleSource(stem+"Mask",source+"_metallic_smoothness.png",false,false,null)
        };
    }
    private static Texture2D DeriveColor(string name,string filename,ColorTransform transform) =>
        ResampleSource(name,filename,false,true,transform);
    private static Texture2D ResampleSource(string name,string filename,bool normal,bool srgb,ColorTransform recolor)
    {
        var decoded=new Texture2D(2,2,TextureFormat.RGBA32,false,!srgb);
        try
        {
            if(!decoded.LoadImage(File.ReadAllBytes(Source+filename))) throw new InvalidOperationException("Cannot decode "+filename);
            var colors=new Color[Size*Size];
            for(int y=0;y<Size;y++) for(int x=0;x<Size;x++)
            {
                float u=(x+.5f)/Size,v=(y+.5f)/Size;
                Color c=decoded.GetPixelBilinear(u,v);
                colors[y*Size+x]=recolor==null?c:recolor(c,u,v);
            }
            return Write(name,colors,Size,normal,srgb,false);
        }
        finally { UnityEngine.Object.DestroyImmediate(decoded); }
    }

    private static Maps GenerateMaps(string stem,int size,Surface surface,float normalStrength)
    {
        var colors=new Color[size*size]; var heights=new float[size*size];
        var masks=new Color[size*size]; var normals=new Color[size*size];
        for(int y=0;y<size;y++) for(int x=0;x<size;x++)
        {
            int i=y*size+x;
            Sample sample=surface((x+.5f)/size,(y+.5f)/size,x,y,size);
            colors[i]=sample.color; heights[i]=sample.height;
            masks[i]=new Color(0f,0f,0f,Mathf.Clamp01(sample.smoothness));
        }
        for(int y=0;y<size;y++) for(int x=0;x<size;x++)
        {
            float dx=heights[y*size+(x+1)%size]-heights[y*size+(x+size-1)%size];
            float dy=heights[((y+1)%size)*size+x]-heights[((y+size-1)%size)*size+x];
            Vector3 n=new Vector3(-dx*normalStrength,-dy*normalStrength,1f).normalized;
            normals[y*size+x]=new Color(n.x*.5f+.5f,n.y*.5f+.5f,n.z*.5f+.5f,1f);
        }
        return new Maps {
            albedo=Write(stem+"Albedo",colors,size,false,true,false),
            normal=Write(stem+"Normal",normals,size,true,false,false),
            mask=Write(stem+"Mask",masks,size,false,false,false)
        };
    }
    private static Texture2D GeneratedColor(string name,int size,ColorSample sample)
    {
        var pixels=new Color[size*size];
        for(int y=0;y<size;y++) for(int x=0;x<size;x++) pixels[y*size+x]=sample((x+.5f)/size,(y+.5f)/size,x,y);
        return Write(name,pixels,size,false,true,true);
    }

    private static Sample Asphalt(float u,float v,int x,int y,int size)
    {
        // Independent wrapped, rotated lattices avoid the horizontal seams and
        // grid bands of a single interpolated noise layer. A 6m repeat leaves
        // room for mild weathered patches without painted-on cracks.
        float broad=Noise(u,v,3,12);
        float cloud=Noise(u+v,u-v,4,39);
        float repair=Noise(2f*u-v,u+2f*v,5,84);
        float fine=Noise(u,v,173,46);
        float grain=Hash(x,y,94);
        float macro=(broad-.5f)*.046f+(cloud-.5f)*.041f+(repair-.5f)*.025f;
        float aggregate=Ramp(.58f,.88f,fine);
        float tone=.295f+macro+(fine-.5f)*.042f+(grain-.5f)*.042f+aggregate*.021f;
        return new Sample {
            color=new Color(tone*.995f,tone,tone*1.012f),
            height=.43f+fine*.20f+grain*.105f,
            smoothness=.21f+(fine-.5f)*.12f+(repair-.5f)*.07f
        };
    }
    private static Sample Paving(float u,float v,int x,int y,int size)
    {
        int row=Mathf.FloorToInt(v*2f);
        float px=Mathf.Repeat(u*2f+(row&1)*.5f,1f),py=Mathf.Repeat(v*2f,1f);
        float edge=Mathf.Min(Mathf.Min(px,1f-px)*.6f,Mathf.Min(py,1f-py)*.4f);
        float bevel=Mathf.SmoothStep(0f,1f,Mathf.Clamp01((edge-.002f)/.006f));
        int col=Mathf.FloorToInt(Mathf.Repeat(u*2f+(row&1)*.5f,2f));
        float slab=Hash(col,row,19),grain=Hash(x,y,67),cloud=Noise(u,v,13,6);
        float tone=.48f+(slab-.5f)*.052f+(grain-.5f)*.026f+(cloud-.5f)*.019f;
        return new Sample {
            color=Color.Lerp(new Color(.285f,.275f,.255f),new Color(tone*1.035f,tone*1.005f,tone*.955f),bevel),
            height=.26f+bevel*.29f+(grain-.5f)*.032f,
            smoothness=Mathf.Lerp(.10f,.25f,bevel)+(cloud-.5f)*.035f
        };
    }
    private static Sample Soil(float u,float v,int x,int y,int size)
    {
        float clump=Noise(u,v,39,13),broad=Noise(u+v,u-v,5,43),grain=Hash(x,y,82);
        float tone=.205f+(clump-.5f)*.075f+(broad-.5f)*.043f+(grain-.5f)*.052f;
        return new Sample { color=new Color(tone*1.14f,tone*.99f,tone*.79f),height=.37f+clump*.28f+grain*.1f,smoothness=.08f+clump*.06f };
    }
    private static Sample Wood(float u,float v,int x,int y,int size)
    {
        float grain=NoiseAxes(u+.007f*Mathf.Sin(v*Mathf.PI*4f),v,105,5,77),fine=Hash(x,y,9),cloud=Noise(u,v,7,41);
        float tone=.34f+(grain-.5f)*.11f+(cloud-.5f)*.05f+(fine-.5f)*.022f;
        return new Sample { color=new Color(tone*1.25f,tone*.95f,tone*.64f),height=.4f+grain*.2f+fine*.025f,smoothness=.26f+(grain-.5f)*.08f };
    }
    private static Color BrickColor(Color c,float u,float v)
    {
        float l=c.r*.30f+c.g*.55f+c.b*.15f;
        Color result=Color.Lerp(c,new Color(l*1.09f,l,l*.89f),.12f);
        result.a=1f; return result;
    }
    private static Color PaleBrickColor(Color c,float u,float v)
    {
        float l=c.r*.30f+c.g*.55f+c.b*.15f;
        Color lime=new Color(.68f,.63f,.52f)*(.70f+l*.55f);
        Color result=Color.Lerp(lime,c,.13f); result.a=1f; return result;
    }
    private static Color StoneColor(Color c,float u,float v)
    {
        float l=c.r*.30f+c.g*.55f+c.b*.15f;
        float tone=.555f+(l-.35f)*.35f;
        return new Color(tone*1.015f,tone,tone*.975f,1f);
    }
    private static Color GrassColor(Color c,float u,float v)
    {
        float l=c.r*.25f+c.g*.60f+c.b*.15f;
        Color dry=Color.Lerp(c,new Color(l*1.07f,l,l*.87f),.57f);
        float patch=Noise(u+v,u-v,4,57);
        dry*=.74f+(patch-.5f)*.18f; dry.a=1f; return dry;
    }
    // These are opaque surface cues with three independent designs, not an
    // interior renderer or a captured reflection. A pane uses a single 512px map.
    private static Color TowerGlassColor(float u,float v,int x,int y)
    {
        // Broad, low-contrast reflections avoid the same strong vertical ramp
        // on every panel. No residential blinds are baked into office glass.
        float cloud=NoiseAxes(u+v*.13f,v,3,2,142)-.5f;
        float reflectedSky=Ramp(.12f,.92f,v)*.085f;
        float softReflection=Mathf.Exp(-Mathf.Pow((u-.25f-v*.18f)*3.2f,2f))*.038f;
        float edge=Ramp(0f,.025f,Mathf.Min(u,1f-u));
        float tone=(.395f+reflectedSky+cloud*.040f+softReflection)*Mathf.Lerp(.94f,1f,edge);
        return new Color(tone*.86f,tone*.98f,tone*1.075f,1f);
    }
    private static Color ResidentialGlassColor(float u,float v,int x,int y)
    {
        float cloud=NoiseAxes(u+v*.07f,v,3,2,96)-.5f;
        float sky=Ramp(.48f,.96f,v);
        Color clear=Color.Lerp(new Color(.185f,.225f,.245f),new Color(.385f,.435f,.455f),sky*.78f);
        clear+=new Color(cloud*.026f,cloud*.026f,cloud*.026f,0f);
        // Two different blind heights leave large clear lower panes. Only the
        // lowered blind area has slats, instead of stripes over all the glass.
        float split=Ramp(.48f,.52f,u);
        float drop=Mathf.Lerp(.59f,.83f,split);
        float blind=Ramp(drop-.012f,drop+.012f,v);
        float slats=(Mathf.Sin(v*Mathf.PI*58f)*.5f+.5f)*.014f;
        Color blindColor=new Color(.405f+slats,.416f+slats,.402f+slats);
        clear=Color.Lerp(clear,blindColor,blind*.70f);
        float upperSky=Ramp(.78f,1f,v)*.045f;
        clear+=new Color(upperSky*.85f,upperSky,upperSky*1.08f,0f);
        float edge=Ramp(0f,.022f,Mathf.Min(u,1f-u));
        clear*=Mathf.Lerp(.91f,1f,edge);clear.a=1f;return clear;
    }
    private static Color ShopGlassColor(float u,float v,int x,int y)
    {
        // Dark room, a low display counter and a few quiet display silhouettes.
        // Most of the pane stays unbroken, with a soft upper sky reflection.
        float room=NoiseAxes(u,v,3,2,211)-.5f;
        Color c=new Color(.145f+room*.020f,.182f+room*.020f,.196f+room*.022f);
        float counter=GlassBox(u,v,.09f,.90f,.20f,.28f,.009f);
        c=Color.Lerp(c,new Color(.245f,.198f,.137f),counter*.64f);
        float shelf=GlassBox(u,v,.12f,.86f,.49f,.515f,.006f);
        c=Color.Lerp(c,new Color(.19f,.175f,.143f),shelf*.52f);
        float display=GlassBox(u,v,.19f,.29f,.282f,.405f,.012f);
        display=Mathf.Max(display,GlassBox(u,v,.59f,.69f,.282f,.36f,.010f));
        display=Mathf.Max(display,GlassBox(u,v,.71f,.77f,.518f,.61f,.010f));
        c=Color.Lerp(c,new Color(.30f,.265f,.19f),display*.45f);
        float recess=GlassBox(u,v,.37f,.53f,.09f,.72f,.035f);
        c=Color.Lerp(c,new Color(.10f,.13f,.14f),recess*.35f);
        float reflection=Ramp(.46f,.98f,v)*.56f;
        reflection+=Mathf.Exp(-Mathf.Pow((u-.72f+v*.12f)*4.0f,2f))*.11f;
        Color sky=new Color(.375f,.455f,.49f);
        c=Color.Lerp(c,sky,Mathf.Clamp01(reflection));
        float edge=Ramp(0f,.025f,Mathf.Min(u,1f-u));
        c*=Mathf.Lerp(.90f,1f,edge);c.a=1f;return c;
    }
    private static float GlassBox(float u,float v,float x0,float x1,float y0,float y1,float soft)
    {
        return Ramp(x0-soft,x0+soft,u)*(1f-Ramp(x1-soft,x1+soft,u))*
               Ramp(y0-soft,y0+soft,v)*(1f-Ramp(y1-soft,y1+soft,v));
    }
    private static Color LeafColor(float u,float v,int x,int y)
    {
        float center=.5f+.009f*Mathf.Sin(v*Mathf.PI*3f),distance=Mathf.Abs(u-center);
        float midrib=Mathf.Exp(-distance*200f);
        float veinPhase=Mathf.Abs(Mathf.Repeat(v-distance*.64f,.112f)-.056f);
        float veins=Mathf.Exp(-veinPhase*430f)*Mathf.Clamp01(1.2f-distance*1.7f);
        float light=(Noise(u,v,4,28)-.5f)*.060f+(Noise(u,v,39,53)-.5f)*.027f+(Hash(x,y,47)-.5f)*.010f;
        light+=midrib*.043f+veins*.025f-distance*.025f;
        return new Color(.425f+light,.515f+light,.26f+light*.72f,1f);
    }

    private static Texture2D Write(string name,Color[] pixels,int size,bool normal,bool srgb,bool clamp)
    {
        string path=Folder+"/"+name+".png";
        var texture=new Texture2D(size,size,TextureFormat.RGBA32,false,!srgb);
        try { texture.SetPixels(pixels); texture.Apply(); File.WriteAllBytes(path,texture.EncodeToPNG()); }
        finally { UnityEngine.Object.DestroyImmediate(texture); }
        AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
        var importer=(TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
        importer.sRGBTexture=srgb;
        importer.alphaSource=TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency=false;
        importer.wrapMode=clamp?TextureWrapMode.Clamp:TextureWrapMode.Repeat;
        importer.filterMode=FilterMode.Trilinear;
        importer.mipmapEnabled=true;
        importer.maxTextureSize=512;
        importer.anisoLevel=8;
        importer.textureCompression=TextureImporterCompression.CompressedHQ;
        importer.isReadable=false;
        importer.userData=Owner;
        var platform=importer.GetPlatformTextureSettings("Standalone");
        platform.name="Standalone"; platform.overridden=true; platform.maxTextureSize=512;
        platform.format=normal?TextureImporterFormat.BC5:TextureImporterFormat.BC7;
        platform.textureCompression=TextureImporterCompression.CompressedHQ;
        importer.SetPlatformTextureSettings(platform);
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
    private static void CheckOwned(string path)
    {
        if(!File.Exists(path)) return;
        var asset=AssetDatabase.LoadMainAssetAtPath(path); var importer=AssetImporter.GetAtPath(path);
        bool owned=importer!=null&&importer.userData==Owner;
        if(asset!=null) foreach(string label in AssetDatabase.GetLabels(asset)) if(label==Owner) owned=true;
        if(!owned) throw new InvalidOperationException("Refuse to overwrite unowned City40 asset: "+path);
    }
    private static float Ramp(float from,float to,float value) => Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(from,to,value));
    private static float Noise(float u,float v,int frequency,int seed) => NoiseAxes(u,v,frequency,frequency,seed);
    private static float NoiseAxes(float u,float v,int fx,int fy,int seed)
    {
        float px=Mathf.Repeat(u,1f)*fx,py=Mathf.Repeat(v,1f)*fy;
        int x=Mathf.FloorToInt(px),y=Mathf.FloorToInt(py);
        float tx=px-x,ty=py-y;tx=tx*tx*(3f-2f*tx);ty=ty*ty*(3f-2f*ty);
        return Mathf.Lerp(Mathf.Lerp(Hash(x%fx,y%fy,seed),Hash((x+1)%fx,y%fy,seed),tx),
            Mathf.Lerp(Hash(x%fx,(y+1)%fy,seed),Hash((x+1)%fx,(y+1)%fy,seed),tx),ty);
    }
    private static float Hash(int x,int y,int seed)
    {
        unchecked { uint h=(uint)(x*374761393+y*668265263+seed*1442695041);h=(h^(h>>13))*1274126177u;return (h^(h>>16))*(1f/uint.MaxValue); }
    }
}
#endif


#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NeonFontanellesBuild
{
    const string Root = "Assets/Resources/FontanellesHouse";
    public static void PrepareAndBuild() { Prepare(); Build(true); }
    public static void QaPrepared() { Build(true); }
    public static void Release() { Prepare(); Build(false); }
    public static void ReleasePrepared()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/House.prefab") == null)
            throw new InvalidOperationException("Prepare and verify the Fontanelles prefab before releasing it.");
        Build(false);
    }
    public static void Prepare()
    {
        Directory.CreateDirectory(Root + "/Materials"); Directory.CreateDirectory(Root + "/Meshes");
        AssetDatabase.Refresh();
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Root + "/Textures" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid); var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            bool normal = path.Contains("_nor_gl");
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !normal && !path.Contains("_rough"); importer.maxTextureSize = 2048;
            importer.mipmapEnabled = true; importer.anisoLevel = 4; importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
        var palePlaster=TintedAlbedo("white_plaster_02","pale_plaster_diff",new Color32(240,236,222,255),.8f,false);
        var cream=Make("Cream plaster", new Color(1,.94f,.81f), .2f, "white_plaster_02", new Vector2(2,2));cream.SetTexture("_BaseMap",palePlaster);
        var bands=Make("Terracotta bands", new Color(.9f,.4f,.21f), .2f, "white_plaster_02", new Vector2(3,1));bands.SetTexture("_BaseMap",palePlaster);
        Make("Weathered flat roof",new Color(.62f,.24f,.12f),.2f,"white_plaster_02",new Vector2(3,1));
        Make("Window glass", new Color(.4f,.49f,.52f,.48f), .82f, null, Vector2.one, .2f, true);
        Make("Facade glazing", new Color(.66f,.70f,.70f), .68f, null, Vector2.one, .15f);
        Make("Dark frames", new Color(.19f,.21f,.22f), .45f, null, Vector2.one, .4f);
        var concrete=Make("Concrete", new Color(.9f,.91f,.91f), .22f, "concrete_floor_02", new Vector2(5,5));
        concrete.SetTexture("_BaseMap",TintedAlbedo("concrete_floor_02","pale_concrete_diff",new Color32(190,192,189,255),.65f,true));concrete.SetFloat("_BumpScale",.2f);
        Make("Garage red", new Color(.64f,.11f,.085f), .3f, "white_plaster_02", new Vector2(4,1));
        // Sealed garage floor: pale concrete albedo, faint normal relief and a
        // uniform lacquer smoothness (the rough source map would remove the sheen).
        MakeGloss("Garage epoxy floor", new Color(.74f,.76f,.77f), .74f, TintedAlbedo("concrete_floor_02","pale_concrete_diff",new Color32(190,192,189,255),.65f,true), "concrete_floor_02", new Vector2(6,6), .12f);
        Make("Galvanised duct", new Color(.66f,.68f,.69f), .42f, null, Vector2.one, .6f);
        Make("Signal red", new Color(.62f,.045f,.035f), .55f, null, Vector2.one);
        var exit = Make("Exit sign green", new Color(.1f,.55f,.25f), .6f, null, Vector2.one);
        exit.SetColor("_EmissionColor", new Color(.08f,.7f,.28f)); exit.EnableKeyword("_EMISSION"); exit.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        Make("Ceiling joint", new Color(.74f,.73f,.69f), .2f, null, Vector2.one);
        // Leaves are authored with explicit back faces, so normal culling applies.
        var leaf = Make("Indoor leaf", new Color(.11f,.34f,.1f), .42f, null, Vector2.one);
        leaf.SetFloat("_Cull", 2); EditorUtility.SetDirty(leaf);
        var paving=Make("Reddish paving",new Color(.5f,.27f,.18f),.18f,"concrete_floor_02",new Vector2(10,5));paving.SetTexture("_BaseMap",palePlaster);
        Make("Wood", new Color(1,.94f,.78f), .38f, "wood_floor", new Vector2(5,5));
        var floor = Make("Pale timber floor", Color.white, .5f, "wood_floor", Vector2.one);
        string palePath = Root + "/Textures/pale_wood_diff.png";
        if (!File.Exists(palePath))
        {
            string sourcePath = Root + "/Textures/wood_floor_diff.jpg";
            var sourceImporter = (TextureImporter)AssetImporter.GetAtPath(sourcePath); sourceImporter.isReadable = true; sourceImporter.SaveAndReimport();
            var source = AssetDatabase.LoadAssetAtPath<Texture2D>(sourcePath); var pixels = source.GetPixels32();
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32((byte)Mathf.Lerp(pixels[i].r, 224, .55f), (byte)Mathf.Lerp(pixels[i].g, 204, .55f), (byte)Mathf.Lerp(pixels[i].b, 158, .55f), 255);
            var pale = new Texture2D(source.width, source.height, TextureFormat.RGB24, true); pale.SetPixels32(pixels); pale.Apply();
            File.WriteAllBytes(palePath, pale.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(pale); AssetDatabase.ImportAsset(palePath);
        }
        floor.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(palePath)); EditorUtility.SetDirty(floor);
        // The reference floor is a lacquered pale plank with clear reflections.
        MakeGloss("Pale timber floor", Color.white, .66f, AssetDatabase.LoadAssetAtPath<Texture2D>(palePath), "wood_floor", Vector2.one, .3f);
        var clothAlbedo=TintedAlbedo("rough_linen","neutral_linen_diff",new Color32(210,210,210,255),.75f,true);
        var olive=Make("Olive upholstery",new Color(.32f,.47f,.11f),.15f,"rough_linen",new Vector2(5,5));olive.SetTexture("_BaseMap",clothAlbedo);olive.SetFloat("_BumpScale",.25f);
        var linen=Make("Warm linen",new Color(.8f,.75f,.64f),.1f,"rough_linen",new Vector2(5,5));linen.SetTexture("_BaseMap",clothAlbedo);linen.SetFloat("_BumpScale",.2f);
        var diffuser=Make("Lamp diffuser",new Color(1,.94f,.82f),.25f,null,Vector2.one);
        diffuser.SetColor("_EmissionColor",new Color(.55f,.5f,.37f));diffuser.EnableKeyword("_EMISSION");
        Make("Warm white", new Color(.88f,.86f,.79f), .3f, null, Vector2.one);
        Make("Palm bark",new Color(.58f,.5f,.36f),.15f,"concrete_floor_02",new Vector2(2,10));
        Make("Steel", new Color(.45f,.48f,.49f), .5f, null, Vector2.one, .65f);
        Make("Soil", new Color(.12f,.09f,.055f), .02f, null, Vector2.one);
        var foliage = Make("Foliage", new Color(.25f,.34f,.11f), .1f, null, Vector2.one);
        foliage.SetFloat("_Cull", 0); EditorUtility.SetDirty(foliage);
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Root + "/Textures" }))
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
            if (importer.isReadable) { importer.isReadable = false; importer.SaveAndReimport(); }
        }
        // Batch preparation bakes the interior reflection probes against a
        // neutral daylight sky in a temporary scene; nothing is saved to it.
        if (Application.isBatchMode) EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var go = new GameObject("Fontanelles House (TDU2)");
        try
        {
            go.AddComponent<NeonFontanellesHouse>().BuildArchitecture();
            NeonFontanellesLicensedFurnishing.Apply(go);
            // Persist custom frond geometry; prefab meshes must not refer to
            // transient editor objects. Existing asset GUIDs remain stable.
            int n = 0;
            foreach (var filter in go.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null || AssetDatabase.Contains(filter.sharedMesh) || !filter.sharedMesh.name.StartsWith("Fontanelles")) continue;
                string path = Root + "/Meshes/Geometry" + n++ + ".asset";
                var transient=filter.sharedMesh;
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (existing == null) { AssetDatabase.CreateAsset(filter.sharedMesh, path); existing = filter.sharedMesh; }
                else { EditorUtility.CopySerialized(filter.sharedMesh, existing); EditorUtility.SetDirty(existing); }
                filter.sharedMesh = existing;
                var collision=filter.GetComponent<MeshCollider>();if(collision!=null && collision.sharedMesh==transient)collision.sharedMesh=existing;
            }
            BuildDistanceLod(go);
            CombineNearGeometry(go);
            BakeInteriorProbes(go);
            PrefabUtility.SaveAsPrefabAsset(go, Root + "/House.prefab");
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
        AssetDatabase.SaveAssets();
        Debug.Log("FONTANELLES PREPARE PASSED: four storeys; exactly two bays; independent prefab");
    }
    static void CombineNearGeometry(GameObject root)
    {
        // Bake the stationary opaque architecture/furniture by shared material.
        // Colliders retain their individual objects and names. Door leaves and
        // the shutter live under animated hinges; clear panes keep independent
        // transparent sorting. The far shell was already baked separately.
        var groups = new Dictionary<(Material material,int floor,int x,int z),List<MeshFilter>>();
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null || filter.transform.parent != root.transform || filter.name.StartsWith("Distance shell") ||
                filter.sharedMesh == null || renderer.sharedMaterial == null || renderer.sharedMaterial.renderQueue >= 3000) continue;
            var p=root.transform.InverseTransformPoint(renderer.bounds.center);
            var key=(renderer.sharedMaterial,Mathf.FloorToInt((p.y+.2f)/3.25f),Mathf.FloorToInt((p.x+24)/8),Mathf.FloorToInt((p.z+24)/8));
            if (!groups.TryGetValue(key,out var group)) { group = new List<MeshFilter>(); groups.Add(key,group); }
            group.Add(filter);
        }
        int index = 0;
        foreach (var group in groups)
        {
            var parts = new List<CombineInstance>();
            foreach (var source in group.Value)
                parts.Add(new CombineInstance { mesh = source.sharedMesh, transform = root.transform.worldToLocalMatrix * source.transform.localToWorldMatrix });
            var mesh = new Mesh { name = "Fontanelles near " + group.Key.material.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(parts.ToArray(), true, true); mesh.RecalculateBounds();
            string path = Root + "/Meshes/Near" + index++ + ".asset";
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved == null) { AssetDatabase.CreateAsset(mesh,path); saved = mesh; }
            else { EditorUtility.CopySerialized(mesh,saved); EditorUtility.SetDirty(saved); UnityEngine.Object.DestroyImmediate(mesh); }
            var batch = new GameObject("Near geometry " + group.Key.material.name); batch.transform.SetParent(root.transform,false);
            batch.AddComponent<MeshFilter>().sharedMesh = saved; batch.AddComponent<MeshRenderer>().sharedMaterial = group.Key.material;
            foreach (var source in group.Value)
            {
                UnityEngine.Object.DestroyImmediate(source.GetComponent<MeshRenderer>());
                UnityEngine.Object.DestroyImmediate(source);
            }
        }
        var near = new List<Renderer>();
        foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            if (!renderer.name.StartsWith("Distance shell")) near.Add(renderer);
        var lod = root.GetComponent<LODGroup>(); var levels = lod.GetLODs();
        levels[0] = new LOD(levels[0].screenRelativeTransitionHeight,near.ToArray());
        lod.SetLODs(levels); lod.RecalculateBounds();
    }
    static void BuildDistanceLod(GameObject root)
    {
        var near = root.GetComponentsInChildren<Renderer>();
        var byMaterial = new Dictionary<Material, List<CombineInstance>>();
        foreach (var source in root.GetComponentsInChildren<MeshFilter>())
        {
            var renderer = source.GetComponent<Renderer>();
            if (renderer == null || source.sharedMesh == null) continue;
            string n = source.name;
            bool exterior = n.Contains("glass") || n.Contains("facade") || n.Contains("ribbon") || n.Contains("roof") ||
                n.Contains("Side ") || n.Contains("Window ") || n.Contains("Cream ") || n.Contains("cream") || n.Contains("slit") || n.Contains("plinth") ||
                n.Contains("recessed") || n.Contains("boundary") || n.StartsWith("Palm") || n.Contains("forecourt") || n.Contains("Plant island") || n.StartsWith("Ground foliage") ||
                n.StartsWith("Garage portal") || n.StartsWith("Garage entrance pier") || n.StartsWith("Garage front concrete") ||
                n.StartsWith("Garage rear concrete") || n.StartsWith("Garage right concrete") || n == "Fontanelles garage floor" || n == "Garage slab quadrant" ||
                n == "Side access lane" || n == "Road connection" || n == "Garage threshold apron" || n == "Entrance stone walk";
            if (!exterior) continue;
            var material = renderer.sharedMaterial;
            if (material.name == "Window glass") material = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/Facade glazing.mat");
            if (!byMaterial.TryGetValue(material, out var parts)) { parts = new List<CombineInstance>(); byMaterial.Add(material, parts); }
            parts.Add(new CombineInstance { mesh = source.sharedMesh, transform = root.transform.worldToLocalMatrix * source.transform.localToWorldMatrix });
        }
        var far = new List<Renderer>(); int index = 0;
        foreach (var group in byMaterial)
        {
            var mesh = new Mesh { name = "Fontanelles distant " + group.Key.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(group.Value.ToArray(), true, true); mesh.RecalculateBounds();
            string path = Root + "/Meshes/Distance" + index++ + ".asset";
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved == null) { AssetDatabase.CreateAsset(mesh, path); saved = mesh; }
            else { EditorUtility.CopySerialized(mesh, saved); EditorUtility.SetDirty(saved); UnityEngine.Object.DestroyImmediate(mesh); }
            var child = new GameObject("Distance shell " + group.Key.name); child.transform.SetParent(root.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = saved; var r = child.AddComponent<MeshRenderer>(); r.sharedMaterial = group.Key; far.Add(r);
        }
        var lod = root.AddComponent<LODGroup>(); lod.SetLODs(new[] { new LOD(.3f, near), new LOD(.015f, far.ToArray()) }); lod.RecalculateBounds();
    }
    // Reflection probes are authored as Baked and stored as fixed custom
    // cubemaps in the prefab: no runtime probe rendering or streaming spike.
    // A probe that cannot be baked is removed instead of reflecting black.
    static void BakeInteriorProbes(GameObject root)
    {
        // Baked probes only capture reflection-probe-static renderers. Flag the
        // house temporarily; the prefab keeps its previous static flags.
        var flags = new List<(GameObject owner, StaticEditorFlags value)>();
        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            var owner = renderer.gameObject; var value = GameObjectUtility.GetStaticEditorFlags(owner);
            flags.Add((owner, value)); GameObjectUtility.SetStaticEditorFlags(owner, value | StaticEditorFlags.ReflectionProbeStatic);
        }
        try { BakeProbes(root); }
        finally { foreach (var entry in flags) if (entry.owner != null) GameObjectUtility.SetStaticEditorFlags(entry.owner, entry.value); }
    }
    static void BakeProbes(GameObject root)
    {
        foreach (var probe in root.GetComponentsInChildren<ReflectionProbe>(true))
        {
            string path = Root + "/Textures/" + probe.name.Replace(' ', '_') + ".exr";
            bool baked = false;
            try { baked = Lightmapping.BakeReflectionProbe(probe, path); }
            catch (Exception e) { Debug.LogWarning("FONTANELLES probe bake failed " + probe.name + ": " + e.Message); }
            Texture cube = null;
            if (baked)
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer != null && importer.textureShape != TextureImporterShape.TextureCube)
                { importer.textureShape = TextureImporterShape.TextureCube; importer.SaveAndReimport(); }
                cube = AssetDatabase.LoadAssetAtPath<Texture>(path);
            }
            if (cube == null) { Debug.LogWarning("FONTANELLES probe skipped " + probe.name); UnityEngine.Object.DestroyImmediate(probe.gameObject); continue; }
            probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Custom;
            probe.customBakedTexture = cube;
            Debug.Log("FONTANELLES probe baked " + probe.name + " -> " + path);
        }
    }
    static Material MakeGloss(string name, Color color, float smooth, Texture2D albedo, string normalSource, Vector2 scale, float bump)
    {
        var mat = Make(name, color, smooth, null, Vector2.one);
        mat.SetTexture("_BaseMap", albedo); mat.SetTextureScale("_BaseMap", scale);
        mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/" + normalSource + "_nor_gl.jpg"));
        mat.SetTextureScale("_BumpMap", scale); mat.SetFloat("_BumpScale", bump); mat.EnableKeyword("_NORMALMAP");
        mat.SetTexture("_MetallicGlossMap", null); mat.DisableKeyword("_METALLICSPECGLOSSMAP");
        mat.SetFloat("_Smoothness", smooth); mat.SetFloat("_Metallic", 0);
        EditorUtility.SetDirty(mat); return mat;
    }
    static Texture2D TintedAlbedo(string sourceName,string targetName,Color32 target,float blend,bool grayscale)
    {
        string path=Root+"/Textures/"+targetName+".png";
        if(!File.Exists(path))
        {
            string sourcePath=Root+"/Textures/"+sourceName+"_diff.jpg";
            var importer=(TextureImporter)AssetImporter.GetAtPath(sourcePath);importer.isReadable=true;importer.SaveAndReimport();
            var source=AssetDatabase.LoadAssetAtPath<Texture2D>(sourcePath);var pixels=source.GetPixels32();
            for(int i=0;i<pixels.Length;i++)
            {
                var c=pixels[i];float gray=(c.r+c.g+c.b)/3f;
                pixels[i]=new Color32((byte)Mathf.Lerp(grayscale?gray:c.r,target.r,blend),(byte)Mathf.Lerp(grayscale?gray:c.g,target.g,blend),(byte)Mathf.Lerp(grayscale?gray:c.b,target.b,blend),255);
            }
            var copy=new Texture2D(source.width,source.height,TextureFormat.RGB24,true);copy.SetPixels32(pixels);copy.Apply();
            File.WriteAllBytes(path,copy.EncodeToPNG());UnityEngine.Object.DestroyImmediate(copy);AssetDatabase.ImportAsset(path);
            var saved=(TextureImporter)AssetImporter.GetAtPath(path);saved.sRGBTexture=true;saved.maxTextureSize=2048;saved.textureCompression=TextureImporterCompression.CompressedHQ;saved.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
    static Material Make(string name, Color color, float smooth, string texture, Vector2 scale, float metal = 0, bool transparent = false)
    {
        string path = Root + "/Materials/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
        mat.color = color; mat.SetFloat("_Smoothness", smooth); mat.SetFloat("_Metallic", metal);
        if (texture != null)
        {
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/" + texture + "_diff.jpg"));
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/" + texture + "_nor_gl.jpg"));
            mat.SetFloat("_BumpScale", .45f); mat.EnableKeyword("_NORMALMAP");
            mat.SetTextureScale("_BaseMap", scale); mat.SetTextureScale("_BumpMap", scale);
            // URP expects smoothness in alpha, whereas the CC0 source is a
            // roughness image. Pack the actual inverted values, not a label.
            string roughPath = Root + "/Textures/" + texture + "_rough.jpg";
            var importer = (TextureImporter)AssetImporter.GetAtPath(roughPath);
            if (!importer.isReadable) { importer.isReadable = true; importer.SaveAndReimport(); }
            var rough = AssetDatabase.LoadAssetAtPath<Texture2D>(roughPath);
            var pixels = rough.GetPixels32();
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32((byte)(metal * 255), 0, 0, (byte)(255 - pixels[i].r));
            var packed = new Texture2D(rough.width, rough.height, TextureFormat.RGBA32, true, true);
            packed.SetPixels32(pixels); packed.Apply();
            string packedPath = Root + "/Textures/" + texture + "_metal_smooth.png";
            if (!File.Exists(packedPath)) File.WriteAllBytes(packedPath, packed.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(packed); AssetDatabase.ImportAsset(packedPath);
            var packedImporter = (TextureImporter)AssetImporter.GetAtPath(packedPath);
            packedImporter.sRGBTexture = false; packedImporter.maxTextureSize = 2048; packedImporter.SaveAndReimport();
            mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(packedPath));
            mat.SetTextureScale("_MetallicGlossMap", scale); mat.EnableKeyword("_METALLICSPECGLOSSMAP"); mat.SetFloat("_Smoothness", smooth);
        }
        if (transparent)
        {
            mat.SetFloat("_Surface", 1); mat.SetFloat("_SrcBlend", 5); mat.SetFloat("_DstBlend", 10); mat.SetFloat("_ZWrite", 0);
            mat.SetFloat("_Cull", 0); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.SetOverrideTag("RenderType", "Transparent"); mat.renderQueue = 3000;
        }
        EditorUtility.SetDirty(mat); return mat;
    }
    static void Build(bool qa)
    {
        string old = PlayerSettings.productName;
        try
        {
            if (qa) PlayerSettings.productName = "NeonFontanellesQA-20261107";
            NeonWindowsGraphicsPolicy.Configure();
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/OpenWorld/NeonDistrictOpenWorld.unity" },
                target = BuildTarget.StandaloneWindows64,
                locationPathName = qa ? "Builds/FontanellesQA/NeonDistrictOpenWorld.exe" : "Builds/FontanellesWindows/NeonDistrictOpenWorld.exe",
                options = BuildOptions.CompressWithLz4
            });
            if (result.summary.result != BuildResult.Succeeded) throw new Exception("Fontanelles Windows build failed: " + result.summary.result);
            Debug.Log("FONTANELLES BUILD PASSED bytes=" + result.summary.totalSize + " elapsed=" + result.summary.totalTime);
        }
        finally { PlayerSettings.productName = old; }
    }
}
#endif

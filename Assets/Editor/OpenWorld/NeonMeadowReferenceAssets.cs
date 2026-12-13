#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Original CC0 plant meshes/photographs, with only scale/alpha packing adapted
// for the resident meadow bank. Does not touch road assets or the saved scene.
public static class NeonMeadowReferenceAssets
{
    const string Bank = "Assets/Resources/NeonNature/";
    const string Output = "Projektmaterial/MeadowReference";
    [MenuItem("Neon District/Landscape/Prepare reference meadow")]
    public static void Prepare()
    {
        Directory.CreateDirectory(Output);
        AssetDatabase.Refresh();
        var inventory = new List<string>();
        PreparePlant("celandine_01", 6, .22f, inventory);
        PreparePlant("shrub_sorrel_01", 7, .23f, inventory);
        PrepareGrassShapes(inventory);
        PrepareSwardCluster(inventory);
        // Fresh spring green while leaving pale seedheads and flowers in the
        // photographs intact; ecological colour variation lives in the shader.
        for (int i = 0; i < 8; i++)
        {
            var material = Resources.Load<Material>("NeonNature/Plant" + i);
            if (material == null) throw new InvalidOperationException("Missing meadow species " + i);
            material.SetColor("_BaseColor", i >= 4 && i != 5 ? new Color(.91f,.96f,.80f) : new Color(.87f,.96f,.70f));
            material.SetFloat("_Freshness", i < 4 || i == 5 ? .78f : .45f);
            material.SetFloat("_FoliageWrap", i < 4 || i == 5 ? .55f : .45f);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
        }
        var distant = Resources.Load<Material>("NeonNature/DistantGrass");
        distant.SetColor("_BaseColor", new Color(.87f,.96f,.70f));
        distant.SetFloat("_Freshness",.78f); distant.SetFloat("_FoliageWrap",.55f);
        EditorUtility.SetDirty(distant);
        File.WriteAllLines(Output + "/ImportedPlants.txt", inventory);
        AssetDatabase.SaveAssets();
    }
    static void PrepareSwardCluster(List<string> inventory)
    {
        const string path="Assets/NeonNatureSources/grass_bermuda_01/grass_bermuda_01_1k.fbx";
        var importer=(ModelImporter)AssetImporter.GetAtPath(path);
        importer.isReadable=true;importer.materialImportMode=ModelImporterMaterialImportMode.None;importer.SaveAndReimport();
        var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var source=model.GetComponentsInChildren<MeshFilter>(true).Single(f=>f.name.EndsWith("_medium_c"));
        var normalized=UnityEngine.Object.Instantiate(source.sharedMesh);var vertices=normalized.vertices;
        for(int i=0;i<vertices.Length;i++)vertices[i]=source.transform.localToWorldMatrix.MultiplyPoint3x4(vertices[i]);
        normalized.vertices=vertices;normalized.RecalculateBounds();var bounds=normalized.bounds;
        for(int i=0;i<vertices.Length;i++)vertices[i]=(vertices[i]-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z))*.19f/bounds.size.y;
        normalized.vertices=vertices;normalized.RecalculateNormals();normalized.RecalculateTangents();normalized.RecalculateBounds();
        var variants=new Mesh[3];
        for(int i=0;i<variants.Length;i++){variants[i]=UnityEngine.Object.Instantiate(normalized);ShapeBlades(variants[i],7+i,false,out _);}
        var instances=new CombineInstance[64];
        for(int i=0;i<instances.Length;i++)
        {
            // Four complete little plants share each irregular rooted tuft.
            // Sixteen joined tufts fill the bed, instead of an 8x8 comb.
            int column=i%8,row=i/8,tuft=column/2+(row/2)*4;
            float heading=tuft*137.508f,phase=tuft*2.399963f;
            float x=(column/2+.5f)*.15f-.3f+(column%2-.5f)*.064f+.012f*Mathf.Sin(phase);
            float z=(row/2+.5f)*.15f-.3f+(row%2-.5f)*.064f+.012f*Mathf.Cos(phase*1.37f);
            float width=.73f+.085f*Mathf.Sin(i*1.31f);
            float height=(.92f+.22f*Mathf.Sin(phase))*(1f+.10f*Mathf.Sin(i*.87f));
            instances[i]=new CombineInstance{mesh=variants[(tuft+i)%3],subMeshIndex=0,transform=Matrix4x4.TRS(
                new Vector3(x,0,z),Quaternion.Euler(0,heading+35*Mathf.Sin(i*1.9f),0),new Vector3(width,height,width))};
        }
        var cluster=new Mesh{name="Plant5"};cluster.CombineMeshes(instances,true,true);cluster.RecalculateBounds();
        // Retain the proven closed-sward footprint after the blade reshaping.
        // This is a local root-bed composition change, never a density increase.
        var v=cluster.vertices;var b=cluster.bounds;
        for(int i=0;i<v.Length;i++){v[i].x=(v[i].x-b.center.x)*.70f/b.size.x;v[i].z=(v[i].z-b.center.z)*.70f/b.size.z;}
        cluster.vertices=v;cluster.RecalculateNormals();cluster.RecalculateTangents();cluster.RecalculateBounds();
        SaveGrassMesh("Plant5",cluster);
        inventory.Add("Plant5: 64 original Bermuda plants in 16 connected irregular tufts, three curved blade variants; 1280 triangles; fixed .70m x .70m footprint; original UVs retained.");
        foreach(var variant in variants)UnityEngine.Object.DestroyImmediate(variant);
        UnityEngine.Object.DestroyImmediate(normalized);
    }
    static Mesh SourceGrass(MeshFilter source,float height)
    {
        var mesh=UnityEngine.Object.Instantiate(source.sharedMesh);var v=mesh.vertices;
        for(int i=0;i<v.Length;i++)v[i]=source.transform.localToWorldMatrix.MultiplyPoint3x4(v[i]);
        mesh.vertices=v;mesh.RecalculateBounds();var b=mesh.bounds;
        for(int i=0;i<v.Length;i++)v[i]=(v[i]-new Vector3(b.center.x,b.min.y,b.center.z))*height/b.size.y;
        mesh.vertices=v;mesh.RecalculateBounds();return mesh;
    }
    static void SaveGrassMesh(string name,Mesh mesh)
    {
        mesh.name=name;var old=AssetDatabase.LoadAssetAtPath<Mesh>(Bank+name+".asset");
        if(old==null)AssetDatabase.CreateAsset(mesh,Bank+name+".asset");
        else{EditorUtility.CopySerialized(mesh,old);UnityEngine.Object.DestroyImmediate(mesh);EditorUtility.SetDirty(old);}
    }
    static void PrepareGrassShapes(List<string> inventory)
    {
        MeshFilter[] Load(string path){var importer=(ModelImporter)AssetImporter.GetAtPath(path);importer.isReadable=true;importer.materialImportMode=ModelImporterMaterialImportMode.None;importer.SaveAndReimport();return AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<MeshFilter>(true);}
        var fine=Load("Assets/NeonLandscapeSources/grass_medium_01/grass_medium_01.fbx");
        var broad=Load("Assets/NeonNatureSources/grass_medium_02/grass_medium_02_1k.fbx");
        for(int species=0;species<4;species++){
            var source=species<2?fine.First(f=>f.name.Contains(species==0?"mid_b_LOD0":"mid_c_LOD0")):broad[species-2];
            var full=SourceGrass(source,.55f);int originalTriangles=full.triangles.Length/3;
            ShapeBlades(full,species,species<2,out int seeds);
            if(full.triangles.Length/3!=originalTriangles)throw new InvalidOperationException("Grass shape refinement changed source triangle count");
            if(species==0&&seeds<4)throw new InvalidOperationException("Original pale seed-head cards were not retained");
            if(species<2){
                var middle=SimplifyShapedGrass(full,species==0?338:452);
                inventory.Add("Medium"+species+": "+middle.triangles.Length/3+" triangles, reshaped original source with matching tips");SaveGrassMesh("Medium"+species,middle);
            }
            inventory.Add("Plant"+species+": "+originalTriangles+" original triangles, curved/narrowed leaf components, "+seeds+" pale seed-head components");
            SaveGrassMesh("Plant"+species,full);
        }
    }
    static void ShapeBlades(Mesh mesh,int variant,bool seedAtlas,out int seedHeads)
    {
        var v=mesh.vertices;var uv=mesh.uv;var triangles=mesh.triangles;var parents=Enumerable.Range(0,triangles.Length/3).ToArray();
        int Root(int i){while(parents[i]!=i){parents[i]=parents[parents[i]];i=parents[i];}return i;}
        var edges=new Dictionary<(int,int),int>();
        for(int triangle=0;triangle<parents.Length;triangle++)for(int side=0;side<3;side++){
            int a=triangles[triangle*3+side],b=triangles[triangle*3+(side+1)%3];var edge=(Math.Min(a,b),Math.Max(a,b));
            if(edges.TryGetValue(edge,out int neighbor))parents[Root(triangle)]=Root(neighbor);else edges[edge]=triangle;
        }
        // A shared root vertex does not merge the five independent Bermuda
        // blades. Shared edges identify each original segmented leaf ribbon.
        var groups=new Dictionary<int,HashSet<int>>();
        for(int t=0;t<triangles.Length;t++){int root=Root(t/3);if(!groups.TryGetValue(root,out var list))groups[root]=list=new HashSet<int>();list.Add(triangles[t]);}
        var originalVertices=(Vector3[])v.Clone();
        seedHeads=0;int component=0;
        foreach(var group in groups.Values){
            float low=float.PositiveInfinity,high=float.NegativeInfinity;Vector2 centreUv=Vector2.zero;
            foreach(int i in group){low=Mathf.Min(low,originalVertices[i].y);high=Mathf.Max(high,originalVertices[i].y);centreUv+=uv[i];}centreUv/=group.Count;
            float span=high-low;if(span<.008f){component++;continue;}
            // These are the actual pale panicle islands in grass_medium_01's
            // original photograph. Their source geometry starts above the stem.
            bool seed=seedAtlas&&low>.30f&&((centreUv.x>.49f&&centreUv.x<.64f&&centreUv.y>.42f&&centreUv.y<.73f)||(centreUv.x>.92f&&centreUv.y>.45f)||(centreUv.x>.81f&&centreUv.y>.78f));
            if(seed)seedHeads++;
            Vector3 root=Vector3.zero,tip=Vector3.zero;int roots=0,tips=0;
            foreach(int i in group){if(originalVertices[i].y<low+span*.09f){root+=originalVertices[i];roots++;}if(originalVertices[i].y>high-span*.09f){tip+=originalVertices[i];tips++;}}root/=roots;tip/=tips;
            Vector3 axis=(tip-root).normalized,side=Vector3.Cross(Vector3.up,axis).normalized;
            if(side.sqrMagnitude<.01f)side=new Vector3(Mathf.Cos(component*2.399963f),0,Mathf.Sin(component*2.399963f));
            Vector3 outward=new Vector3(tip.x-root.x,0,tip.z-root.z).normalized;
            if(outward.sqrMagnitude<.01f)outward=Vector3.Cross(side,Vector3.up);
            float wave=Mathf.Sin(component*1.731f+variant*2.17f);
            float narrow=seed?1.42f:(variant<2?.74f:variant<4?.64f:.82f)+.075f*wave;
            foreach(int i in group){
                Vector3 d=originalVertices[i]-root;float t=Mathf.Clamp01((originalVertices[i].y-low)/span);
                d+=side*(Vector3.Dot(d,side)*(narrow-1));
                if(seed){d.y*=1.14f;d+=side*(.008f*wave*t*t);}
                else{float bend=span*(variant<4?.13f:.19f);d+=(outward*.85f+side*(wave*.45f))*(bend*t*t);d.y-=span*.035f*t*t;}
                v[i]=root+d;
            }
            component++;
        }
        mesh.vertices=v;mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
    }
    static Mesh SimplifyShapedGrass(Mesh source,int budget)
    {
        // Use the previous source-preserving collapse, with a strict old-LOD
        // triangle ceiling. Curvature/seed shaping cannot increase GPU work.
        var v=source.vertices;var uv=source.uv;var triangles=source.triangles;float cell=.035f;
        for(int attempt=0;attempt<14;attempt++,cell*=1.045f){
            var positions=new List<Vector3>();var tex=new List<Vector2>();var indices=new List<int>();var cells=new Dictionary<(int,int,int,int,int),int>();
            int Index(int id){var p=v[id];var t=uv[id];var key=(Mathf.RoundToInt(p.x/cell),Mathf.RoundToInt(p.y/cell),Mathf.RoundToInt(p.z/cell),Mathf.RoundToInt(t.x*16),Mathf.RoundToInt(t.y*16));if(!cells.TryGetValue(key,out int n)){n=positions.Count;cells[key]=n;positions.Add(p);tex.Add(t);}return n;}
            for(int i=0;i<triangles.Length;i+=3){int a=Index(triangles[i]),b=Index(triangles[i+1]),c=Index(triangles[i+2]);if(a!=b&&b!=c&&a!=c)indices.AddRange(new[]{a,b,c});}
            if(indices.Count/3>budget&&attempt<13)continue;
            if(indices.Count/3>budget)throw new InvalidOperationException("Refined grass LOD exceeds previous geometry budget");
            var mesh=new Mesh();mesh.SetVertices(positions);mesh.SetUVs(0,tex);mesh.SetTriangles(indices,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();return mesh;
        }
        throw new InvalidOperationException("Unable to prepare original grass LOD");
    }

    static void PreparePlant(string id, int species, float height, List<string> inventory)
    {
        string folder = "Assets/NeonNatureSources/" + id + "/";
        string modelPath = folder + id + "_2k.fbx";
        var importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
        if (importer == null) throw new InvalidOperationException("Original FBX absent: " + modelPath);
        importer.isReadable = true; importer.importCameras = importer.importLights = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.None; importer.SaveAndReimport();
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        var candidates = model.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null && f.sharedMesh.vertexCount > 0).ToArray();
        foreach (var f in candidates) inventory.Add(id + "/" + f.name + ": " + f.sharedMesh.triangles.Length / 3 + " triangles; " + f.sharedMesh.bounds);
        string diffusePath = folder + id + "_diff_2k.jpg", alphaPath = folder + id + "_alpha_2k.png";
        Texture2D diffuse = Readable(diffusePath, true), alpha = Readable(alphaPath, false);
        // These supplied models are complete multi-leaf plants. Several of the
        // smaller sorrel meshes are individual detached leaves, not groundcover.
        string chosenName = species == 6 ? "celandine_01_e_LOD0" : "shrub_sorrel_01_c";
        var chosen = candidates.Single(f => f.name == chosenName);
        if(species==7)
        {
            // Leaf-only sorrel variants share a flower atlas but contain no
            // flower geometry. Select an original complete flowering specimen
            // by its actual UV triangles, never by the texture's name alone.
            var flowering=new List<MeshFilter>();
            foreach(var candidate in candidates)
            {
                int pink=0,green=0;var indices=candidate.sharedMesh.triangles;var tex=candidate.sharedMesh.uv;
                for(int t=0;t<indices.Length;t+=3)
                {
                    Vector2 at=(tex[indices[t]]+tex[indices[t+1]]+tex[indices[t+2]])/3f;
                    Color colour=diffuse.GetPixelBilinear(at.x,at.y);
                    if(alpha.GetPixelBilinear(at.x,at.y).r<.35f)continue;
                    if(colour.r>colour.g*1.25f&&colour.b>colour.g*1.15f)pink++;
                    if(colour.g>colour.r*1.05f&&colour.g>colour.b*1.2f)green++;
                }
                inventory.Add(candidate.name+": original pink petal triangles="+pink+", green leaf/stem triangles="+green);
                if(pink>=6&&green>=20)flowering.Add(candidate);
            }
            chosen=flowering.OrderBy(f=>f.sharedMesh.triangles.Length).FirstOrDefault();
            if(chosen==null)throw new InvalidOperationException("No complete original flowering sorrel specimen found");
        }
        Mesh mesh = UnityEngine.Object.Instantiate(chosen.sharedMesh);
        var vertices = mesh.vertices;
        for (int i = 0; i < vertices.Length; i++) vertices[i] = chosen.transform.localToWorldMatrix.MultiplyPoint3x4(vertices[i]);
        mesh.vertices = vertices; mesh.RecalculateBounds();
        Bounds bounds = mesh.bounds;
        if (bounds.size.y < .001f) throw new InvalidOperationException("Flat source plant: " + id);
        float scale = height / bounds.size.y;
        for (int i = 0; i < vertices.Length; i++) vertices[i] = (vertices[i] - new Vector3(bounds.center.x,bounds.min.y,bounds.center.z)) * scale;
        mesh.vertices = vertices; mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        mesh.name = "Plant" + species;
        var oldMesh = AssetDatabase.LoadAssetAtPath<Mesh>(Bank + mesh.name + ".asset");
        if (oldMesh == null) AssetDatabase.CreateAsset(mesh, Bank + mesh.name + ".asset");
        else { EditorUtility.CopySerialized(mesh, oldMesh); UnityEngine.Object.DestroyImmediate(mesh); EditorUtility.SetDirty(oldMesh); }
        inventory.Add("SELECTED Plant" + species + ": " + chosen.name + " normalized height=" + height + "m");
        var pixels = diffuse.GetPixels32(); var mask = alpha.GetPixels32();
        if (pixels.Length != mask.Length) throw new InvalidOperationException("Original atlas sizes differ");
        for (int i = 0; i < pixels.Length; i++) pixels[i].a = mask[i].r;
        var packed = new Texture2D(diffuse.width,diffuse.height,TextureFormat.RGBA32,false);
        packed.SetPixels32(pixels); packed.Apply();
        string rgbaPath = folder + "RGBA.png";
        File.WriteAllBytes(rgbaPath, packed.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(packed);
        AssetDatabase.ImportAsset(rgbaPath,ImportAssetOptions.ForceSynchronousImport);
        foreach (string p in new[]{diffusePath,alphaPath,rgbaPath,folder+id+"_nor_gl_2k.exr",folder+id+"_rough_2k.exr"})
        {
            var textureImporter = AssetImporter.GetAtPath(p) as TextureImporter;
            if (textureImporter == null) throw new InvalidOperationException("Original texture absent: " + p);
            bool normal = p.Contains("nor_gl"), data = normal || p.Contains("rough") || p == alphaPath;
            textureImporter.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            textureImporter.sRGBTexture = !data; textureImporter.isReadable = false;
            textureImporter.alphaIsTransparency = p == rgbaPath; textureImporter.mipmapEnabled = true;
            textureImporter.mipMapsPreserveCoverage = p == rgbaPath; textureImporter.alphaTestReferenceValue = .32f;
            textureImporter.filterMode = FilterMode.Trilinear; textureImporter.anisoLevel = 8;
            textureImporter.maxTextureSize = 2048; textureImporter.textureCompression = TextureImporterCompression.CompressedHQ;
            textureImporter.SaveAndReimport();
        }
        var material = new Material(Shader.Find("NeonDistrict/Instanced Meadow Wind")) { name = "Plant" + species, enableInstancing = true };
        material.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(rgbaPath));
        material.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(folder+id+"_nor_gl_2k.exr"));
        material.SetTexture("_RoughnessMap",AssetDatabase.LoadAssetAtPath<Texture2D>(folder+id+"_rough_2k.exr"));
        material.SetFloat("_Cutoff",.32f); material.SetFloat("_Wind",.022f); material.SetFloat("_NormalStrength",.65f);
        material.SetColor("_BaseColor",new Color(.91f,.96f,.80f));material.SetFloat("_Freshness",.45f);material.SetFloat("_FoliageWrap",.45f);
        var oldMaterial = AssetDatabase.LoadAssetAtPath<Material>(Bank+material.name+".mat");
        if (oldMaterial == null) AssetDatabase.CreateAsset(material,Bank+material.name+".mat");
        else { EditorUtility.CopySerialized(material,oldMaterial);UnityEngine.Object.DestroyImmediate(material);EditorUtility.SetDirty(oldMaterial); }
    }
    static Texture2D Readable(string path, bool srgb)
    {
        var importer=(TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType=TextureImporterType.Default;importer.sRGBTexture=srgb;importer.isReadable=true;
        importer.maxTextureSize=2048;importer.textureCompression=TextureImporterCompression.Uncompressed;importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
    public static void Build()
    {
        try
        {
            bool codeOnly=Environment.GetCommandLineArgs().Contains("-neon-meadow-code-only");
            if(!codeOnly)
            {
            bool runtimeOnly=Environment.GetCommandLineArgs().Contains("-neon-meadow-runtime-only");
            if(!runtimeOnly)Prepare();
            else{var flowers=new List<string>();PreparePlant("shrub_sorrel_01",7,.23f,flowers);PrepareGrassShapes(flowers);PrepareSwardCluster(flowers);File.WriteAllLines(Output+"/FlowerValidation.txt",flowers);}
            NeonSwardCanopyBake.Prepare();
            NeonMeadowDistantCanopyBake.Prepare();
            NeonLandscapeAssets.PrepareMeadowReference();
            if(!runtimeOnly)NeonMountainMeadowBake.Bake();
            // Native mesh assets edited in place must have fresh import artifacts
            // before the player is serialized, not only an updated YAML file.
            AssetDatabase.SaveAssets();
            foreach(string path in Directory.GetFiles(Bank,"*.asset"))
                AssetDatabase.ImportAsset(path.Replace('\\','/'),ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)if(OpenWorldLandscape.IsMeadowHillChunk(x,z))
                AssetDatabase.ImportAsset($"Assets/Resources/NeonLandscapeCache/Chunk{x}_{z}.asset",ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
            }
            int cases = NeonInstancedGrass.ValidateInterpolationGrid();
            Debug.Log("MEADOW INTERPOLATION PASS: " + cases);
            string distribution = NeonInstancedGrass.ValidateMeadowDistribution();
            Debug.Log(distribution);
            File.WriteAllText(Output+"/DistributionValidation.txt",distribution);
            // A material binding is part of the ring's source fingerprint. Only
            // refresh it after all three complete meshes compare identically.
            NeonRoadSurfaceAssets.RefreshIdenticalTerrainManifest();
            bool timing = PlayerSettings.enableFrameTimingStats;
            SimulationMode previousSimulation = Physics.simulationMode;
            BuildReport report;
            try
            {
                // Editor contact validators use manual simulation. BuildPlayer
                // serializes that live state, even if DynamicsManager.asset on
                // disk still says FixedUpdate. Ship normal automatic physics;
                // the Windows driving diagnostic independently rejects Script.
                Physics.simulationMode = SimulationMode.FixedUpdate;
                if (Physics.simulationMode != SimulationMode.FixedUpdate)
                    throw new InvalidOperationException("Windows build requires automatic FixedUpdate physics.");
                Debug.Log("MEADOW BUILD PHYSICS: FixedUpdate (previous editor mode="+previousSimulation+")");
                PlayerSettings.enableFrameTimingStats = true;
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                    scenes = new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},
                    locationPathName = "Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe",
                    target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
                });
            }
            finally { PlayerSettings.enableFrameTimingStats = timing; Physics.simulationMode = previousSimulation; AssetDatabase.SaveAssets(); }
            File.WriteAllText(Output+"/Build.txt",$"{report.summary.result}\nErrors={report.summary.totalErrors}\nWarnings={report.summary.totalWarnings}\nSeconds={report.summary.totalTime.TotalSeconds}\nBytes={report.summary.totalSize}\n");
            EditorApplication.Exit(report.summary.result==BuildResult.Succeeded?0:1);
        }
        catch(Exception error){Debug.LogException(error);Directory.CreateDirectory(Output);File.WriteAllText(Output+"/Build-Failure.txt",error.ToString());EditorApplication.Exit(1);}
    }
}
#endif

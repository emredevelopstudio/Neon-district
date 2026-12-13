#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

/// <summary>Bakes the CC0 forest specimens and binds the prepared mature tree crowns for native woodland.</summary>
public static class NeonForestAssets
{
    const string Folder="Assets/Resources/NeonForest/";
    public const string Proof="Projektmaterial/Waelder-20261109";
    static readonly string[] Sources={"pine_sapling_small","fir_sapling_medium","tree_small_02"};
    static readonly string[] Nodes={"pine_sapling_small_a","fir_sapling_medium_a_LOD0","tree_small_02_LOD0"};
    [Serializable] sealed class PhotoManifest {public float[] aspectRatios,heightFractions,baseFractions;}
    static readonly List<string> inventory=new List<string>();
    [MenuItem("Neon District/Landscape/Prepare dense mixed forests")]
    public static void Prepare()
    {
        Directory.CreateDirectory(Folder);Directory.CreateDirectory(Proof);AssetDatabase.Refresh();inventory.Clear();
        var bank=AssetDatabase.LoadAssetAtPath<NeonForestBank>(Folder+"Bank.asset");
        if(bank==null){bank=ScriptableObject.CreateInstance<NeonForestBank>();AssetDatabase.CreateAsset(bank,Folder+"Bank.asset");}
        var manifest=JsonUtility.FromJson<PhotoManifest>(Resources.Load<TextAsset>("NeonRingForest/Manifest").text);
        bank.species=new NeonForestBank.Species[3];
        for(int species=0;species<3;species++)
        {
            string path="Assets/Resources/NeonRidgeNature/"+Sources[species]+"/"+Sources[species]+"_LOD2.gltf";
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Transform specimen=source.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==Nodes[species]);
            // glTFast can promote a single-node scene to its importer-named root.
            if(specimen==null&&species==2)specimen=source.transform;
            if(specimen==null)throw new InvalidOperationException("Missing forest specimen "+Nodes[species]);
            var filters=specimen.GetComponentsInChildren<MeshFilter>(true);
            Bounds bounds=BoundsOf(filters);Vector3 root=RootOf(filters,bounds);
            var data=new NeonForestBank.Species {name=Sources[species],aspect=manifest.aspectRatios[species],
                heightFraction=manifest.heightFractions[species],baseFraction=manifest.baseFractions[species],
                crownOffset=new Vector3(bounds.center.x-root.x,0,bounds.center.z-root.z)/bounds.size.y};
            var nearSource=AssetDatabase.LoadAssetAtPath<GameObject>(path.Replace("_LOD2.gltf","_LOD1.gltf"));
            var nearSpecimen=nearSource.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==Nodes[species])??nearSource.transform;
            data.near=Parts(nearSpecimen.GetComponentsInChildren<MeshFilter>(true),root,bounds.size.y,"Tree"+species+"Near",int.MaxValue,0,true);
            data.middle=Parts(filters,root,bounds.size.y,"Tree"+species+"Middle",int.MaxValue,0,true);
            Stem(filters,root,bounds.size.y,out data.stem,out data.stemRadius);
            data.views=new Material[4];
            for(int view=0;view<4;view++)
            {
                var material=WindMaterial("Tree"+species+"View"+view,Resources.Load<Texture2D>("NeonRingForest/Tree"+species+"_"+view),null,true);
                material.SetFloat("_VolumeNormals",1);material.SetFloat("_Wind",.035f);
                material.SetColor("_BaseColor",new Color(.77f,.84f,.69f));EditorUtility.SetDirty(material);data.views[view]=material;
            }
            bank.species[species]=data;
        }
        var crownMaterial=AssetDatabase.LoadAssetAtPath<Material>(Folder+"WoodlandFoliage.mat");
        NeonForestBank.Part Crown(string name) => new NeonForestBank.Part {
            mesh=AssetDatabase.LoadAssetAtPath<Mesh>(Folder+name+".asset"), material=crownMaterial };
        bank.firCrown=Crown("WoodlandFir");
        bank.broadleafCrown=Crown("WoodlandBroadleaf");
        var quad=new Mesh {name="Forest source-photo quad"};
        quad.vertices=new[]{new Vector3(-.5f,0,0),new Vector3(.5f,0,0),new Vector3(-.5f,1,0),new Vector3(.5f,1,0)};
        quad.uv=new[]{Vector2.zero,Vector2.right,Vector2.up,Vector2.one};quad.triangles=new[]{0,2,1,1,2,3};
        quad.RecalculateNormals();quad.RecalculateTangents();quad.RecalculateBounds();bank.billboard=SaveMesh("Billboard",quad);
        var shrub=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/EnvironmentModels/shrub_02/shrub_02_1k.gltf");
        var shrubFilters=shrub.GetComponentsInChildren<MeshFilter>(true);var sb=BoundsOf(shrubFilters);
        var shrubDiffuse=PackShrubAlpha();
        bank.shrubs=Parts(shrubFilters,RootOf(shrubFilters,sb),sb.size.y,"Shrub",int.MaxValue,0,false,shrubDiffuse);
        PrepareUnderstoryLod(bank);
        bank.ferns=PrepareFern();
        bank.nettles=PrepareGroundPlant("nettle_plant","nettle_plant_medium_a_LOD0","alpha",2100);
        bank.wildflowers=PrepareGroundPlant("periwinkle_plant","periwinkle_plant_01_LOD0","opacity",2400);
        var trail=new Material(Shader.Find("Universal Render Pipeline/Lit")){name="Forest track earth",enableInstancing=true};
        trail.SetTexture("_BaseMap",Resources.Load<Texture2D>("NeonLandscape/gravel_ground_01/gravel_ground_01_diff_2k"));
        trail.SetTexture("_BumpMap",Resources.Load<Texture2D>("NeonLandscape/gravel_ground_01/gravel_ground_01_nor_gl_2k"));
        trail.EnableKeyword("_NORMALMAP");trail.SetFloat("_BumpScale",.7f);trail.SetColor("_BaseColor",new Color(.67f,.59f,.43f));
        trail.SetTextureScale("_BaseMap",new Vector2(.65f,.65f));trail.SetFloat("_Smoothness",.08f);
        bank.trail=SaveMaterial("TrailEarth",trail);
        EditorUtility.SetDirty(bank);AssetDatabase.SaveAssets();
        int total=0,chunks=0,shrubs=0,ferns=0;
        for(int z=0;z<10;z++)for(int x=0;x<10;x++)if(NeonForestLayout.IsVegetatedChunk(x,z))
        {
            total+=BakeChunk(bank,x,z,out int s,out int f);shrubs+=s;ferns+=f;chunks++;
        }
        inventory.Add($"TOTAL chunks={chunks}; trees={total}; shrubs={shrubs}; ferns={ferns}; footprint={chunks} km2; world=10x10km");
        File.WriteAllLines(Proof+"/ForestInventory.txt",inventory);AssetDatabase.SaveAssets();AssetDatabase.Refresh();
        ValidateChangedReservations(bank);
        Debug.Log("DENSE FOREST PREPARED "+inventory[inventory.Count-1]);
    }
    static NeonForestBank.Part[] PrepareGroundPlant(string id,string node,string opacity,int budget)
    {
        string folder="Assets/ForestSources/"+id+"/",textures=folder+"textures/";
        var dataImporter=(TextureImporter)AssetImporter.GetAtPath(textures+id+"_arm_1k.jpg");
        if(dataImporter.sRGBTexture){dataImporter.sRGBTexture=false;dataImporter.SaveAndReimport();}
        AssetDatabase.ImportAsset(folder+id+"_1k.gltf",ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);
        var source=AssetDatabase.LoadAssetAtPath<GameObject>(folder+id+"_1k.gltf");
        if(source==null)throw new InvalidOperationException("Download verified CC0 plant source first: "+id);
        var specimen=source.GetComponentsInChildren<Transform>(true).First(t=>t.name==node);
        var filters=specimen.GetComponentsInChildren<MeshFilter>(true);Bounds bounds=BoundsOf(filters);
        var groups=new Dictionary<Material,List<CombineInstance>>();
        foreach(var filter in filters)
        {
            var materials=filter.GetComponent<Renderer>().sharedMaterials;
            for(int sub=0;sub<filter.sharedMesh.subMeshCount;sub++)
            {
                var material=materials[sub];if(!groups.TryGetValue(material,out var list))groups[material]=list=new List<CombineInstance>();
                list.Add(new CombineInstance{mesh=filter.sharedMesh,subMeshIndex=sub,transform=
                    Matrix4x4.Scale(Vector3.one/bounds.size.y)*Matrix4x4.Translate(-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z))*filter.transform.localToWorldMatrix});
            }
        }
        var diffuse=new Texture2D(2,2,TextureFormat.RGBA32,false);var mask=new Texture2D(2,2,TextureFormat.RGBA32,false);
        Texture2D rgba;
        try
        {
            diffuse.LoadImage(File.ReadAllBytes(textures+id+"_diff_1k.jpg"));mask.LoadImage(File.ReadAllBytes(textures+id+"_"+opacity+"_1k.png"));
            if(diffuse.width!=mask.width||diffuse.height!=mask.height)throw new InvalidOperationException("Plant opacity dimensions differ");
            var pixels=diffuse.GetPixels32();var alpha=mask.GetPixels32();for(int i=0;i<pixels.Length;i++)pixels[i].a=alpha[i].r;
            diffuse.SetPixels32(pixels);diffuse.Apply();string path=Folder+id+"RGBA.png";File.WriteAllBytes(path,diffuse.EncodeToPNG());AssetDatabase.ImportAsset(path);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);importer.alphaIsTransparency=true;importer.mipmapEnabled=true;
            importer.mipMapsPreserveCoverage=true;importer.alphaTestReferenceValue=.3f;importer.maxTextureSize=1024;importer.filterMode=FilterMode.Trilinear;importer.SaveAndReimport();
            rgba=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        finally{Object.DestroyImmediate(diffuse);Object.DestroyImmediate(mask);}
        var normalImporter=(TextureImporter)AssetImporter.GetAtPath(textures+id+"_nor_gl_1k.jpg");normalImporter.textureType=TextureImporterType.NormalMap;normalImporter.SaveAndReimport();
        var normal=AssetDatabase.LoadAssetAtPath<Texture2D>(textures+id+"_nor_gl_1k.jpg");
        var result=new List<NeonForestBank.Part>();int part=0;
        foreach(var pair in groups)
        {
            var full=new Mesh{indexFormat=IndexFormat.UInt32};full.CombineMeshes(pair.Value.ToArray(),true,true);
            var mesh=Simplify(full,budget,.005f);Object.DestroyImmediate(full);string name=id+"Part"+part++;
            var material=WindMaterial(name,rgba,normal,true);material.SetColor("_BaseColor",Color.white);material.SetFloat("_Wind",.045f);
            EditorUtility.SetDirty(material);result.Add(new NeonForestBank.Part{mesh=SaveMesh(name,mesh),material=material});
            inventory.Add(name+": "+mesh.triangles.Length/3+" triangles; CC0 source="+node+"; original UVs/normal/opacity");
        }
        return result.ToArray();
    }
    public static void PrepareUnderstoryLod(NeonForestBank bank)
    {
        var parts=new List<NeonForestBank.Part>();int i=0;
        foreach(var source in bank.shrubs)
        {
            var mesh=Simplify(source.mesh,5500,.004f);
            parts.Add(new NeonForestBank.Part{mesh=SaveMesh("ShrubMiddlePart"+i++,mesh),material=source.material});
            inventory.Add("Shrub middle: "+mesh.triangles.Length/3+" triangles; source UVs, material, albedo and normals retained");
        }
        bank.shrubsMiddle=parts.ToArray();EditorUtility.SetDirty(bank);AssetDatabase.SaveAssets();
    }
    static void ValidateChangedReservations(NeonForestBank bank)
    {
        var road=NeonWorldExpansionPlan.Roads.First();Vector3 p=road.points[road.points.Length/2];
        var tree=new NeonForestLayout.Tree{position=p,height=14,width=1,yaw=0,species=0};
        var root=new GameObject("Changed forest road regression");
        try
        {
            var chunk=root.AddComponent<NeonForestChunk>();chunk.bank=bank;chunk.expansionReservationKey="older street layout";
            var placement=Matrix4x4.TRS(p,Quaternion.identity,Vector3.one);
            chunk.cells=new[]{new NeonForestChunk.Cell{trees=new[]{tree},shrubs=new[]{placement},ferns=new[]{placement},bounds=new Bounds(p,Vector3.one*20)}};
            var holder=new GameObject("Solid forest stems 0 0");holder.transform.SetParent(root.transform,false);
            var collider=holder.AddComponent<MeshCollider>();var mesh=NeonForestCollisionMesh.Build(new[]{tree},bank);collider.sharedMesh=mesh;holder.AddComponent<OpenWorldGeneratedMesh>().mesh=mesh;
            chunk.RefreshExpansionReservations();
            if(chunk.cells[0].trees.Length!=0||chunk.cells[0].shrubs.Length!=0||chunk.cells[0].ferns.Length!=0||collider.sharedMesh!=null)
                throw new InvalidOperationException("Changed-road filter retained vegetation or its solid collision on a new street");
            File.WriteAllText(Proof+"/Changed-Road-Guard.txt","PASS: a tree, shrubs, ferns and a solid trunk collider from an older cache were removed at the centre of an actual current infill road.\n");
        }
        finally{Object.DestroyImmediate(root);}
    }
    static Bounds BoundsOf(MeshFilter[] filters)
    {
        bool first=true;Bounds bounds=default;
        foreach(var filter in filters)foreach(var v in filter.sharedMesh.vertices)
        {Vector3 p=filter.transform.localToWorldMatrix.MultiplyPoint3x4(v);if(first){bounds=new Bounds(p,Vector3.zero);first=false;}else bounds.Encapsulate(p);}
        return bounds;
    }
    static Vector3 RootOf(MeshFilter[] filters,Bounds bounds)
    {
        Vector3 root=Vector3.zero;int count=0;
        foreach(var filter in filters)foreach(var v in filter.sharedMesh.vertices)
        {Vector3 p=filter.transform.localToWorldMatrix.MultiplyPoint3x4(v);if(p.y<bounds.min.y+bounds.size.y*.025f){root+=p;count++;}}
        root=count>0?root/count:bounds.center;root.y=bounds.min.y;return root;
    }
    static void Stem(MeshFilter[] filters,Vector3 root,float height,out Vector3[] stem,out float[] radius)
    {
        float[] levels={.015f,.09f,.20f,.32f};stem=new Vector3[levels.Length];radius=new float[levels.Length];
        // Samples from wood only follow the original curved lower stem. Foliage is never a collision volume.
        var wood=new List<Vector3>();
        foreach(var filter in filters)
        {
            var mats=filter.GetComponent<Renderer>().sharedMaterials;var vertices=filter.sharedMesh.vertices;
            for(int sub=0;sub<mats.Length;sub++)if(!Foliage(mats[sub].name))
                foreach(int i in filter.sharedMesh.GetTriangles(sub))wood.Add((filter.transform.localToWorldMatrix.MultiplyPoint3x4(vertices[i])-root)/height);
        }
        for(int level=0;level<levels.Length;level++)
        {
            var sample=wood.Where(p=>Mathf.Abs(p.y-levels[level])<.022f).ToArray();
            Vector3 centre=sample.Length>0?sample.Aggregate(Vector3.zero,(a,b)=>a+b)/sample.Length:Vector3.up*levels[level];centre.y=levels[level];
            // Clamp branch outliers; the first metres are the drivable collision zone.
            centre.x=Mathf.Clamp(centre.x,-.045f,.045f);centre.z=Mathf.Clamp(centre.z,-.045f,.045f);
            stem[level]=centre;
            float r=sample.Length>0?sample.Average(p=>new Vector2(p.x-centre.x,p.z-centre.z).magnitude):.014f;
            radius[level]=Mathf.Clamp(r,.013f,.031f)*(1f-level*.1f);
        }
    }
    static bool Foliage(string name){name=name.ToLowerInvariant();return name.Contains("leav")||name.Contains("twig")||name.Contains("shrub")||name.Contains("fern");}
    static Texture TextureOf(Material source,string a,string b)
    {return source.HasProperty(a)?source.GetTexture(a):source.HasProperty(b)?source.GetTexture(b):null;}
    static NeonForestBank.Part[] Parts(MeshFilter[] filters,Vector3 root,float sourceHeight,string name,int budget,float cell,bool tree,Texture diffuseOverride=null)
    {
        var groups=new Dictionary<Material,List<CombineInstance>>();
        foreach(var filter in filters)
        {
            Material[] mats=filter.GetComponent<Renderer>().sharedMaterials;
            for(int sub=0;sub<Mathf.Min(mats.Length,filter.sharedMesh.subMeshCount);sub++)
            {
                if(!groups.TryGetValue(mats[sub],out var list))groups[mats[sub]]=list=new List<CombineInstance>();
                list.Add(new CombineInstance {mesh=filter.sharedMesh,subMeshIndex=sub,
                    transform=Matrix4x4.Scale(Vector3.one/sourceHeight)*Matrix4x4.Translate(-root)*filter.transform.localToWorldMatrix});
            }
        }
        var parts=new List<NeonForestBank.Part>();int part=0;
        foreach(var group in groups)
        {
            string id=name+"Part"+part++;var full=new Mesh {indexFormat=IndexFormat.UInt32};full.CombineMeshes(group.Value.ToArray(),true,true);
            bool foliage=Foliage(group.Key.name)||!tree;
            var mesh=Simplify(full,budget,cell);Object.DestroyImmediate(full);
            var material=WindMaterial(id,diffuseOverride??TextureOf(group.Key,"baseColorTexture","_BaseMap")??group.Key.mainTexture,
                TextureOf(group.Key,"normalTexture","_BumpMap"),foliage);
            material.SetColor("_BaseColor",foliage?new Color(.76f,.88f,.66f):Color.white);
            material.SetFloat("_Wind",foliage?.045f:0);EditorUtility.SetDirty(material);
            inventory.Add(id+": "+mesh.triangles.Length/3+" triangles; source="+group.Key.name+"; texture="+material.GetTexture("_BaseMap")?.name);
            parts.Add(new NeonForestBank.Part {mesh=SaveMesh(id,mesh),material=material});
        }
        return parts.ToArray();
    }
    static Mesh Simplify(Mesh source,int budget,float cell)
    {
        if(source.triangles.Length/3<=budget)return Object.Instantiate(source);
        var vertices=source.vertices;var tex=source.uv;var triangles=source.triangles;
        for(int attempt=0;attempt<24;attempt++,cell*=1.32f)
        {
            var points=new List<Vector3>();var uv=new List<Vector2>();var ids=new List<int>();
            var cells=new Dictionary<(int,int,int,int,int),int>();var map=new int[vertices.Length];
            for(int i=0;i<vertices.Length;i++)
            {
                var p=vertices[i];var t=tex.Length>i?tex[i]:Vector2.zero;
                var key=(Mathf.RoundToInt(p.x/cell),Mathf.RoundToInt(p.y/cell),Mathf.RoundToInt(p.z/cell),Mathf.RoundToInt(t.x*24),Mathf.RoundToInt(t.y*24));
                if(!cells.TryGetValue(key,out int index)){index=points.Count;cells[key]=index;points.Add(p);uv.Add(t);}map[i]=index;
            }
            var unique=new HashSet<(int,int,int)>();
            for(int i=0;i<triangles.Length;i+=3)
            {
                int a=map[triangles[i]],b=map[triangles[i+1]],c=map[triangles[i+2]];
                if(a==b||a==c||b==c||!unique.Add((a,b,c)))continue;ids.Add(a);ids.Add(b);ids.Add(c);
            }
            if(ids.Count/3>budget&&attempt<23)continue;
            var mesh=new Mesh{indexFormat=IndexFormat.UInt32};mesh.SetVertices(points);mesh.SetUVs(0,uv);mesh.SetTriangles(ids,0);
            mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();return mesh;
        }
        throw new InvalidOperationException("Forest simplification failed");
    }
    static Material WindMaterial(string name,Texture diffuse,Texture normal,bool foliage)
    {
        if(diffuse==null)throw new InvalidOperationException("Missing photographic diffuse for "+name);
        var mat=new Material(Shader.Find("NeonDistrict/Instanced Meadow Wind")){name=name,enableInstancing=true};
        mat.SetTexture("_BaseMap",diffuse);mat.SetTexture("_BumpMap",normal);mat.SetFloat("_NormalStrength",normal!=null?.65f:0);
        mat.SetFloat("_Cutoff",foliage?.30f:0);mat.SetFloat("_Wind",foliage?.035f:0);mat.SetFloat("_FoliageWrap",foliage?.45f:0);
        mat.SetFloat("_Transmission",foliage?.09f:0);mat.SetFloat("_SmoothnessScale",.08f);
        return SaveMaterial(name,mat);
    }
    static NeonForestBank.Part[] PrepareFern()
    {
        const string path="Assets/ForestSources/fern_02/fern_02_1k.fbx";
        var importer=(ModelImporter)AssetImporter.GetAtPath(path);importer.isReadable=true;importer.materialImportMode=ModelImporterMaterialImportMode.None;importer.SaveAndReimport();
        var source=AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<MeshFilter>(true).First();
        const string textures="Assets/ForestSources/fern_02/textures/";
        Color[] Read(string file,out int width,out int height){string p=textures+file;var i=(TextureImporter)AssetImporter.GetAtPath(p);i.isReadable=true;i.textureCompression=TextureImporterCompression.Uncompressed;i.SaveAndReimport();var t=AssetDatabase.LoadAssetAtPath<Texture2D>(p);width=t.width;height=t.height;return t.GetPixels();}
        var colour=Read("fern_02_diff_1k.jpg",out int w,out int h);var alpha=Read("fern_02_alpha_1k.png",out int aw,out int ah);
        if(w!=aw||h!=ah)throw new InvalidOperationException("Fern alpha size mismatch");
        for(int i=0;i<colour.Length;i++)colour[i].a=alpha[i].r;
        var rgba=new Texture2D(w,h,TextureFormat.RGBA32,false);rgba.SetPixels(colour);rgba.Apply();
        string dest=Folder+"FernRGBA.png";File.WriteAllBytes(dest,rgba.EncodeToPNG());Object.DestroyImmediate(rgba);AssetDatabase.ImportAsset(dest);
        var textureImporter=(TextureImporter)AssetImporter.GetAtPath(dest);textureImporter.alphaIsTransparency=true;textureImporter.mipmapEnabled=true;
        textureImporter.mipMapsPreserveCoverage=true;textureImporter.alphaTestReferenceValue=.3f;textureImporter.maxTextureSize=1024;textureImporter.SaveAndReimport();
        var normal=(TextureImporter)AssetImporter.GetAtPath(textures+"fern_02_nor_gl_1k.exr");normal.textureType=TextureImporterType.NormalMap;normal.SaveAndReimport();
        var full=Object.Instantiate(source.sharedMesh);var vertices=full.vertices;var matrix=source.transform.localToWorldMatrix;
        for(int i=0;i<vertices.Length;i++)vertices[i]=matrix.MultiplyPoint3x4(vertices[i]);full.vertices=vertices;full.RecalculateBounds();var bounds=full.bounds;
        for(int i=0;i<vertices.Length;i++)vertices[i]=(vertices[i]-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z))/bounds.size.y;
        full.vertices=vertices;full.RecalculateBounds();var mesh=Simplify(full,1300,.008f);Object.DestroyImmediate(full);
        var material=WindMaterial("Fern",AssetDatabase.LoadAssetAtPath<Texture2D>(dest),AssetDatabase.LoadAssetAtPath<Texture2D>(textures+"fern_02_nor_gl_1k.exr"),true);
        material.SetColor("_BaseColor",new Color(.75f,.85f,.62f));EditorUtility.SetDirty(material);
        inventory.Add("Fern02: "+mesh.triangles.Length/3+" triangles; new CC0 original photographic fronds/UVs");
        return new[]{new NeonForestBank.Part {mesh=SaveMesh("Fern",mesh),material=material}};
    }
    static Texture2D PackShrubAlpha()
    {
        var diffuse=new Texture2D(2,2,TextureFormat.RGBA32,false);
        var alpha=new Texture2D(2,2,TextureFormat.RGBA32,false);
        try
        {
            diffuse.LoadImage(File.ReadAllBytes("Assets/EnvironmentModels/shrub_02/textures/shrub_02_diff_1k.jpg"));
            alpha.LoadImage(File.ReadAllBytes("Assets/ForestSources/shrub_02/shrub_02_alpha_1k.png"));
            if(diffuse.width!=alpha.width||diffuse.height!=alpha.height)throw new InvalidOperationException("Shrub alpha size mismatch");
            var pixels=diffuse.GetPixels32();var mask=alpha.GetPixels32();
            for(int i=0;i<pixels.Length;i++)pixels[i].a=mask[i].r;
            diffuse.SetPixels32(pixels);diffuse.Apply();string path=Folder+"ShrubRGBA.png";
            File.WriteAllBytes(path,diffuse.EncodeToPNG());AssetDatabase.ImportAsset(path);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);importer.alphaIsTransparency=true;importer.mipmapEnabled=true;
            importer.mipMapsPreserveCoverage=true;importer.alphaTestReferenceValue=.3f;importer.maxTextureSize=1024;importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        finally{Object.DestroyImmediate(diffuse);Object.DestroyImmediate(alpha);}
    }
    static int BakeChunk(NeonForestBank bank,int cx,int cz,out int shrubCount,out int fernCount)
    {
        var root=new GameObject("Dense forest "+cx+"_"+cz);var chunk=root.AddComponent<NeonForestChunk>();chunk.bank=bank;chunk.expansionReservationKey=NeonForestLayout.ExpansionReservationKey;
        var cells=new List<NeonForestChunk.Cell>();int count=0;shrubCount=fernCount=0;
        try
        {
            for(int z=0;z<4;z++)for(int x=0;x<4;x++)
            {
                float x0=-5000+cx*1000+x*250,z0=-5000+cz*1000+z*250;
                var trees=NeonForestLayout.Trees(x0,z0,250);count+=trees.Count;
                var shrubs=new List<Matrix4x4>();var ferns=new List<Matrix4x4>();var nettles=new List<Matrix4x4>();var flowers=new List<Matrix4x4>();
                foreach(var tree in trees)
                {
                    uint seed=NeonForestLayout.Hash(Mathf.FloorToInt(tree.position.x),Mathf.FloorToInt(tree.position.z));
                    for(int p=0;p<5;p++)
                    {
                        uint h=NeonForestLayout.Hash(unchecked((int)seed)+p,cz*17+cx);
                        float angle=NeonForestLayout.Unit(h)*Mathf.PI*2,distance=2.1f+NeonForestLayout.Unit(h>>7)*4.2f;
                        float px=tree.position.x+Mathf.Cos(angle)*distance,pz=tree.position.z+Mathf.Sin(angle)*distance;
                        if(NeonForestLayout.Protected(px,pz,2)||NeonForestLayout.TrailDistance(px,pz)<4.2f)continue;
                        var position=new Vector3(px,OpenWorldLandscape.GroundSurfaceHeight(px,pz)-.025f,pz);
                        float height=p==0?Mathf.Lerp(.7f,1.65f,NeonForestLayout.Unit(h>>2)):p==3?Mathf.Lerp(.45f,.95f,NeonForestLayout.Unit(h>>3)):
                            p==4?Mathf.Lerp(.25f,.48f,NeonForestLayout.Unit(h>>3)):Mathf.Lerp(.38f,.9f,NeonForestLayout.Unit(h>>3));
                        var matrix=Matrix4x4.TRS(position,Quaternion.Euler(0,angle*Mathf.Rad2Deg,0),Vector3.one*height);
                        if(p==0)shrubs.Add(matrix);else if(p<3)ferns.Add(matrix);else if(p==3)nettles.Add(matrix);else flowers.Add(matrix);
                    }
                }
                var collision=CollisionMesh(trees,bank);string id="Chunk"+cx+"_"+cz+"Cell"+x+"_"+z;
                if(collision.vertexCount>0)
                {
                    collision.SetPreBakeCollisionMesh(false,true);
                    var holder=new GameObject("Solid forest stems "+x+" "+z);holder.transform.SetParent(root.transform,false);
                    var collider=holder.AddComponent<MeshCollider>();collider.sharedMesh=SaveMesh(id+"Collision",collision);
                    collider.cookingOptions=MeshColliderCookingOptions.CookForFasterSimulation|MeshColliderCookingOptions.EnableMeshCleaning|MeshColliderCookingOptions.WeldColocatedVertices|MeshColliderCookingOptions.UseFastMidphase;
                }
                else Object.DestroyImmediate(collision);
                float low=trees.Count>0?trees.Min(t=>t.position.y):-40,high=trees.Count>0?trees.Max(t=>t.position.y+t.height):100;
                var bounds=new Bounds(new Vector3(x0+125,(low+high)*.5f,z0+125),new Vector3(280,high-low+8,280));
                cells.Add(new NeonForestChunk.Cell {bounds=bounds,trees=trees.ToArray(),shrubs=shrubs.ToArray(),ferns=ferns.ToArray(),nettles=nettles.ToArray(),wildflowers=flowers.ToArray()});
                shrubCount+=shrubs.Count;fernCount+=ferns.Count;
            }
            chunk.cells=cells.ToArray();BakeTrails(root,bank,cx,cz);
            PrefabUtility.SaveAsPrefabAsset(root,Folder+"Chunk"+cx+"_"+cz+".prefab");
            inventory.Add($"Chunk {cx},{cz}: trees={count}, shrubs={shrubCount}, ferns={fernCount}");
            return count;
        }
        finally{Object.DestroyImmediate(root);}
    }
    public static Mesh CollisionMesh(List<NeonForestLayout.Tree> trees,NeonForestBank bank)
    {
        return NeonForestCollisionMesh.Build(trees,bank);
    }
    static void BakeTrails(GameObject root,NeonForestBank bank,int cx,int cz)
    {
        float x0=-5000+cx*1000,z0=-5000+cz*1000;var points=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();
        foreach(var route in NeonForestLayout.Trails)
        {
            float along=0;
            for(int segment=1;segment<route.Length;segment++)
            {
                Vector2 a=route[segment-1],b=route[segment],delta=b-a;float length=delta.magnitude;Vector2 side=new Vector2(-delta.y,delta.x).normalized;
                int steps=Mathf.CeilToInt(length/2.5f);
                for(int s=0;s<steps;s++)
                {
                    Vector2 p=Vector2.Lerp(a,b,(float)s/steps),q=Vector2.Lerp(a,b,(s+1f)/steps),middle=(p+q)*.5f;
                    if(middle.x<x0||middle.x>=x0+1000||middle.y<z0||middle.y>=z0+1000||NeonForestLayout.Protected(middle.x,middle.y,0)){along+=length/steps;continue;}
                    int first=points.Count;
                    int routeIndex=Array.IndexOf(NeonForestLayout.Trails,route);
                    float width=(routeIndex&1)==1?1.7f:2.5f;
                    // Irregular verges keep the dirt ribbons from reading as
                    // perfectly cut asphalt through the forest.
                    float edge=.12f*Mathf.Sin(along*.11f)+.07f*Mathf.Sin(along*.37f);
                    width+=edge;
                    foreach(var pos in new[]{p-side*width,p+side*width,q-side*width,q+side*width})
                        points.Add(new Vector3(pos.x,OpenWorldLandscape.GroundSurfaceHeight(pos.x,pos.y)+.035f,pos.y));
                    uv.AddRange(new[]{new Vector2(0,along*.25f),new Vector2(2,along*.25f),new Vector2(0,(along+length/steps)*.25f),new Vector2(2,(along+length/steps)*.25f)});
                    triangles.AddRange(new[]{first,first+1,first+2,first+1,first+3,first+2});along+=length/steps;
                }
            }
        }
        if(points.Count==0)return;
        var mesh=new Mesh {indexFormat=IndexFormat.UInt32};mesh.SetVertices(points);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
        var holder=new GameObject("Driveable woodland earth trails");holder.transform.SetParent(root.transform,false);
        var saved=SaveMesh("Chunk"+cx+"_"+cz+"Trails",mesh);
        holder.AddComponent<MeshFilter>().sharedMesh=saved;holder.AddComponent<MeshRenderer>().sharedMaterial=bank.trail;
        holder.AddComponent<MeshCollider>().sharedMesh=saved;
        holder.AddComponent<NeonTyreSurface>().kind=NeonTyreSurface.Kind.Soil;
    }
    static Mesh SaveMesh(string name,Mesh mesh)
    {
        mesh.name=name;string path=Folder+name+".asset";var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(old==null){AssetDatabase.CreateAsset(mesh,path);return mesh;}EditorUtility.CopySerialized(mesh,old);Object.DestroyImmediate(mesh);EditorUtility.SetDirty(old);return old;
    }
    static Material SaveMaterial(string name,Material material)
    {
        string path=Folder+name+".mat";var old=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(old==null){AssetDatabase.CreateAsset(material,path);return material;}EditorUtility.CopySerialized(material,old);Object.DestroyImmediate(material);EditorUtility.SetDirty(old);return old;
    }
    public static void PrepareBatch()
    {try{Prepare();EditorApplication.Exit(0);}catch(Exception error){Debug.LogException(error);File.WriteAllText(Proof+"/Prepare-Failed.txt",error.ToString());EditorApplication.Exit(1);}}
    public static void PrepareAndBuild()
    {try{Prepare();Build();}catch(Exception error){Debug.LogException(error);File.WriteAllText(Proof+"/Prepare-Failed.txt",error.ToString());EditorApplication.Exit(1);}}
    public static void RebakePlacements()
    {
        var bank=Resources.Load<NeonForestBank>("NeonForest/Bank");
        if(bank==null||bank.nettles==null||bank.wildflowers==null)throw new InvalidOperationException("Prepare the vegetation bank before rebaking placements");
        inventory.Clear();Directory.CreateDirectory(Proof);
        AssetDatabase.StartAssetEditing();
        try
        {
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)if(NeonForestLayout.IsVegetatedChunk(x,z))BakeChunk(bank,x,z,out _,out _);
        }
        finally{AssetDatabase.StopAssetEditing();}
        AssetDatabase.SaveAssets();AssetDatabase.Refresh();
        File.WriteAllLines(Proof+"/UpdatedPlacements.txt",inventory);
    }
    public static void Build()
    {
        try
        {
            var bank=Resources.Load<NeonForestBank>("NeonForest/Bank");if(bank==null||bank.species.Length!=3)throw new Exception("Forest bank missing");
            foreach(string guid in AssetDatabase.FindAssets("t:Mesh",new[]{Folder.TrimEnd('/')}))
            {
                string path=AssetDatabase.GUIDToAssetPath(guid);if(!path.Contains("Collision"))continue;
                var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);mesh.SetPreBakeCollisionMesh(false,true);EditorUtility.SetDirty(mesh);
            }
            AssetDatabase.SaveAssets();
            string output="Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe";
            bool scriptsOnly=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-forest-scripts")>=0;
            var options=BuildOptions.CompressWithLz4|(scriptsOnly?BuildOptions.BuildScriptsOnly:BuildOptions.None);
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},locationPathName=output,target=BuildTarget.StandaloneWindows64,options=options});
            File.WriteAllText(Proof+(scriptsOnly?"/Scripts-Build.txt":"/Build.txt"),$"Result={report.summary.result}\nErrors={report.summary.totalErrors}\nWarnings={report.summary.totalWarnings}\nSeconds={report.summary.totalTime.TotalSeconds}\nBytes={report.summary.totalSize}\nOutput={Path.GetFullPath(output)}\n");
            EditorApplication.Exit(report.summary.result==BuildResult.Succeeded?0:1);
        }
        catch(Exception error){Debug.LogException(error);File.WriteAllText(Proof+"/Build-Failed.txt",error.ToString());EditorApplication.Exit(1);}
    }
}
#endif

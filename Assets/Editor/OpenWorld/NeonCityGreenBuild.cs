#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

public static class NeonCityGreenBuild
{
    const string Folder="Assets/Resources/NeonCityGreen/";
    public const string Proof="Projektmaterial/Innenstadt-Gruen-20261109";
    static readonly List<string> inventory=new List<string>();
    [MenuItem("Neon District/Landscape/Prepare downtown lawns and trees")]
    public static void Prepare()
    {
        Directory.CreateDirectory(Folder);Directory.CreateDirectory(Proof);AssetDatabase.Refresh();inventory.Clear();
        var bank=AssetDatabase.LoadAssetAtPath<NeonCityGreenBank>(Folder+"Bank.asset");
        if(bank==null){bank=ScriptableObject.CreateInstance<NeonCityGreenBank>();AssetDatabase.CreateAsset(bank,Folder+"Bank.asset");}
        var bounds=Resources.Load<Mesh>("NeonNature/Leaves0").bounds;
        bank.trees=new NeonCityGreenBank.Species[2];
        for(int s=0;s<2;s++)
        {
            bool upright=s==1;
            var species=new NeonCityGreenBank.Species{name=upright?"Upright broadleaf":"Round broadleaf",lods=new NeonCityGreenBank.Lod[3]};
            species.bark=WoodMaterial("Tree"+s+"Bark",Resources.Load<Material>("NeonNature/Bark"));
            species.branches=WoodMaterial("Tree"+s+"Branches",Resources.Load<Material>("NeonNature/Branches"));
            var leaf=new Material(Resources.Load<Material>("NeonNature/Leaves")){name="Tree"+s+"Leaves",enableInstancing=true};
            leaf.SetColor("_BaseColor",upright?new Color(.63f,.82f,.55f):new Color(.72f,.91f,.62f));
            leaf.SetFloat("_Cutoff",.28f);leaf.SetFloat("_Wind",.038f);leaf.SetFloat("_FoliageWrap",.38f);leaf.SetFloat("_Transmission",.11f);
            species.leaves=SaveMaterial(leaf.name,leaf);
            Vector3 Shape(Vector3 p)
            {
                float sx=(upright?1.95f:2.75f)/bounds.extents.x,sz=(upright?1.9f:2.6f)/bounds.extents.z;
                float crown=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.2f,3,p.y));p.x*=Mathf.Lerp(1,sx,crown);p.z*=Mathf.Lerp(1,sz,crown);
                if(p.y>2.2f)p.y=2.2f+(p.y-2.2f)*(upright?1.06f:.95f);return p;
            }
            for(int l=0;l<3;l++)
            {
                var source=Resources.Load<Mesh>("NeonNature/Leaves"+l);int cards=Mathf.Min(source.vertexCount/4,l==0?16000:l==1?4000:600);
                float expand=l==0?1.7f:l==1?1.4f:2f;
                var vertices=source.vertices;var uv=source.uv;var points=new List<Vector3>();var tex=new List<Vector2>();var indices=new List<int>();
                for(int i=0;i<cards;i++)
                {
                    int at=(int)((long)i*(source.vertexCount/4)/cards)*4;Vector3 center=(vertices[at]+vertices[at+1]+vertices[at+2]+vertices[at+3])*.25f;int k=points.Count;
                    for(int j=0;j<4;j++){points.Add(Shape(center+(vertices[at+j]-center)*expand));tex.Add(uv[at+j]);}
                    indices.AddRange(new[]{k,k+1,k+2,k,k+2,k+3});
                }
                var leaves=new Mesh{indexFormat=IndexFormat.UInt32};leaves.SetVertices(points);leaves.SetUVs(0,tex);leaves.SetTriangles(indices,0);leaves.RecalculateNormals();leaves.RecalculateTangents();leaves.RecalculateBounds();
                Mesh Wood(string part)
                {
                    var m=Object.Instantiate(Resources.Load<Mesh>("NeonNature/"+part+l));var v=m.vertices;for(int j=0;j<v.Length;j++)v[j]=Shape(v[j]);m.vertices=v;m.RecalculateNormals();m.RecalculateTangents();m.RecalculateBounds();return SaveMesh("Tree"+s+part+l,m);
                }
                species.lods[l]=new NeonCityGreenBank.Lod{bark=Wood("Bark"),branches=Wood("Branches"),leaves=SaveMesh("Tree"+s+"Leaves"+l,leaves)};
                inventory.Add($"Tree {s} LOD {l}: {cards*2} photographic leaf triangles; crown shape={species.name}; original leaf UVs retained");
            }
            bank.trees[s]=species;
        }
        NeonCityLawnAssets.Prepare(bank);
        inventory.Add("City lawn: 192 narrow tapered 3D blades per cluster, 576 near triangles (previously 1280); matched 8-triangle far mesh and fresh unlit silhouette/albedo projections.");
        var forest=Resources.Load<NeonForestBank>("NeonForest/Bank");bank.flower=forest.wildflowers[0].mesh;bank.flowerMaterial=forest.wildflowers[0].material;
        EditorUtility.SetDirty(bank);AssetDatabase.SaveAssets();
        Validate(bank);File.WriteAllLines(Proof+"/assets.txt",inventory);
    }
    static Material WoodMaterial(string name,Material source)
    {
        var m=new Material(Shader.Find("NeonDistrict/Instanced Meadow Wind")){name=name,enableInstancing=true};
        m.SetTexture("_BaseMap",source.GetTexture("_BaseMap"));m.SetTexture("_BumpMap",source.GetTexture("_BumpMap"));m.SetFloat("_Cutoff",0);m.SetFloat("_Wind",0);m.SetFloat("_FoliageWrap",0);m.SetFloat("_Transmission",0);m.SetColor("_BaseColor",Color.white);return SaveMaterial(name,m);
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
    static void Validate(NeonCityGreenBank bank)
    {
        if(bank.trees.Length!=2)throw new InvalidOperationException("City canopy variants missing");
        foreach(var species in bank.trees)
        {
            long previous=long.MaxValue;
            foreach(var lod in species.lods)
            {
                long triangles=(long)(lod.bark.GetIndexCount(0)+lod.branches.GetIndexCount(0)+lod.leaves.GetIndexCount(0))/3;
                if(triangles>=previous)throw new InvalidOperationException("City tree LOD did not reduce geometry");previous=triangles;
                if(lod.leaves.bounds.size.x<2||lod.leaves.bounds.size.y<2)throw new InvalidOperationException("City crown lost its volume");
            }
        }
        foreach(var p in new[]{new Vector2(36,77),new Vector2(47,80),new Vector2(60,72),new Vector2(17,120),new Vector2(190,170)})
            if(!NeonCityGreenPlan.IsPaving(p.x,p.y))throw new InvalidOperationException("Unprotected visual garden path: "+p);
        foreach(var p in new[]{new Vector2(55,78),new Vector2(38,139),new Vector2(184,138.2f)})
            if(NeonCityGreenPlan.IsPaving(p.x,p.y)||!NeonCityGreenPlan.OwnsGrass(p.x,p.y))throw new InvalidOperationException("Planted bed blocked: "+p);
        int streetTrees=0;var plantingSites=new HashSet<Vector2Int>();
        for(int z=4;z<=5;z++)for(int x=4;x<=5;x++)
        {
            var planting=NeonCityStreetGreen.Plan(-5000+x*1000,-5000+z*1000);
            foreach(var m in planting)
                if(!plantingSites.Add(new Vector2Int(Mathf.RoundToInt(m.m03*100),Mathf.RoundToInt(m.m23*100))))throw new InvalidOperationException("Duplicate tree at a city chunk boundary");
            streetTrees+=planting.Count;
        }
        if(streetTrees<100)throw new InvalidOperationException("Neighbourhood tree rows missing");
        inventory.Add("Neighbourhood grass-verge trees: "+streetTrees+"; unique across four city chunks; road, junction, plot and front access clearances applied.");
        inventory.Add(NeonInstancedGrass.ValidateMeadowDistribution());inventory.Add(NeonInstancedGrass.ValidateCityLawnDistribution());inventory.Add("Interpolation checks: "+NeonInstancedGrass.ValidateInterpolationGrid());
    }
    public static void PrepareAndBuild()
    {
        Directory.CreateDirectory(Proof);
        try
        {
            Prepare();NeonGltfColorSpaceGuard.Validate();
            var data=JsonUtility.FromJson<NeonRingTerrainCache.Manifest>(File.ReadAllText("Assets/Resources/NeonRingTerrain/Manifest.json"));
            if(data.sourceHash!=NeonRingTerrainCache.ComputeSourceHash())NeonRingTerrainBake.BakeMenu();
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},locationPathName="Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe",target=BuildTarget.StandaloneWindows64,options=BuildOptions.CompressWithLz4});
            File.WriteAllText(Proof+"/build.txt",$"Result={result.summary.result}\nErrors={result.summary.totalErrors}\nWarnings={result.summary.totalWarnings}\nSeconds={result.summary.totalTime.TotalSeconds}\nBytes={result.summary.totalSize}\n");
            EditorApplication.Exit(result.summary.result==BuildResult.Succeeded?0:1);
        }
        catch(Exception error){Debug.LogException(error);File.WriteAllText(Proof+"/Failed.txt",error.ToString());EditorApplication.Exit(1);}
    }
}
#endif

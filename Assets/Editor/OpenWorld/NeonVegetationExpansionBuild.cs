#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Reproducible asset import, whole-world clearance audit and shipping build.</summary>
public static class NeonVegetationExpansionBuild
{
    public const string Proof="Projektmaterial/Vegetation-20261109";
    [Serializable] sealed class Inventory
    {
        public int chunks,forestChunks,groveChunks,trees,shrubs,ferns,nettles,wildflowers,collisionMeshes,trailMeshes;
        public long collisionTriangles;
        public string world="10 x 10 km; original city, roads and circuits retained";
        public List<string> cells=new List<string>();
    }
    public static void PrepareAndBuild()
    {
        Directory.CreateDirectory(Proof);
        try
        {
            NeonForestAssets.Prepare();ValidateWorld();BuildPlayer();
            EditorApplication.Exit(0);
        }
        catch(Exception error)
        {Debug.LogException(error);File.WriteAllText(Proof+"/Failed.txt",error.ToString());EditorApplication.Exit(1);}
    }
    public static void ValidateAndBuild()
    {
        Directory.CreateDirectory(Proof);
        try
        {
            var bank=Resources.Load<NeonForestBank>("NeonForest/Bank");
            if(bank.shrubsMiddle==null||bank.shrubsMiddle.Length==0)NeonForestAssets.PrepareUnderstoryLod(bank);
            string key=NeonForestLayout.ExpansionReservationKey;bool stale=false;
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)if(NeonForestLayout.IsVegetatedChunk(x,z))
            {
                var prefab=Resources.Load<GameObject>("NeonForest/Chunk"+x+"_"+z);
                if(prefab==null||prefab.GetComponent<NeonForestChunk>().expansionReservationKey!=key)stale=true;
            }
            if(stale)NeonForestAssets.RebakePlacements();
            ValidateWorld();BuildPlayer();EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);File.WriteAllText(Proof+"/Failed.txt",error.ToString());EditorApplication.Exit(1);}
    }
    static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    static void Parts(NeonForestBank.Part[] parts,string name)
    {
        Require(parts!=null&&parts.Length>0,"Missing plant: "+name);
        foreach(var part in parts)
        {
            Require(part.mesh!=null&&part.mesh.vertexCount>0&&part.mesh.GetIndexCount(0)>0,"Empty mesh: "+name);
            Require(part.material!=null&&part.material.enableInstancing&&part.material.GetTexture("_BaseMap")!=null,"Instancing or photographic albedo missing: "+name);
            Require(part.material.GetFloat("_Wind")>0||name.Contains("tree"),"Wind absent: "+name);
        }
    }
    public static void ValidateWorld()
    {
        var bank=Resources.Load<NeonForestBank>("NeonForest/Bank");Require(bank!=null&&bank.species.Length==3,"Tree bank missing");
        Parts(bank.shrubs,"shrub");Parts(bank.shrubsMiddle,"shrub middle");Parts(bank.ferns,"fern");Parts(bank.nettles,"nettle");Parts(bank.wildflowers,"periwinkle");
        foreach(var species in bank.species)
        {
            Parts(species.near,"tree near");Parts(species.middle,"tree middle");
            Require(species.views.Length==4&&species.stem.Length>=4,"Tree LOD photos or solid stem absent");
        }
        var audit=new Inventory();
        for(int z=0;z<10;z++)for(int x=0;x<10;x++)
        {
            if(!NeonForestLayout.IsVegetatedChunk(x,z))continue;
            var prefab=Resources.Load<GameObject>("NeonForest/Chunk"+x+"_"+z);Require(prefab!=null,"Missing streamed woodland tile "+x+","+z);
            var chunk=prefab.GetComponent<NeonForestChunk>();Require(chunk.cells.Length==16,"Invalid forest culling cells");
            Require(chunk.expansionReservationKey==NeonForestLayout.ExpansionReservationKey,"Stale road/plot reservations");
            int trees=0;
            foreach(var cell in chunk.cells)
            {
                foreach(var tree in cell.trees)
                {
                    Vector3 p=tree.position;Require(float.IsFinite(p.y)&&tree.height>0&&tree.species>=0&&tree.species<3,"Invalid tree");
                    Require(!NeonSuzukaSite.Contains(p,10f),"Tree overlaps Suzuka's reserved site");
                    Require(p.x>=-5000+x*1000&&p.x< -4000+x*1000&&p.z>=-5000+z*1000&&p.z< -4000+z*1000,"Tree escapes owning tile");
                    Require(!NeonForestLayout.Protected(p.x,p.z)&&NeonForestLayout.TrailDistance(p.x,p.z)>=NeonForestLayout.TrailHalfWidth+2.1f,"Tree overlaps road, plot or trail: "+p);
                    trees++;
                }
                void Plants(Matrix4x4[] instances)
                {
                    Require(instances!=null,"Missing understory distribution");
                    foreach(var m in instances)
                        Require(float.IsFinite(m.m13)&&!NeonForestLayout.Protected(m.m03,m.m23,2)&&NeonForestLayout.TrailDistance(m.m03,m.m23)>=4.2f,"Understory overlaps a protected corridor");
                }
                Plants(cell.shrubs);Plants(cell.ferns);Plants(cell.nettles);Plants(cell.wildflowers);
                audit.shrubs+=cell.shrubs.Length;audit.ferns+=cell.ferns.Length;audit.nettles+=cell.nettles.Length;audit.wildflowers+=cell.wildflowers.Length;
            }
            foreach(var collider in prefab.GetComponentsInChildren<MeshCollider>())
            {
                Require(collider.sharedMesh!=null,"Missing vegetation collision mesh");
                if(collider.name.StartsWith("Solid forest stems",StringComparison.Ordinal))
                {audit.collisionMeshes++;audit.collisionTriangles+=(long)collider.sharedMesh.GetIndexCount(0)/3;}
                else
                {
                    Require(collider.GetComponent<NeonTyreSurface>()?.kind==NeonTyreSurface.Kind.Soil,"Forest trail does not provide a soil driving surface");
                    audit.trailMeshes++;
                }
            }
            audit.chunks++;audit.trees+=trees;
            if(NeonForestLayout.IsForestChunk(x,z))audit.forestChunks++;else if(trees>0)audit.groveChunks++;
            audit.cells.Add(x+","+z+": "+trees+" trees");
        }
        Require(audit.chunks==96&&audit.groveChunks>50&&audit.nettles>1000&&audit.wildflowers>1000,"Insufficient world coverage or new plants");
        string grass=NeonInstancedGrass.ValidateMeadowDistribution();int edges=NeonInstancedGrass.ValidateInterpolationGrid();
        string reservations=NeonVegetationReservations.Validate();
        foreach(var message in ShaderUtil.GetShaderMessages(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Resources/NeonLandscape/GrassWind.shader")))
            Require(message.severity!=UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error,message.message);
        File.WriteAllText(Proof+"/world-inventory.json",JsonUtility.ToJson(audit,true));
        File.WriteAllText(Proof+"/validation.txt","PASS: 96 streamed tiles; every baked tree and understory placement respects the current road/plot/trail reservations; solid stem meshes and soil trails.\n"+grass+"\n"+reservations+"\nInterpolation edge cases: "+edges+"\nGPU appearance and FPS are checked separately in the Windows player.\n");
        Debug.Log("VEGETATION WORLD AUDIT PASS: "+audit.trees+" trees; "+audit.groveChunks+" additional grove tiles");
    }
    static void BuildPlayer()
    {
        // glTF's packed AO/roughness/metalness is linear data, including in
        // the source-model importer cache (the runtime bank uses URP materials).
        foreach(string id in new[]{"nettle_plant","periwinkle_plant"})
        {
            string folder="Assets/ForestSources/"+id+"/";
            var importer=(TextureImporter)AssetImporter.GetAtPath(folder+"textures/"+id+"_arm_1k.jpg");
            if(importer.sRGBTexture){importer.sRGBTexture=false;importer.SaveAndReimport();}
            AssetDatabase.ImportAsset(folder+id+"_1k.gltf",ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);
        }
        NeonGltfColorSpaceGuard.Validate();
        var manifest=JsonUtility.FromJson<NeonRingTerrainCache.Manifest>(File.ReadAllText("Assets/Resources/NeonRingTerrain/Manifest.json"));
        if(manifest.sourceHash!=NeonRingTerrainCache.ComputeSourceHash())NeonRingTerrainBake.BakeMenu();
        AssetDatabase.SaveAssets();bool oldTiming=PlayerSettings.enableFrameTimingStats;
        BuildReport result;
        try
        {
            PlayerSettings.enableFrameTimingStats=true;
            result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},
                locationPathName="Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe",target=BuildTarget.StandaloneWindows64,options=BuildOptions.CompressWithLz4});
        }
        finally{PlayerSettings.enableFrameTimingStats=oldTiming;AssetDatabase.SaveAssets();}
        File.WriteAllText(Proof+"/build.txt",$"Result={result.summary.result}\nErrors={result.summary.totalErrors}\nWarnings={result.summary.totalWarnings}\nSeconds={result.summary.totalTime.TotalSeconds}\nBytes={result.summary.totalSize}\n");
        Require(result.summary.result==BuildResult.Succeeded&&result.summary.totalErrors==0,"Windows build failed");
    }
}
#endif

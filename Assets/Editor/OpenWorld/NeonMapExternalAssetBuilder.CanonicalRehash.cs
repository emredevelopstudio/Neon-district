#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static partial class NeonMapExternalAssetBuilder
{
    [Serializable] sealed class CanonicalFile {public string path,afterSha256;}
    [Serializable] sealed class CanonicalInventory {public string newBankSha256;public List<CanonicalFile> allReviewedAssetFiles;}
    [Serializable] sealed class CanonicalMaterial {public string path,beforeSha256,canonicalAfterSha256;}
    [Serializable] sealed class CanonicalProof
    {public string baselineInventorySha256,oldBankSha256;public bool allOtherBankAssetFilesExactlyMatch,threeOnlyCanonicalMaterialChangesProved;public List<CanonicalMaterial> materials;}
    [Serializable] sealed class CanonicalEntryResult {public string id,oldFarHash,newFarHash,oldGeometryHash,newGeometryHash;}
    [Serializable] sealed class CanonicalRehashResult
    {
        public string utc,proofFileSha256,inventoryFileSha256,oldBankHash,newBankHash;
        public bool metadataOnly=true,lodMeshesRebuilt=false,materialFilesWritten=false,pngOrPrefabOrColliderWritten=false,productionApproval=false;
        public List<CanonicalEntryResult> entries=new List<CanonicalEntryResult>();
    }
    public static void CanonicalMaterialRehashRun()
    {
        bool force=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;
        try
        {
            if(EditorApplication.isPlaying)throw new InvalidOperationException("Canonical metadata repair requires Edit Mode");
            string Argument(string flag){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,flag);if(i<0||i+1>=a.Length)throw new InvalidOperationException("Required explicit argument: "+flag);return a[i+1];}
            string proofPath=Argument("-neon-material-proof"),inventoryPath=Argument("-neon-material-inventory"),proofSha=Argument("-neon-material-proof-sha"),inventorySha=Argument("-neon-material-inventory-sha");
            if(!Path.IsPathRooted(proofPath)||!Path.IsPathRooted(inventoryPath)||Hash(File.ReadAllBytes(proofPath))!=proofSha||Hash(File.ReadAllBytes(inventoryPath))!=inventorySha)throw new InvalidOperationException("Explicit canonical proof/inventory bytes differ from caller pins");
            var proof=JsonUtility.FromJson<CanonicalProof>(File.ReadAllText(proofPath));var inventory=JsonUtility.FromJson<CanonicalInventory>(File.ReadAllText(inventoryPath));
            if(proof==null||inventory==null||!proof.allOtherBankAssetFilesExactlyMatch||!proof.threeOnlyCanonicalMaterialChangesProved||proof.baselineInventorySha256!=inventorySha||proof.oldBankSha256!=inventory.newBankSha256||proof.materials==null||proof.materials.Count!=3)throw new InvalidOperationException("Complete exact pre-canonical proof required");
            var allowed=new Dictionary<string,CanonicalMaterial>(StringComparer.Ordinal);foreach(var m in proof.materials)allowed.Add(m.path,m);
            foreach(string name in Names)if(!allowed.ContainsKey(Output+"/Materials/"+name+"_SourceEnvelope_v2.mat"))throw new InvalidOperationException("Only the three original envelope materials may differ");
            var initialFiles=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var row in inventory.allReviewedAssetFiles)
            {
                // Main has its own target producer pins/Urban resource. It is
                // deliberately not accepted as Work's runtime approval.
                if(row.path.StartsWith("Assets/Resources/NeonMap/UrbanLayout.json",StringComparison.Ordinal))continue;
                bool bankPath=row.path.StartsWith(Output+"/",StringComparison.Ordinal)||row.path==Resource+"/Buildings.asset"||row.path==Resource+"/Buildings.asset.meta";
                if(!bankPath||row.path.Contains("..")||!File.Exists(row.path))throw new InvalidOperationException("Unexpected or missing scoped dependency: "+row.path);
                byte[] bytes=File.ReadAllBytes(row.path);string actual=Hash(bytes);initialFiles.Add(row.path,actual);
                if(!allowed.TryGetValue(row.path,out var m)){if(actual!=row.afterSha256)throw new InvalidOperationException("Unrelated bank dependency changed: "+row.path);continue;}
                if(m.beforeSha256!=row.afterSha256||actual!=m.canonicalAfterSha256)throw new InvalidOperationException("Canonical material bytes differ from exact expected pair: "+row.path);
                string current=Encoding.UTF8.GetString(bytes);var marker="    - _BaseMap:\n        m_Texture: ";int begin=current.IndexOf(marker,StringComparison.Ordinal);if(begin<0)throw new InvalidOperationException("Original base-map binding missing");begin+=marker.Length;int end=current.IndexOf('\n',begin);string texture=current.Substring(begin,end-begin);
                string original=current.Replace("  stringTagMap:\n    RenderType: Opaque\n","  stringTagMap: {}\n").Replace("  disabledShaderPasses:\n  - MOTIONVECTORS\n","  disabledShaderPasses: []\n").Replace("    - _MainTex:\n        m_Texture: "+texture+"\n","    - _MainTex:\n        m_Texture: {fileID: 0}\n");
                if(Hash(Encoding.UTF8.GetBytes(original))!=m.beforeSha256)throw new InvalidOperationException("Material changes exceed the three exact documented derived URP fields: "+row.path);
                var material=AssetDatabase.LoadAssetAtPath<Material>(row.path);var clone=new Material(material);try{string before=EditorJsonUtility.ToJson(clone);BaseShaderGUI.SetMaterialKeywords(clone,UnityEditor.Rendering.Universal.ShaderGUI.LitGUI.SetMaterialKeywords);if(EditorJsonUtility.ToJson(clone)!=before)throw new InvalidOperationException("Current material is not already a complete URP canonical fixed point: "+row.path);}finally{UnityEngine.Object.DestroyImmediate(clone);}
            }
            NeonExactRoadWorld.AuditForce=true;NeonExactPoiLayout.AuditForce=true;NeonExactRoadProfiles.PrepareAcceptedBake();
            var ticket=NeonMapUrbanLayout.BeginExternalPaletteGeometryRebind();
            var bank=AssetDatabase.LoadAssetAtPath<NeonMapExternalBuildingBank>(Resource+"/Buildings.asset");if(bank==null||bank.Format!=2||bank.BakeHash!=proof.oldBankSha256||bank.Entries.Length!=Names.Length)throw new InvalidOperationException("Original V2 bank differs");
            var result=new CanonicalRehashResult{utc=DateTime.UtcNow.ToString("o"),proofFileSha256=proofSha,inventoryFileSha256=inventorySha,oldBankHash=bank.BakeHash};
            var digest=new StringBuilder("external-buildings-v"+Version).Append('|').Append(bank.SourceManifestHash).Append('|').Append(Hash(File.ReadAllBytes(Source+"/Provenance/material-bindings.json")));
            var pendingHashes=new List<string[]>();var pendingGeometry=new List<string>();
            for(int model=0;model<Names.Length;model++)
            {
                string name=Names[model],id="quaternius:downtown-standard:"+name;var e=bank.Entries[model];if(e.Id!=id||e.SourceSha256!=Hash(File.ReadAllBytes(Source+"/Quaternius/Models/"+name+".fbx")))throw new InvalidOperationException("Source identity/content changed");
                var lods=e.Prefab.GetComponent<LODGroup>().GetLODs();if(lods.Length!=3)throw new InvalidOperationException("Original LODGroup inventory changed");var hashes=new string[3];
                for(int lod=0;lod<3;lod++)
                {
                    if(lods[lod].renderers.Length!=1)throw new InvalidOperationException("Original LOD renderer inventory changed");var renderer=lods[lod].renderers[0];var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;var mats=new List<Material>(renderer.sharedMaterials);int count=0;for(int sub=0;sub<mesh.subMeshCount;sub++)count+=(int)mesh.GetIndexCount(sub)/3;if(count!=e.LodTriangles[lod])throw new InvalidOperationException("Original triangle count changed");
                    hashes[lod]=MeshHash(mesh,mats);if(lod<2&&hashes[lod]!=e.LodMeshHashes[lod])throw new InvalidOperationException("Near/middle dependency hash changed; repair must remain Far-only");
                    if(lod==2&&(mats.Count!=1||AssetDatabase.GetAssetPath(mats[0])!=Output+"/Materials/"+name+"_SourceEnvelope_v2.mat"||hashes[lod]==e.LodMeshHashes[lod]))throw new InvalidOperationException("Expected exactly the verified far-material hash transition");
                    digest.Append('|').Append(name).Append('|').Append(lod).Append('|').Append(count).Append('|').Append(mats.Count);foreach(var v in mesh.vertices){Bits(digest,v.x);Bits(digest,v.y);Bits(digest,v.z);}for(int sub=0;sub<mesh.subMeshCount;sub++)foreach(int index in mesh.GetIndices(sub))digest.Append(',').Append(index);
                }
                var geometry=new StringBuilder(e.SourceSha256).Append('|').Append(string.Join("|",hashes));Bits(geometry,e.Size.x);Bits(geometry,e.Size.y);Bits(geometry,e.Size.z);Bits(geometry,e.BoundsCenter.x);Bits(geometry,e.BoundsCenter.y);Bits(geometry,e.BoundsCenter.z);string hash=Hash(Encoding.UTF8.GetBytes(geometry.ToString()));digest.Append('|').Append(hash);pendingHashes.Add(hashes);pendingGeometry.Add(hash);
                result.entries.Add(new CanonicalEntryResult{id=e.Id,oldFarHash=e.LodMeshHashes[2],newFarHash=hashes[2],oldGeometryHash=e.GeometrySha256,newGeometryHash=hash});
            }
            result.newBankHash=Hash(Encoding.UTF8.GetBytes(digest.ToString()));if(result.newBankHash==result.oldBankHash)throw new InvalidOperationException("No verified canonical dependency transition found");
            foreach(var pair in initialFiles)if(Hash(File.ReadAllBytes(pair.Key))!=pair.Value)throw new InvalidOperationException("Dependency changed during metadata collection");
            const string report="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/URP-Canonical-Metadata-Rehash.UNREVIEWED.json";Directory.CreateDirectory(Path.GetDirectoryName(report));File.WriteAllText(report,JsonUtility.ToJson(result,true),new UTF8Encoding(false));
            // The only owned asset write: hash metadata on this existing bank.
            // No new mesh, renderer, prefab, material, texture or collider.
            for(int i=0;i<bank.Entries.Length;i++){bank.Entries[i].LodMeshHashes=pendingHashes[i];bank.Entries[i].GeometrySha256=pendingGeometry[i];}bank.BakeHash=result.newBankHash;EditorUtility.SetDirty(bank);AssetDatabase.SaveAssetIfDirty(bank);ValidateBank();
            foreach(var pair in initialFiles)if(pair.Key!=Resource+"/Buildings.asset"&&Hash(File.ReadAllBytes(pair.Key))!=pair.Value)throw new InvalidOperationException("Metadata-only repair wrote an unrelated dependency: "+pair.Key);
            NeonMapUrbanLayout.CompleteExternalPaletteGeometryRebind(ticket);
            if(!NeonMapUrbanLayoutValidation.Export().sourceAndParcelPass||!NeonMapUrbanGeometryValidation.Export().actualMeshColliderPass)throw new InvalidOperationException("Fresh exact pose/actual mesh proof required after canonical hash rebind");
            NeonMapUrbanBakeBuilder.PublishFromCurrentReview();Debug.Log("VERIFIED FAR-MATERIAL CANONICAL METADATA REHASH PASS; zero LOD/prefab/texture/material writes, complete unchanged-pose rebind + fresh actual mesh proof; no Windows/FPS approval");
            if(Application.isBatchMode)EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
        finally{NeonExactRoadWorld.AuditForce=force;NeonExactPoiLayout.AuditForce=poi;}
    }
}
#endif

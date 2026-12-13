#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
public static partial class NeonMapFacadeBake
{
 [Serializable] sealed class CompletionMap{public string role,path,sha256,plannedUnityAsset;public bool sRGB,normalMap,streamingMipmaps;public int width,height,maximumTextureSize;}
 [Serializable] sealed class CompletionModel{public string id,source,license,licenseURL;public CompletionMap[] maps;}
 [Serializable] sealed class CompletionLibrary{public int format;public bool completed;public CompletionModel[] models;}
 [Serializable] public sealed class CompletionDetailProof{public string sourceMaterial,family,sourceUrl,license;public string[] textureAssets,sourceSha256;public float metres;public bool sourceOriginalPropertiesRetained,ownedAdditionalBindingsVerified;}
 sealed class CompletionTextures{public Texture2D diffuse,normal,arm;public CompletionModel source;public string[] paths,hashes;}
 static readonly Dictionary<string,CompletionTextures> completionTextures=new Dictionary<string,CompletionTextures>(StringComparer.Ordinal);
 static readonly string[] completionKeywords={"_NEON_DETAIL_BRICK","_NEON_DETAIL_CONCRETE","_NEON_DETAIL_PLASTER","_NEON_DETAIL_IRON","_NEON_DETAIL_PLATE"};
 static void PrepareCompletionDetailSources()
 {
  completionTextures.Clear();string manifest=System.IO.Path.GetFullPath("Tools/CityCompletion20261113/FacadeSources/Source-Library.json");
  var library=JsonUtility.FromJson<CompletionLibrary>(File.ReadAllText(manifest));
  if(library==null||library.format!=1||!library.completed||library.models==null||library.models.Length!=5)throw new InvalidOperationException("Actual five-family CC0 completion detail library required");
  report.completionDetailLibrarySha256=HashFile(manifest);Pin(manifest);
  foreach(var family in library.models)
  {
   if(family.license!="CC0-1.0"||family.licenseURL!="https://polyhaven.com/license"||family.maps==null||family.maps.Length!=3)throw new InvalidOperationException("Pinned actual CC0 three-map family required");
   var textures=new CompletionTextures{source=family,paths=new string[3],hashes=new string[3]};
   foreach(var map in family.maps)
   {
    int index=map.role=="Diffuse"?0:map.role=="nor_gl"?1:(map.role=="arm"||map.role=="ARM")?2:-1;
    string prefix="Assets/Art/NeonMapFacade20261113/SourceMaterials/"+family.id+"/";
    if(index<0||!map.plannedUnityAsset.StartsWith(prefix,StringComparison.Ordinal)||map.plannedUnityAsset.Contains("..")||System.IO.Path.GetExtension(map.plannedUnityAsset)!=".png"||map.width!=2048||map.height!=2048||HashFile(map.path)!=map.sha256||textures.paths[index]!=null)throw new InvalidOperationException("Actual CC0 source bytes, roles, dimensions or owned target differ");
    string asset=map.plannedUnityAsset;Directory.CreateDirectory(System.IO.Path.GetDirectoryName(asset));
    if(File.Exists(asset)){if(HashFile(asset)!=map.sha256)throw new InvalidOperationException("An existing completion source asset differs; no overwrite permitted: "+asset);}else File.Copy(map.path,asset);
    AssetDatabase.ImportAsset(asset,ImportAssetOptions.ForceSynchronousImport);
    var importer=(TextureImporter)AssetImporter.GetAtPath(asset);importer.textureType=index==1?TextureImporterType.NormalMap:TextureImporterType.Default;importer.sRGBTexture=index==0;importer.alphaSource=TextureImporterAlphaSource.None;importer.mipmapEnabled=true;importer.streamingMipmaps=true;importer.maxTextureSize=2048;importer.filterMode=FilterMode.Trilinear;importer.anisoLevel=16;importer.mipMapBias=-.15f;importer.isReadable=false;
    importer.textureCompression=TextureImporterCompression.CompressedHQ;
    var windows=importer.GetPlatformTextureSettings("Standalone");windows.name="Standalone";windows.overridden=true;windows.maxTextureSize=2048;windows.format=index==1?TextureImporterFormat.BC5:TextureImporterFormat.BC7;importer.SetPlatformTextureSettings(windows);importer.SaveAndReimport();
    var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(asset);if(texture==null||texture.width!=2048||texture.height!=2048||HashFile(asset)!=map.sha256)throw new InvalidOperationException("Actual imported completion source mismatch");
    textures.paths[index]=asset;textures.hashes[index]=map.sha256;if(index==0)textures.diffuse=texture;else if(index==1)textures.normal=texture;else textures.arm=texture;Pin(map.path);Pin(asset);
   }
   if(textures.diffuse==null||textures.normal==null||textures.arm==null)throw new InvalidOperationException("Incomplete completion texture bindings");completionTextures.Add(family.id,textures);
  }
 }
 static void ApplyCompletionDetail(Material source,string key,bool room,Material owned)
 {
  foreach(var keyword in completionKeywords)owned.DisableKeyword(keyword);
  if(room||!owned.HasProperty("_WallDetailMap"))return;
  string name=((key??"")+" "+source.name).ToLowerInvariant(),family=null,selected=null;float metres=3;
  if(name.Contains("brick")){family="brick_wall_001";selected=completionKeywords[0];}
  else if(name.Contains("plaster")||name.Contains("stucco")){family="painted_plaster_wall";selected=completionKeywords[2];metres=2;}
  else if(name.Contains("stone")||name.Contains("granite")||name.Contains("concrete")){family="concrete_wall_003";selected=completionKeywords[1];}
  else if(name.Contains("stair")||name.Contains("grate")){family="metal_plate";selected=completionKeywords[4];metres=.5f;}
  else if(key=="MetalDark"||name.Contains("corrugat")){family="corrugated_iron_02";selected=completionKeywords[3];metres=2.7f;}
  if(family==null)return;var value=completionTextures[family];owned.SetTexture("_WallDetailMap",value.diffuse);owned.SetTexture("_WallDetailNormal",value.normal);owned.SetTexture("_WallDetailArm",value.arm);owned.EnableKeyword(selected);owned.EnableKeyword("_NORMALMAP");
  bool verified=owned.GetTexture("_WallDetailMap")==value.diffuse&&owned.GetTexture("_WallDetailNormal")==value.normal&&owned.GetTexture("_WallDetailArm")==value.arm;
  if(!verified)throw new InvalidOperationException("Owned additional completion PBR binding mismatch");
  report.completionDetails.Add(new CompletionDetailProof{sourceMaterial=AssetDatabase.GetAssetPath(source),family=family,sourceUrl=value.source.source,license=value.source.license,textureAssets=value.paths,sourceSha256=value.hashes,metres=metres,sourceOriginalPropertiesRetained=true,ownedAdditionalBindingsVerified=verified});
 }
}
#endif

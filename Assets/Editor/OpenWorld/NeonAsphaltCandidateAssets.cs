#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
public static class NeonAsphaltCandidateAssets
{
 const string R="Assets/Resources/NeonAsphaltAudit/";
 public static void Prepare()
 {
  var shader=AssetDatabase.LoadAssetAtPath<Shader>(R+"Candidate.shader");
  var material=new Material(Resources.Load<Material>("NeonAsphaltAudit/Before"));material.shader=shader;
  material.SetTexture("_WearMap",Map("aerial_asphalt_01","diff"));material.SetTexture("_WearNormal",Map("aerial_asphalt_01","nor_gl"));material.SetTexture("_WearMask",Map("aerial_asphalt_01","mask"));material.SetFloat("_WearStrength",.18f);material.SetFloat("_HeightMetres",0);Save("MacroFixOnly",material);
  var lit=new Material(Resources.Load<Material>("NeonAsphaltAudit/OriginalLit"));lit.SetTexture("_BaseMap",Map("asphalt_pit_lane","diff"));lit.SetTexture("_BumpMap",Map("asphalt_pit_lane","nor_gl"));lit.SetTexture("_MetallicGlossMap",Map("asphalt_pit_lane","mask"));lit.SetTexture("_OcclusionMap",Map("asphalt_pit_lane","mask"));lit.SetTextureScale("_BaseMap",Vector2.one*(NeonRoadSurface.MetresPerTile/2f));Save("PitLaneOriginal",lit);
  var candidate=new Material(material);candidate.SetTexture("_BaseMap",lit.GetTexture("_BaseMap"));candidate.SetTexture("_BumpMap",lit.GetTexture("_BumpMap"));candidate.SetTexture("_MetallicGlossMap",lit.GetTexture("_MetallicGlossMap"));candidate.SetTexture("_HeightMap",Map("asphalt_pit_lane","disp"));candidate.SetColor("_BaseColor",Color.white);candidate.SetFloat("_BumpScale",1);candidate.SetFloat("_Smoothness",1);candidate.SetFloat("_MetresPerTile",2);candidate.SetFloat("_AggregateStrength",0);candidate.SetFloat("_WearStrength",0);candidate.SetFloat("_HeightMetres",.08f);candidate.SetFloat("_HeightCenter",112f/255f);Save("Candidate",candidate);
  AssetDatabase.SaveAssets();
 }
 static Texture2D Map(string asset,string kind)
 {
  string file=kind=="mask"?"road_UnityMask.png":asset+"_"+kind+"_4k.jpg";string path="Assets/NeonNatureSources/"+asset+"/"+file;
  var i=(TextureImporter)AssetImporter.GetAtPath(path);bool normal=kind=="nor_gl";
  i.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;i.sRGBTexture=kind=="diff";i.maxTextureSize=4096;i.mipmapEnabled=true;i.streamingMipmaps=false;i.wrapMode=TextureWrapMode.Repeat;i.filterMode=FilterMode.Trilinear;i.anisoLevel=16;i.textureCompression=TextureImporterCompression.CompressedHQ;
  var p=i.GetPlatformTextureSettings("Standalone");p.overridden=true;p.maxTextureSize=4096;p.format=normal?TextureImporterFormat.BC5:TextureImporterFormat.BC7;p.compressionQuality=100;i.SetPlatformTextureSettings(p);i.SaveAndReimport();return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
 }
 static void Save(string name,Material m){string p=R+name+".mat";var old=AssetDatabase.LoadAssetAtPath<Material>(p);if(old==null)AssetDatabase.CreateAsset(m,p);else{EditorUtility.CopySerialized(m,old);}}
}
#endif

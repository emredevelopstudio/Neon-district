#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using System.Collections.Generic;
using UnityEngine.Rendering;
public static class NeonPilotAssets
{
 public static readonly string[] Names={"jacaranda_tree","modular_urban_apartments_facade","modular_factory_facade"};
 public const string Source="Assets/NeonNatureSources/", Output="Assets/Resources/NeonNaturePilot/";
 public static void Inspect()
 {
  Directory.CreateDirectory("Projektmaterial/Grafik12");var rows=new System.Collections.Generic.List<string>();
  foreach(string name in Names){
   string path=Directory.GetFiles(Source+name,"*.fbx")[0];var importer=(ModelImporter)AssetImporter.GetAtPath(path);importer.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;importer.importCameras=importer.importLights=false;importer.SaveAndReimport();
   var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);rows.Add("MODEL "+name+" root "+model.transform.localScale);
   foreach(var r in model.GetComponentsInChildren<MeshRenderer>()){
    var m=r.GetComponent<MeshFilter>().sharedMesh;rows.Add(r.name+" | bounds="+r.bounds.ToString("F3")+" | local="+m.bounds.ToString("F3")+" | pos="+r.transform.position.ToString("F3")+" | rotation="+r.transform.rotation.eulerAngles.ToString("F1")+" | scale="+r.transform.lossyScale.ToString("F3")+" | triangles="+Enumerable.Range(0,m.subMeshCount).Sum(i=>(long)m.GetIndexCount(i)/3)+" | slots="+string.Join(",",r.sharedMaterials.Select(x=>x==null?"null":x.name)));
   }
  }
  File.WriteAllLines("Projektmaterial/Grafik12/PilotModelInventory.txt",rows);Debug.Log("Pilot original model inventory saved");
 }
 static readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();
 public static void FinishRoadAndBuild(){try{var road=NeonRoadSurface.Shared;road.SetColor("_BaseColor",new Color(.50f,.60f,.71f));EditorUtility.SetDirty(road);AssetDatabase.SaveAssets();NeonNatureBuild.Run();}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
 public static void PrepareAndBuild(){try{Prepare();NeonNatureBuild.Run();}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
 public static void Prepare()
 {
  Directory.CreateDirectory(Output);AssetDatabase.Refresh();materials.Clear();
  foreach(string asset in Names.Concat(new[]{"asphalt_03"}))foreach(string path in Directory.GetFiles(Source+asset)){
   var importer=AssetImporter.GetAtPath(path) as TextureImporter;if(importer==null)continue;
   bool normal=path.Contains("nor_gl"),data=normal||path.Contains("UnityMask")||path.Contains("rough")||path.Contains("_ao_")||path.Contains("_metal_")||path.Contains("_alpha_");
   if(importer.textureType==(normal?TextureImporterType.NormalMap:TextureImporterType.Default)&&importer.sRGBTexture==!data&&importer.alphaIsTransparency==path.Contains("UnityRGBA")&&importer.maxTextureSize==(asset=="asphalt_03"?4096:2048)&&importer.anisoLevel>=8)continue;
   importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;importer.sRGBTexture=!data;importer.alphaIsTransparency=path.Contains("UnityRGBA");importer.mipmapEnabled=true;importer.mipMapsPreserveCoverage=path.Contains("UnityRGBA");importer.alphaTestReferenceValue=.4f;importer.filterMode=FilterMode.Trilinear;importer.anisoLevel=8;importer.maxTextureSize=asset=="asphalt_03"?4096:2048;importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.SaveAndReimport();
  }
  foreach(string name in Names.Skip(1)){var importer=(ModelImporter)AssetImporter.GetAtPath(Directory.GetFiles(Source+name,"*.fbx")[0]);importer.isReadable=true;importer.SaveAndReimport();}
  var ti=(ModelImporter)AssetImporter.GetAtPath(Directory.GetFiles(Source+Names[0],"*.fbx")[0]);ti.generateMeshLods=true;ti.maximumMeshLod=6;ti.SaveAndReimport();
  var treeMesh=Load(Names[0]).GetComponentInChildren<MeshFilter>().sharedMesh;var lodLog=new List<string>();
  for(int sub=0;sub<treeMesh.subMeshCount;sub++){var lods=new List<MeshLodRange>();treeMesh.GetLods(lods,sub);lodLog.Add("submesh="+sub+" LOD triangles="+string.Join(",",lods.Select(x=>x.indexCount/3)));}
  File.WriteAllLines("Projektmaterial/Grafik12/NativeTreeLods.txt",lodLog);
  var urban=Load(Names[1]);var brick=Load(Names[2]);
  foreach(bool masonry in new[]{false,true}){
   string kind=masonry?"Brick":"Plaster";var source=masonry?brick:urban;string asset=masonry?Names[2]:Names[1];
   foreach(string type in new[]{"Window","Shop","Door","Crown"}){
    var root=new GameObject(kind+type);
    if(type=="Crown")Part(source,"crown_standard_standard_01",root.transform,asset);
    else if(type=="Door"){Part(source,"wall_door_centered_large_01",root.transform,asset);Part(source,"door_centered_large_01",root.transform,asset);}
    else if(type=="Shop"&&!masonry){Part(source,"wall_door_centered_large_01",root.transform,asset);Part(source,"door_centered_large_01",root.transform,asset);}
    else if(type=="Shop"){Part(source,"wall_window_tall_large_03",root.transform,asset);Part(source,"window_tall_large_03",root.transform,asset);}
    else{Part(source,"wall_window_centered_large_01",root.transform,asset);Part(source,"window_centered_large_01",root.transform,asset);}
    PrefabUtility.SaveAsPrefabAsset(root,Output+kind+type+".prefab");UnityEngine.Object.DestroyImmediate(root);
   }
  }
  // Assemble original authored bays; the meshes/UVs are never approximated.
  foreach(var spec in new[]{new Vector4(11.8f,15,12,0),new Vector4(11.8f,15,12,1),new Vector4(14.4f,11.8f,9,1),new Vector4(15.6f,11.8f,12,0),new Vector4(15,11.8f,9,1)}){
   int index=Array.IndexOf(new[]{new Vector4(11.8f,15,12,0),new Vector4(11.8f,15,12,1),new Vector4(14.4f,11.8f,9,1),new Vector4(15.6f,11.8f,12,0),new Vector4(15,11.8f,9,1)},spec);
   var root=new GameObject("Original CC0 building "+index);string kind=spec.w>.5?"Brick":"Plaster";int floors=Mathf.RoundToInt(spec.z/3);
   var originalWall=(spec.w>.5?brick:urban).GetComponentsInChildren<MeshRenderer>().Single(r=>r.name=="wall_window_centered_large_01");
   Vector3 sourceNormal=Vector3.zero;foreach(var n in originalWall.GetComponent<MeshFilter>().sharedMesh.normals)sourceNormal+=originalWall.transform.TransformDirection(n);bool flip=sourceNormal.z>0;
   Debug.Log("Original facade outward-normal correction "+kind+" flip="+flip+" average="+sourceNormal.normalized);
   for(int side=0;side<4;side++){
    float span=side%2==0?spec.x:spec.y;int columns=Mathf.RoundToInt(span/3);var face=new GameObject("Facade "+side).transform;face.SetParent(root.transform,false);
    face.localRotation=Quaternion.Euler(0,side*90,0);face.localPosition=side==0?new Vector3(-spec.x*.5f,0,-spec.y*.5f):side==1?new Vector3(-spec.x*.5f,0,spec.y*.5f):side==2?new Vector3(spec.x*.5f,0,spec.y*.5f):new Vector3(spec.x*.5f,0,-spec.y*.5f);
    if(flip){face.localPosition+=face.localRotation*Vector3.right*span;face.localRotation*=Quaternion.Euler(0,180,0);}
    for(int col=0;col<columns;col++){
     for(int floor=0;floor<floors;floor++){string type=floor==0?(col==columns/2?"Door":"Shop"):"Window";var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Output+kind+type+".prefab");var bay=UnityEngine.Object.Instantiate(prefab,face,false);bay.transform.localPosition=new Vector3(col*span/columns,floor*3,0);bay.transform.localScale=new Vector3(span/columns/3,1,1);}
     var crown=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Output+kind+"Crown.prefab"),face,false);crown.transform.localPosition=new Vector3(col*span/columns,spec.z,0);crown.transform.localScale=new Vector3(span/columns/3,1,1);
    }
   }
   // Material batching preserves every vertex and triangle in the source bays.
   BatchOriginals(root,index);PrefabUtility.SaveAsPrefabAsset(root,Output+"Building"+index+".prefab");UnityEngine.Object.DestroyImmediate(root);
  }
  var treeSource=Load(Names[0]).GetComponentsInChildren<MeshRenderer>().Single();var tree=new GameObject("Original Jacaranda canopy");var visual=new GameObject("Original unmodified mesh");visual.transform.SetParent(tree.transform,false);visual.transform.localRotation=treeSource.transform.rotation;float scale=7.5f/treeSource.bounds.size.y;visual.transform.localScale=treeSource.transform.lossyScale*scale;visual.transform.localPosition=Vector3.up*(-treeSource.bounds.min.y*scale);visual.AddComponent<MeshFilter>().sharedMesh=treeSource.GetComponent<MeshFilter>().sharedMesh;visual.AddComponent<MeshRenderer>().sharedMaterials=treeSource.sharedMaterials.Select(m=>MaterialFor(Names[0],m.name)).ToArray();
  PrefabUtility.SaveAsPrefabAsset(tree,Output+"OriginalTree.prefab");UnityEngine.Object.DestroyImmediate(tree);
  var road=NeonRoadSurface.Shared;road.SetTexture("_BaseMap",Texture(Source+"asphalt_03","*_diff_4k.*"));road.SetTexture("_BumpMap",Texture(Source+"asphalt_03","*_nor_gl_4k.*"));road.SetTexture("_MetallicGlossMap",Texture(Source+"asphalt_03","road_UnityMask.png"));road.SetColor("_BaseColor",new Color(.50f,.60f,.71f));road.SetFloat("_AggregateStrength",.15f);EditorUtility.SetDirty(road);
  foreach(string name in new[]{"grass_medium_02","grass_bermuda_01","dandelion_01"})foreach(string path in Directory.GetFiles(Source+name)){
   var importer=AssetImporter.GetAtPath(path) as TextureImporter;if(importer==null)continue;bool normal=path.Contains("nor_gl"),rough=path.Contains("rough");if(!normal&&!rough)continue;importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;importer.sRGBTexture=false;importer.mipmapEnabled=true;importer.anisoLevel=8;importer.maxTextureSize=2048;importer.SaveAndReimport();
  }
  for(int species=0;species<6;species++){
   var mat=Resources.Load<Material>("NeonNature/Plant"+species);mat.SetColor("_BaseColor",new Color(.72f,.78f,.60f));
   string dir=species<2?"Assets/NeonLandscapeSources/grass_medium_01":Source+(species<4?"grass_medium_02":species==4?"dandelion_01":"grass_bermuda_01");
   var normal=Texture(dir,"*_nor_gl_*");var rough=Texture(dir,"*_rough_*");if(normal!=null)mat.SetTexture("_BumpMap",normal);if(rough!=null)mat.SetTexture("_RoughnessMap",rough);mat.SetFloat("_NormalStrength",.7f);EditorUtility.SetDirty(mat);
  }
  AssetDatabase.SaveAssets();File.WriteAllText("Projektmaterial/Grafik12/PilotAssetBuild.txt","Five buildings assembled from original Poly Haven modules, no triangle reduction. Original Jacaranda 3863832 triangles. Asphalt 03 source PBR, asphalt_02 rejected.\n");
 }
 static GameObject Load(string name)=>AssetDatabase.LoadAssetAtPath<GameObject>(Directory.GetFiles(Source+name,"*.fbx")[0].Replace('\\','/'));
 static Texture2D Texture(string dir,string pattern){string file=Directory.GetFiles(dir,pattern).FirstOrDefault(p=>!p.EndsWith(".meta"));return file==null?null:AssetDatabase.LoadAssetAtPath<Texture2D>(file.Replace('\\','/'));}
 static void Part(GameObject source,string name,Transform parent,string asset)
 {
  var original=source.GetComponentsInChildren<MeshRenderer>().Single(r=>r.name==name);var child=new GameObject(name);child.transform.SetParent(parent,false);child.transform.localRotation=original.transform.rotation;child.transform.localScale=original.transform.lossyScale;child.AddComponent<MeshFilter>().sharedMesh=original.GetComponent<MeshFilter>().sharedMesh;child.AddComponent<MeshRenderer>().sharedMaterials=original.sharedMaterials.Select(m=>MaterialFor(asset,m.name)).ToArray();
 }
 static Material MaterialFor(string asset,string original)
 {
  string id=original.Replace(asset+"_","");if(id=="brick_doors")id="doors";string key=asset+"_"+id;if(materials.TryGetValue(key,out var cached))return cached;
  string dir=Source+asset;var mat=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=key,enableInstancing=true};
  if(id.Contains("glass")){mat.SetColor("_BaseColor",new Color(.10f,.14f,.17f));mat.SetFloat("_Smoothness",.86f);}
  else{
   var rgba=Texture(dir,id+"_UnityRGBA.png");mat.SetTexture("_BaseMap",rgba!=null?rgba:Texture(dir,asset+"_"+id+"_diff_2k.*"));mat.SetTexture("_BumpMap",Texture(dir,asset+"_"+id+"_nor_gl_2k.*"));mat.EnableKeyword("_NORMALMAP");var mask=Texture(dir,id+"_UnityMask.png");mat.SetTexture("_MetallicGlossMap",mask);mat.SetTexture("_OcclusionMap",mask);mat.EnableKeyword("_METALLICSPECGLOSSMAP");mat.EnableKeyword("_OCCLUSIONMAP");mat.SetFloat("_Smoothness",1);mat.SetFloat("_OcclusionStrength",.85f);
   if(id=="leaves"){mat.SetColor("_BaseColor",new Color(.53f,.68f,.38f));mat.SetFloat("_Smoothness",.45f);mat.SetFloat("_AlphaClip",1);mat.SetFloat("_Cutoff",.4f);mat.SetFloat("_Cull",0);mat.EnableKeyword("_ALPHATEST_ON");mat.renderQueue=2450;mat.SetOverrideTag("RenderType","TransparentCutout");}
  }
  string path=Output+key+".mat";var old=AssetDatabase.LoadAssetAtPath<Material>(path);if(old!=null){EditorUtility.CopySerialized(mat,old);UnityEngine.Object.DestroyImmediate(mat);mat=old;}else AssetDatabase.CreateAsset(mat,path);materials[key]=mat;return mat;
 }
 static void BatchOriginals(GameObject root,int index)
 {
  var groups=new Dictionary<Material,List<CombineInstance>>();var renderers=root.GetComponentsInChildren<MeshRenderer>();
  foreach(var r in renderers){var mesh=r.GetComponent<MeshFilter>().sharedMesh;for(int s=0;s<mesh.subMeshCount;s++){var material=r.sharedMaterials[s];if(!groups.TryGetValue(material,out var list))groups[material]=list=new List<CombineInstance>();list.Add(new CombineInstance{mesh=mesh,subMeshIndex=s,transform=root.transform.worldToLocalMatrix*r.transform.localToWorldMatrix});}}
  int part=0;foreach(var pair in groups){var mesh=new Mesh{indexFormat=IndexFormat.UInt32,name="Original modules "+index+" "+part};mesh.CombineMeshes(pair.Value.ToArray(),true,true,false);string path=Output+"Building"+index+"_"+part+".asset";var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(old!=null){EditorUtility.CopySerialized(mesh,old);UnityEngine.Object.DestroyImmediate(mesh);mesh=old;}else AssetDatabase.CreateAsset(mesh,path);var child=new GameObject(pair.Key.name);child.transform.SetParent(root.transform,false);child.AddComponent<MeshFilter>().sharedMesh=mesh;child.AddComponent<MeshRenderer>().sharedMaterial=pair.Key;part++;}
  foreach(var r in renderers)UnityEngine.Object.DestroyImmediate(r.gameObject);
 }
}
#endif

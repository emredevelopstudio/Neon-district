#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
public static class NeonNatureAssets
{
 const string S="Assets/NeonNatureSources/", R="Assets/Resources/NeonNature/";
 public static void Prepare()
 {
  Directory.CreateDirectory(R);AssetDatabase.Refresh();
  foreach(string p in AssetDatabase.FindAssets("t:Texture2D",new[]{S.TrimEnd('/')} ).Select(AssetDatabase.GUIDToAssetPath)){
   var i=(TextureImporter)AssetImporter.GetAtPath(p);bool normal=p.Contains("nor_gl");i.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;i.sRGBTexture=!normal&&!p.Contains("alpha")&&!p.Contains("rough")&&!p.Contains("UnityMask")&&!p.Contains("_ao_")&&!p.Contains("_metal_")&&!p.Contains("_arm_");i.alphaIsTransparency=p.Contains("RGBA");i.mipmapEnabled=true;i.mipMapsPreserveCoverage=p.Contains("RGBA");i.alphaTestReferenceValue=.32f;i.filterMode=FilterMode.Trilinear;i.anisoLevel=8;i.maxTextureSize=2048;i.textureCompression=TextureImporterCompression.CompressedHQ;i.SaveAndReimport();
  }
  var grass=Model("Assets/NeonLandscapeSources/grass_medium_01/grass_medium_01.fbx");
  var g2=Model(S+"grass_medium_02/grass_medium_02_1k.fbx");
  var bermuda=Model(S+"grass_bermuda_01/grass_bermuda_01_1k.fbx");
  var flower=Model(S+"dandelion_01/dandelion_01_1k.fbx");
  var log=new List<string>();
  for(int species=0;species<6;species++){
   MeshFilter f=species<2?grass.First(x=>x.name.Contains(species==0?"mid_b_LOD0":"mid_c_LOD0")):species<4?g2[species-2]:species==4?flower.First(x=>x.name.Contains("_a_LOD2")):bermuda.First(x=>x.name.EndsWith("_medium_c"));
   var mesh=Normalized(f,species==4?.24f:species==5?.19f:.55f);log.Add(f.name+" "+mesh.triangles.Length/3+" triangles, "+mesh.bounds);Save("Plant"+species,mesh);
   var mat=new Material(Shader.Find("NeonDistrict/Instanced Meadow Wind"));mat.enableInstancing=true;mat.SetColor("_BaseColor",new Color(.56f,.66f,.43f));mat.SetFloat("_Cutoff",.32f);mat.SetFloat("_Wind",species==4?.018f:.065f);
   var path=species<2?"Assets/Resources/NeonNature/Grass01RGBA.png":S+(species<4?"grass_medium_02":species==4?"dandelion_01":"grass_bermuda_01")+"/RGBA.png";
   mat.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(path));SaveMat("Plant"+species,mat);
  }
  for(int lod=0;lod<2;lod++){var f=grass.First(x=>x.name.Contains(lod==0?"mid_b_LOD0":"mid_c_LOD0"));var full=Normalized(f,.55f);var m=SimplifyGrass(full);UnityEngine.Object.DestroyImmediate(full);log.Add("Medium "+lod+" triangles="+m.triangles.Length/3);Save("Medium"+lod,m);}
  var grassAlpha=(TextureImporter)AssetImporter.GetAtPath(R+"Grass01RGBA.png");grassAlpha.alphaIsTransparency=true;grassAlpha.mipmapEnabled=true;grassAlpha.mipMapsPreserveCoverage=true;grassAlpha.alphaTestReferenceValue=.32f;grassAlpha.sRGBTexture=true;grassAlpha.filterMode=FilterMode.Trilinear;grassAlpha.SaveAndReimport();
  var distant=new Material(Resources.Load<Material>("NeonNature/Plant0"));distant.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(R+"DistantGrass.png"));distant.SetFloat("_VolumeNormals",1);distant.SetFloat("_NormalStrength",0);distant.SetTexture("_BumpMap",null);distant.SetTexture("_RoughnessMap",null);SaveMat("DistantGrass",distant);
  var atlas=(TextureImporter)AssetImporter.GetAtPath(R+"DistantGrass.png");atlas.alphaIsTransparency=true;atlas.mipmapEnabled=true;atlas.mipMapsPreserveCoverage=true;atlas.alphaTestReferenceValue=.32f;atlas.wrapMode=TextureWrapMode.Clamp;atlas.filterMode=FilterMode.Trilinear;atlas.SaveAndReimport();
  // HDR radiance is linear data, including when the project uses Linear lighting.
  var skyImport=AssetImporter.GetAtPath(R+"DaySky.hdr") as TextureImporter;
  if(skyImport!=null&&skyImport.sRGBTexture){skyImport.sRGBTexture=false;skyImport.SaveAndReimport();}
  var sky=new Material(Shader.Find("Skybox/Panoramic"));sky.SetTexture("_MainTex",AssetDatabase.LoadAssetAtPath<Texture2D>(R+"DaySky.hdr"));sky.SetFloat("_Exposure",.85f);sky.SetFloat("_Rotation",25);SaveMat("DaySky",sky);
  PrepareTree(log);
  // Capture original PBR data; never convert roughness directly to smoothness.
  var ground=Resources.Load<Material>("NeonLandscape/Meadow");ground.SetFloat("_DryAmount",.23f);ground.SetColor("_BaseColor",new Color(.30f,.36f,.22f));ground.SetFloat("_BumpScale",.85f);EditorUtility.SetDirty(ground);
  var road=Resources.Load<Material>("NeonAutobahn20/Asphalt");road.SetColor("_BaseColor",new Color(.50f,.60f,.71f));road.SetTexture("_WearMap",AssetDatabase.LoadAssetAtPath<Texture2D>(R+"AsphaltWear.jpg"));road.SetFloat("_AggregateStrength",.15f);road.SetFloat("_AggregateMetres",1.3f);EditorUtility.SetDirty(road);
  var wearImport=(TextureImporter)AssetImporter.GetAtPath(R+"AsphaltWear.jpg");wearImport.sRGBTexture=true;wearImport.mipmapEnabled=true;wearImport.anisoLevel=8;wearImport.maxTextureSize=2048;wearImport.SaveAndReimport();
  var paint=new Material(road);paint.SetColor("_BaseColor",new Color(.45f,.44f,.39f));paint.SetFloat("_PaintMode",1);SaveMat("RoadPaint",paint);
  var paving=Resources.Load<Material>("NeonLandscape/Paving");paving.SetColor("_BaseColor",new Color(.76f,.77f,.75f));paving.SetFloat("_MetresPerTile",2.3f);EditorUtility.SetDirty(paving);
  Directory.CreateDirectory("Projektmaterial/Grafik12");File.WriteAllLines("Projektmaterial/Grafik12/ImportedModels.txt",log);AssetDatabase.SaveAssets();
 }
 public static void PrepareAndBuild(){try{Prepare();NeonNatureBuild.Run();}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
 // Rebuild only the original-source tree bank. Re-evaluating the FBX makes
 // the coverage adjustment idempotent; repeated builds cannot enlarge it again.
 public static void PrepareReferenceTreeBank()
 {
  var log=new List<string>();PrepareTree(log);
  Directory.CreateDirectory("Projektmaterial/MeadowReference");
  File.WriteAllLines("Projektmaterial/MeadowReference/TreeBank.txt",log);
 }
 static MeshFilter[] Model(string p){var i=(ModelImporter)AssetImporter.GetAtPath(p);i.isReadable=true;i.materialImportMode=ModelImporterMaterialImportMode.None;i.importCameras=i.importLights=false;i.SaveAndReimport();return AssetDatabase.LoadAssetAtPath<GameObject>(p).GetComponentsInChildren<MeshFilter>();}
 static Mesh Normalized(MeshFilter f,float height){var m=UnityEngine.Object.Instantiate(f.sharedMesh);var v=m.vertices;var matrix=f.transform.localToWorldMatrix;for(int i=0;i<v.Length;i++)v[i]=matrix.MultiplyPoint3x4(v[i]);m.vertices=v;m.RecalculateBounds();var b=m.bounds;for(int i=0;i<v.Length;i++)v[i]=(v[i]-new Vector3(b.center.x,b.min.y,b.center.z))*height/b.size.y;m.vertices=v;m.RecalculateNormals();m.RecalculateTangents();m.RecalculateBounds();return m;}
 static void Save(string n,Mesh m){m.name=n;var old=AssetDatabase.LoadAssetAtPath<Mesh>(R+n+".asset");if(old==null)AssetDatabase.CreateAsset(m,R+n+".asset");else{EditorUtility.CopySerialized(m,old);UnityEngine.Object.DestroyImmediate(m);EditorUtility.SetDirty(old);}}
 static void SaveMat(string n,Material m){m.name=n;var old=AssetDatabase.LoadAssetAtPath<Material>(R+n+".mat");if(old==null)AssetDatabase.CreateAsset(m,R+n+".mat");else{EditorUtility.CopySerialized(m,old);UnityEngine.Object.DestroyImmediate(m);EditorUtility.SetDirty(old);}}
 struct TreeLeafCard { public Vector3 center,u,v; public Vector2 mean,lo,hi; }
 static void PrepareTree(List<string> log)
 {
  var source=Normalized(Model(S+"tree_small_02/tree_small_02_1k.fbx")[0],7);var v=source.vertices;var uv=source.uv;var tr=source.GetTriangles(1);var parents=Enumerable.Range(0,v.Length).ToArray();
  // Retain the original trunk/branch geometry and UVs while giving the tree a
  // mature lower bole and a lower crown. Root and total height remain fixed.
  Vector3 rootCenter=Vector3.zero;int rootSamples=0;
  foreach(var p in v)if(p.y<.22f){rootCenter+=p;rootSamples++;}
  if(rootSamples>0)rootCenter/=rootSamples;
  for(int i=0;i<v.Length;i++)
  {
   Vector3 p=v[i];float bole=1f+.38f*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.1f,2.4f,p.y)));
   p.x=rootCenter.x+(p.x-rootCenter.x)*bole;p.z=rootCenter.z+(p.z-rootCenter.z)*bole;
   p.y=p.y<2.2f?p.y*.78f:Mathf.Lerp(2.2f*.78f,7f,(p.y-2.2f)/4.8f);v[i]=p;
  }
  int Find(int i){while(parents[i]!=i){parents[i]=parents[parents[i]];i=parents[i];}return i;}
  for(int i=0;i<tr.Length;i+=3){int root=Find(tr[i]);parents[Find(tr[i+1])]=root;parents[Find(tr[i+2])]=root;}
  var parts=new Dictionary<int,HashSet<int>>();foreach(int id in tr){int root=Find(id);if(!parts.TryGetValue(root,out var set))parts[root]=set=new HashSet<int>();set.Add(id);}
  var leaves=parts.Values.OrderBy(x=>unchecked((uint)x.First()*2654435761u)).ToArray();
  var cards=new List<TreeLeafCard>();
  foreach(var part in leaves)
  {
   Vector3 center=Vector3.zero;Vector2 mean=Vector2.zero,lo=Vector2.one*100,hi=-lo;
   foreach(int id in part){center+=v[id];mean+=uv[id];lo=Vector2.Min(lo,uv[id]);hi=Vector2.Max(hi,uv[id]);}center/=part.Count;mean/=part.Count;
   float uu=0,vv=0,uvv=0;Vector3 up=Vector3.zero,vp=Vector3.zero;
   foreach(int id in part){Vector2 d=uv[id]-mean;Vector3 q=v[id]-center;uu+=d.x*d.x;vv+=d.y*d.y;uvv+=d.x*d.y;up+=q*d.x;vp+=q*d.y;}
   float det=uu*vv-uvv*uvv;if(Mathf.Abs(det)<1e-12f)continue;
   cards.Add(new TreeLeafCard{center=center,mean=mean,lo=lo,hi=hi,u=(up*vv-vp*uvv)/det,v=(vp*uu-up*uvv)/det});
  }
  if(cards.Count<1000)throw new InvalidOperationException("Original tree leafcard extraction failed.");
  var crown=new Bounds(cards[0].center,Vector3.zero);foreach(var card in cards)crown.Encapsulate(card.center);
  for(int lod=0;lod<3;lod++){
   // Three source-crown subsets fill the original sparse azimuths. They share
   // the SAME triangle budget, rather than drawing three complete trees.
   var points=new List<Vector3>();var tex=new List<Vector2>();var ids=new List<int>();
   int count=Mathf.Min(cards.Count,lod==0?30000:lod==1?6500:1800);float expand=lod==0?2.15f:lod==1?4.2f:7.2f;
   for(int i=0;i<count;i++){
    // Evenly cover the full source bank at each LOD, independent of source FBX order.
    int sourceIndex=(int)((long)i*cards.Count/count);var card=cards[sourceIndex];int layer=sourceIndex%3;
    Quaternion turn=Quaternion.Euler(0,layer==0?0:layer==1?117:243,0);
    Vector3 Shape(Vector3 p)
    {
     if(layer==0)return p;
     Vector3 q=p-crown.center;q.x/=crown.extents.x;q.z/=crown.extents.z;q=turn*q;
     q.x*=crown.extents.x*.96f;q.z*=crown.extents.z*.96f;q.y=q.y*.96f+(layer==1?.10f:-.10f);
     return q+crown.center;
    }
    int k=points.Count;
    foreach(var t in new[]{card.lo,new Vector2(card.lo.x,card.hi.y),card.hi,new Vector2(card.hi.x,card.lo.y)})
    {Vector2 d=t-card.mean;points.Add(Shape(card.center+(card.u*d.x+card.v*d.y)*expand));tex.Add(t);}
    ids.AddRange(new[]{k,k+1,k+2,k,k+2,k+3});
   }
   if(ids.Count/3>(lod==0?60000:lod==1?13000:3600))throw new InvalidOperationException("Tree crown exceeded its GPU triangle budget.");
   Save("Leaves"+lod,Make(points,tex,ids));log.Add("Tree leaves LOD"+lod+" triangles="+ids.Count/3+" original leafcard expansion="+expand+"; 3 redistributed original crown subsets, unchanged photographic UVs; source valid cards="+cards.Count);
   // Keep bark/branch submeshes separate so the two photographed UV atlases stay correct.
   for(int sub=0;sub<3;sub+=2){points=new List<Vector3>();tex=new List<Vector2>();ids=new List<int>();var cells=new Dictionary<(int,int,int,int,int),int>();float cell=lod==0?.06f:lod==1?.16f:.35f;int Index(int id){Vector3 p=v[id];Vector2 t=uv[id];var key=(Mathf.RoundToInt(p.x/cell),Mathf.RoundToInt(p.y/cell),Mathf.RoundToInt(p.z/cell),Mathf.RoundToInt(t.x*12),Mathf.RoundToInt(t.y*12));if(!cells.TryGetValue(key,out int k)){k=points.Count;cells[key]=k;points.Add(p);tex.Add(t);}return k;}
    var triangles=source.GetTriangles(sub);for(int i=0;i<triangles.Length;i+=3){int a=Index(triangles[i]),b=Index(triangles[i+1]),c=Index(triangles[i+2]);if(a!=b&&b!=c&&a!=c)ids.AddRange(new[]{a,b,c});}Save((sub==0?"Bark":"Branches")+lod,Make(points,tex,ids));log.Add("Tree wood "+sub+" LOD"+lod+" triangles="+ids.Count/3);
   }
  }
  foreach(string part in new[]{"Bark","Branches","Leaves"}){
   var mat=new Material(Shader.Find(part=="Leaves"?"NeonDistrict/Instanced Meadow Wind":"Universal Render Pipeline/Lit"));mat.enableInstancing=true;string file=part=="Leaves"?"LeavesRGBA.png":part=="Bark"?"tree_small_02_diff_1k.jpg":"tree_small_02_branch_diff_1k.png";mat.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(S+"tree_small_02/"+file));mat.SetColor("_BaseColor",part=="Leaves"?new Color(.30f,.42f,.17f):Color.white);mat.SetFloat("_Smoothness",.15f);if(part=="Leaves"){
    mat.SetFloat("_Wind",.035f);mat.SetFloat("_Cutoff",.33f);mat.SetFloat("_NormalStrength",.7f);
    mat.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(S+"tree_small_02/tree_small_02_leaves_nor_gl_1k.jpg"));
    mat.SetTexture("_RoughnessMap",AssetDatabase.LoadAssetAtPath<Texture2D>(S+"tree_small_02/tree_small_02_leaves_arm_1k.jpg"));
    mat.SetVector("_RoughnessChannel",new Vector4(0,1,0,0));
   }else{mat.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(S+"tree_small_02/"+(part=="Bark"?"tree_small_02_nor_gl_1k.jpg":"tree_small_02_branch_nor_gl_1k.png")));mat.EnableKeyword("_NORMALMAP");}SaveMat(part,mat);
  }
  UnityEngine.Object.DestroyImmediate(source);
 }
 static Mesh SimplifyGrass(Mesh source){var vertices=source.vertices;var uv=source.uv;var positions=new List<Vector3>();var tex=new List<Vector2>();var ids=new List<int>();var cells=new Dictionary<(int,int,int,int,int),int>();int Index(int id){var p=vertices[id];var t=uv[id];var key=(Mathf.RoundToInt(p.x/.035f),Mathf.RoundToInt(p.y/.035f),Mathf.RoundToInt(p.z/.035f),Mathf.RoundToInt(t.x*16),Mathf.RoundToInt(t.y*16));if(!cells.TryGetValue(key,out int n)){n=positions.Count;cells[key]=n;positions.Add(p);tex.Add(t);}return n;}var tri=source.triangles;for(int i=0;i<tri.Length;i+=3){int a=Index(tri[i]),b=Index(tri[i+1]),c=Index(tri[i+2]);if(a!=b&&b!=c&&a!=c)ids.AddRange(new[]{a,b,c});}return Make(positions,tex,ids);}
 static Mesh Make(List<Vector3> p,List<Vector2> uv,List<int> t){var m=new Mesh{indexFormat=IndexFormat.UInt32};m.SetVertices(p);m.SetUVs(0,uv);m.SetTriangles(t,0);m.RecalculateNormals();m.RecalculateTangents();m.RecalculateBounds();return m;}
}
#endif

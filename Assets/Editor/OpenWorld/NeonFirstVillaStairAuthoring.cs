#if UNITY_EDITOR
using System;using System.IO;using UnityEditor;using UnityEngine;
// Explicit one-time authoring; never replaces an edited prefab.
public static class NeonFirstVillaStairAuthoring
{
 const string Folder="Assets/Resources/VillaFirstStair", Path=Folder+"/Staircase.prefab";
 public static void Create()
 {
  if(AssetDatabase.LoadAssetAtPath<GameObject>(Path)!=null)throw new InvalidOperationException("Staircase prefab already exists; refusing to overwrite it.");
  Directory.CreateDirectory(Folder);AssetDatabase.Refresh();
  var stone=Resources.Load<Material>("VillaPremiumAssets/VillaMarbleFinish");var wood=Resources.Load<Material>("VillaPremiumAssets/VillaFacadeWood");var metal=Resources.Load<Material>("NeonCity50/Bronze");var glass=Resources.Load<Material>("NeonVillaOutlookGlass");
  if(stone==null||wood==null||metal==null||glass==null)throw new InvalidOperationException("Missing authored villa materials");
  var root=new GameObject("First villa staircase");
  const int count=22;const float run=.28f,h=7.28f,offset=2f;float rise=h/(count*2f),angle=Mathf.Atan2(rise,run)*Mathf.Rad2Deg,length=Mathf.Sqrt((count*run)*(count*run)+(h*.5f)*(h*.5f));
  for(int i=0;i<count;i++)
  {
   float low=(i+1)*rise, high=h*.5f+(i+1)*rise;
   float zl=15.72f+offset+(i+.5f)*run,zu=21.88f+offset-(i+.5f)*run;
   Box(root.transform,"Lower step "+(i+1),new Vector3(4.8f,low-(rise+.006f)*.5f,zl),new Vector3(1.5f,rise+.006f,run+.012f),stone,true);
   Box(root.transform,"Upper step "+(i+1),new Vector3(7.95f,high-(rise+.006f)*.5f,zu),new Vector3(1.7f,rise+.006f,run+.012f),stone,true);
   Box(root.transform,"Lower step brass nosing "+(i+1),new Vector3(4.8f,low+.003f,zl-.13f),new Vector3(1.46f,.009f,.017f),metal,false);
   Box(root.transform,"Upper step brass nosing "+(i+1),new Vector3(7.95f,high+.003f,zu+.13f),new Vector3(1.66f,.009f,.017f),metal,false);
  }
  Box(root.transform,"Half-turn landing",new Vector3(6.35f,h*.5f-.08f,24.33f),new Vector3(4.8f,.16f,1.2f),stone,true);
  Box(root.transform,"Upper landing",new Vector3(5.45f,h-.08f,16.9f),new Vector3(7.2f,.16f,1.8f),stone,true);
  foreach(var flight in new[]{0,1})
  {
   float cx=flight==0?4.8f:7.95f,width=flight==0?1.48f:1.68f,cy=flight==0?h*.25f:h*.75f,sign=flight==0?-1f:1f;
   var support=Box(root.transform,flight==0?"Lower continuous walnut support":"Upper continuous walnut support",new Vector3(cx,cy-.20f,20.8f),new Vector3(width,.22f,length),wood,false);support.localRotation=Quaternion.Euler(sign*angle,0,0);
   foreach(float x in flight==0?new[]{3.97f,5.63f}:new[]{7.02f,8.88f})
   {
    var hand=Box(root.transform,"Stair slim bronze handrail",new Vector3(x,cy+.96f,20.8f),new Vector3(.065f,.065f,length),metal,false);hand.localRotation=Quaternion.Euler(sign*angle,0,0);
    var panel=Box(root.transform,"Stair safety glass",new Vector3(x,cy+.46f,20.8f),new Vector3(.025f,.84f,length-.08f),glass,false);panel.localRotation=Quaternion.Euler(sign*angle,0,0);
    for(int i=2;i<count;i+=5)
    {
     float y=flight==0?(i+1)*rise:h*.5f+(i+1)*rise;
     float z=flight==0?17.72f+(i+.5f)*run:23.88f-(i+.5f)*run;
     Box(root.transform,"Stair bronze post",new Vector3(x,y+.46f,z),new Vector3(.045f,.92f,.045f),metal,false);
    }
   }
  }
  PrefabUtility.SaveAsPrefabAsset(root,Path);UnityEngine.Object.DestroyImmediate(root);AssetDatabase.SaveAssets();AssetDatabase.Refresh();RefineGlass();Debug.Log("FIRST VILLA STAIR PREFAB PASS");
 }
 public static void RefineGlass()
 {
  const string lowerPath=Folder+"/LowerFlightGlass.asset",upperPath=Folder+"/UpperFlightGlass.asset";
  if(AssetDatabase.LoadAssetAtPath<Mesh>(lowerPath)!=null || AssetDatabase.LoadAssetAtPath<Mesh>(upperPath)!=null)
   throw new InvalidOperationException("Flight glass assets already exist; refusing to overwrite authored edits.");
  var root=PrefabUtility.LoadPrefabContents(Path);
  try
  {
   var old=new System.Collections.Generic.List<Transform>();foreach(Transform child in root.transform)if(child.name=="Stair safety glass")old.Add(child);
   if(old.Count!=4)throw new InvalidOperationException("Expected four original glass panels");
   var material=Resources.Load<Material>("NeonVillaOutlookGlass");if(material==null)throw new InvalidOperationException("Glass material missing");
   var lower=PanelMesh(17.72f,7.28f/44f,23.88f,7.28f*.5f);
   var upper=PanelMesh(23.88f,7.28f*.5f+7.28f/44f,17.72f,7.28f);
   AssetDatabase.CreateAsset(lower,lowerPath);AssetDatabase.CreateAsset(upper,upperPath);
   foreach(var child in old){float x=child.localPosition.x;bool isLower=x<6.5f;UnityEngine.Object.DestroyImmediate(child.gameObject);var g=new GameObject(isLower?"Lower custom-cut safety glass":"Upper custom-cut safety glass");g.transform.SetParent(root.transform,false);g.transform.localPosition=new Vector3(x,0,0);g.AddComponent<MeshFilter>().sharedMesh=isLower?lower:upper;g.AddComponent<MeshRenderer>().sharedMaterial=material;}
   PrefabUtility.SaveAsPrefabAsset(root,Path);AssetDatabase.SaveAssets();AssetDatabase.Refresh();Debug.Log("FIRST VILLA GLASS MESH PASS");
  }
  finally{PrefabUtility.UnloadPrefabContents(root);}
 }
 static Mesh PanelMesh(float z0,float y0,float z1,float y1)
 {
  var m=new Mesh{name="Tailored sloping stair glass"};m.vertices=new[]{new Vector3(0,y0,z0),new Vector3(0,y1,z1),new Vector3(0,y1+.90f,z1),new Vector3(0,y0+.90f,z0)};m.uv=new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)};m.triangles=new[]{0,1,2,0,2,3};m.RecalculateNormals();m.RecalculateBounds();return m;
 }
 static Transform Box(Transform parent,string name,Vector3 position,Vector3 size,Material material,bool solid){var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;var t=go.transform;t.SetParent(parent,false);t.localPosition=position;t.localScale=size;go.GetComponent<Renderer>().sharedMaterial=material;if(!solid)UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());return t;}
}
#endif

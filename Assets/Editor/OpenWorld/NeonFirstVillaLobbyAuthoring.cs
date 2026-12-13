#if UNITY_EDITOR
using System;using UnityEditor;using UnityEngine;
// A separately authored decoration prefab; user edits are never regenerated.
public static class NeonFirstVillaLobbyAuthoring
{
 const string Folder="Assets/Resources/VillaFirstStair", Path=Folder+"/LobbyDetails.prefab";
 public static void Create()
 {
  if(AssetDatabase.LoadAssetAtPath<GameObject>(Path)!=null)throw new InvalidOperationException("Lobby prefab already exists; refusing to overwrite it.");
  var wood=Resources.Load<Material>("VillaPremiumAssets/VillaFacadeWood");var metal=Resources.Load<Material>("NeonCity50/Bronze");var template=Resources.Load<Material>("VillaPremiumAssets/VillaFacadeStucco");
  var textile=template!=null ? template.GetTexture("_BaseMap") as Texture2D : null;
  if(wood==null||metal==null||template==null||textile==null)throw new InvalidOperationException("Villa detail materials unavailable");
  string rugPath=Folder+"/LobbyTextile.mat";if(AssetDatabase.LoadAssetAtPath<Material>(rugPath)!=null)throw new InvalidOperationException("Lobby material already exists");
  var rug=new Material(template){name="Lobby woven textile",color=new Color(.72f,.69f,.63f)};if(rug.HasProperty("_BaseMap")){rug.SetTexture("_BaseMap",textile);rug.SetTextureScale("_BaseMap",new Vector2(3f,2f));}if(rug.HasProperty("_Smoothness"))rug.SetFloat("_Smoothness",.13f);AssetDatabase.CreateAsset(rug,rugPath);
  var root=new GameObject("First villa authored living details");
  foreach(float x in new[]{-8.1f,-5.6f})Place(root.transform,"SaCalaFurniture/modern_arm_chair_01/modern_arm_chair_01_1k","Lobby detailed armchair",new Vector3(x,.06f,24.8f),new Vector3(1.05f,1.05f,1.05f),Quaternion.Euler(0,180,0),true);
  Place(root.transform,"SaCalaFurniture/side_table_01/side_table_01_1k","Lobby detailed side table",new Vector3(-6.85f,.06f,24.35f),new Vector3(.6f,.65f,.6f),Quaternion.identity,true);
  Box(root.transform,"Lobby seating woven rug",new Vector3(-6.85f,.038f,24.65f),new Vector3(5.3f,.012f,2.7f),rug,false);
  Box(root.transform,"Lobby seating feature wall",new Vector3(-6.85f,2.55f,26.32f),new Vector3(6.4f,4.45f,.045f),wood,false);
  foreach(float x in new[]{-9.8f,-8.8f,-7.8f,-6.8f,-5.8f,-4.8f,-3.8f})Box(root.transform,"Lobby seating brass inset",new Vector3(x,2.55f,26.28f),new Vector3(.025f,4.30f,.025f),metal,false);
  foreach(float x in new[]{-7f,-1f,5f})
  {
   Place(root.transform,"SaCalaRoomDetails/modern_ceiling_lamp_01/modern_ceiling_lamp_01_1k","Lobby detailed pendant",new Vector3(x,6.1f,20.6f),new Vector3(.72f,.40f,.72f),Quaternion.identity,false);
   Box(root.transform,"Lobby pendant suspension",new Vector3(x,6.75f,20.6f),new Vector3(.025f,.75f,.025f),metal,false);
   Light(root.transform,"Lobby warm pendant light",new Vector3(x,5.9f,20.6f),2f,8f);
  }
  Place(root.transform,"SaCalaRoomDetails/ceramic_vase_01/ceramic_vase_01_1k","Lobby table ceramic",new Vector3(-6.85f,.68f,24.35f),new Vector3(.22f,.32f,.22f),Quaternion.identity,false);
  // The living-room details sit against the walls and above head height; the
  // entrance, kitchen, terrace, stair exit and city-facing windows stay clear.
  Place(root.transform,"VillaPremiumAssets/modern_wooden_cabinet/modern_wooden_cabinet_1k","Living detailed cabinet",new Vector3(-11.05f,7.32f,22.2f),new Vector3(.65f,1.2f,2.1f),Quaternion.Euler(0,90,0),true);
  Place(root.transform,"SaCalaRoomDetails/potted_plant_04/potted_plant_04_1k","Living detailed plant",new Vector3(-10.9f,7.32f,30.6f),new Vector3(.9f,1.75f,.9f),Quaternion.identity,false);
  foreach(float x in new[]{-5f,0f,5f})
  {
   Place(root.transform,"SaCalaRoomDetails/modern_ceiling_lamp_01/modern_ceiling_lamp_01_1k","Living detailed pendant",new Vector3(x,12.02f,19f),new Vector3(.68f,.36f,.68f),Quaternion.identity,false);
   Box(root.transform,"Living pendant suspension",new Vector3(x,12.55f,19f),new Vector3(.025f,.42f,.025f),metal,false);
   Light(root.transform,"Living soft pendant light",new Vector3(x,11.9f,19f),.85f,7f);
  }
  PrefabUtility.SaveAsPrefabAsset(root,Path);UnityEngine.Object.DestroyImmediate(root);AssetDatabase.SaveAssets();AssetDatabase.Refresh();Debug.Log("FIRST VILLA LOBBY PREFAB PASS");
 }
 static void Light(Transform parent,string name,Vector3 p,float intensity,float range){var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.localPosition=p;var l=go.AddComponent<Light>();l.type=LightType.Point;l.color=new Color(1f,.87f,.72f);l.intensity=intensity;l.range=range;}
 static Transform Box(Transform parent,string name,Vector3 p,Vector3 size,Material mat,bool solid){var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;var t=go.transform;t.SetParent(parent,false);t.localPosition=p;t.localScale=size;go.GetComponent<Renderer>().sharedMaterial=mat;if(!solid)UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());return t;}
 static void Place(Transform parent,string path,string name,Vector3 target,Vector3 max,Quaternion rot,bool solid)
 {
  var source=Resources.Load<GameObject>(path);if(source==null)throw new InvalidOperationException("Missing detailed model "+path);
  var go=(GameObject)PrefabUtility.InstantiatePrefab(source,parent);if(go==null)throw new InvalidOperationException("Cannot instantiate "+path);go.name=name;go.transform.localPosition=Vector3.zero;go.transform.localRotation=rot;
  foreach(var collider in go.GetComponentsInChildren<Collider>(true))collider.enabled=false;
  var renderers=go.GetComponentsInChildren<Renderer>(true);if(renderers.Length==0)throw new InvalidOperationException("No renderer "+path);
  Bounds b=LocalBounds(parent,renderers);Vector3 size=b.size;if(size.x<.001f||size.y<.001f||size.z<.001f)throw new InvalidOperationException("Invalid model bounds "+path);
  float factor=Mathf.Min(max.x/size.x,Mathf.Min(max.y/size.y,max.z/size.z));go.transform.localScale*=factor;b=LocalBounds(parent,renderers);
  go.transform.localPosition+=new Vector3(target.x-b.center.x,target.y-b.min.y,target.z-b.center.z);
  if(solid){var hit=new GameObject(name+" collision").transform;hit.SetParent(parent,false);hit.localPosition=target+Vector3.up*(max.y*.5f);hit.gameObject.AddComponent<BoxCollider>().size=max*.88f;}
 }
 static Bounds LocalBounds(Transform root,Renderer[] renderers){bool first=true;Bounds outBounds=new Bounds();foreach(var r in renderers){Bounds b=r.bounds;for(int i=0;i<8;i++){Vector3 p=new Vector3((i&1)==0?b.min.x:b.max.x,(i&2)==0?b.min.y:b.max.y,(i&4)==0?b.min.z:b.max.z);p=root.InverseTransformPoint(p);if(first){outBounds=new Bounds(p,Vector3.zero);first=false;}else outBounds.Encapsulate(p);}}return outBounds;}
}
#endif

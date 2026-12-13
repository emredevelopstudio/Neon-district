#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
public static class NeonVillaTabletAuthoring
{
    public static void Create()
    {
        const string folder="Assets/Resources/VillaVehicleTablet", path=folder+"/VehicleTablet.prefab";
        if(AssetDatabase.LoadAssetAtPath<GameObject>(path)!=null){Debug.Log("TABLET PREFAB EXISTS");return;}
        Directory.CreateDirectory(folder);AssetDatabase.Refresh();
        var shader=Shader.Find("Universal Render Pipeline/Lit");
        var frame=new Material(shader){name="Tablet brushed black",color=new Color(.035f,.045f,.055f)};
        frame.SetFloat("_Metallic",.55f);frame.SetFloat("_Smoothness",.65f);AssetDatabase.CreateAsset(frame,folder+"/Frame.mat");
        var screen=new Material(shader){name="Tablet blue glass",color=new Color(.035f,.12f,.16f)};
        screen.SetFloat("_Smoothness",.85f);screen.EnableKeyword("_EMISSION");screen.SetColor("_EmissionColor",new Color(.015f,.10f,.14f));AssetDatabase.CreateAsset(screen,folder+"/Screen.mat");
        var root=new GameObject("Fahrzeugtablet");root.transform.localPosition=new Vector3(2.5f,VillaInteriorEnvironment.HouseElevation+1.55f,31.65f);
        var body=GameObject.CreatePrimitive(PrimitiveType.Cube);body.name="Tablet frame";body.transform.SetParent(root.transform,false);body.transform.localScale=new Vector3(1.05f,.67f,.09f);body.GetComponent<Renderer>().sharedMaterial=frame;
        var face=GameObject.CreatePrimitive(PrimitiveType.Cube);face.name="Tablet screen";face.transform.SetParent(root.transform,false);face.transform.localPosition=new Vector3(0,0,-.051f);face.transform.localScale=new Vector3(.96f,.58f,.012f);face.GetComponent<Renderer>().sharedMaterial=screen;Object.DestroyImmediate(face.GetComponent<Collider>());
        var text=new GameObject("Fahrzeuge text");text.transform.SetParent(root.transform,false);text.transform.localPosition=new Vector3(0,.025f,-.06f);text.transform.localRotation=Quaternion.identity;
        var tm=text.AddComponent<TextMesh>();tm.text="FAHRZEUGE";tm.anchor=TextAnchor.MiddleCenter;tm.alignment=TextAlignment.Center;tm.characterSize=.02f;tm.fontSize=48;tm.color=new Color(.75f,.96f,1f);
        PrefabUtility.SaveAsPrefabAsset(root,path);Object.DestroyImmediate(root);AssetDatabase.SaveAssets();AssetDatabase.Refresh();Debug.Log("TABLET PREFAB PASS");
    }
}
#endif

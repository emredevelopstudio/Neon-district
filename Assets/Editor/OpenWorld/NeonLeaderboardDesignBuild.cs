#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

// Targeted, repeatable authoring: preserves terminal positions and all furniture.
public static class NeonLeaderboardDesignBuild
{
    const string Folder="Assets/Resources/NeonTimingTablet";
    static Mesh Mesh(string name,float width,float height,float depth,float radius)
    {
        string path=Folder+"/"+name+".asset";var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(existing!=null)return existing;
        const int steps=8;var edge=new List<Vector2>();
        for(int corner=0;corner<4;corner++)
        {
            float angle=corner*90;Vector2 center=new Vector2(corner==0||corner==3?width*.5f-radius:-width*.5f+radius,corner<2?height*.5f-radius:-height*.5f+radius);
            for(int i=0;i<=steps;i++){float a=(angle+i*90f/steps)*Mathf.Deg2Rad;edge.Add(center+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*radius);}
        }
        // Start at the top-right, proceeding counterclockwise around the face.
        var v=new List<Vector3>();var t=new List<int>();int n=edge.Count;
        for(int side=0;side<2;side++)foreach(var p in edge)v.Add(new Vector3(p.x,p.y,(side==0?-1:1)*depth*.5f));
        for(int i=1;i<n-1;i++){t.Add(0);t.Add(i+1);t.Add(i);t.Add(n);t.Add(n+i);t.Add(n+i+1);}
        for(int i=0;i<n;i++){int j=(i+1)%n;t.Add(i);t.Add(j);t.Add(n+i);t.Add(j);t.Add(n+j);t.Add(n+i);}
        var mesh=new Mesh{name=name};mesh.SetVertices(v);mesh.SetTriangles(t,0);mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,path);return mesh;
    }
    static Material Material(string name,Color color,float metal=0,bool unlit=false)
    {
        string path=Folder+"/"+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(m==null){m=new Material(Shader.Find(unlit?"Universal Render Pipeline/Unlit":"Universal Render Pipeline/Lit")){name=name};AssetDatabase.CreateAsset(m,path);}
        m.SetColor("_BaseColor",color);if(m.HasProperty("_Metallic"))m.SetFloat("_Metallic",metal);if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",.42f);EditorUtility.SetDirty(m);return m;
    }
    static Transform Group(Transform parent,string name,Vector3 p)
    {var t=new GameObject(name).transform;t.SetParent(parent,false);t.localPosition=p;return t;}
    static GameObject Shape(Transform parent,string name,Vector3 p,Mesh mesh,Material material)
    {
        var go=Group(parent,name,p).gameObject;go.AddComponent<MeshFilter>().sharedMesh=mesh;var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=material;r.shadowCastingMode=ShadowCastingMode.Off;return go;
    }
    static void Bar(Transform parent,string name,Vector3 p,Vector3 scale,Material m)
    {var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(parent,false);go.transform.localPosition=p;go.transform.localScale=scale;go.GetComponent<Renderer>().sharedMaterial=m;UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());go.GetComponent<Renderer>().shadowCastingMode=ShadowCastingMode.Off;}
    static TextMesh Text(Transform parent,string name,string value,Vector3 p,float size,Color color)
    {
        var text=Group(parent,name,p).gameObject.AddComponent<TextMesh>();text.text=value;text.fontSize=80;text.characterSize=size;text.anchor=TextAnchor.MiddleLeft;text.alignment=TextAlignment.Left;text.color=color;text.GetComponent<Renderer>().shadowCastingMode=ShadowCastingMode.Off;return text;
    }
    [MenuItem("Neon District/Villa/Upgrade leaderboard tablets")]
    public static void Author()
    {
        if(!AssetDatabase.IsValidFolder(Folder))AssetDatabase.CreateFolder("Assets/Resources","NeonTimingTablet");
        var edge=Material("Brushed titanium",new Color(.25f,.30f,.31f),.7f);var graphite=Material("Graphite unibody",new Color(.035f,.055f,.065f),.45f);var glass=Material("Bonded display",new Color(.015f,.042f,.055f),0,true);
        var cyan=Material("Mint display accent",new Color(.25f,.92f,.8f),0,true);var dim=Material("Display rules",new Color(.07f,.16f,.18f),0,true);
        var led=Material("Status diode",new Color(.08f,.55f,.45f),.2f);led.EnableKeyword("_EMISSION");led.SetColor("_EmissionColor",new Color(.05f,.7f,.6f)*.4f);
        var outer=Mesh("Rounded titanium edge",1.32f,.86f,.065f,.065f);var body=Mesh("Rounded graphite body",1.292f,.832f,.066f,.057f);var face=Mesh("Rounded bonded display",1.18f,.71f,.007f,.04f);
        int count=0;
        foreach(string path in new[]{"Assets/Resources/VillaLuxury/FirstVillaLuxury.prefab","Assets/Resources/VillaLuxury/MeditationLuxury.prefab"})
        {
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach(var tablet in root.GetComponentsInChildren<NeonLeaderboardTablet>(true))
                {
                    var parent=tablet.transform;var remove=new HashSet<string>{"Rounded surround","Graphite bezel","Glass screen","Status light","Display typography","Timing device v2"};
                    for(int i=parent.childCount-1;i>=0;i--)if(remove.Contains(parent.GetChild(i).name))UnityEngine.Object.DestroyImmediate(parent.GetChild(i).gameObject);
                    var device=Group(parent,"Timing device v2",Vector3.zero);var view=device.gameObject.AddComponent<NeonLeaderboardDeviceView>();
                    Shape(device,"Titanium edge",Vector3.zero,outer,edge);Shape(device,"Graphite body",new Vector3(0,0,-.006f),body,graphite);Shape(device,"Bonded screen",new Vector3(0,0,-.044f),face,glass);
                    Text(device,"Wordmark","N E O N  /  T I M I N G",new Vector3(-.49f,.26f,-.053f),.0042f,new Color(.35f,.93f,.86f));
                    Text(device,"Screen heading","BESTENLISTEN",new Vector3(-.49f,.145f,-.054f),.008f,new Color(.92f,.97f,.97f));
                    view.scope=Text(device,"Scope","DEINE PERSÖNLICHEN ZEITEN",new Vector3(-.49f,.055f,-.054f),.0037f,new Color(.5f,.65f,.68f));
                    Bar(device,"Header rule",new Vector3(0,-.014f,-.054f),new Vector3(.98f,.005f,.002f),dim);
                    for(int i=0;i<3;i++){float y=-.075f-i*.062f;Bar(device,"Rank marker "+i,new Vector3(-.465f,y,-.055f),new Vector3(.038f,.032f,.002f),i==0?cyan:dim);Bar(device,"Entry line "+i,new Vector3(-.19f,y,-.055f),new Vector3(.42f,.009f,.002f),dim);Bar(device,"Time line "+i,new Vector3(.35f,y,-.055f),new Vector3(.20f,.009f,.002f),i==0?cyan:dim);}
                    view.interaction=Text(device,"Interaction","RUNDEN. REKORDE. PLATZIERUNGEN.",new Vector3(-.49f,-.285f,-.054f),.0035f,new Color(.55f,.71f,.72f));
                    var diode=Shape(device,"Status diode",new Vector3(.54f,.27f,-.054f),Mesh("Rounded status diode",.025f,.009f,.003f,.004f),led);view.indicator=diode.GetComponent<Renderer>();
                    count++;
                }
                PrefabUtility.SaveAsPrefabAsset(root,path);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }
        if(count!=4)throw new InvalidOperationException("Expected four leaderboard devices, found "+count);AssetDatabase.SaveAssets();Debug.Log("LEADERBOARD DESIGN AUTHOR PASS: four editable rounded devices; terminal transforms preserved");
    }
    public static void Build()
    {
        try
        {
            Author();var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{NeonOpenWorldEditor.ScenePath},locationPathName="Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe",target=BuildTarget.StandaloneWindows64,options=BuildOptions.None});
            Directory.CreateDirectory("Projektmaterial/Bestenlisten-Design");File.WriteAllText("Projektmaterial/Bestenlisten-Design/Build.txt",$"{result.summary.result}; errors={result.summary.totalErrors}; warnings={result.summary.totalWarnings}; seconds={result.summary.totalTime.TotalSeconds:F1}");
            if(result.summary.result!=BuildResult.Succeeded||result.summary.totalErrors!=0)throw new InvalidOperationException("Leaderboard UI build failed");Debug.Log("LEADERBOARD DESIGN BUILD PASS");EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
#endif

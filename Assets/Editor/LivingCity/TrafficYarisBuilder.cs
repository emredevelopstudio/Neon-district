#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEngine;

// Prepares the CC BY 2017 Volkswagen Yaris for civilian traffic. The source's
// disconnected wheel geometry was partitioned without changing its triangles.
public static class TrafficYarisBuilder
{
    const string ModelPath="Assets/Art/TrafficVehicles/Sketchfab/yaris_monki.glb";
    const string Output="Assets/Art/TrafficVehicles/Sketchfab/Prepared/yaris_monki";
    static readonly string[] WheelNames={"Wheel_FL","Wheel_FR","Wheel_RL","Wheel_RR"};
    static T Save<T>(T value,string path) where T:UnityEngine.Object
    {
        var old=AssetDatabase.LoadAssetAtPath<T>(path);
        if(old==null){AssetDatabase.CreateAsset(value,path);return value;}
        EditorUtility.CopySerialized(value,old);EditorUtility.SetDirty(old);UnityEngine.Object.DestroyImmediate(value);return old;
    }
    public static void Prepare() => Build();
    public static void Run()
    {
        try{Build();AssetDatabase.SaveAssets();AssetDatabase.Refresh();Debug.Log("YARIS BUILD PASS");EditorApplication.Exit(0);}
        catch(Exception ex){Debug.LogException(ex);EditorApplication.Exit(1);}
    }
    static void Build()
    {
        Directory.CreateDirectory(Output);AssetDatabase.Refresh();
        var model=AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if(model==null)throw new Exception("Yaris source model was not imported");
        var root=new GameObject("traffic_toyota_yaris");
        try
        {
            var wrapper=new GameObject("Orientation");wrapper.transform.SetParent(root.transform,false);
            wrapper.transform.localScale=Vector3.one*1.3f;
            var original=UnityEngine.Object.Instantiate(model,wrapper.transform,false);original.name="Source";
            int meshIndex=0;
            foreach(var filter in original.GetComponentsInChildren<MeshFilter>(true))
            {
                if(filter.sharedMesh==null)continue;
                var mesh=UnityEngine.Object.Instantiate(filter.sharedMesh);var vertices=mesh.vertices;var triangles=mesh.triangles;
                if(triangles.Length==0)throw new Exception("Empty Yaris mesh "+filter.name);
                var bounds=new Bounds(vertices[triangles[0]],Vector3.zero);
                foreach(int index in triangles)bounds.Encapsulate(vertices[index]);
                mesh.bounds=bounds;mesh.name="Yaris compact bounds "+meshIndex;
                filter.sharedMesh=Save(mesh,Output+"/mesh_"+(meshIndex++)+".asset");
            }
            Transform Find(string name)=>original.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==name) ?? throw new Exception("Missing Yaris part "+name);
            if(Find("YarisWheelFL").position.z<Find("YarisWheelRL").position.z)wrapper.transform.localRotation=Quaternion.Euler(0,180,0);
            var raw=new Transform[4];var positions=new Vector3[4];int n=0;
            foreach(var name in new[]{"YarisWheelFL","YarisWheelFR","YarisWheelRL","YarisWheelRR"})
            {
                var part=Find(name);var renderers=part.GetComponentsInChildren<Renderer>(true);
                if(renderers.Length!=1)throw new Exception("Yaris wheel geometry missing: "+part.name);
                var bounds=renderers[0].bounds;foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
                raw[n]=part;positions[n++]=bounds.center;
            }
            var shift=new Vector3(-positions.Average(p=>p.x),-.31f-positions.Average(p=>p.y),-positions.Average(p=>p.z));
            wrapper.transform.position+=shift;
            var wheels=new Transform[4];var centers=new Vector3[4];
            for(int i=0;i<4;i++)
            {
                Vector3 center=positions[i]+shift;int index=(center.z>=0?0:2)+(center.x>=0?1:0);
                if(wheels[index]!=null)throw new Exception("Ambiguous Yaris wheel at "+center);
                wheels[index]=raw[i];centers[index]=center;
            }
            for(int i=0;i<4;i++)
            {
                if(wheels[i]==null)throw new Exception("Missing Yaris wheel pivot");
                var pivot=new GameObject(WheelNames[i]).transform;pivot.SetParent(root.transform,false);pivot.position=centers[i];wheels[i].SetParent(pivot,true);
            }
            var all=root.GetComponentsInChildren<Renderer>(true);if(all.Length==0)throw new Exception("No Yaris renderers");
            var car=all[0].bounds;foreach(var renderer in all)car.Encapsulate(renderer.bounds);
            float wheelbase=(centers[0].z+centers[1].z-centers[2].z-centers[3].z)*.5f;
            if(car.size.z<3.2f||car.size.z>4.9f||car.size.x<1.4f||car.size.x>2.3f||wheelbase<1.9f||wheelbase>3.2f)
                throw new Exception("Invalid Yaris dimensions "+car.size+" wheelbase="+wheelbase);
            var lamps=new List<CityTrafficLampBinding>();
            var shader=Shader.Find("Universal Render Pipeline/Lit");if(shader==null)throw new Exception("URP shader unavailable");
            void Lamp(string name,CityTrafficLampKind kind,Vector3 pos,Vector3 size,Color unlit,Color lit)
            {
                var part=GameObject.CreatePrimitive(PrimitiveType.Cube);part.name=name;part.transform.SetParent(root.transform,false);
                part.transform.localPosition=pos;part.transform.localScale=size;UnityEngine.Object.DestroyImmediate(part.GetComponent<Collider>());
                var off=new Material(shader){name=name+" off",color=unlit};off=Save(off,Output+"/"+name+"-off.asset");
                var on=new Material(shader){name=name+" on",color=lit};on.EnableKeyword("_EMISSION");on.SetColor("_EmissionColor",lit*1.3f);on=Save(on,Output+"/"+name+"-on.asset");
                part.GetComponent<Renderer>().sharedMaterial=off;
                lamps.Add(new CityTrafficLampBinding{RendererPath=name,Kind=kind,OffMaterial=off,OnMaterial=on});
            }
            foreach(int side in new[]{-1,1})
            {
                string suffix=side<0?"L":"R";float x=side*car.size.x*.29f;float y=car.min.y+car.size.y*.48f;
                Lamp("Head"+suffix,CityTrafficLampKind.Headlight,new Vector3(x,y,car.max.z-.24f),new Vector3(.24f,.08f,.018f),new Color(.55f,.55f,.52f),new Color(1,.92f,.8f));
                Lamp("Brake"+suffix,CityTrafficLampKind.Brake,new Vector3(x,y,car.min.z+.16f),new Vector3(.22f,.08f,.018f),new Color(.30f,.02f,.01f),new Color(1,.03f,.02f));
                Lamp("Indicator"+suffix,side<0?CityTrafficLampKind.IndicatorLeft:CityTrafficLampKind.IndicatorRight,new Vector3(side*car.size.x*.36f,y,car.max.z-.24f),new Vector3(.10f,.07f,.018f),new Color(.28f,.11f,.01f),new Color(1,.35f,.02f));
            }
            var prefab=PrefabUtility.SaveAsPrefabAsset(root,Output+"/traffic_toyota_yaris.prefab");
            var spec=ScriptableObject.CreateInstance<CityTrafficVehicleSpec>();spec.Id="traffic_toyota_yaris";spec.DisplayName="Toyota Yaris 2007";spec.Prefab=prefab;spec.Size=car.size;spec.Wheelbase=wheelbase;spec.Mass=1200;spec.WheelRadius=.30f;spec.WheelPositions=centers;spec.WheelPaths=WheelNames;spec.PaintVariants=Array.Empty<Material>();spec.Lamps=lamps.ToArray();
            Save(spec,"Assets/Resources/TrafficVehicles/traffic_toyota_yaris.asset");
            Debug.Log("YARIS BUILT dimensions="+car.size+" wheelbase="+wheelbase+" wheels=4 lamps="+lamps.Count);
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
}
#endif



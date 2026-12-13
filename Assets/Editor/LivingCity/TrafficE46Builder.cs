#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEngine;

// Staged independently until the shared Unity test window is free.
public static class TrafficE46Builder
{
    const string ModelPath="Assets/Art/TrafficVehicles/Sketchfab/e46_roh3d.glb";
    const string Output="Assets/Art/TrafficVehicles/Sketchfab/Prepared/e46_roh3d";
    static readonly string[] Wheels={"Wheel_FL","Wheel_FR","Wheel_RL","Wheel_RR"};

    static T Save<T>(T value,string path) where T:UnityEngine.Object
    {
        var existing=AssetDatabase.LoadAssetAtPath<T>(path);
        if(existing==null){AssetDatabase.CreateAsset(value,path);return value;}
        EditorUtility.CopySerialized(value,existing);EditorUtility.SetDirty(existing);UnityEngine.Object.DestroyImmediate(value);return existing;
    }

    public static void Prepare() => Build();
    public static void Run()
    {
        try { Build(); AssetDatabase.SaveAssets(); AssetDatabase.Refresh(); Debug.Log("E46 BUILD PASS"); EditorApplication.Exit(0); }
        catch(Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    static void Build()
    {
        Directory.CreateDirectory(Output);AssetDatabase.Refresh();
        var model=AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if(model==null)throw new Exception("E46 source model was not imported");
        var root=new GameObject("traffic_bmw_e46");
        try
        {
            var wrapper=new GameObject("Orientation");wrapper.transform.SetParent(root.transform,false);wrapper.transform.localScale=Vector3.one*.01f;
            var original=UnityEngine.Object.Instantiate(model,wrapper.transform,false);original.name="Source";
            int i=0;
            // Each source part shares the original vertex buffer. Set bounds
            // from referenced triangles so wheel pivots use actual geometry.
            foreach(var filter in original.GetComponentsInChildren<MeshFilter>(true))
            {
                var old=filter.sharedMesh;if(old==null)continue;
                var mesh=UnityEngine.Object.Instantiate(old);var vertices=mesh.vertices;var triangles=mesh.triangles;
                if(triangles.Length==0)throw new Exception("Empty E46 mesh "+filter.name);
                var bounds=new Bounds(vertices[triangles[0]],Vector3.zero);
                foreach(var index in triangles)bounds.Encapsulate(vertices[index]);
                mesh.bounds=bounds;mesh.name="E46 compact bounds "+i;
                filter.sharedMesh=Save(mesh,Output+"/mesh_"+(i++)+".asset");
            }
            Transform Find(string name)=>original.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==name) ?? throw new Exception("E46 part missing: "+name);
            // The downloaded model points along the opposite longitudinal
            // direction in some importers. Normalize its actual headlights to +Z.
            var front=Find("E46HeadL").GetComponentInChildren<Renderer>(true);
            var rear=Find("E46BrakeL").GetComponentInChildren<Renderer>(true);
            if(front==null||rear==null)throw new Exception("E46 front/rear lamps missing");
            if(front.bounds.center.z<rear.bounds.center.z)wrapper.transform.localRotation=Quaternion.Euler(0,180,0);
            var wheelRoots=new Transform[4];var centers=new Vector3[4];
            foreach(var name in new[]{"E46WheelFL","E46WheelFR","E46WheelRL","E46WheelRR"})
            {
                var wheel=Find(name);var renderers=wheel.GetComponentsInChildren<Renderer>(true);if(renderers.Length==0)throw new Exception("No wheel renderers: "+name);
                var bounds=renderers[0].bounds;foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
                Vector3 centre=bounds.center;int index=(centre.z>=0?0:2)+(centre.x>=0?1:0);
                if(wheelRoots[index]!=null)throw new Exception("Ambiguous E46 wheels at "+centre);
                wheelRoots[index]=wheel;centers[index]=centre;
            }
            if(wheelRoots.Any(x=>x==null))throw new Exception("Missing E46 wheel");
            var shift=new Vector3(-centers.Average(x=>x.x),-.31f-centers.Average(x=>x.y),-centers.Average(x=>x.z));wrapper.transform.position+=shift;
            for(i=0;i<4;i++)
            {
                centers[i]+=shift;var pivot=new GameObject(Wheels[i]).transform;pivot.SetParent(root.transform,false);pivot.position=centers[i];wheelRoots[i].SetParent(pivot,true);
            }
            var lamps=new List<CityTrafficLampBinding>();
            void Bind(string name,CityTrafficLampKind kind,Color color)
            {
                var renderer=Find(name).GetComponentInChildren<Renderer>(true);if(renderer==null)throw new Exception("No lamp renderer: "+name);
                var off=renderer.sharedMaterial;if(off==null)throw new Exception("No lamp material: "+name);
                var on=new Material(Shader.Find("Universal Render Pipeline/Lit"));on.name=name+" illuminated";on.SetColor("_BaseColor",color);on.SetFloat("_Smoothness",.6f);on.EnableKeyword("_EMISSION");on.SetColor("_EmissionColor",color*1.3f);
                on=Save(on,Output+"/"+name+".asset");
                lamps.Add(new CityTrafficLampBinding{RendererPath=AnimationUtility.CalculateTransformPath(renderer.transform,root.transform),Kind=kind,OffMaterial=off,OnMaterial=on});
            }
            foreach(var side in new[]{"L","R"})
            {
                Bind("E46Head"+side,CityTrafficLampKind.Headlight,new Color(1,.92f,.8f));
                Bind("E46Brake"+side,CityTrafficLampKind.Brake,new Color(1,.04f,.02f));
                var indicator=Find("E46Indicator"+side).GetComponentInChildren<Renderer>(true);
                if(indicator==null)throw new Exception("No E46 indicator "+side);
                Bind("E46Indicator"+side,indicator.bounds.center.x<0?CityTrafficLampKind.IndicatorLeft:CityTrafficLampKind.IndicatorRight,new Color(1,.35f,.02f));
            }
            var all=root.GetComponentsInChildren<Renderer>(true);if(all.Length==0)throw new Exception("No E46 renderers");var carBounds=all[0].bounds;foreach(var renderer in all)carBounds.Encapsulate(renderer.bounds);
            float wheelbase=(centers[0].z+centers[1].z-centers[2].z-centers[3].z)*.5f;
            if(carBounds.size.z<3.5f||carBounds.size.z>5.2f||carBounds.size.x<1.4f||carBounds.size.x>2.3f||wheelbase<2f||wheelbase>3.2f)throw new Exception("Invalid E46 dimensions "+carBounds.size+", wheelbase="+wheelbase);
            var prefab=PrefabUtility.SaveAsPrefabAsset(root,Output+"/traffic_bmw_e46.prefab");
            var spec=ScriptableObject.CreateInstance<CityTrafficVehicleSpec>();spec.Id="traffic_bmw_e46";spec.DisplayName="BMW 3er E46";spec.Prefab=prefab;spec.Size=carBounds.size;spec.Wheelbase=wheelbase;spec.Mass=1450f;spec.WheelRadius=.32f;spec.WheelPositions=centers;spec.WheelPaths=Wheels;spec.PaintVariants=Array.Empty<Material>();spec.Lamps=lamps.ToArray();
            Save(spec,"Assets/Resources/TrafficVehicles/traffic_bmw_e46.asset");
            Debug.Log("E46 BUILT dimensions="+carBounds.size+" wheelbase="+wheelbase+" wheels="+wheelRoots.Length+" lamps="+lamps.Count);
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
}
#endif

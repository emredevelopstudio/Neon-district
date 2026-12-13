#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEngine;

// Prepares only the separately licensed traffic assets. No garage/player asset is loaded.
public static class CityTrafficAssetBuilder
{
    private const string Source="Assets/Art/TrafficVehicles";
    private const string Prepared=Source+"/Prepared";
    private const string ResourcesPath="Assets/Resources/TrafficVehicles";
    private static readonly string[] Ids={"hatchback","sedan","wagon","suv"};
    private static readonly string[] Names={"District Hatchback","District Sedan","District Estate","District SUV"};
    private static readonly float[] Masses={1350,1450,1550,1750};
    private static readonly string[] Families={"Hatchback","Sedan","Wagon","SUV"};
    private static readonly string[] Diffuses={"HatchbackYellow","SedanYellow","WagonBlue","SUVBlack"};
    private static readonly string[] WheelFamilies={"wheel_B","Wheel_A","Wheel_A","wheel_E"};
    private static readonly Dictionary<string,Material> WheelMaterials=new Dictionary<string,Material>();
    private enum Lens { Static, White, Red, Amber }
    [Serializable] private sealed class PreparationReport { public string unityVersion,createdUtc,notes;public VehicleReport[] vehicles; }
    [Serializable] private sealed class VehicleReport
    {
        public string id,prefabPath,specPath,error;
        public Vector3 size,bodyCenter,footpoint;
        public Vector3[] wheelPositions;
        public float radius,wheelbase,mass,sourceYawCorrection,redOpticsMeanZ,paintMaskCoverage;
        public int inputTriangles,preparedTriangles,bodyTriangles,lampTriangles,paintVariantCount,lampBindingCount;
        public string[] lampKinds;
    }
    private sealed class NormalizedSource { public GameObject Root;public MeshRenderer Body;public List<MeshRenderer> Wheels;public int OpticsSlot;public float Yaw; }
    private sealed class LampGroup { public string Name;public CityTrafficLampKind Kind;public readonly List<int> Triangles=new List<int>(); }

    public static void Prepare()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Traffic asset preparation requires batch mode.");
        Directory.CreateDirectory(Prepared+"/Meshes");Directory.CreateDirectory(Prepared+"/Textures");Directory.CreateDirectory(Prepared+"/Materials");Directory.CreateDirectory(Prepared+"/Prefabs");Directory.CreateDirectory(ResourcesPath);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);WheelMaterials.Clear();
        var report=new PreparationReport{unityVersion=Application.unityVersion,createdUtc=DateTime.UtcNow.ToString("o"),
            notes="Four licensed traffic-only models. Source geometry retained in metres; source light removed. +Z front polarity established from red lens UVs. Four actual renderer-bounds wheel centres. Native optics triangles partitioned without adding lamp geometry. Opaque reflective glazing. Masked paint recolour preserves shading/neutral trim. Full source mesh throughout visibility; no distance disappearance or substitute toy LOD.",vehicles=new VehicleReport[4]};
        int failures=0;
        for(int i=0;i<Ids.Length;i++)
        {
            try{report.vehicles[i]=PrepareVehicle(i);}
            catch(Exception error){failures++;report.vehicles[i]=new VehicleReport{id=Ids[i],error=error.ToString()};Debug.LogError("TRAFFIC PREPARATION FAIL "+Ids[i]+": "+error);}
        }
        // CPU readability is needed only during baking; shipped source textures return to compressed GPU assets.
        foreach(string texturePath in Directory.GetFiles(Source+"/Textures"))
            if(texturePath.EndsWith(".png",StringComparison.OrdinalIgnoreCase)||texturePath.EndsWith(".jpg",StringComparison.OrdinalIgnoreCase))
            {
                var textureImporter=AssetImporter.GetAtPath(texturePath) as TextureImporter;
                if(textureImporter!=null&&(textureImporter.isReadable||textureImporter.textureCompression!=TextureImporterCompression.CompressedHQ))
                {textureImporter.isReadable=false;textureImporter.textureCompression=TextureImporterCompression.CompressedHQ;textureImporter.SaveAndReimport();}
            }
        AssetDatabase.SaveAssets();
        string reportDirectory=Path.GetFullPath("Projektmaterial/LivingCity/TrafficAssets");Directory.CreateDirectory(reportDirectory);
        string output=Path.Combine(reportDirectory,"model-preparation.json");File.WriteAllText(output,JsonUtility.ToJson(report,true));
        if(failures>0)throw new InvalidOperationException("Traffic preparation failed for "+failures+" models. Report: "+output);
        Debug.Log("TRAFFIC PREPARATION PASS: four canonical traffic prefabs and four resource specs; "+output);
    }
    private static VehicleReport PrepareVehicle(int index)
    {
        string id=Ids[index],family=Families[index],directory=Prepared+"/Materials/"+id;
        Directory.CreateDirectory(directory);AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var source=LoadSource(id);GameObject canonical=null;
        try
        {
            Texture2D lensTexture=LoadTexture("lights.jpg",true,true);
            Normalize(source,lensTexture);
            Bounds full=AllBounds(source.Root.GetComponentsInChildren<Renderer>(true));
            Bounds body=RendererBounds(source.Body);
            if(full.size.z<3||full.size.z>6||full.size.x<1.4f||full.size.x>2.6f)throw new InvalidOperationException("Unexpected source dimensions: "+full.size);
            canonical=new GameObject("traffic_"+id);
            var report=new VehicleReport{id=id,size=full.size,bodyCenter=body.center,footpoint=new Vector3(0,full.min.y,0),mass=Masses[index],sourceYawCorrection=source.Yaw};
            Texture2D baseMap=LoadTexture(Diffuses[index]+".png",true,true);
            Texture2D metal=LoadTexture(family+"_Metallic.png",false,true),gloss=LoadTexture(family+"_Glossiness.png",false,true);
            Texture2D metallicSmoothness=CombineMetallicSmoothness(metal,gloss,id+"_MetallicSmoothness");
            Material[] paints=CreatePaints(index,baseMap,metallicSmoothness,directory,out float coverage);report.paintMaskCoverage=coverage;report.paintVariantCount=paints.Length;
            var glass=Lit("Traffic opaque reflective glazing",new Color(.055f,.080f,.095f),null,null,.12f,.90f);
            glass=SaveAsset(glass,Prepared+"/Materials/Traffic_Glass.mat");
            var opticsOff=LensMaterial("Traffic optics unlit",lensTexture,Color.black,0f,.82f);
            opticsOff=SaveAsset(opticsOff,Prepared+"/Materials/Traffic_Optics_Off.mat");
            Material wheel=WheelMaterial(WheelFamilies[index]);
            var wheelPositions=new Vector3[4];var ordered=OrderWheels(source.Wheels);float radius=0;
            string[] wheelNames={"Wheel_FL","Wheel_FR","Wheel_RL","Wheel_RR"};
            for(int i=0;i<4;i++)
            {
                var renderer=ordered[i];Bounds bounds=RendererBounds(renderer);wheelPositions[i]=bounds.center;
                radius+=(bounds.size.y+bounds.size.z)*.25f;
                var pivot=new GameObject(wheelNames[i]).transform;pivot.SetParent(canonical.transform,false);pivot.localPosition=bounds.center;pivot.localRotation=Quaternion.identity;
                var meshObject=new GameObject(renderer.name);meshObject.transform.SetParent(pivot,false);
                meshObject.transform.position=renderer.transform.position;meshObject.transform.rotation=renderer.transform.rotation;meshObject.transform.localScale=renderer.transform.lossyScale;
                meshObject.AddComponent<MeshFilter>().sharedMesh=renderer.GetComponent<MeshFilter>().sharedMesh;
                var copy=meshObject.AddComponent<MeshRenderer>();var sourceMaterials=renderer.sharedMaterials;var mapped=new Material[sourceMaterials.Length];
                for(int slot=0;slot<mapped.Length;slot++)mapped[slot]=sourceMaterials[slot]!=null&&sourceMaterials[slot].name.IndexOf("Body",StringComparison.OrdinalIgnoreCase)>=0?paints[0]:wheel;
                copy.sharedMaterials=mapped;
            }
            radius/=4;
            var input=source.Body.GetComponent<MeshFilter>().sharedMesh;var inputTriangles=new List<int>();
            for(int i=0;i<input.subMeshCount;i++)inputTriangles.AddRange(input.GetTriangles(i));
            report.inputTriangles=inputTriangles.Count/3;foreach(var w in source.Wheels)report.inputTriangles+=TriangleCount(w.GetComponent<MeshFilter>().sharedMesh);
            var staticOptics=new List<int>();var groups=CreateLampGroups();
            int[] optical=input.GetTriangles(source.OpticsSlot);Vector3[] vertices=input.vertices;Vector2[] uv=input.uv;Matrix4x4 matrix=source.Body.localToWorldMatrix;
            float redSum=0,redWeight=0;
            for(int i=0;i<optical.Length;i+=3)
            {
                int a=optical[i],b=optical[i+1],c=optical[i+2];
                Vector3 p=(matrix.MultiplyPoint3x4(vertices[a])+matrix.MultiplyPoint3x4(vertices[b])+matrix.MultiplyPoint3x4(vertices[c]))/3;
                Lens color=ClassifyLens((uv[a]+uv[b]+uv[c])/3,lensTexture);
                LampGroup group=null;
                if(color==Lens.Red){group=groups[1];float area=TriangleArea(matrix,vertices,a,b,c);redSum+=p.z*area;redWeight+=area;}
                else if(color==Lens.Amber)group=p.x<0?groups[3]:groups[4];
                else if(color==Lens.White)group=p.z>0?groups[0]:groups[2];
                var target=group==null?staticOptics:group.Triangles;target.Add(a);target.Add(b);target.Add(c);
            }
            report.redOpticsMeanZ=redWeight>0?redSum/redWeight:0;
            if(redWeight<=0||report.redOpticsMeanZ>-.25f)throw new InvalidOperationException("Red optics did not establish a rear-facing canonical model: "+report.redOpticsMeanZ);
            var bodyGroups=new List<int[]>{input.GetTriangles(0),input.GetTriangles(1),staticOptics.ToArray()};
            // These four source models have exactly Body / Glass / Optics slots, checked rather than guessed.
            if(source.OpticsSlot!=2||input.subMeshCount!=3)throw new InvalidOperationException("Body material layout changed; refusing ambiguous remap.");
            Mesh bodyMesh=SaveAsset(ExtractMesh(input,matrix,bodyGroups.ToArray(),id+" canonical body"),Prepared+"/Meshes/"+id+"_Body.asset");
            var bodyObject=new GameObject("Body");bodyObject.transform.SetParent(canonical.transform,false);bodyObject.AddComponent<MeshFilter>().sharedMesh=bodyMesh;
            bodyObject.AddComponent<MeshRenderer>().sharedMaterials=new[]{paints[0],glass,opticsOff};report.bodyTriangles=TriangleCount(bodyMesh);
            var lampRoot=new GameObject("Lamps").transform;lampRoot.SetParent(canonical.transform,false);
            var bindings=new List<CityTrafficLampBinding>();var kinds=new List<string>();
            foreach(var group in groups)
            {
                if(group.Triangles.Count==0)continue;
                Mesh mesh=SaveAsset(ExtractMesh(input,matrix,new[]{group.Triangles.ToArray()},id+" "+group.Name),Prepared+"/Meshes/"+id+"_"+group.Name+".asset");
                var part=new GameObject(group.Name);part.transform.SetParent(lampRoot,false);part.AddComponent<MeshFilter>().sharedMesh=mesh;
                Color emission=group.Kind==CityTrafficLampKind.Brake?new Color(1,.08f,.03f):group.Kind==CityTrafficLampKind.IndicatorLeft||group.Kind==CityTrafficLampKind.IndicatorRight?new Color(1,.52f,.05f):new Color(1,.95f,.84f);
                float power=group.Kind==CityTrafficLampKind.Brake?4f:group.Kind==CityTrafficLampKind.Headlight?2.6f:3.5f;
                Material off=group.Kind==CityTrafficLampKind.Brake?SaveAsset(LensMaterial(group.Name+" dim tail",lensTexture,emission,.25f,.85f),directory+"/"+group.Name+"_Off.mat"):opticsOff;
                Material on=SaveAsset(LensMaterial(group.Name+" lit",lensTexture,emission,power,.95f),directory+"/"+group.Name+"_On.mat");
                part.AddComponent<MeshRenderer>().sharedMaterial=off;
                bindings.Add(new CityTrafficLampBinding{RendererPath="Lamps/"+group.Name,Kind=group.Kind,OffMaterial=off,OnMaterial=on});
                kinds.Add(group.Kind+": "+group.Triangles.Count/3+" native triangles");report.lampTriangles+=group.Triangles.Count/3;
            }
            if(groups[0].Triangles.Count==0||groups[1].Triangles.Count==0||groups[3].Triangles.Count==0||groups[4].Triangles.Count==0)
                throw new InvalidOperationException("Native head/brake/left/right lamp partition incomplete.");
            if(groups[2].Triangles.Count==0)Debug.LogWarning("TRAFFIC PREPARATION: "+id+" has no distinct white rear reverse-lens triangles; no geometry invented.");
            report.wheelPositions=wheelPositions;report.radius=radius;report.wheelbase=((wheelPositions[0].z+wheelPositions[1].z)-(wheelPositions[2].z+wheelPositions[3].z))*.5f;
            report.lampBindingCount=bindings.Count;report.lampKinds=kinds.ToArray();
            if(radius<.25f||radius>.5f||report.wheelbase<2||report.wheelbase>3.5f)throw new InvalidOperationException("Implausible actual wheel metadata.");
            foreach(var r in canonical.GetComponentsInChildren<Renderer>())report.preparedTriangles+=TriangleCount(r.GetComponent<MeshFilter>().sharedMesh);
            if(report.preparedTriangles!=report.inputTriangles)throw new InvalidOperationException("Preparation changed source triangle coverage: "+report.preparedTriangles+" / "+report.inputTriangles);
            if(canonical.GetComponentsInChildren<Collider>(true).Length!=0||canonical.GetComponentsInChildren<Light>(true).Length!=0||canonical.GetComponentsInChildren<Rigidbody>(true).Length!=0)
                throw new InvalidOperationException("Prepared visual must contain no physics or imported scene lights.");
            report.prefabPath=Prepared+"/Prefabs/traffic_"+id+".prefab";
            GameObject prefab=PrefabUtility.SaveAsPrefabAsset(canonical,report.prefabPath);
            if(prefab==null)throw new IOException("Could not save canonical prefab.");
            var spec=ScriptableObject.CreateInstance<CityTrafficVehicleSpec>();spec.Id="traffic_"+id;spec.DisplayName=Names[index];spec.Prefab=prefab;
            spec.Size=full.size;spec.Mass=Masses[index];spec.WheelRadius=radius;spec.Wheelbase=report.wheelbase;spec.WheelPositions=wheelPositions;spec.WheelPaths=wheelNames;
            spec.BodyRendererPath="Body";spec.PaintMaterialSlot=0;spec.PaintVariants=paints;spec.Lamps=bindings.ToArray();spec.EngineLoop=null;
            report.specPath=ResourcesPath+"/traffic_"+id+".asset";SaveAsset(spec,report.specPath);
            Debug.Log("TRAFFIC PREPARED: "+id+" size="+full.size+" wheels="+wheelPositions.Length+" radius="+radius.ToString("F3")+" lamps="+bindings.Count+" triangles="+report.preparedTriangles+" paints="+paints.Length);
            return report;
        }
        finally{if(canonical!=null)UnityEngine.Object.DestroyImmediate(canonical);if(source.Root!=null)UnityEngine.Object.DestroyImmediate(source.Root);}
    }
    private static NormalizedSource LoadSource(string id)
    {
        string path=Source+"/Models/"+id+".fbx";var importer=AssetImporter.GetAtPath(path) as ModelImporter;
        if(importer==null)throw new FileNotFoundException("Missing traffic model importer",path);
        bool changed=!importer.isReadable||importer.importLights||importer.importCameras;
        if(changed){importer.isReadable=true;importer.importLights=false;importer.importCameras=false;importer.SaveAndReimport();}
        var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(asset==null)throw new InvalidOperationException("Traffic FBX is unavailable: "+path);
        var result=new NormalizedSource{Root=UnityEngine.Object.Instantiate(asset),Wheels=new List<MeshRenderer>()};
        result.Root.hideFlags=HideFlags.HideAndDontSave;result.Root.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
        foreach(var r in result.Root.GetComponentsInChildren<MeshRenderer>(true))
        {
            if(r.name.IndexOf("Body",StringComparison.OrdinalIgnoreCase)>=0)result.Body=r;
            else if(r.name.IndexOf("Wheel",StringComparison.OrdinalIgnoreCase)>=0)result.Wheels.Add(r);
        }
        if(result.Body==null||result.Wheels.Count!=4){UnityEngine.Object.DestroyImmediate(result.Root);throw new InvalidOperationException("Expected one body and four wheel renderers: "+id);}
        result.OpticsSlot=-1;var materials=result.Body.sharedMaterials;
        for(int i=0;i<materials.Length;i++)if(materials[i]!=null&&materials[i].name.IndexOf("Optics",StringComparison.OrdinalIgnoreCase)>=0)result.OpticsSlot=i;
        if(result.OpticsSlot<0){UnityEngine.Object.DestroyImmediate(result.Root);throw new InvalidOperationException("Optics submesh absent: "+id);}
        return result;
    }
    private static void Normalize(NormalizedSource source,Texture2D atlas)
    {
        float yaw=-source.Body.transform.eulerAngles.y;source.Root.transform.rotation=Quaternion.Euler(0,yaw,0);
        var mesh=source.Body.GetComponent<MeshFilter>().sharedMesh;var vertices=mesh.vertices;var uv=mesh.uv;var triangles=mesh.GetTriangles(source.OpticsSlot);
        float sum=0,weight=0;Matrix4x4 matrix=source.Body.localToWorldMatrix;
        for(int i=0;i<triangles.Length;i+=3)
        {
            int a=triangles[i],b=triangles[i+1],c=triangles[i+2];if(ClassifyLens((uv[a]+uv[b]+uv[c])/3,atlas)!=Lens.Red)continue;
            float area=TriangleArea(matrix,vertices,a,b,c);sum+=(matrix.MultiplyPoint3x4(vertices[a]).z+matrix.MultiplyPoint3x4(vertices[b]).z+matrix.MultiplyPoint3x4(vertices[c]).z)/3*area;weight+=area;
        }
        Bounds body=RendererBounds(source.Body);if(weight<=0||Mathf.Abs(sum/weight-body.center.z)<body.size.z*.12f)throw new InvalidOperationException("Optics UVs do not unambiguously identify rear polarity.");
        if(sum/weight>body.center.z)yaw+=180f;
        source.Root.transform.rotation=Quaternion.Euler(0,yaw,0);source.Yaw=Mathf.Repeat(yaw+180,360)-180;
        body=RendererBounds(source.Body);Bounds all=AllBounds(source.Root.GetComponentsInChildren<Renderer>(true));
        source.Root.transform.position+=new Vector3(-body.center.x,-.65f-all.min.y,-body.center.z);
    }
    private static MeshRenderer[] OrderWheels(List<MeshRenderer> wheels)
    {
        var ordered=new MeshRenderer[4];
        var sorted=new List<MeshRenderer>(wheels);sorted.Sort((a,b)=>RendererBounds(b).center.z.CompareTo(RendererBounds(a).center.z));
        for(int axle=0;axle<2;axle++)
        {
            var a=sorted[axle*2];var b=sorted[axle*2+1];if(RendererBounds(a).center.x>RendererBounds(b).center.x){var swap=a;a=b;b=swap;}
            ordered[axle*2]=a;ordered[axle*2+1]=b;
        }
        return ordered;
    }
    private static List<LampGroup> CreateLampGroups()=>new List<LampGroup>
    {
        new LampGroup{Name="Front_Headlights",Kind=CityTrafficLampKind.Headlight},new LampGroup{Name="Rear_Brake",Kind=CityTrafficLampKind.Brake},
        new LampGroup{Name="Rear_Reverse",Kind=CityTrafficLampKind.Reverse},new LampGroup{Name="Left_Indicators",Kind=CityTrafficLampKind.IndicatorLeft},new LampGroup{Name="Right_Indicators",Kind=CityTrafficLampKind.IndicatorRight}
    };
    private static Lens ClassifyLens(Vector2 uv,Texture2D atlas)
    {
        float u=Mathf.Repeat(uv.x,1),v=Mathf.Repeat(uv.y,1);
        // Native shared lamp atlas: coloured rectangle/circle regions, in bottom-origin UV coordinates.
        if(u>.63f&&v>.65f&&v<.85f||u>.79f&&v>.85f||u>.35f&&u<.56f&&v<.22f)return Lens.Red;
        if(u>.63f&&v>.45f&&v<.65f||u>.60f&&u<.79f&&v>.85f||u>.56f&&u<.78f&&v<.22f)return Lens.Amber;
        Color c=atlas.GetPixelBilinear(u,v);Color.RGBToHSV(c,out float h,out float s,out float value);
        if(value>.08f&&s>.3f&&(h<.055f||h>.95f))return Lens.Red;
        if(value>.10f&&s>.3f&&h>=.055f&&h<.19f)return Lens.Amber;
        return value>.025f?Lens.White:Lens.Static;
    }
    private static float TriangleArea(Matrix4x4 m,Vector3[] v,int a,int b,int c)=>Mathf.Max(.0000001f,Vector3.Cross(m.MultiplyPoint3x4(v[b])-m.MultiplyPoint3x4(v[a]),m.MultiplyPoint3x4(v[c])-m.MultiplyPoint3x4(v[a])).magnitude*.5f);
    private static Mesh ExtractMesh(Mesh source,Matrix4x4 matrix,int[][] groups,string name)
    {
        var positions=source.vertices;var normals=source.normals;var uv=source.uv;var tangents=source.tangents;
        var outputPositions=new List<Vector3>();var outputNormals=new List<Vector3>();var outputUV=new List<Vector2>();var outputTangents=new List<Vector4>();
        var remap=new Dictionary<int,int>();var output=new List<int[]>();Matrix4x4 normalMatrix=matrix.inverse.transpose;
        foreach(var group in groups)
        {
            var indices=new int[group.Length];for(int i=0;i<group.Length;i++)
            {
                int old=group[i];if(!remap.TryGetValue(old,out int next))
                {
                    next=outputPositions.Count;remap.Add(old,next);outputPositions.Add(matrix.MultiplyPoint3x4(positions[old]));
                    if(normals.Length==positions.Length)outputNormals.Add(normalMatrix.MultiplyVector(normals[old]).normalized);
                    outputUV.Add(uv.Length==positions.Length?uv[old]:Vector2.zero);
                    if(tangents.Length==positions.Length){Vector3 t=matrix.MultiplyVector(new Vector3(tangents[old].x,tangents[old].y,tangents[old].z)).normalized;outputTangents.Add(new Vector4(t.x,t.y,t.z,tangents[old].w));}
                }
                indices[i]=next;
            }
            output.Add(indices);
        }
        var mesh=new Mesh{name=name};mesh.SetVertices(outputPositions);mesh.SetUVs(0,outputUV);if(outputNormals.Count==outputPositions.Count)mesh.SetNormals(outputNormals);
        if(outputTangents.Count==outputPositions.Count)mesh.SetTangents(outputTangents);mesh.subMeshCount=output.Count;
        for(int i=0;i<output.Count;i++)mesh.SetTriangles(output[i],i,false);mesh.RecalculateBounds();if(outputNormals.Count!=outputPositions.Count)mesh.RecalculateNormals();
        return mesh;
    }
    private static Material[] CreatePaints(int index,Texture2D source,Texture2D metalSmooth,string directory,out float coverage)
    {
        int count=index==3?1:3;var result=new Material[count];Color[] pixels=source.GetPixels();float sum=0;
        for(int variant=0;variant<count;variant++)
        {
            Texture2D diffuse=source;
            if(variant>0)
            {
                var colors=new Color[pixels.Length];for(int i=0;i<colors.Length;i++)
                {
                    Color.RGBToHSV(pixels[i],out float h,out float s,out float v);float reference=index==2?.60f:.145f,tolerance=index==2?.13f:.085f;
                    float distance=Mathf.Abs(Mathf.DeltaAngle(h*360,reference*360))/360;
                    float hueMask=1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(tolerance*.65f,tolerance,distance));
                    float mask=hueMask*Mathf.InverseLerp(.22f,.55f,s)*Mathf.InverseLerp(.04f,.16f,v);
                    float targetHue=variant==1?.59f:index==2?.98f:.59f,targetSaturation=variant==1?.035f:.58f,valueScale=variant==1?.78f:.65f;
                    Color target=Color.HSVToRGB(targetHue,targetSaturation,v*valueScale);target.a=pixels[i].a;colors[i]=Color.Lerp(pixels[i],target,mask);if(variant==1)sum+=mask;
                }
                diffuse=SaveTexture(colors,source.width,source.height,Ids[index]+"_Paint"+variant,true);
            }
            var material=Lit("Traffic "+Ids[index]+" paint "+variant,Color.white,diffuse,metalSmooth,1,1);
            result[variant]=SaveAsset(material,directory+"/Paint"+variant+".mat");
        }
        coverage=count>1?sum/pixels.Length:0;return result;
    }
    private static Material WheelMaterial(string family)
    {
        if(WheelMaterials.TryGetValue(family,out var cached))return cached;
        var diffuse=LoadTexture(family+"_Diffuse.png",true,true);var metallic=LoadTexture(family+"_Metallic.png",false,true);var gloss=LoadTexture(family+"_Glossiness.png",false,true);
        var packed=CombineMetallicSmoothness(metallic,gloss,family+"_MetallicSmoothness");
        var material=SaveAsset(Lit("Traffic "+family,Color.white,diffuse,packed,1,1),Prepared+"/Materials/"+family+".mat");WheelMaterials.Add(family,material);return material;
    }
    private static Texture2D CombineMetallicSmoothness(Texture2D metallic,Texture2D gloss,string name)
    {
        int width=Mathf.Max(metallic.width,gloss.width),height=Mathf.Max(metallic.height,gloss.height);
        var metalPixels=metallic.GetPixels32();var glossPixels=gloss.GetPixels32();var pixels=new Color32[width*height];
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)
        {
            int mx=Mathf.Min(metallic.width-1,x*metallic.width/width),my=Mathf.Min(metallic.height-1,y*metallic.height/height);
            int gx=Mathf.Min(gloss.width-1,x*gloss.width/width),gy=Mathf.Min(gloss.height-1,y*gloss.height/height);
            pixels[y*width+x]=new Color32(metalPixels[my*metallic.width+mx].r,0,0,glossPixels[gy*gloss.width+gx].r);
        }
        string path=Prepared+"/Textures/"+name+".png";var texture=new Texture2D(width,height,TextureFormat.RGBA32,false,true);
        try{texture.SetPixels32(pixels);texture.Apply();File.WriteAllBytes(path,texture.EncodeToPNG());}finally{UnityEngine.Object.DestroyImmediate(texture);}
        AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);ConfigureTexture(path,false,false);return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
    private static Texture2D LoadTexture(string name,bool srgb,bool readable)
    {
        string path=Source+"/Textures/"+name;if(!File.Exists(path))throw new FileNotFoundException("Expected traffic texture missing",path);
        AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);ConfigureTexture(path,srgb,readable);
        var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(path);if(texture==null)throw new InvalidOperationException("Texture did not import: "+path);return texture;
    }
    private static Texture2D SaveTexture(Color[] pixels,int width,int height,string name,bool srgb)
    {
        string path=Prepared+"/Textures/"+name+".png";var texture=new Texture2D(width,height,TextureFormat.RGBA32,false,!srgb);
        try{texture.SetPixels(pixels);texture.Apply();File.WriteAllBytes(path,texture.EncodeToPNG());}finally{UnityEngine.Object.DestroyImmediate(texture);}
        AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);ConfigureTexture(path,srgb,false);return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
    private static void ConfigureTexture(string path,bool srgb,bool readable)
    {
        var importer=AssetImporter.GetAtPath(path) as TextureImporter;if(importer==null)throw new InvalidOperationException("TextureImporter missing: "+path);
        var compression=readable?TextureImporterCompression.Uncompressed:TextureImporterCompression.CompressedHQ;
        bool changed=importer.sRGBTexture!=srgb||importer.isReadable!=readable||!importer.mipmapEnabled||importer.alphaIsTransparency||importer.textureCompression!=compression;
        if(changed){importer.sRGBTexture=srgb;importer.isReadable=readable;importer.mipmapEnabled=true;importer.alphaIsTransparency=false;importer.textureCompression=compression;importer.anisoLevel=4;importer.filterMode=FilterMode.Trilinear;importer.SaveAndReimport();}
    }
    private static Material Lit(string name,Color color,Texture2D diffuse,Texture2D metalSmooth,float metallic,float smoothness)
    {
        Shader shader=Shader.Find("Universal Render Pipeline/Lit");if(shader==null)throw new InvalidOperationException("URP Lit shader missing.");
        var material=new Material(shader){name=name};material.SetColor("_BaseColor",color);if(diffuse!=null)material.SetTexture("_BaseMap",diffuse);
        material.SetFloat("_Metallic",metallic);material.SetFloat("_Smoothness",smoothness);material.SetFloat("_Surface",0);material.SetFloat("_Cull",2);material.SetFloat("_AlphaClip",0);
        if(metalSmooth!=null){material.SetTexture("_MetallicGlossMap",metalSmooth);material.EnableKeyword("_METALLICSPECGLOSSMAP");material.SetFloat("_SmoothnessTextureChannel",0);}
        return material;
    }
    private static Material LensMaterial(string name,Texture2D atlas,Color emission,float power,float baseBrightness)
    {
        var material=Lit(name,Color.white*baseBrightness,atlas,null,.12f,.82f);
        if(power>0){material.EnableKeyword("_EMISSION");material.SetTexture("_EmissionMap",atlas);material.SetColor("_EmissionColor",emission*power);}
        return material;
    }
    private static T SaveAsset<T>(T value,string path) where T:UnityEngine.Object
    {
        var existing=AssetDatabase.LoadAssetAtPath<T>(path);
        if(existing==null){AssetDatabase.CreateAsset(value,path);return value;}
        EditorUtility.CopySerialized(value,existing);EditorUtility.SetDirty(existing);UnityEngine.Object.DestroyImmediate(value);return existing;
    }
    private static int TriangleCount(Mesh mesh){int count=0;for(int i=0;i<mesh.subMeshCount;i++)if(mesh.GetTopology(i)==MeshTopology.Triangles)count+=(int)mesh.GetIndexCount(i)/3;return count;}
    private static Bounds RendererBounds(Renderer renderer)
    {
        var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;Bounds local=mesh.bounds;var world=new Bounds(renderer.localToWorldMatrix.MultiplyPoint3x4(local.center),Vector3.zero);
        for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)for(int z=-1;z<=1;z+=2)world.Encapsulate(renderer.localToWorldMatrix.MultiplyPoint3x4(local.center+Vector3.Scale(local.extents,new Vector3(x,y,z))));return world;
    }
    private static Bounds AllBounds(Renderer[] renderers){if(renderers.Length==0)throw new InvalidOperationException("No vehicle renderers.");Bounds b=RendererBounds(renderers[0]);for(int i=1;i<renderers.Length;i++)b.Encapsulate(RendererBounds(renderers[i]));return b;}
}
#endif

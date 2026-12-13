#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Read-only model inspection after normal import. Batch entry point:
// -batchmode -quit -executeMethod CityTrafficAssetPreparation.Inspect
public static class CityTrafficAssetPreparation
{
    private const string Root="Assets/Art/TrafficVehicles";
    private static readonly string[] ModelNames={"hatchback","sedan","wagon","suv"};
    [Serializable] private sealed class Report
    {
        public string unityVersion,createdUtc,assetRoot,notes;
        public ModelReport[] models;
    }
    [Serializable] private sealed class ModelReport
    {
        public string id,assetPath,error,importerDescription,rootName,dominantLengthAxis,yawNote;
        public float importGlobalScale,suggestedYawDegrees;
        public int rendererCount,transformCount,wheelCandidateCount,steeringCandidateCount,lampCandidateCount;
        public long meshVertices,meshTriangles;
        public BoundsReport worldBounds;
        public TransformReport[] transforms;
        public RendererReport[] renderers;
        public CandidateReport[] wheelCandidates,steeringCandidates,lampCandidates;
    }
    [Serializable] private sealed class BoundsReport
    {
        public Vector3 center,size,min,max;
        public BoundsReport(Bounds b){center=b.center;size=b.size;min=b.min;max=b.max;}
    }
    [Serializable] private sealed class TransformReport
    {
        public string path,indexedPath,name,parentPath;
        public Vector3 localPosition,localEulerAngles,localScale,worldPosition,worldEulerAngles,worldScale,forward,right,up;
        public Quaternion localRotation,worldRotation;
        public int childCount;
    }
    [Serializable] private sealed class RendererReport
    {
        public string path,indexedPath,rendererType,meshName;
        public int meshVertices,subMeshCount;
        public long meshIndices,meshTriangles;
        public BoundsReport worldBounds,meshLocalBounds;
        public string[] submeshMaterialNames;
        public SubmeshReport[] submeshes;
        public MaterialReport[] materials;
    }
    [Serializable] private sealed class SubmeshReport
    {
        public int index,materialSlot;
        public long indexCount,triangles;
        public string topology,materialName;
    }
    [Serializable] private sealed class MaterialReport
    {
        public string name,assetPath,shader;
        public int slot;
        public Color baseColor;
        public float metallic,smoothness;
        public TextureReport[] textures;
    }
    [Serializable] private sealed class TextureReport
    {
        public string property,name,assetPath;
        public int width,height;
    }
    [Serializable] private sealed class CandidateReport
    {
        public string path,indexedPath,name,reason;
        public BoundsReport worldBounds;
        public Vector3 worldPosition,localPosition,worldScale;
        public Quaternion localRotation,worldRotation;
    }

    public static void Prepare() { CityTrafficAssetBuilder.Prepare(); }

    public static void Inspect()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Traffic-asset inspection requires batch mode.");
        var report=new Report
        {
            unityVersion=Application.unityVersion,createdUtc=DateTime.UtcNow.ToString("o"),assetRoot=Root,
            notes="Imported FBX hierarchy at its authored root pose; temporary instance only, no scene/prefab/material/import-setting edits. Bounds are transformed mesh/local renderer bounds. Yaw suggestion aligns the longest horizontal axis only; forward polarity and wheel rolling axes require visual confirmation. Candidate lists are name/material heuristics, not certified rig mappings.",
            models=new ModelReport[ModelNames.Length]
        };
        int failed=0;
        for(int i=0;i<ModelNames.Length;i++)
        {
            string id=ModelNames[i],path=Root+"/Models/"+id+".fbx";
            try{report.models[i]=InspectModel(id,path);}
            catch(Exception error){failed++;report.models[i]=new ModelReport{id=id,assetPath=path,error=error.ToString()};Debug.LogError("TRAFFIC ASSET INSPECTION: "+id+": "+error.Message);}
        }
        string directory=Path.GetFullPath("Projektmaterial/LivingCity/TrafficAssets");Directory.CreateDirectory(directory);
        string output=Path.Combine(directory,"model-inspection.json");File.WriteAllText(output,JsonUtility.ToJson(report,true));
        if(failed!=0)throw new InvalidOperationException("Traffic inspection failed for "+failed+" model(s); partial report: "+output);
        Debug.Log("TRAFFIC ASSET INSPECTION PASS: four imported models, hierarchy/meshes/materials/wheel candidates recorded; "+output+"; inspection only, no rig or forward-direction certification");
    }

    private static ModelReport InspectModel(string id,string path)
    {
        if(!File.Exists(path))throw new FileNotFoundException("Expected traffic FBX is missing",path);
        AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
        var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if(asset==null)throw new InvalidOperationException("FBX did not import as a GameObject: "+path);
        GameObject instance=null;
        try
        {
            instance=UnityEngine.Object.Instantiate(asset);instance.name=asset.name;
            instance.hideFlags=HideFlags.HideAndDontSave;
            foreach(var component in instance.GetComponentsInChildren<MonoBehaviour>(true))if(component!=null)component.enabled=false;
            var importer=AssetImporter.GetAtPath(path) as ModelImporter;
            var result=new ModelReport{id=id,assetPath=path,rootName=instance.name,importGlobalScale=importer==null?1f:importer.globalScale,
                importerDescription=importer==null?"No ModelImporter":"ModelImporter; globalScale recorded, all import settings preserved",
                yawNote="Heuristic only: dominant horizontal bounds axis mapped to +Z. The required 0/180-degree front polarity and each wheel local rotation axis remain unverified."};
            var transforms=instance.GetComponentsInChildren<Transform>(true);var transformReports=new List<TransformReport>(transforms.Length);
            var wheelCandidates=new List<CandidateReport>();var steeringCandidates=new List<CandidateReport>();var lampCandidates=new List<CandidateReport>();
            foreach(var t in transforms)
            {
                transformReports.Add(new TransformReport
                {
                    path=PathOf(instance.transform,t,false),indexedPath=PathOf(instance.transform,t,true),name=t.name,parentPath=t==instance.transform?"":PathOf(instance.transform,t.parent,false),
                    localPosition=t.localPosition,localRotation=t.localRotation,localEulerAngles=t.localEulerAngles,localScale=t.localScale,
                    worldPosition=t.position,worldRotation=t.rotation,worldEulerAngles=t.eulerAngles,worldScale=t.lossyScale,forward=t.forward,right=t.right,up=t.up,childCount=t.childCount
                });
                string name=t.name.ToLowerInvariant();
                if(name.Contains("steer"))steeringCandidates.Add(Candidate(instance.transform,t,"transform name contains steer"));
                else if(name.Contains("wheel")||name.Contains("tyre")||name.Contains("tire")||name.Contains("rim"))wheelCandidates.Add(Candidate(instance.transform,t,"transform name contains wheel/tyre/tire/rim"));
                if(IsLampName(name))lampCandidates.Add(Candidate(instance.transform,t,"transform name indicates a possible light"));
            }
            var renderers=instance.GetComponentsInChildren<Renderer>(true);var rendererReports=new List<RendererReport>(renderers.Length);
            bool hasBounds=false;Bounds total=new Bounds(instance.transform.position,Vector3.zero);
            foreach(var renderer in renderers)
            {
                Mesh mesh=MeshOf(renderer);Bounds local=mesh!=null?mesh.bounds:renderer.localBounds;
                if(renderer is SkinnedMeshRenderer skin)local=skin.localBounds;
                Bounds world=TransformBounds(renderer.localToWorldMatrix,local);
                if(!hasBounds){total=world;hasBounds=true;}else total.Encapsulate(world);
                var sourceMaterials=renderer.sharedMaterials;var materials=new MaterialReport[sourceMaterials.Length];var materialNames=new string[sourceMaterials.Length];
                bool lampMaterial=false;
                for(int i=0;i<sourceMaterials.Length;i++)
                {
                    materials[i]=InspectMaterial(sourceMaterials[i],i);materialNames[i]=sourceMaterials[i]==null?"<null>":sourceMaterials[i].name;
                    if(sourceMaterials[i]!=null&&IsLampName(sourceMaterials[i].name.ToLowerInvariant()))lampMaterial=true;
                }
                var item=new RendererReport{path=PathOf(instance.transform,renderer.transform,false),indexedPath=PathOf(instance.transform,renderer.transform,true),rendererType=renderer.GetType().Name,
                    meshName=mesh==null?"":mesh.name,meshVertices=mesh==null?0:mesh.vertexCount,subMeshCount=mesh==null?0:mesh.subMeshCount,
                    worldBounds=new BoundsReport(world),meshLocalBounds=new BoundsReport(local),submeshMaterialNames=materialNames,materials=materials};
                var submeshes=new List<SubmeshReport>();
                if(mesh!=null)for(int i=0;i<mesh.subMeshCount;i++)
                {
                    long count=mesh.GetIndexCount(i);bool triangles=mesh.GetTopology(i)==MeshTopology.Triangles;
                    long triangleCount=triangles?count/3:0;item.meshIndices+=count;item.meshTriangles+=triangleCount;
                    submeshes.Add(new SubmeshReport{index=i,materialSlot=i,indexCount=count,triangles=triangleCount,topology=mesh.GetTopology(i).ToString(),materialName=i<materialNames.Length?materialNames[i]:"<missing material slot>"});
                }
                item.submeshes=submeshes.ToArray();rendererReports.Add(item);result.meshVertices+=item.meshVertices;result.meshTriangles+=item.meshTriangles;
                if(lampMaterial&&!IsLampName(renderer.name.ToLowerInvariant()))lampCandidates.Add(Candidate(instance.transform,renderer.transform,"one or more submesh material names indicate a possible light"));
            }
            if(!hasBounds||renderers.Length==0)throw new InvalidOperationException("Imported model has no renderer bounds: "+path);
            result.rendererCount=renderers.Length;result.transformCount=transforms.Length;result.worldBounds=new BoundsReport(total);
            result.dominantLengthAxis=total.size.x>total.size.z?"X":"Z";result.suggestedYawDegrees=total.size.x>total.size.z?90f:0f;
            result.transforms=transformReports.ToArray();result.renderers=rendererReports.ToArray();
            result.wheelCandidates=wheelCandidates.ToArray();result.steeringCandidates=steeringCandidates.ToArray();result.lampCandidates=lampCandidates.ToArray();
            result.wheelCandidateCount=result.wheelCandidates.Length;result.steeringCandidateCount=result.steeringCandidates.Length;result.lampCandidateCount=result.lampCandidates.Length;
            Debug.Log("TRAFFIC ASSET INSPECTED: "+id+" renderers="+result.rendererCount+" vertices="+result.meshVertices+" triangles="+result.meshTriangles+" size="+total.size+" wheel-name candidates="+result.wheelCandidateCount);
            return result;
        }
        finally{if(instance!=null)UnityEngine.Object.DestroyImmediate(instance);}
    }
    private static MaterialReport InspectMaterial(Material material,int slot)
    {
        var report=new MaterialReport{slot=slot,name=material==null?"<null>":material.name,textures=new TextureReport[0]};
        if(material==null)return report;
        report.assetPath=AssetDatabase.GetAssetPath(material);report.shader=material.shader==null?"<missing>":material.shader.name;
        report.baseColor=material.HasProperty("_BaseColor")?material.GetColor("_BaseColor"):material.HasProperty("_Color")?material.GetColor("_Color"):Color.white;
        report.metallic=material.HasProperty("_Metallic")?material.GetFloat("_Metallic"):0;
        report.smoothness=material.HasProperty("_Smoothness")?material.GetFloat("_Smoothness"):material.HasProperty("_Glossiness")?material.GetFloat("_Glossiness"):0;
        var textures=new List<TextureReport>();
        foreach(string name in material.GetTexturePropertyNames())
        {
            Texture texture=material.GetTexture(name);if(texture==null)continue;
            textures.Add(new TextureReport{property=name,name=texture.name,assetPath=AssetDatabase.GetAssetPath(texture),width=texture.width,height=texture.height});
        }
        report.textures=textures.ToArray();return report;
    }
    private static CandidateReport Candidate(Transform root,Transform t,string reason)
    {
        bool first=true;Bounds bounds=new Bounds(t.position,Vector3.zero);
        foreach(var renderer in t.GetComponentsInChildren<Renderer>(true))
        {
            var mesh=MeshOf(renderer);Bounds local=renderer is SkinnedMeshRenderer skin?skin.localBounds:mesh!=null?mesh.bounds:renderer.localBounds;
            Bounds world=TransformBounds(renderer.localToWorldMatrix,local);if(first){bounds=world;first=false;}else bounds.Encapsulate(world);
        }
        return new CandidateReport{path=PathOf(root,t,false),indexedPath=PathOf(root,t,true),name=t.name,reason=reason,worldBounds=new BoundsReport(bounds),worldPosition=t.position,
            localPosition=t.localPosition,localRotation=t.localRotation,worldRotation=t.rotation,worldScale=t.lossyScale};
    }
    private static bool IsLampName(string name)=>name.Contains("light")||name.Contains("lamp")||name.Contains("brake")||name.Contains("indicator")||name.Contains("blink")||name.Contains("taillight")||name.Contains("headlight");
    private static Mesh MeshOf(Renderer renderer)
    {
        if(renderer is SkinnedMeshRenderer skin)return skin.sharedMesh;
        var filter=renderer.GetComponent<MeshFilter>();return filter==null?null:filter.sharedMesh;
    }
    private static Bounds TransformBounds(Matrix4x4 matrix,Bounds local)
    {
        var world=new Bounds(matrix.MultiplyPoint3x4(local.center),Vector3.zero);
        for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)for(int z=-1;z<=1;z+=2)
            world.Encapsulate(matrix.MultiplyPoint3x4(local.center+Vector3.Scale(local.extents,new Vector3(x,y,z))));
        return world;
    }
    private static string PathOf(Transform root,Transform t,bool indexed)
    {
        if(t==root)return "";var parts=new List<string>();
        for(var node=t;node!=null&&node!=root;node=node.parent)parts.Add(indexed?node.name+"["+node.GetSiblingIndex()+"]":node.name);
        parts.Reverse();return string.Join("/",parts.ToArray());
    }
}
#endif

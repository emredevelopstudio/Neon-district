using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Authored materials/rules remain editable. Only visual mesh UVs are adapted;
// no collision, layout, ownership, world quality setting or save is changed.
public sealed class NeonVillaSurfaceRefresh : MonoBehaviour
{
    [Serializable] public sealed class Rule
    {
        public string objectName,sourceMaterial;public bool prefix,meterUV=true;public Material material;
        public bool Matches(Renderer renderer,Material source)
        {
            if(!string.IsNullOrEmpty(objectName) && !(prefix?renderer.name.StartsWith(objectName,StringComparison.Ordinal):renderer.name==objectName))return false;
            return string.IsNullOrEmpty(sourceMaterial) || source!=null && source.name.Replace(" (Instance)","")==sourceMaterial;
        }
    }
    public bool includeFirstExterior;
    public Rule[] rules=Array.Empty<Rule>();
    public int AppliedSurfaceCount{get;private set;}
    public int MeterMeshCount{get;private set;}
    readonly List<Mesh> meshes=new List<Mesh>();
    Light[] lights;ReflectionProbe[] probes;float nextUpdate;bool[] captured;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Subscribe(){SceneManager.sceneLoaded-=Install;SceneManager.sceneLoaded+=Install;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Initial(){Install(SceneManager.GetActiveScene(),LoadSceneMode.Single);}
    static void Install(Scene scene,LoadSceneMode mode)
    {
        if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity" ||
            Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-villa-surface-before")>=0)return;
        if(FindFirstObjectByType<NeonVillaSurfaceInstallation>()!=null || FindFirstObjectByType<NeonVillaSurfaceRefresh>()!=null)return;
        new GameObject("Villa surface installation").AddComponent<NeonVillaSurfaceInstallation>();
    }
    void Start()
    {
        var root=transform.parent;if(root==null)return;Apply(root);
        if(includeFirstExterior){var exterior=FindFirstObjectByType<NeonVillaExterior>();if(exterior!=null)Apply(exterior.transform);}
        foreach(var light in root.GetComponentsInChildren<Light>())
            if(light.name=="Living warm ceiling light"){light.intensity=Mathf.Min(light.intensity,1.1f);light.range=Mathf.Min(light.range,7f);}
        lights=GetComponentsInChildren<Light>();probes=GetComponentsInChildren<ReflectionProbe>();captured=new bool[probes.Length];
        foreach(var probe in probes){probe.resolution=NeonGraphicsPresentation.ResolveAuthoredProbeResolution(probe,QualitySettings.GetQualityLevel()>=4?256:128);probe.mode=ReflectionProbeMode.Realtime;probe.refreshMode=ReflectionProbeRefreshMode.ViaScripting;}
        // Refresh the existing nearest room/garage probe after replacement.
        var view=Camera.main;if(view!=null)foreach(var probe in root.GetComponentsInChildren<ReflectionProbe>())
            if(!probe.transform.IsChildOf(transform) && probe.bounds.Contains(view.transform.position))NeonReflectionCaptureTelemetry.Request(probe,NeonReflectionCaptureTelemetry.Owner.VillaSurface);
        Debug.Log("VILLA SURFACE FINISH READY: "+name+"; material slots="+AppliedSurfaceCount+"; metre UV meshes="+MeterMeshCount);
    }
    void Apply(Transform root)
    {
        foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if(!renderer.enabled || renderer is ParticleSystemRenderer || renderer is TrailRenderer)continue;
            var materials=renderer.sharedMaterials;bool changed=false,meter=false;
            for(int slot=0;slot<materials.Length;slot++)foreach(var rule in rules)
            {
                if(rule.material==null || !rule.Matches(renderer,materials[slot]))continue;
                materials[slot]=rule.material;changed=true;meter|=rule.meterUV;AppliedSurfaceCount++;break;
            }
            if(!changed)continue;renderer.sharedMaterials=materials;
            if(meter)MetreUV(renderer,root);
        }
    }
    void MetreUV(Renderer renderer,Transform root)
    {
        var filter=renderer.GetComponent<MeshFilter>();var source=filter!=null?filter.sharedMesh:null;
        // Unity primitive boxes have stretched 0..1 face UVs. Imported models
        // keep their own authored topology, textures and UVs.
        if(source==null || !source.isReadable)return;
        if(source.name!="Cube" || source.vertexCount!=24)
        {
            if(source.uv.Length==source.vertexCount && source.tangents.Length!=source.vertexCount)
            {var tangentMesh=Instantiate(source);tangentMesh.name="Villa normal-map tangents - "+renderer.name;tangentMesh.RecalculateTangents();filter.sharedMesh=tangentMesh;meshes.Add(tangentMesh);}
            return;
        }
        var mesh=Instantiate(source);mesh.name="Villa metre UV - "+renderer.name;
        var vertices=source.vertices;var normals=source.normals;var uv=new Vector2[vertices.Length];
        for(int i=0;i<vertices.Length;i++)
        {
            Vector3 p=root.InverseTransformPoint(renderer.transform.TransformPoint(vertices[i]));
            Vector3 n=root.InverseTransformDirection(renderer.transform.TransformDirection(normals[i]));
            n=new Vector3(Mathf.Abs(n.x),Mathf.Abs(n.y),Mathf.Abs(n.z));
            uv[i]=n.y>n.x && n.y>n.z?new Vector2(p.x,p.z):n.x>n.z?new Vector2(p.z,p.y):new Vector2(p.x,p.y);
        }
        mesh.uv=uv;mesh.RecalculateTangents();filter.sharedMesh=mesh;meshes.Add(mesh);MeterMeshCount++;
    }
    void Update()
    {
        if(lights==null || Time.unscaledTime<nextUpdate)return;nextUpdate=Time.unscaledTime+.7f;
        var camera=Camera.main;if(camera==null)return;Vector3 observer=camera.transform.position;
        foreach(var light in lights)light.enabled=(light.transform.position-observer).sqrMagnitude<35f*35f;
        for(int i=0;i<probes.Length;i++)
        {
            bool inside=probes[i].bounds.Contains(observer);
            if(inside && !captured[i])NeonReflectionCaptureTelemetry.Request(probes[i],NeonReflectionCaptureTelemetry.Owner.VillaSurface);captured[i]=inside;
        }
    }
    void OnDestroy(){foreach(var mesh in meshes)if(mesh!=null)Destroy(mesh);}
}
public sealed class NeonVillaSurfaceInstallation:MonoBehaviour
{
    IEnumerator Start()
    {
        // Earlier room decorators own their saved geometry and run first.
        for(int i=0;i<16;i++)yield return null;
        var first=FindFirstObjectByType<VillaInteriorEnvironment>();var second=FindFirstObjectByType<NeonMeditationVilla>();
        Attach(first!=null?first.transform:null,"FirstSurfaceRefresh");Attach(second!=null?second.transform:null,"SecondSurfaceRefresh");Destroy(gameObject);
    }
    static void Attach(Transform parent,string name)
    {
        if(parent==null || parent.Find(name)!=null)return;var prefab=Resources.Load<GameObject>("VillaSurfaceRefresh/"+name);
        if(prefab!=null){var go=Instantiate(prefab,parent,false);go.name=name;}
    }
}

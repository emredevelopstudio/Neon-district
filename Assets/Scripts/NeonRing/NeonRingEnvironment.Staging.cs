using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>The editor's complete build and runtime's frame-by-frame build share one ordered pipeline.</summary>
public sealed partial class NeonRingEnvironment
{
    private bool building;
    private bool ConstructionActive => this != null && !disposed && circuit != null;

    public void Build(NeonRingCircuit owner)
    {
        IEnumerator steps=BuildPipeline(owner,false);
        try{while(steps.MoveNext()){} }
        finally{if(steps is IDisposable disposable)disposable.Dispose();}
    }
    public IEnumerator BuildStaged(NeonRingCircuit owner) => BuildPipeline(owner,true);

    private IEnumerable<object> ForwardStages(IEnumerator steps)
    {
        try
        {
            while(ConstructionActive && steps.MoveNext())yield return null;
        }
        finally{if(steps is IDisposable disposable)disposable.Dispose();}
    }
    private IEnumerator BuildPipeline(NeonRingCircuit owner,bool asynchronous)
    {
        if(Built || building || owner==null || disposed)yield break;
        building=true;circuit=owner;
        try
        {
            concrete=ResourceMaterial("StoneCool",new Color(.52f,.54f,.53f));
            yield return null;if(!ConstructionActive)yield break;
            steel=ResourceMaterial("MetalDark",new Color(.40f,.44f,.46f));
            SetColor(steel,new Color(.46f,.50f,.52f));SetFloat(steel,"_Metallic",.75f);SetFloat(steel,"_Smoothness",.34f);
            yield return null;if(!ConstructionActive)yield break;
            dark=ResourceMaterial("MetalDark",new Color(.06f,.09f,.11f));
            glass=ResourceMaterial("GlassSlate",new Color(.13f,.22f,.25f));
            yield return null;if(!ConstructionActive)yield break;
            white=Solid("Ring ceramic white",new Color(.86f,.86f,.81f),.16f);
            red=Solid("Ring vermilion",new Color(.61f,.055f,.035f),.20f);
            blue=Solid("Ring grandstand blue",new Color(.035f,.16f,.26f),.25f);
            green=Solid("Ring runoff green",new Color(.15f,.34f,.28f),.10f);
            yield return null;if(!ConstructionActive)yield break;
            gravel=ResourceMaterial("Soil",new Color(.48f,.42f,.30f));SetColor(gravel,new Color(.64f,.56f,.41f));
            // Shared ground keeps both the PBR sward and the actual collidable
            // grassy embankments eligible for the world's meadow instances.
            // Do not recolour or add the shared material to this owner's list.
            grass=NeonLandscapeSurface.Ground;
            if(grass==null){grass=ResourceMaterial("Grass",new Color(.27f,.37f,.19f));SetColor(grass,new Color(.74f,.82f,.60f));}
            yield return null;if(!ConstructionActive)yield break;
            lamp=Solid("Ring lamp diffuser",new Color(.85f,.87f,.76f),.3f);SetFloat(lamp,"_Metallic",0f);
            if(lamp.HasProperty("_EmissionColor")){lamp.EnableKeyword("_EMISSION");lamp.SetColor("_EmissionColor",new Color(.32f,.34f,.28f));}
            fence=MakeFenceMaterial();
            yield return null;if(!ConstructionActive)yield break;

            foreach(object step in ForwardStages(BuildLocalLandscapeDressingStages()))yield return null;
            if(!ConstructionActive)yield break;
            foreach(object step in ForwardStages(BuildVergeAndApronStages()))yield return null;
            if(!ConstructionActive)yield break;
            BuildBridgeArchitecture();yield return null;if(!ConstructionActive)yield break;
            foreach(object step in ForwardStages(BuildSafetyStages()))yield return null;
            if(!ConstructionActive)yield break;
            BuildEntranceArchitecture();yield return null;if(!ConstructionActive)yield break;
            BuildPitComplex();yield return null;if(!ConstructionActive)yield break;
            BuildGrandstand(190f,-39f,80f,8);yield return null;if(!ConstructionActive)yield break;
            BuildGrandstand(650f,-39f,52f,6);yield return null;if(!ConstructionActive)yield break;
            BuildStartAndBrakingSigns();yield return null;if(!ConstructionActive)yield break;
            foreach(object step in ForwardStages(BuildForestStages(asynchronous)))yield return null;
            if(!ConstructionActive)yield break;
            RenderPipelineManager.beginCameraRendering+=RenderForest;
            Built=true;
            Debug.Log($"NEON RING ENVIRONMENT architecture={ArchitectureSections} safetySections={SafetySections} realTrees={TreeCount} instancedTrees={InstancedTreeCount} renderers={GetComponentsInChildren<Renderer>(true).Length}");
        }
        finally{building=false;}
    }
}

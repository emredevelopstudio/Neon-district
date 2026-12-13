using System;
using System.Collections.Generic;
using UnityEngine;

// Called once for each newly constructed native building, before optional
// static batching. No renderer.material, object-origin seed or per-frame scan.
public static class NeonMapFacadeTreatment
{
    public static bool AuditBypass;
    public static bool DiagnosticBaseline {get;private set;}
    public static int BoundRenderers {get;private set;}
    public static int SharedMaterialCount=>bank!=null?bank.bindings.Length:0;
    static NeonMapFacadeBank bank;
    static readonly Dictionary<Material,Material> replacements=new Dictionary<Material,Material>();
    static readonly List<Renderer> renderers=new List<Renderer>(64);
    static readonly List<Material> materials=new List<Material>(16);
    public static NeonMapFacadeBank ActiveBank=>Load();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        bank=null;replacements.Clear();renderers.Clear();materials.Clear();BoundRenderers=0;AuditBypass=false;
        DiagnosticBaseline=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-facade-baseline")>=0;
    }
    static NeonMapFacadeBank Load()
    {
        if(AuditBypass||!NeonMapRebuildMode.Enabled||DiagnosticBaseline&&NeonSaveSystem.IsDiagnosticRun)return null;
        if(bank!=null)return bank;
        var candidate=Resources.Load<NeonMapFacadeBank>(NeonMapFacadeBank.ResourcePath);
        if(candidate==null||!candidate.reviewed)throw new InvalidOperationException("Reviewed native facade treatment bank missing; explicit offline facade bake required");
        if(candidate.format!=NeonMapFacadeBank.CurrentFormat||string.IsNullOrEmpty(candidate.policyHash)||candidate.mapSha256!=NeonMapUrbanLayout.Shared.MapSha256||candidate.buildingSha256!=NeonMapUrbanLayout.Shared.BuildingSha256||candidate.sourceBankSha256!=NeonMapUrbanLayout.Shared.ExternalBankSha256)
            throw new InvalidOperationException("Facade bank is stale for the existing native building geometry");
        Bind(candidate);return bank;
    }
    static void Bind(NeonMapFacadeBank candidate)
    {
        replacements.Clear();
        foreach(var entry in candidate.bindings)
        {
            if(entry.source==null||entry.replacement==null||entry.replacement.shader==null||!entry.replacement.shader.isSupported||replacements.ContainsKey(entry.source))
                throw new InvalidOperationException("Invalid or duplicate shared facade material entry");
            replacements.Add(entry.source,entry.replacement);
        }
        bank=candidate;
    }
#if UNITY_EDITOR
    // Exercises precisely the production Apply method on offline source
    // fixtures, while avoiding a dependency on an already published bank.
    public static void AuditApply(Transform root,NeonMapFacadeBank candidate)
    {
        var previous=bank;bool bypass=AuditBypass;
        try{Bind(candidate);AuditBypass=false;Apply(root);}
        finally{bank=null;replacements.Clear();if(previous!=null)Bind(previous);AuditBypass=bypass;}
    }
#endif
    public static void Apply(Transform buildingRoot)
    {
        if(buildingRoot==null)throw new ArgumentNullException(nameof(buildingRoot));var palette=Load();if(palette==null)return;
        renderers.Clear();buildingRoot.GetComponentsInChildren(true,renderers);
        foreach(var renderer in renderers)
        {
            materials.Clear();renderer.GetSharedMaterials(materials);bool changed=false;
            for(int i=0;i<materials.Count;i++)
            {
                var original=materials[i];if(original==null)continue;
                if(replacements.TryGetValue(original,out var replacement)){materials[i]=replacement;changed=true;}
                // This existing far-window material is generated once by the
                // legacy builder, rather than being a persistent source asset.
                else if(original.shader!=null&&original.shader.name=="NeonDistrict/City/Facade windows"&&palette.distantWindowMaterial!=null)
                {materials[i]=palette.distantWindowMaterial;changed=true;}
            }
            if(changed){renderer.SetSharedMaterials(materials);BoundRenderers++;}
        }
        materials.Clear();renderers.Clear();
    }
}

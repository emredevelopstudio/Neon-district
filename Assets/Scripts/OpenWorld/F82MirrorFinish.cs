using UnityEngine;

// Only the two verified mirror panes. The source Chrome material is also used
// on unrelated trim, so its shared asset must never be edited globally.
public sealed class F82MirrorFinish : MonoBehaviour
{
    Material mirror;
    public int PaneCount{get;private set;}
    public void Configure(Transform model)
    {
        // The glossy candidate looked too dark outside local geometry probes.
        // Keep the established pane in normal play until its reflection feed
        // passes visual acceptance. The experiment remains reproducible.
        if(!NeonWorldQualityPackage.Enabled || System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-neon-f82-mirror-candidate")<0)return;
        foreach(var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            if(renderer.name!="Mesh.087" && renderer.name!="Mesh.088")continue;
            var original=renderer.sharedMaterial;
            if(original==null || original.name!="Chrome")continue;
            if(mirror==null)
            {
                mirror=new Material(original){name="F82 polished exterior mirror panes"};
                mirror.SetColor("baseColorFactor",new Color(.78f,.80f,.82f,1));
                mirror.SetFloat("metallicFactor",1);
                // glTF omitted roughness: its default of one produced a matte
                // grey pane. Existing environment probes provide reflections.
                mirror.SetFloat("roughnessFactor",.045f);
            }
            renderer.sharedMaterial=mirror;
            PaneCount++;
        }
        if(PaneCount!=2)Debug.LogWarning("F82 MIRROR FINISH: expected two verified panes, found "+PaneCount);
        else Debug.Log("F82 MIRROR FINISH: two original panes; polished dielectric-coated metal, existing environment probes");
    }
    void OnDestroy(){if(mirror!=null)Destroy(mirror);}
}

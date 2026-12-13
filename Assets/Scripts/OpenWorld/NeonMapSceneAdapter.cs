using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections.Generic;

// Retain the authored gameplay scene, car and property controllers. The new
// map owns public-road geometry and replaces only obsolete street scenery.
public static class NeonMapSceneAdapter
{
    // These names are the inventoried direct children of the authored public
    // street. Garage fixtures and the four functional properties are separate.
    static readonly HashSet<string> OldPublicPieces=new HashSet<string>(System.StringComparer.Ordinal)
    {
        "Ground","Original workshop road","Center line","Crosswalk","Road edge",
        "Left sidewalk north","Left sidewalk south","Right sidewalk",
        "Left curb north","Left curb south","Right curb",
        "Pavement joint left","Pavement joint right","Drain slot","Drain surround",
        "Planter","Roadside tree","Tree bed","Tree crown","Tree trunk",
        "Streetlight pole","Streetlight arm","Streetlight lamp",
        "Street building","Building roof","Building lower facade",
        "Facade accent","Facade base","Facade cornice","Shop canopy"
    };
    public static int RemovedPublicObjects {get;private set;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){RemovedPublicObjects=0;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void First()=>Loaded(SceneManager.GetActiveScene(),LoadSceneMode.Single);
    static void Loaded(Scene scene,LoadSceneMode mode)
    {
        if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity"||!NeonMapRebuildMode.Enabled)return;
        foreach(var root in scene.GetRootGameObjects())
        {
            foreach(var t in root.GetComponentsInChildren<Transform>(true))
            {
                string n=t.name;
                if(t.parent==null||t.parent.name!="Neon District Environment")continue;
                bool obsolete=OldPublicPieces.Contains(n)||n.StartsWith("Storefront ",System.StringComparison.Ordinal)
                    ||n.StartsWith("Upper window",System.StringComparison.Ordinal)||n.StartsWith("Realistic planter shrub ",System.StringComparison.Ordinal);
                if(obsolete&&t.gameObject.activeSelf){t.gameObject.SetActive(false);RemovedPublicObjects++;}
            }
        }
        Physics.SyncTransforms();
    }
}

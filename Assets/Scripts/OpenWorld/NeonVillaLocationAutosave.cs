using UnityEngine;
using UnityEngine.SceneManagement;

// Queue the central save when the player changes position inside the villa.
// This keeps the existing versioned save and ownership data authoritative.
[DisallowMultipleComponent]
public sealed class NeonVillaLocationAutosave : MonoBehaviour
{
    private const float SampleInterval = 5f;
    private const float MinimumDistance = .75f;
    private float nextSample;
    private Vector3 previousPosition;
    private bool havePosition;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Subscribe() { SceneManager.sceneLoaded -= Install; SceneManager.sceneLoaded += Install; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallCurrent() { Install(SceneManager.GetActiveScene(), LoadSceneMode.Single); }
    private static void Install(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.GetComponentInChildren<NeonVillaLocationAutosave>(true) != null) return;
        var owner = new GameObject("Villa location autosave");
        SceneManager.MoveGameObjectToScene(owner, scene);
        owner.AddComponent<NeonVillaLocationAutosave>();
    }
    private void Update()
    {
        if (!NeonSaveSystem.SessionRunning || NeonSaveSystem.IsDiagnosticRun || Time.unscaledTime < nextSample) return;
        nextSample = Time.unscaledTime + SampleInterval;
        var car = FindFirstObjectByType<PrototypeCarController>();
        var villa = car != null ? car.GetComponent<VillaGarageTransition>() : null;
        var walker = car != null ? car.GetComponent<GarageFirstPerson>() : null;
        if (villa == null || !villa.InVilla || walker == null || !walker.IsOnFoot || walker.PlayerTransform == null)
        { havePosition = false; return; }
        Vector3 position = walker.PlayerTransform.position;
        if (!havePosition || (position - previousPosition).sqrMagnitude >= MinimumDistance * MinimumDistance)
        {
            previousPosition = position;
            havePosition = true;
            NeonSaveSystem.RequestAutosave();
        }
    }
    private void OnApplicationQuit()
    {
        // Safe quit only: TrySave retains all existing collision, menu, loading,
        // diagnostic and atomic-write checks and never overwrites an unsafe save.
        var save = NeonSaveSystem.Instance;
        if (NeonSaveSystem.SessionRunning && !NeonSaveSystem.IsDiagnosticRun && save != null)
            save.TrySave(out _);
    }
}

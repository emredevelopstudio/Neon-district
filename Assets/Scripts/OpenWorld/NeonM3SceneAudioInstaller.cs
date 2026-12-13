using System;
using UnityEngine;
using UnityEngine.SceneManagement;

// The E92 FMOD component lives in the newer integrated vehicle audio system.
// Restore its single instance whenever the open-world scene is reloaded.
internal static class NeonM3SceneAudioInstaller
{
    private const string OpenWorldScene = "Assets/OpenWorld/NeonDistrictOpenWorld.unity";
#if UNITY_EDITOR
    internal static Type ValidationEngineType;
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= Install;
        SceneManager.sceneLoaded += Install;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallInitial() => Install(SceneManager.GetActiveScene(), LoadSceneMode.Single);

    private static void Install(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != OpenWorldScene) return;
        Type type = typeof(PrototypeCarController).Assembly.GetType("M3E92V22FmodEngine");
#if UNITY_EDITOR
        if (ValidationEngineType != null &&
            UnityEditor.SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            type = ValidationEngineType;
#endif
        if (type == null || !typeof(MonoBehaviour).IsAssignableFrom(type)) return;
        foreach (var car in UnityEngine.Object.FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None))
            if (car.gameObject.scene == scene && car.GetComponent(type) == null)
                car.gameObject.AddComponent(type);
    }
}
#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

internal sealed class NeonDeveloperMode : MonoBehaviour
{
    internal const string LocalMarkerName = "neon-district-developer.enabled";
    private const string PreferencePrefix = "NeonDistrict.Developer.";
    private static bool switching;
    private static string returnNotice;
    private static bool? localAccess;

    internal static bool Active { get; private set; }
    internal static bool Available
    {
        get
        {
            if (NeonSaveSystem.IsDiagnosticRun || NeonCityQaPlayerPrefs.Isolated) return false;
#if UNITY_EDITOR
            if (Application.isBatchMode && NeonSaveSystem.IsIsolatedUiTest) return true;
#endif
            if (!localAccess.HasValue)
                localAccess = File.Exists(Path.Combine(Application.persistentDataPath, LocalMarkerName));
            return localAccess.Value;
        }
    }

    internal static string PreferenceKey(string key)
    {
        // Input bindings and hardware settings belong to the local installation.
        if (!Active || key.StartsWith("NeonDistrict.Settings.", StringComparison.Ordinal) ||
            key.StartsWith("NeonDistrict.Input.", StringComparison.Ordinal)) return key;
        return PreferencePrefix + key;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        Active = switching = false;
        returnNotice = null;
        localAccess = null;
        NeonSaveSystem.ResetDeveloperProfile();
    }

    internal static string ConsumeReturnNotice()
    {
        string message = returnNotice;
        returnNotice = null;
        return message;
    }

    internal static bool TrySwitch(bool enter, string message = null)
    {
        if (switching || Active == enter || (enter && !Available)) return false;
        var world = SceneManager.GetActiveScene();
        if (world.buildIndex < 0) return false;
        switching = true;
        var owner = new GameObject("Neon developer session transition");
        DontDestroyOnLoad(owner);
        var transition = owner.AddComponent<NeonDeveloperMode>();
        transition.StartCoroutine(transition.Switch(world, enter, message));
        return true;
    }

    private IEnumerator Switch(Scene world, bool enter, string message)
    {
        NeonLaunchCover.Show();
        NeonWorldLoading.ShowStartupCover();
        yield return null;
        NeonSaveSystem.Instance?.EndSession();
        NeonWorldLoading.DismissCover();

        // Complete the old world's shutdown before changing the preference
        // namespace. Odometer and other teardown writes still use its profile.
        int buildIndex = world.buildIndex;
        var empty = SceneManager.CreateScene("Developer profile transition");
        SceneManager.SetActiveScene(empty);
        yield return SceneManager.UnloadSceneAsync(world);

        NeonSaveSystem.ChangeDeveloperProfile(enter);
        Active = enter;
        if (enter && !NeonSaveSystem.TryPrepareDeveloperSession(out message))
        {
            Active = false;
            NeonSaveSystem.ChangeDeveloperProfile(false);
        }
        returnNotice = message;
        NeonWorldLoading.UseGarageLaunchCover();
        var loading = SceneManager.LoadSceneAsync(buildIndex, LoadSceneMode.Single);
        yield return loading;
        switching = false;
        Destroy(gameObject);
    }
}
#endif

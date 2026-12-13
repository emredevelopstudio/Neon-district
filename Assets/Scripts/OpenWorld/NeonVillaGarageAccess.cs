using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

// Remove the two R8 addresses that intersect the Sa Cala and Meditation Villa
// driveways before the streetscape can stream their renderers and colliders.
public sealed class NeonVillaGarageAccess : MonoBehaviour
{
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static Scene scheduledScene;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register()
    {
        scheduledScene = default;
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
    }
    static void SceneLoaded(Scene scene, LoadSceneMode mode) => Install();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    public static void Install()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity" || scheduledScene == scene) return;
        scheduledScene = scene;
        var owner = new GameObject("Sa Cala garage access clearance");
        SceneManager.MoveGameObjectToScene(owner, scene);
        owner.AddComponent<NeonVillaGarageAccess>();
    }

    // All sceneLoaded producers have indexed their addresses before Start.
    void Start()
    {
        try
        {
            var owner = GameObject.Find("R8 · Straßenraum und Landschaft");
            if (owner == null) return;
            foreach (var producer in owner.GetComponents<MonoBehaviour>())
            {
                if (producer == null || producer.GetType().Name != "NeonDreiSpielorte") continue;
                var type = producer.GetType();
                var cells = type.GetField("cells", Fields)?.GetValue(producer) as IDictionary;
                if (cells == null) throw new InvalidOperationException("R8 address index unavailable");
                var address = type.GetNestedType("Site", BindingFlags.Public | BindingFlags.NonPublic);
                var keyField = address.GetField("k", Fields);
                var xField = address.GetField("x", Fields);
                var zField = address.GetField("z", Fields);
                var instanceField = address.GetField("instance", Fields);
                foreach (IList entries in cells.Values)
                {
                    for (int i = entries.Count - 1; i >= 0; i--)
                    {
                        object site = entries[i];
                        string key = (string)keyField.GetValue(site);
                        float x = (float)xField.GetValue(site);
                        float z = (float)zField.GetValue(site);
                        if (!IsBlockedAddress(key, x, z)) continue;
                        var instance = instanceField.GetValue(site) as GameObject;
                        if (instance != null)
                        {
                            // Release also removes manual GPU frontage registrations.
                            var release = type.GetMethod("Release", Fields);
                            if (release == null) throw new InvalidOperationException("R8 frontage release unavailable");
                            instance.SetActive(false);
                            release.Invoke(producer, new[] { site });
                        }
                        (type.GetField("pending", Fields)?.GetValue(producer) as IList)?.Remove(site);
                        (type.GetField("live", Fields)?.GetValue(producer) as IList)?.Remove(site);
                        entries.RemoveAt(i);
                        Debug.Log(string.Format("VILLA GARAGE ACCESS: removed {0} at ({1:R}, {2:R})", key, x, z));
                    }
                }
            }
        }
        catch (Exception error) { Debug.LogError("VILLA GARAGE ACCESS: " + error); }
        finally { Destroy(gameObject); }
    }

    public static bool IsBlockedAddress(string key, float x, float z) =>
        (key == "CourJasmin" && Mathf.Abs(x + 86.8f) < .01f && Mathf.Abs(z + 1.2f) < .01f) ||
#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
        // This R8 hall crosses the Stadtblick gate in the developer garage.
        (NeonDeveloperMode.Active && key == "Halle" && Mathf.Abs(x + 158.275f) < .01f && Mathf.Abs(z - 196.85f) < .01f) ||
#endif
        (key == "Passage" && Mathf.Abs(x + 188.2f) < .01f && Mathf.Abs(z - 187.25f) < .01f);
}

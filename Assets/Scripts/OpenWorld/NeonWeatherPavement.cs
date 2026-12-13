using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// The streamed pavements already use the shared weather-capable Paving asset.
// Adapt only these authored outdoor scene surfaces, preserving their photographed maps.
public sealed class NeonWeatherPavement : MonoBehaviour
{
    readonly List<Material> copies = new List<Material>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        new GameObject("Authored outdoor pavement weather").AddComponent<NeonWeatherPavement>();
    }
    IEnumerator Start()
    {
        yield return null;
        var shader = Resources.Load<Shader>("NeonLandscape/GroundWorld"); if (shader == null) yield break;
        var cache = new Dictionary<Material,Material>();
        foreach (string name in new[] { "Left sidewalk", "Right sidewalk", "Workshop crossing sidewalks", "Workshop block pavement" })
        {
            var go = GameObject.Find(name); if (go == null) continue;
            var renderer = go.GetComponent<Renderer>(); if (renderer == null) continue;
            Material source = renderer.sharedMaterial;
            if (source == null || source.HasProperty("_WeatherResponse")) continue;
            if (!cache.TryGetValue(source, out Material copy))
            {
                copy = new Material(source) { name = source.name + " · outdoor weather", shader = shader };
                copy.SetFloat("_WeatherResponse",1); copy.SetFloat("_DryAmount",0); copy.SetFloat("_MetresPerTile",2.3f);
                if (source.GetTexture("_MetallicGlossMap") == null) copy.SetFloat("_Smoothness",.28f);
                cache[source] = copy; copies.Add(copy);
            }
            renderer.sharedMaterial = copy;
        }
    }
    void OnDestroy() { foreach (var material in copies) if (material != null) Destroy(material); }
}

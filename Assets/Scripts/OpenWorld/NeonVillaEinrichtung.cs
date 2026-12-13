using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 2026-12-04: CC0 furnishing layer for the villas Sa Cala and Villa Stadtblick (Tools/Villen20261204/Villen.py,
// own layout from 3dassets.dev and Poly Haven models). It ships as the asset bundle StreamingAssets/NeonVillen/neonvillen,
// built in Buildkopien/Villen-20261203/BundleProjekt (VillenBuild.RunVillen). Its materials carry a placeholder shader;
// the game's own URP Lit takes over here. Without the bundle the villas stay exactly as they are.
// Each layer's floor (y 0) sits on the villa floor; x/z match the villa's local frame. The existing furniture stays.
// The layer appears one frame after the villa's own Start() calls, so their free-space checks see the original rooms.
[DisallowMultipleComponent]
public sealed class NeonVillaEinrichtung : MonoBehaviour
{
    public string Model;
    static AssetBundle bundle;
    static bool bundleTried;
    static readonly Dictionary<string, GameObject> models = new Dictionary<string, GameObject>();

    public static void Mount(Transform parent, string model, Vector3 floor)
    {
        if (parent == null || !Application.isPlaying) return;
        foreach (Transform child in parent)
            if (child.GetComponent<NeonVillaEinrichtung>() != null) return;
        var holder = new GameObject("Villen-Einrichtung " + model);
        holder.transform.SetParent(parent, false);
        holder.transform.localPosition = floor;
        holder.AddComponent<NeonVillaEinrichtung>().Model = model;
    }

    IEnumerator Start()
    {
        yield return null;
        var source = Load(Model);
        if (source == null) yield break;
        var layer = Instantiate(source, transform, false);
        layer.name = Model;
        layer.transform.localPosition = Vector3.zero;
        layer.transform.localRotation = Quaternion.identity;
        layer.transform.localScale = Vector3.one;
    }

    static GameObject Load(string name)
    {
        if (models.TryGetValue(name, out var cached)) return cached;
        GameObject model = null;
        try
        {
            if (!bundleTried)
            {
                bundleTried = true;
                string path = System.IO.Path.Combine(Application.streamingAssetsPath, "NeonVillen", "neonvillen");
                if (System.IO.File.Exists(path)) bundle = AssetBundle.LoadFromFile(path);
            }
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            model = bundle != null && lit != null ? bundle.LoadAsset<GameObject>(name) : null;
            if (model == null) Debug.LogWarning("Villen-Einrichtung: " + name + " fehlt im Paket, die Villa bleibt wie bisher.");
            else
            {
                var done = new HashSet<Material>();
                foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                    foreach (var material in renderer.sharedMaterials)
                        if (material != null && done.Add(material)) UseGameLit(material, lit);
            }
        }
        catch (System.Exception e) { Debug.LogWarning("Villen-Einrichtung: Paket nicht lesbar: " + e.Message); model = null; }
        models[name] = model;
        return model;
    }

    static void UseGameLit(Material m, Shader lit)
    {
        string[] keywords = m.shaderKeywords;
        m.shader = lit;
        m.shaderKeywords = keywords;
        void Key(string keyword, bool on) { if (on) m.EnableKeyword(keyword); else m.DisableKeyword(keyword); }
        Key("_NORMALMAP", m.GetTexture("_BumpMap") != null);
        Key("_METALLICSPECGLOSSMAP", m.GetTexture("_MetallicGlossMap") != null);
        Key("_OCCLUSIONMAP", m.GetTexture("_OcclusionMap") != null);
        if (m.GetTexture("_EmissionMap") != null) m.EnableKeyword("_EMISSION");
        bool clip = m.GetFloat("_AlphaClip") > .5f, transparent = m.GetFloat("_Surface") > .5f;
        Key("_ALPHATEST_ON", clip);
        Key("_SURFACE_TYPE_TRANSPARENT", transparent);
        m.renderQueue = transparent ? 3000 + (int)m.GetFloat("_QueueOffset") : clip ? 2450 : -1;
    }
}

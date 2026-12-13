#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Grafik 04.12.2026 (Schritt 1, PC Ultra): Unity's screen space reflections (URP 17.6, still behind the
// scripting define URP_SCREEN_SPACE_REFLECTION). Car paint, glass, polished stone and wet surfaces with
// Unity's lit shaders then mirror the actual street instead of only the sky probe.
// Only the premium renderers (PremiumDay 3 / PremiumNight 2, quality "Sehr hoch" and "Ultra") get the feature;
// the laptop on "Mittel" keeps its renderers unchanged.
// Two batch runs, because the feature type only exists after the recompile with the define:
//   -executeMethod NeonSsrEinbau.DefineSetzen      (adds the define, Unity recompiles on the next start)
//   -executeMethod NeonSsrEinbau.FeatureEinbauen   (adds the renderer feature to both premium renderers)
public static class NeonSsrEinbau
{
    public const string Define = "URP_SCREEN_SPACE_REFLECTION";
    static readonly string[] Renderers =
    {
        "Assets/NeonDistrictPrototype/Rendering/PremiumDayRenderer.asset",
        "Assets/NeonDistrictPrototype/Rendering/PremiumNightRenderer.asset",
    };

    public static void DefineSetzen()
    {
        var target = NamedBuildTarget.Standalone;
        var list = new List<string>(PlayerSettings.GetScriptingDefineSymbols(target).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
        if (!list.Contains(Define)) list.Add(Define);
        PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", list));
        AssetDatabase.SaveAssets();
        Debug.Log("NEON SSR DEFINE: " + PlayerSettings.GetScriptingDefineSymbols(target));
        if (Application.isBatchMode) EditorApplication.Exit(0);
    }

    public static void FeatureEinbauen()
    {
#if URP_SCREEN_SPACE_REFLECTION
        try
        {
            foreach (string path in Renderers)
            {
                var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
                if (data == null) throw new InvalidOperationException("Renderer fehlt: " + path);
                if (data.rendererFeatures.Exists(f => f is ScreenSpaceReflectionRendererFeature))
                {
                    Debug.Log("NEON SSR: schon vorhanden in " + path);
                    continue;
                }
                var feature = ScriptableObject.CreateInstance<ScreenSpaceReflectionRendererFeature>();
                feature.name = "Screen Space Reflection (Grafik 2026-12-04)";
                AssetDatabase.AddObjectToAsset(feature, data);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);
                var serialized = new SerializedObject(data);
                var features = serialized.FindProperty("m_RendererFeatures");
                var map = serialized.FindProperty("m_RendererFeatureMap");
                features.arraySize++;
                features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
                map.arraySize++;
                map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                data.SetDirty();
                EditorUtility.SetDirty(data);
                Debug.Log("NEON SSR: eingebaut in " + path + " (Features " + data.rendererFeatures.Count + ")");
            }
            AssetDatabase.SaveAssets();
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogError("NEON SSR FEHLER: " + e);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
#else
        Debug.LogError("NEON SSR FEHLER: Define " + Define + " fehlt noch, erst DefineSetzen ausfuehren");
        if (Application.isBatchMode) EditorApplication.Exit(1);
#endif
    }

    // Parked 04.12.2026: in Unity 6.6 / URP 17.6 the default SSR mode (per material) turned every URP Lit surface on
    // the main camera NaN/black (photo test SSR-Test-A/B, independent of filter, marching and temporal settings);
    // "after opaque" stayed NaN-free but composited wrong colours. The volume default would also run it wherever our
    // volume is missing (menu, garage). So the feature leaves both premium renderers again, the intermediate texture
    // goes back to Auto and the define is removed (Unity recompiles on the next start).
    //   -executeMethod NeonSsrEinbau.FeatureEntfernen
    public static void FeatureEntfernen()
    {
        try
        {
            foreach (string path in Renderers)
            {
                var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
                if (data == null) throw new InvalidOperationException("Renderer fehlt: " + path);
                var serialized = new SerializedObject(data);
                var features = serialized.FindProperty("m_RendererFeatures");
                var map = serialized.FindProperty("m_RendererFeatureMap");
                int removed = 0;
                for (int i = features.arraySize - 1; i >= 0; i--)
                {
                    var feature = features.GetArrayElementAtIndex(i).objectReferenceValue;
                    if (feature == null || feature.GetType().Name != "ScreenSpaceReflectionRendererFeature") continue;
                    features.GetArrayElementAtIndex(i).objectReferenceValue = null;
                    features.DeleteArrayElementAtIndex(i);
                    map.DeleteArrayElementAtIndex(i);
                    AssetDatabase.RemoveObjectFromAsset(feature);
                    UnityEngine.Object.DestroyImmediate(feature, true);
                    removed++;
                }
                serialized.FindProperty("m_IntermediateTextureMode").intValue = 0;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(data);
                if (features.arraySize != map.arraySize) throw new InvalidOperationException("Featureliste und Map ungleich in " + path);
                Debug.Log("NEON SSR: entfernt aus " + path + " (" + removed + ", Features jetzt " + features.arraySize + ")");
            }
            AssetDatabase.SaveAssets();
            var target = NamedBuildTarget.Standalone;
            var list = new List<string>(PlayerSettings.GetScriptingDefineSymbols(target).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
            list.Remove(Define);
            PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", list));
            AssetDatabase.SaveAssets();
            Debug.Log("NEON SSR ENTFERNT PASS: Define jetzt '" + PlayerSettings.GetScriptingDefineSymbols(target) + "'");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogError("NEON SSR FEHLER: " + e);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
}
#endif

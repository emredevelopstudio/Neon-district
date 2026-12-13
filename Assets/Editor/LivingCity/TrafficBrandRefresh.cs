#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public static class TrafficBrandRefresh
{
    public static void Run()
    {
        try
        {
            TrafficE46Builder.Prepare();
            TrafficPoloBuilder.Prepare();
            TrafficYarisBuilder.Prepare();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("BRAND REFRESH PASS");
            EditorApplication.Exit(0);
        }
        catch(Exception exception){Debug.LogException(exception);EditorApplication.Exit(1);}
    }
}
#endif

using System;
using System.Collections.Generic;
using UnityEngine;

// Shared city resources and their surface finishes. Missing variants still
// fall back to the corresponding City40 materials.
public static class NeonCity50Materials
{
    public const string FlatWindowFlag="-neon-city50-flat-windows";
    private static readonly bool flatWindows=Array.IndexOf(Environment.GetCommandLineArgs(),FlatWindowFlag)>=0;
    public static bool FlatWindows => flatWindows;
    private static readonly Dictionary<string,Material> cache=new Dictionary<string,Material>();
    private static bool logged;
    public static Material Get(string key)
    {
        if (key == "Bricks029") return NeonCityStreetAssets.Brick ?? Get("BrickRed");
        if (key == "Asphalt" || key == "AsphaltPatch") return NeonRoadSurface.Shared;
        if (key == "Grass" && NeonLandscapeSurface.Ground != null) return NeonLandscapeSurface.Ground;
        if (key == "Paving" && NeonLandscapeSurface.Paving != null) return NeonLandscapeSurface.Paving;
        bool window=key=="GlassBlue"||key=="GlassSlate"||key=="GlassWarm"||key=="ShopGlass";
        string resource=key+(window&&FlatWindows?"Lit":"");
        if (!cache.TryGetValue(resource, out Material material) || material == null)
        {
            cache[resource] = material = Resources.Load<Material>("NeonCity50/" + resource);
            if (material != null && Application.isPlaying) ApplyFinish(key, material);
        }
        if(window&&material!=null&&material.shader!=null&&!material.shader.isSupported)
        {
            Debug.LogWarning("CITY50 INTERIOR FALLBACK: unsupported shader for "+key+"; loading explicit ordinary-Lit variant. This run is not an interior-mapping pass.");
            resource=key+"Lit";
            if(!cache.TryGetValue(resource,out material)||material==null)
                cache[resource]=material=Resources.Load<Material>("NeonCity50/"+resource);
        }
        if(window&&material!=null&&!logged)
        {
            logged=true;
            Debug.Log("CITY50 WINDOW MATERIAL MODE: requested="+(FlatWindows?"ordinary-Lit":"box-projected-interior")+"; actualShader="+material.shader.name+"; shared resources; no transparent render queue.");
        }
        return material;
    }

    private static void ApplyFinish(string key, Material material)
    {
        switch (key)
        {
            case "PlasterCream":
            case "PlasterSage":
                UseSurfaceScan(material, "NeonNaturePilot/modular_urban_apartments_facade_plaster", .74f, .75f, .22f);
                break;
            case "BrickRed":
            case "BrickPale":
                UseSurfaceScan(material, "NeonNaturePilot/modular_factory_facade_brick", .80f, .9f, .3f);
                break;
            case "StoneWarm":
                UseSurfaceScan(material, "VillaSurfaceRefresh/Honed ivory travertine", .7f, .92f, .56f);
                break;
            case "StoneCool":
                UseSurfaceScan(material, "VillaSurfaceRefresh/Honed graphite stone", .65f, .92f, .55f);
                break;
            case "Granite":
                UseSurfaceScan(material, "VillaSurfaceRefresh/Honed ivory travertine", 1f, .92f, .36f);
                material.SetColor("_BaseColor", new Color(.69f, .735f, .77f));
                break;
            case "GlassBlue":
            case "GlassSlate":
            case "ShopGlass":
                if (material.HasProperty("_ReflectionStrength"))
                    material.SetFloat("_ReflectionStrength", 1.06f);
                break;
        }
    }

    private static void UseSurfaceScan(Material material, string resource, float tiling, float relief, float smoothness)
    {
        var scan = Resources.Load<Material>(resource);
        if (scan == null) return;
        // Copy the whole scan so the grain and shading agree at every scale.
        foreach (string property in new[] { "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap" })
            material.SetTexture(property, scan.GetTexture(property));
        material.SetTextureScale("_BaseMap", Vector2.one * tiling);
        material.SetFloat("_BumpScale", relief);
        material.SetFloat("_Smoothness", smoothness);
        var albedo = material.GetTexture("_BaseMap");
        if (albedo != null) Debug.Log($"CITY SURFACE SCAN: {material.name}; {albedo.width}x{albedo.height}; {scan.name}");
    }
}


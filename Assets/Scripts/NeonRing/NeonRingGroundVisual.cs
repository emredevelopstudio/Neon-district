using System.Collections.Generic;
using UnityEngine;

/// <summary>Colour-only adaptation on the original terrain mesh. No duplicate surface or collision edits.</summary>
public static class NeonRingGroundVisual
{
    private static readonly Dictionary<Material,Material> materials=new Dictionary<Material,Material>();
    public static Material Material(Material original)
    {
        if(original==null)return null;
        // The shared meadow shader already carries continuous photographic
        // groundcover and slope variation. Keep that same sward on the circuit
        // landscape instead of replacing it with the old uniform olive tint.
        if(original.shader!=null && original.shader.name=="NeonDistrict/Landscape World")return original;
        if(materials.TryGetValue(original,out var cached)&&cached!=null)return cached;
        Shader shader=Resources.Load<Shader>("NeonRing/GroundBlend");
        if(shader==null){Debug.LogWarning("Neon Ring ground shader unavailable; retaining original terrain material.");return original;}
        var result=new Material(original){name="Neon Ring local ground blend",shader=shader};materials[original]=result;return result;
    }
    public static Color VertexColor(float x,float z)
    {
        Vector3 p=new Vector3(x,0,z);if(!NeonRingSite.Contains(p,140f))return new Color(0,1,1,1);
        float distance=NeonRingCircuit.NearestDistance(p);
        float access=NeonRingSite.AccessDistance(p,out _);distance=Mathf.Min(distance,access);
        float weight=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(30f,140f,distance));
        return new Color(weight,1,1,1);
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        foreach(var material in materials.Values)if(material!=null){if(Application.isPlaying)Object.Destroy(material);else Object.DestroyImmediate(material);}
        materials.Clear();
    }
}


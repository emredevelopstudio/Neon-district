using System;
using UnityEngine;
using UnityEngine.Rendering;
using NeonDistrict.LivingCity;

// Two native meshes per model. Placing a car creates only static renderers.
[PreferBinarySerialization]
public sealed class NeonStreetParking : ScriptableObject
{
    [Serializable] public struct Slot { public Material source; public int finish; }
    public Mesh nearMesh, farMesh;
    public Slot[] slots;
    public int colour;
    public Vector2 footprint;
    Material[] finishes;

    Material[] Materials()
    {
        if (finishes != null) return finishes;
        finishes = new Material[slots.Length];
        for (int i = 0; i < slots.Length; i++)
        {
            var m = CityVehiclePresentation.ParkedMaterial(slots[i].source, slots[i].finish, colour);
            finishes[i] = m.enableInstancing ? m : new Material(m) { enableInstancing = true };
            if (finishes[i] != m && m.renderQueue >= 3000 && m.name.StartsWith("Civilian Glass",StringComparison.Ordinal))
                CityVehiclePresentation.RegisterGlazing(finishes[i]);
        }
        return finishes;
    }

    internal void Warm(Action<Material,Mesh,int,bool> add)
    {
        var mats = Materials();
        foreach (var mesh in new[] {nearMesh, farMesh})
            for (int i = 0; i < mats.Length; i++)
            {
                add(mats[i], mesh, i, false);
                add(mats[i], mesh, i, true);
            }
    }

    internal void Place(Transform parent, Vector3 ground, Quaternion rotation, GameObject contact)
    {
        var root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(ground, rotation);
        var lods = new LOD[2];
        for (int i = 0; i < lods.Length; i++)
        {
            var body = new GameObject(i == 0 ? "Karosserie" : "Fernmodell");
            body.transform.SetParent(root.transform, false);
            body.AddComponent<MeshFilter>().sharedMesh = i == 0 ? nearMesh : farMesh;
            var renderer = body.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = Materials();
            lods[i] = new LOD(i == 0 ? .16f : .024f, new Renderer[] { renderer });
        }
        var group = root.AddComponent<LODGroup>();
        group.SetLODs(lods);
        group.RecalculateBounds();
        var shadow = Instantiate(contact, root.transform, false);
        shadow.transform.localPosition = Vector3.up * .012f;
        shadow.transform.localScale = new Vector3(footprint.x * 1.16f, 1f, footprint.y * 1.08f);
        NeonTyreSeating.BindParked(root.transform,lods,nearMesh,farMesh,shadow.transform);
    }
}

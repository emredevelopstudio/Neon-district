using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonDistrict.LivingCity
{
    public sealed partial class CityVehiclePresentation
    {
        enum Finish
        {
            Original, Paint, Glass, Trim, Tyre, Alloy, AtlasAlloy, E46Atlas, PoloWheel, YarisWheel, PoloNose, PoloLower, PoloTail, PoloSkirt
        }

        // Artist sRGB swatches shared by every civilian model and both mesh levels.
        static readonly Color32[] streetPalette =
        {
            new(63,67,72,255), new(177,184,188,255), new(39,61,84,255),
            new(224,222,213,255), new(116,35,43,255), new(35,73,61,255)
        };
        const string FinishPath = "TrafficVehicles/Finishes/";
        static readonly Dictionary<(Material, Finish), Material[]> finishSets = new();
        static readonly Dictionary<Finish, Texture2D> atlasMasks = new();
        readonly List<(Renderer renderer, Material[] colours)> paintedParts = new();
        static Shader civilianShader;
        bool civilian;
        float lastVisualSpeed, brakeHold;
        bool hasVisualSpeed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetFinishes()
        {
            foreach (var set in finishSets.Values)
                foreach (var material in set)
                if (material)
                    UnityEngine.Object.Destroy(material);
            glazing.Clear();
            dayGlazing = false;
            finishSets.Clear();
            atlasMasks.Clear();
            civilianShader = null;
        }

        // Names refer to the prepared source meshes. Lens chambers, badges and
        // interiors keep their source materials even when they share an atlas.
        static Finish Surface(string id, string node)
        {
            switch (id)
            {
                case "traffic_fox":
                    if (node == "Object_48")
                        return Finish.Glass;
                    if (!node.StartsWith("Object_", StringComparison.Ordinal) || !int.TryParse(node.AsSpan(7), out int fox))
                        return Finish.Original;
                    if (fox >= 17 && fox <= 19)
                        return Finish.Paint;
                    if (fox >= 20 && fox <= 30)
                        return Finish.Trim;
                    if (fox >= 31 && fox <= 34)
                        return Finish.Tyre;
                    if (fox >= 42 && fox <= 45)
                        return Finish.Alloy;
                    break;
                case "traffic_golf_2025":
                    switch (node)
                    {
                        case "Object_48":
                        case "Object_113":
                        case "Object_124":
                        case "Object_135":
                        case "Object_142":
                        case "Object_150":
                            return Finish.Paint;
                        case "Object_66":
                        case "Object_109":
                        case "Object_121":
                        case "Object_132":
                        case "Object_87":
                        case "Object_139":
                        case "Object_146":
                        case "Object_170":
                            return Finish.Glass;
                        case "Object_10":
                        case "Object_15":
                        case "Object_20":
                        case "Object_25":
                            return Finish.Tyre;
                        case "Object_8":
                        case "Object_13":
                        case "Object_18":
                        case "Object_23":
                            return Finish.AtlasAlloy;
                        case "Object_76":
                        case "Object_93":
                            return Finish.Trim;
                    }
                    break;
                case "traffic_bmw_e46":
                    if (node == "Object_2" || node == "Object_3" || node.StartsWith("E46Wheel", StringComparison.Ordinal))
                        return Finish.E46Atlas;
                    break;
                case "traffic_vw_polo":
                    if (node == "Object_3")
                        return Finish.PoloNose;
                    if (node == "Object_4")
                        return Finish.PoloLower;
                    if (node == "Object_5")
                        return Finish.PoloTail;
                    if (node == "Object_7")
                        return Finish.PoloSkirt;
                    if (node == "Object_9" || node == "Object_11")
                        return Finish.Paint;
                    if (node == "Object_6")
                        return Finish.Glass;
                    if (node == "Object_8" || node == "Object_10")
                        return Finish.Trim;
                    if (node.StartsWith("PoloWheel", StringComparison.Ordinal))
                        return node.EndsWith("_0", StringComparison.Ordinal) ? Finish.PoloWheel : Finish.Tyre;
                    break;
                case "traffic_toyota_yaris":
                    if (node == "Object_16")
                        return Finish.Paint;
                    if (node == "Object_18")
                        return Finish.Glass;
                    if (node == "Object_17" || node.StartsWith("YarisWheel", StringComparison.Ordinal))
                        return Finish.YarisWheel;
                    break;
            }
            return Finish.Original;
        }

        static readonly List<Material> glazing = new();
        static bool dayGlazing;
        internal static void SetDayGlazing(bool day)
        {
            dayGlazing = day;
            foreach (var material in glazing)
                if (material) ApplyGlazing(material);
        }
        internal static void RegisterGlazing(Material material)
        {
            glazing.Add(material);
            ApplyGlazing(material);
        }
        static void ApplyGlazing(Material m)
        {
            Color glass = dayGlazing ? new Color32(29,43,53,161) : new Color32(71,83,91,111);
            float roughness = dayGlazing ? .025f : .085f;
            float metallic = dayGlazing ? .50f : .26f;
            if (m.HasProperty("baseColorFactor"))
                m.SetColor("baseColorFactor", glass);
            if (m.HasProperty("_BaseColor"))
                m.SetColor("_BaseColor", glass);
            if (m.HasProperty("roughnessFactor"))
                m.SetFloat("roughnessFactor", roughness);
            if (m.HasProperty("_Smoothness"))
                m.SetFloat("_Smoothness", 1f - roughness);
            if (m.HasProperty("metallicFactor"))
                m.SetFloat("metallicFactor", metallic);
            if (m.HasProperty("_Metallic"))
                m.SetFloat("_Metallic", metallic);
        }

        static Material[] Finishes(Material source, Finish kind)
        {
            if (finishSets.TryGetValue((source, kind), out var set))
                return set;
            bool photoPanels = kind is Finish.PoloNose or Finish.PoloLower or Finish.PoloTail or Finish.PoloSkirt;
            bool paint = kind == Finish.Paint || kind == Finish.E46Atlas || photoPanels;
            var result = new Material[paint ? streetPalette.Length : 1];
            var baseMap = LampTexture(source);
            bool atlas = photoPanels || kind is Finish.E46Atlas or Finish.PoloWheel or Finish.YarisWheel;
            if (atlas && !atlasMasks.ContainsKey(kind))
            {
                var mask = Resources.Load<Texture2D>(FinishPath + kind);
                if (!mask)
                    throw new InvalidOperationException("Missing civilian surface mask: " + kind);
                atlasMasks.Add(kind, mask);
            }
            if (!civilianShader)
                civilianShader = Resources.Load<Shader>(FinishPath + "CivilianSurface");
            if (!civilianShader)
                throw new InvalidOperationException("Missing civilian surface shader");

            for (int i = 0; i < result.Length; i++)
            {
                // Keep the imported transparent window mode and sorting for cars with a cabin.
                bool transparent = kind == Finish.Glass && source.renderQueue >= 3000;
                var m = transparent ? new Material(source) : new Material(civilianShader);
                m.name = "Civilian " + kind + " " + i + " (" + source.name + ")";
                if (transparent)
                {
                    if(baseMap)
                    {
                        var sampled=CitySurfaceSampler.For(baseMap);
                        if(m.HasProperty("baseColorTexture"))m.SetTexture("baseColorTexture",sampled);
                        if(m.HasProperty("_BaseMap"))m.SetTexture("_BaseMap",sampled);
                    }
                    RegisterGlazing(m);
                }
                else
                {
                    Color tint = Color.white;
                    float metal = .04f, smooth = .28f, coat = 0;
                    if (kind == Finish.Paint)
                    {
                        tint = streetPalette[i];
                        metal = .40f;
                        smooth = .79f;
                        coat = .94f;
                    }
                    else if (kind == Finish.Glass)
                    {
                        tint = new Color32(44, 56, 65, 255);
                        metal = .38f;
                        smooth = .94f;
                        coat = .52f;
                    }
                    else if (kind == Finish.Trim)
                        tint = new Color32(52, 54, 56, 255);
                    else if (kind == Finish.Tyre)
                    {
                        tint = baseMap ? new Color32(124, 122, 120, 255) : new Color32(42, 41, 40, 255);
                        metal = 0;
                        smooth = .14f;
                    }
                    else if (kind == Finish.Alloy || kind == Finish.AtlasAlloy)
                    {
                        tint = kind == Finish.Alloy ? new Color32(158, 162, 165, 255) : Color.white;
                        metal = .91f;
                        smooth = .70f;
                    }
                    if (baseMap && (atlas || kind == Finish.Tyre || kind == Finish.AtlasAlloy || kind == Finish.Glass))
                        m.SetTexture("_BaseMap", CitySurfaceSampler.For(baseMap));
                    if (atlas)
                    {
                        m.SetTexture("_DetailAlbedoMap", atlasMasks[kind]);
                        m.SetFloat("_DetailAlbedoMapScale", 1);
                        m.SetColor("_SpecColor", streetPalette[i]);
                    }
                    var normal = source.HasProperty("normalTexture") ? source.GetTexture("normalTexture") : null;
                    if (normal && (atlas || kind == Finish.Tyre))
                    {
                        m.SetTexture("_BumpMap", CitySurfaceSampler.For(normal));
                        if (kind == Finish.Tyre) m.SetFloat("_BumpScale", .7f);
                        m.EnableKeyword("_NORMALMAP");
                    }
                    m.SetColor("_BaseColor", tint);
                    m.SetFloat("_Metallic", metal);
                    m.SetFloat("_Smoothness", smooth);
                    m.SetFloat("_ClearCoatMask", coat);
                    if (paint || coat > 0)
                        m.EnableKeyword("_CLEARCOAT");
                }
                result[i] = m;
            }
            finishSets.Add((source, kind), result);
            return result;
        }

        void PrepareFinishes(int variant)
        {
            civilian = Array.IndexOf(CityTrafficVehicleCatalog.Ids, ModelId) >= 0;
            if (!civilian)
                return;
            civilianLampBlock = new MaterialPropertyBlock();
            lastLampBits = -1;
            foreach (var renderer in GetComponentsInChildren<MeshRenderer>(true))
            {
                Finish kind = Surface(ModelId, renderer.name);
                if (kind == Finish.Original || !renderer.sharedMaterial)
                    continue;
                var set = Finishes(renderer.sharedMaterial, kind);
                if (set.Length > 1)
                    paintedParts.Add((renderer, set));
                else
                    renderer.sharedMaterial = set[0];
            }
            SelectStreetColour(variant);
        }

        void SelectStreetColour(int variant)
        {
            int modelIndex = Array.IndexOf(CityTrafficVehicleCatalog.Ids, ModelId);
            // Stagger the first cars across distinct swatches, then rotate
            // each model's colour as it returns through the traffic pool.
            PaintVariant = (int)((uint)(variant / CityTrafficVehicleCatalog.Ids.Length + modelIndex) % (uint)streetPalette.Length);
            foreach (var part in paintedParts)
                part.renderer.sharedMaterial = part.colours[PaintVariant];
        }

        internal static void CollectFinishes(CityTrafficVehicleSpec spec, NeonVehicleMeshLodBank bank, Action<Material, Mesh, int> add)
        {
            PrepareRotor();add(rotorSteel,rotorMesh,0);
            foreach (var filter in spec.Prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (!mesh || !filter.TryGetComponent<MeshRenderer>(out var renderer))
                    continue;
                var reduced = bank ? bank.Find(mesh)?.lod : null;
                var source = renderer.sharedMaterials;
                for (int slot = 0; slot < source.Length && slot < mesh.subMeshCount; slot++)
                {
                    if (!source[slot])
                        continue;
                    var kind = Surface(spec.Id, renderer.name);
                    // Uniform colours use one GPU program; cache all palette materials here.
                    var material = kind == Finish.Original ? source[slot] : Finishes(source[slot], kind)[0];
                    add(material, mesh, slot);
                    if (reduced && slot < reduced.subMeshCount)
                        add(material, reduced, slot);
                }
            }
            foreach (var binding in spec.Lamps)
            {
                var node = spec.Prefab.transform.Find(binding.RendererPath);
                if (!node || !node.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh)
                    continue;
                add(binding.OffMaterial, filter.sharedMesh, 0);
                add(binding.OnMaterial, filter.sharedMesh, 0);
            }
        }

        internal static void PrepareLensMaterials(Mesh sample, List<Material> temporary, Action<Material, Mesh, int> add)
        {
            // Runtime lens subsets have positions, normals and UV0. Use the
            // same factories as the visible chambers, including the additive pass.
            var opaque = MappedLamp(null, "Civilian mapped lens warmup", Color.red, Texture2D.whiteTexture);
            var overlay = LampOverlay(null, "Civilian overlay warmup", Color.red, Texture2D.whiteTexture);
            temporary.Add(opaque);
            temporary.Add(overlay);
            add(opaque, sample, 0);
            add(overlay, sample, 0);
        }
    }
}

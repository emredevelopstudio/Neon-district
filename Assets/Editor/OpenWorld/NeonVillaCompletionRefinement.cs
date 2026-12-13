#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public static partial class NeonVillaCompletionAuthoring
{
    private const string RefinementGroup = "Architecture and lighting refinement";

    public static void BuildRefinedVillas()
    {
        stone = RequireMaterial("VillaSurfaceRefresh/Honed ivory travertine");
        bronze = RequireMaterial("VillaLuxury/Champagne bronze");
        black = RequireMaterial("VillaLuxury/Graphite");
        glow = RequireMaterial("VillaLuxury/Warm diffuser");
        oak = RequireMaterial("VillaSurfaceRefresh/Natural oak veneer");
        linen = RequireMaterial("VillaSurfaceRefresh/Natural woven wool");
        RefineVilla(false);
        RefineVilla(true);
        RefineMeditationLayout();
        EditRefinement("Assets/Resources/VillaPrivateSuite/RoofPool.prefab", (_, detail) => RefinePool(detail));
        EditRefinement("Assets/Resources/VillaSurfaceRefresh/SecondSurfaceRefresh.prefab", (root, _) =>
        {
            var surface = root.GetComponent<NeonVillaSurfaceRefresh>();
            foreach (var rule in surface.rules)
            {
                if (rule.objectName != "Meditation garage floor") continue;
                var concrete = Clone("Meditation satin concrete", RequireMaterial("Workshop42/brushed_concrete_03"),
                    new Color(.49f, .51f, .52f), .30f, new Vector2(.65f, .65f));
                concrete.SetTexture("_OcclusionMap", RequireMaterial("VillaSurfaceRefresh/Honed graphite stone").GetTexture("_OcclusionMap"));
                concrete.SetFloat("_OcclusionStrength", .12f);
                concrete.SetTextureScale("_MetallicGlossMap", new Vector2(.65f, .65f));
                EditorUtility.SetDirty(concrete);
                rule.material = concrete;
            }
        });
        AssetDatabase.SaveAssets();
        Debug.Log("VILLA REFINEMENT AUTHORED: two villas, pool details and satin showroom floor.");
        NeonVillaSevenBayBuild.Run();
    }

    private static void RefineMeditationLayout()
    {
        const string path = "Assets/Resources/MeditationVillaV2/MeditationVilla.prefab";
        var villa = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var bays = villa.transform.Find("Parking anchors");
            if (bays == null) throw new InvalidOperationException("Missing Meditation parking anchors");
            bool changed = false;
            changed |= AddMeditationBay(bays, 7, NeonMeditationVilla.SeventhBayLocalPosition, NeonMeditationVilla.SeventhBayLocalYaw);
            changed |= AddMeditationBay(bays, 8, NeonMeditationVilla.EighthBayLocalPosition, NeonMeditationVilla.EighthBayLocalYaw);
            var slab = villa.transform.Find("Meditation house floor main");
            // Recess the slab edge above the stair. Its outer edge and the
            // upper landing stay fixed, with more headroom at the handrail.
            if (slab != null && Mathf.Abs(slab.localPosition.x - 1.4f) < .001f &&
                Mathf.Abs(slab.localScale.x - 21.2f) < .001f)
            {
                slab.localPosition += Vector3.right * .13f;
                slab.localScale -= Vector3.right * .26f;
                changed = true;
            }
            if (changed) PrefabUtility.SaveAsPrefabAsset(villa, path);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(villa);
        }
    }

    private static bool AddMeditationBay(Transform bays, int number, Vector3 position, float yaw)
    {
        string name = $"Stellplatz {number}";
        if (bays.Find(name) != null) return false;
        if (bays.childCount != number - 1)
            throw new InvalidOperationException($"Cannot append {name}: unexpected Meditation parking anchor count");
        Group(bays, name, position).localRotation = Quaternion.Euler(0, yaw, 0);
        return true;
    }

    private static Material RequireMaterial(string resource)
    {
        var material = Resources.Load<Material>(resource);
        if (material == null) throw new InvalidOperationException("Missing villa material " + resource);
        return material;
    }

    private static void EditRefinement(string path, Action<GameObject, Transform> edit)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            if (root.transform.Find(RefinementGroup) != null) return;
            var detail = Group(root.transform, RefinementGroup, Vector3.zero);
            edit(root, detail);
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void RefineVilla(bool second)
    {
        string path = Folder + (second ? "Second" : "First") + "VillaCompletion.prefab";
        EditRefinement(path, (root, detail) =>
        {
            float floorHeight = second ? NeonMeditationVilla.HouseFloor : VillaInteriorEnvironment.HouseElevation;
            RefineFront(Group(detail, "Stone entrance and garden edge", Vector3.zero), second);
            RefineRooms(Group(detail, "Room and circulation lighting", Vector3.zero), second, floorHeight);
            if (second)
                RefineAquarium(root.GetComponent<NeonVillaCompletionFinish>(), detail);
            RefineCollectionLighting(Group(detail, "Garage lighting", Vector3.zero), second);
        });
    }

    private static void RefineFront(Transform detail, bool second)
    {
        // Clad the closed piers and the spandrel above the moving gate.
        // All new facade pieces are decorative, outside the existing opening.
        foreach (float side in new[] { -1f, 1f })
        {
            Box(detail, "Recessed bronze gate reveal", new Vector3(side * 4.64f, 2.54f, -14.44f),
                new Vector3(.12f, 4.95f, .22f), bronze);
            for (int i = 0; i < 5; i++)
            {
                float x = side * (5.25f + i * .22f);
                Box(detail, "Timber entry screen slat", new Vector3(x, 2.63f, -14.53f),
                    new Vector3(.115f, 3.92f, .19f), oak);
            }
        }
        Box(detail, "Entry canopy fascia", new Vector3(0, 5.14f, -14.51f),
            new Vector3(9.55f, .25f, .34f), black);
        Box(detail, "Canopy warm underside", new Vector3(0, 5.004f, -14.55f),
            new Vector3(8.85f, .022f, .055f), glow);

        if (!second)
        {
            // This band closes the street-facing edge of the raised pool
            // platform at deck height, leaving the outlook glass above it.
            Box(detail, "Pool terrace structural edge", new Vector3(-1.2f, 7.09f, -13.06f),
                new Vector3(16.32f, .42f, .20f), stone);
            Box(detail, "Pool terrace shadow gap", new Vector3(-1.2f, 6.88f, -13.17f),
                new Vector3(16.32f, .055f, .045f), black);
        }
        else
        {
            Box(detail, "Warm timber roof return", new Vector3(0, 5.34f, -14.49f),
                new Vector3(31.75f, .16f, .10f), oak);
        }
    }

    private static void RefineRooms(Transform detail, bool second, float h)
    {
        // Keep lighting and architectural trim off the walking plane and
        // outside openings. Suite lights fall on their existing furnishings.
        foreach (float x in new[] { -5.2f, 6.7f })
        {
            float y = h + (second ? 3.64f : 2.8f);
            Box(detail, "Suite recessed opal lens", new Vector3(x, y, 38.6f),
                new Vector3(.37f, .034f, .12f), glow);
            Spot(detail, "Suite soft fill", new Vector3(x, y - .045f, 38.6f), 5.0f, 1.35f, 82);
        }
        float hallY = h + (second ? 2.74f : 2.71f);
        foreach (float z in new[] { 33.7f, 35.1f, 36.5f })
        {
            Box(detail, "Hall bronze light channel", new Vector3(0, hallY, z),
                new Vector3(.50f, .048f, .09f), bronze);
            Box(detail, "Hall light diffuser", new Vector3(0, hallY - .031f, z),
                new Vector3(.46f, .018f, .045f), glow);
        }
        if (second)
        {
            Rounded(detail, "Woven reading zone", new Vector3(7.1f, h + .008f, 20.1f),
                new Vector3(5.0f, .025f, 3.3f), .17f, linen);
            for (int i = 0; i < 5; i++)
            {
                float z = 15.1f + i * 1.8f;
                Box(detail, "Recessed stair light", new Vector3(-11.139f, .64f + i * 1.12f, z),
                    new Vector3(.03f, .055f, .20f), glow);
            }
        }
    }

    private static void RefineAquarium(NeonVillaCompletionFinish finish, Transform detail)
    {
        var tank = Group(detail, "Aquarium glazing and reef", Vector3.zero);
        // The existing glass colliders remain the tank boundary. The housing
        // sits over its frame, with reef details behind the glass.
        foreach (float x in new[] { -4.08f, 4.08f })
            Box(tank, "Aquarium bronze jamb", new Vector3(x, 9.24f, 15.27f),
                new Vector3(.16f, 7.28f, .105f), bronze);
        foreach (float y in new[] { 5.82f, 12.88f })
            Box(tank, "Aquarium recessed frame", new Vector3(0, y, 15.27f),
                new Vector3(8.21f, .22f, .10f), black);
        var reef = RequireMaterial("VillaLuxury/Basalt");
        Box(tank, "Raised aquarium substrate", new Vector3(0, 5.81f, 14.79f),
            new Vector3(7.9f, .16f, .75f), stone);
        for (int i = 0; i < 7; i++)
        {
            var rock = Rounded(tank, "Aquarium reef ledge " + i,
                new Vector3(-3.2f + i * 1.05f, 5.89f, 14.78f + .1f * (i % 2)),
                new Vector3(.64f + .12f * (i % 3), .19f + .11f * (i % 3), .43f), .17f, reef);
            rock.transform.localRotation = Quaternion.Euler(0, 11f * i, 0);
        }
        var background = Clone("Aquarium blue-green backdrop", RequireMaterial("VillaSurfaceRefresh/Warm mineral plaster"),
            new Color(.15f, .42f, .47f), .18f, new Vector2(2f, 3f));
        background.EnableKeyword("_EMISSION");
        background.SetColor("_EmissionColor", new Color(.024f, .093f, .109f));
        EditorUtility.SetDirty(background);
        var changes = new System.Collections.Generic.List<NeonVillaCompletionFinish.SurfaceChange>(finish.surfaces)
        {
            new NeonVillaCompletionFinish.SurfaceChange { name = "Aquarium deep water", material = background }
        };
        finish.surfaces = changes.ToArray();
        for (int i = 0; i < 3; i++)
        {
            Spot(tank, "Aquarium shielded blue light", new Vector3((i - 1) * 2.45f, 10f, 14.88f), 5.5f, 2.3f, 48);
            var light = tank.GetChild(tank.childCount - 1).GetComponent<Light>();
            light.color = new Color(.52f, .87f, 1f);
        }
    }

    private static void RefineCollectionLighting(Transform detail, bool second)
    {
        if (!second)
        {
            // The existing pendants remain the main sources. Wash the oxblood
            // panels indirectly and leave the arch, bay and door volumes open.
            foreach (float x in new[] { -11.4f, 0f, 10.7f })
                Spot(detail, "Sa Cala warm gallery wash", new Vector3(x, 4.55f, 11.1f), 5.4f, 1.15f, 64);
            return;
        }
        foreach (float side in new[] { -1f, 1f })
        {
            Box(detail, "Showroom perimeter soffit", new Vector3(side * 15.2f, 5.11f, 0),
                new Vector3(1.1f, .13f, 26.2f), black);
            Box(detail, "Showroom concealed light rail", new Vector3(side * 14.68f, 5.032f, 0),
                new Vector3(.055f, .027f, 25.7f), glow);
            foreach (float z in new[] { -8.4f, 0f, 8.4f })
                Spot(detail, "Showroom wall grazing light", new Vector3(side * 14.95f, 4.97f, z), 5.3f, 1.05f, 58);
        }
    }

    private static void RefinePool(Transform detail)
    {
        // RoofPool is authored in world-oriented local coordinates. The
        // coping and drain slots are outside the water and safety boundary.
        foreach (float x in new[] { -22.02f, -15.98f })
        {
            Box(detail, "Recessed pool drain channel", new Vector3(x, 7.285f, .6f),
                new Vector3(.095f, .012f, 7.10f), black);
            for (int i = 0; i < 16; i++)
                Box(detail, "Brushed drain bridge", new Vector3(x, 7.294f, -2.72f + i * .44f),
                    new Vector3(.095f, .009f, .045f), bronze);
        }
        foreach (float x in new[] { -24.15f, -13.24f })
            Box(detail, "Terrace shadow perimeter joint", new Vector3(x, 7.282f, .8f),
                new Vector3(.027f, .007f, 15.7f), black);
        for (int i = 0; i < 9; i++)
        {
            float z = -6.4f + 1.68f * i;
            float start = z > -3.2f && z < 4.4f ? -15.90f : -24.14f;
            Box(detail, "Limestone terrace transverse joint", new Vector3((start - 13.26f) * .5f, 7.282f, z),
                new Vector3(-13.26f - start, .007f, .018f), stone);
        }
    }
}
#endif

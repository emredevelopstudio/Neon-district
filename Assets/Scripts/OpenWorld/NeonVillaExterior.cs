using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// The actual home interior is elsewhere. This is the physical exterior and
// drive-in portal in the open world; the old workshop floor remains drivable.
public sealed class NeonVillaExterior : MonoBehaviour
{
    public static Vector3 EntranceCenter => NeonExactPoiLayout.Home(new Vector3(-12f, 0f, 2f));
    private readonly List<Material> materials = new List<Material>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        if (FindFirstObjectByType<NeonVillaExterior>() != null || GameObject.Find("Garage floor") == null) return;
        new GameObject("Villa exterior").AddComponent<NeonVillaExterior>();
    }

    private IEnumerator Start()
    {
        // Other AfterSceneLoad installers first finish creating their workshop
        // decorations. Preserve the original scene and physical driveway.
        yield return null;
        HideOldWorkshop();
        BuildVilla();
        RetireOverlappingShell();
        gameObject.AddComponent<SaCalaExteriorPlanting>();
        gameObject.AddComponent<SaCalaExteriorRoofDetails>();
        gameObject.AddComponent<NeonVillaRoofAccess>();
        gameObject.AddComponent<SaCalaPoolSurface>();
    }

    // The former facade was a smaller visual shell inside the new garage.
    // Only this villa's overlapping shell objects are disabled; world objects,
    // the real gate, roof deck and the original scene remain untouched.
    private void RetireOverlappingShell()
    {
        var interior = NeonExactPoiLayout.Home(new Bounds(new Vector3(-26f,2.75f,2f), new Vector3(27.7f,5.4f,31.6f)));
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null || renderer.name.StartsWith("Roof ") || renderer.name.StartsWith("Villa upper roof")) continue;
            Bounds b=renderer.bounds;
            if (b.max.y < .15f || !b.Intersects(interior)) continue;
            renderer.enabled=false;
            foreach(Collider collider in renderer.GetComponents<Collider>()) collider.enabled=false;
        }
    }

    private void HideOldWorkshop()
    {
        var environment = GameObject.Find("Neon District Environment");
        if (environment != null)
        {
            string[] names = { "Workshop back wall", "Workshop north wall", "Workshop south wall", "Garage roof",
                "Garage front beam", "Garage corner", "Front sign panel", "Front sign accent", "Workshop sign",
                "Cabinet", "Cabinet door", "Cabinet handle", "Lift post", "Lift pad", "Tool cabinet", "Tool drawer",
                "Tyre stack", "Bay floor line", "Ceiling strip", "Garage fill light" };
            var hidden = new HashSet<string>(names);
            foreach (Transform child in environment.transform)
                if (hidden.Contains(child.name)) child.gameObject.SetActive(false);
        }
        foreach (string name in new[] { "Workshop visual improvements", "Home garage extension", "Workshop night entrance lighting", "Tuning workshop sign" })
        {
            var item = GameObject.Find(name);
            if (item != null) item.SetActive(false);
        }
    }

    private Material Surface(string name, Color color, float metallic = 0f, float smooth = .3f, Color? emission = null)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        var material = new Material(shader) { name = "Villa " + name, color = color };
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smooth);
        if (emission.HasValue)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission.Value);
        }
        materials.Add(material);
        return material;
    }

    private void BuildVilla()
    {
        var plaster = Surface("ibiza white plaster", new Color(.91f, .90f, .87f), 0f, .19f);
        var white = Surface("white render", new Color(.96f, .95f, .92f), 0f, .22f);
        var stone = Surface("stone", new Color(.35f, .32f, .29f), 0f, .22f);
        var timber = Surface("walnut", new Color(.31f, .18f, .10f), 0f, .30f);
        var frame = Surface("black metal", new Color(.075f, .08f, .08f), .5f, .52f);
        var glazing = Surface("reflective glass", new Color(.18f, .30f, .34f), .3f, .88f);
        var paving = Surface("paving", new Color(.39f, .39f, .36f), 0f, .15f);
        var foliage = Surface("foliage", new Color(.16f, .25f, .14f), 0f, .15f);
        var lamp = Surface("warm light", new Color(1f, .86f, .64f), 0f, .5f, new Color(1f, .65f, .32f) * 2f);

        // Open garage port faces the road (+X). Nothing solid crosses its clear
        // center: the transition trigger can be reached by driving inside.
        Box("Villa garage west wall", new Vector3(-24.2f, 1.75f, 1.3f), new Vector3(.35f, 3.5f, 15.5f), stone, true);
        Box("Villa garage south wall", new Vector3(-18.1f, 1.75f, -6.4f), new Vector3(12.4f, 3.5f, .35f), stone, true);
        Box("Villa garage north wall", new Vector3(-18.1f, 1.75f, 8.9f), new Vector3(12.4f, 3.5f, .35f), stone, true);
        Box("Garage port south pier", new Vector3(-12f, 1.7f, -4.15f), new Vector3(.8f, 3.4f, 4.4f), plaster, true);
        Box("Garage port north pier", new Vector3(-12f, 1.7f, 7.35f), new Vector3(.8f, 3.4f, 3.1f), plaster, true);
        Box("Garage port header", new Vector3(-12f, 3.22f, 2f), new Vector3(.85f, .56f, 8f), frame, true);
        Box("Garage entrance threshold", new Vector3(-11.9f, .043f, 2f), new Vector3(1.0f, .015f, 8f), paving, false);
        Box("Garage entrance soffit", new Vector3(-12.2f, 3.50f, 2f), new Vector3(2.5f, .18f, 8f), white, false);
        foreach (float z in new[] { -.8f, 2f, 4.8f })
            Box("Garage downlight", new Vector3(-11.9f, 3.395f, z), new Vector3(.28f, .025f, .28f), lamp, false);

        // Asymmetric second story and deep projecting rooflines give the house
        // a legible residential silhouette rather than a workshop shed.
        Box("Villa upper volume", new Vector3(-18.8f, 5.18f, .8f), new Vector3(11.1f, 3.35f, 16f), white, true);
        Box("Villa upper roof", new Vector3(-18.7f, 6.95f, .8f), new Vector3(12.5f, .28f, 17.5f), white, true);
        Box("Villa upper roof cap", new Vector3(-18.7f, 7.16f, .8f), new Vector3(12.1f, .16f, 17.1f), white, false);
        // A continuous ribbon of glazing spans the upper facade. These are
        // exterior decorative panels on the existing shell, not a new passage.
        Box("Villa garage upper window", new Vector3(-13.22f, 5.22f, .8f), new Vector3(.07f, 2.65f, 14.1f), glazing, false);
        FrameWindow(-13.15f, 5.22f, .8f, 2.65f, 14.1f, frame, 5);
        Box("Villa balcony ledge", new Vector3(-12.75f, 3.98f, 1.1f), new Vector3(1.65f, .18f, 10.2f), plaster, false);
        Box("Balcony handrail", new Vector3(-12.08f, 4.9f, 1.1f), new Vector3(.08f, .08f, 10f), frame, false);
        foreach (float z in new[] { -3.8f, -1.3f, 1.1f, 3.5f, 6f })
            Box("Balcony upright", new Vector3(-12.08f, 4.43f, z), new Vector3(.08f, .96f, .08f), frame, false);

        // Living wing, with the entrance door set beside a large picture window.
        // Keep the existing living wing silhouette, but leave a true clear
        // opening through the front-door bay rather than a solid collider.
        Box("Villa living wing south", new Vector3(-18.7f, 2.45f, 9.17f), new Vector3(11f, 4.9f, .54f), plaster, true);
        Box("Villa living wing north", new Vector3(-18.7f, 2.45f, 14.365f), new Vector3(11f, 4.9f, 5.87f), plaster, true);
        Box("Villa living wing entrance lintel", new Vector3(-18.7f, 3.925f, 10.45f), new Vector3(11f, 1.95f, 2.02f), plaster, true);
        Box("Villa living roof", new Vector3(-18.7f, 4.98f, 13.1f), new Vector3(12f, .22f, 9.4f), white, true);
        Box("Villa living roof cap", new Vector3(-18.7f, 5.16f, 13.1f), new Vector3(11.7f, .14f, 9.1f), white, false);
        Box("Villa living picture window", new Vector3(-13.17f, 2.43f, 14.78f), new Vector3(.08f, 3.55f, 5.05f), glazing, false);
        FrameWindow(-13.11f, 2.43f, 14.78f, 3.55f, 5.05f, frame, 2);
        foreach (float side in new[] { -1f, 1f })
            Box("Villa front door jamb", new Vector3(-13.12f, 1.53f, 10.45f + side * 1.04f), new Vector3(.18f, 3.05f, .12f), frame, false);
        Box("Villa front door frame top", new Vector3(-13.12f, 3.0f, 10.45f), new Vector3(.18f, .12f, 2.2f), frame, false);
        var frontHinge = new GameObject("Villa front exterior door hinge").transform;
        frontHinge.SetParent(transform, false);
        frontHinge.position = NeonExactPoiLayout.Home(new Vector3(-13.01f, 0f, 9.54f));
        var frontLeaf = Box("Villa front door", new Vector3(-13.01f, 1.52f, 10.45f), new Vector3(.08f, 2.8f, 1.82f), timber, true);
        frontLeaf.transform.SetParent(frontHinge, true);
        var frontHandle = Box("Villa front door handle", new Vector3(-12.93f, 1.35f, 11.13f), new Vector3(.09f, .54f, .055f), lamp, false);
        frontHandle.transform.SetParent(frontHinge, true);
        Box("Villa entrance canopy", new Vector3(-12.35f, 3.15f, 10.45f), new Vector3(1.8f, .16f, 3.4f), frame, false);
        Box("Villa entry step", new Vector3(-12.0f, .075f, 10.45f), new Vector3(2.4f, .12f, 3.5f), paving, false);
        foreach (float z in new[] { 9.05f, 11.85f, 16.9f })
        {
            Box("Villa wall lantern", new Vector3(-13.02f, 2.65f, z), new Vector3(.20f, .56f, .22f), frame, false);
            Box("Villa wall lantern glow", new Vector3(-12.9f, 2.65f, z), new Vector3(.035f, .38f, .14f), lamp, false);
        }

        // A quiet forecourt and planting frame the entrance without narrowing it.
        Box("Villa forecourt", new Vector3(-10.1f, .041f, 2f), new Vector3(4.7f, .012f, 10.6f), paving, false);
        for (float z = -3f; z <= 7f; z += 2f)
            Box("Forecourt joint", new Vector3(-10f, .049f, z), new Vector3(4.4f, .007f, .025f), stone, false);
        foreach (float z in new[] { -7.1f, 18f })
        {
            Box("Villa planter", new Vector3(-13.35f, .43f, z), new Vector3(1.8f, .86f, 2.2f), plaster, true);
            for (int i = 0; i < 3; i++)
            {
                var shrub = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                shrub.name = "Villa clipped planting";
                shrub.transform.SetParent(transform, false);
                shrub.transform.position = NeonExactPoiLayout.Home(new Vector3(-13.35f, 1.05f + .08f * (i % 2), z + (i - 1) * .6f));
                shrub.transform.localScale = new Vector3(1.05f, .75f, .9f);
                shrub.GetComponent<Renderer>().sharedMaterial = foliage;
                Destroy(shrub.GetComponent<Collider>());
            }
        }
        // Low-profile paving connects the pedestrian entry with the forecourt.
        // All decorative surfaces are non-colliding; leave both portals clear.
        Box("Villa entry path", new Vector3(-9.4f, .044f, 10.45f), new Vector3(5.0f, .012f, 2.4f), paving, false);
        foreach (float x in new[] { -11.1f, -10.25f, -9.4f, -8.55f, -7.7f })
            Box("Entry paving joint", new Vector3(x, .052f, 10.45f), new Vector3(.022f, .006f, 2.32f), stone, false);
        foreach (float z in new[] { 9.24f, 11.66f })
            Box("Entry path edge", new Vector3(-9.4f, .052f, z), new Vector3(4.9f, .006f, .04f), stone, false);

        // Small garden beds frame the building beyond the vehicle and entry paths.
        foreach (float z in new[] { -8.75f, 19.4f })
        {
            // 2026-12-04: the garage hall now covers the inner part of the south bed (exterior x < -11.85);
            // its stone showed as a grey patch on the garage floor. Only the strip outside the hall wall stays.
            float west = z < 0f ? -11.85f : -17.4f;
            Box("Villa landscape bed", new Vector3((west - 10.4f) * .5f, .046f, z), new Vector3(-10.4f - west, .014f, 2.15f), stone, false);
            Box("Villa landscape border", new Vector3(-10.45f, .055f, z), new Vector3(.08f, .02f, 2.15f), plaster, false);
            foreach (float x in new[] { -16.2f, -14.8f, -13.4f, -12f, -10.9f })
            {
                var plant = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                plant.name = "Villa garden planting";
                plant.transform.SetParent(transform, false);
                plant.transform.position = NeonExactPoiLayout.Home(new Vector3(x, .40f, z));
                plant.transform.localScale = new Vector3(.75f, .72f, .75f);
                plant.GetComponent<Renderer>().sharedMaterial = foliage;
                Destroy(plant.GetComponent<Collider>());
            }
        }

        // Balcony infill and roofline trim retain the original facade silhouette.
        foreach (float z in new[] { -2.55f, -.1f, 2.3f, 4.75f })
            Box("Balcony dark glass infill", new Vector3(-12.10f, 4.45f, z), new Vector3(.025f, .70f, 2.25f), glazing, false);
        Box("Villa living fascia", new Vector3(-12.68f, 4.87f, 13.1f), new Vector3(.06f, .20f, 9.2f), timber, false);
        Box("Villa upper fascia", new Vector3(-12.42f, 6.82f, .8f), new Vector3(.06f, .18f, 17.2f), timber, false);
        // Light stone and restrained trim sit on the existing exterior shell;
        // all decorative layers leave the door and vehicle opening unobstructed.
        var sandstone = Surface("light limestone", new Color(.79f, .77f, .72f), 0f, .16f);
        var warmWood = Surface("light oak", new Color(.50f, .39f, .27f), 0f, .23f);
        var palmLeaf = Surface("tropical leaf", new Color(.15f, .31f, .13f), 0f, .15f);
        var palmLeafLight = Surface("tropical leaf light", new Color(.24f, .39f, .17f), 0f, .14f);
        var palmBark = Surface("palm bark", new Color(.36f, .31f, .23f), 0f, .13f);

        // Slim stone seams and a deep wood edge add scale to the residential
        // facade without placing another wall across the garage opening.
        foreach (float z in new[] { -5.5f, -4.4f, -3.3f, -2.3f, 6.15f, 7.2f, 8.25f })
            Box("Garage limestone vertical seam", new Vector3(-11.585f, 1.65f, z), new Vector3(.018f, 3.1f, .025f), sandstone, false);
        foreach (float y in new[] { .62f, 1.42f, 2.22f, 3.02f })
        {
            Box("Garage limestone south course", new Vector3(-11.58f, y, -4.14f), new Vector3(.018f, .025f, 4.25f), sandstone, false);
            Box("Garage limestone north course", new Vector3(-11.58f, y, 7.35f), new Vector3(.018f, .025f, 2.9f), sandstone, false);
        }
        Box("Garage timber fascia", new Vector3(-11.54f, 3.35f, 2f), new Vector3(.06f, .24f, 8f), warmWood, false);
        Box("Residential window sill", new Vector3(-13.02f, .61f, 14.78f), new Vector3(.36f, .12f, 5.3f), sandstone, false);
        Box("Residential window header", new Vector3(-13.03f, 4.28f, 14.78f), new Vector3(.28f, .12f, 5.3f), sandstone, false);
        foreach (float z in new[] { 12.50f, 12.72f, 12.94f, 13.16f })
            Box("Villa teak privacy screen", new Vector3(-13.035f, 2.35f, z), new Vector3(.12f, 2.55f, .09f), warmWood, false);
        foreach (float x in new[] { -12.93f, -12.60f, -12.27f, -11.94f, -11.61f })
            Box("Villa entry canopy teak rib", new Vector3(x, 3.045f, 10.45f), new Vector3(.08f, .07f, 3.24f), warmWood, false);

        // Palms are set back from both usable approaches.
        BuildPalm(new Vector3(-15.8f, .05f, -8.75f), 3.8f, palmBark, palmLeaf, palmLeafLight);
        BuildPalm(new Vector3(-15.8f, .05f, 19.4f), 4.25f, palmBark, palmLeaf, palmLeafLight);

        // The world-side rooftop is the actual city-view terrace. Its separate
        // access component supplies the walkable surface and safety boundaries.
        var poolWater = Surface("roof pool water", new Color(.09f, .32f, .36f), .05f, .72f);
        var poolHighlight = Surface("roof pool reflection", new Color(.40f, .70f, .72f), 0f, .55f);
        Box("Roof terrace teak deck", new Vector3(-18.7f, 7.255f, .8f), new Vector3(11.5f, .025f, 16.5f), warmWood, false);
        for (float z = -7.1f; z <= 8.7f; z += .40f)
            Box("Roof deck plank seam", new Vector3(-18.7f, 7.270f, z), new Vector3(11.4f, .004f, .018f), timber, false);
        Box("Roof pool water", new Vector3(-19f, 7.288f, .6f), new Vector3(5.4f, .028f, 7.0f), poolWater, false);
        foreach (float x in new[] { -21.8f, -16.2f })
            Box("Roof pool white coping", new Vector3(x, 7.32f, .6f), new Vector3(.20f, .14f, 7.3f), white, false);
        foreach (float z in new[] { -3f, 4.2f })
            Box("Roof pool white coping", new Vector3(-19f, 7.32f, z), new Vector3(5.8f, .14f, .20f), white, false);
        foreach (float z in new[] { -2f, -.5f, 1f, 2.5f })
            Box("Roof pool glint", new Vector3(-19f, 7.306f, z), new Vector3(4.7f, .004f, .022f), poolHighlight, false);
        // White roofline and fine metal balustrade remain inside the existing
        // roof footprint, visually framing the raised private terrace.
        foreach (float z in new[] { -7.5f, 9.1f })
            Box("Roof terrace end parapet", new Vector3(-18.7f, 7.42f, z), new Vector3(11.8f, .36f, .15f), white, false);
        Box("Roof terrace west parapet", new Vector3(-24.5f, 7.42f, .8f), new Vector3(.15f, .36f, 16.6f), white, false);
        Box("Roof terrace front parapet", new Vector3(-12.9f, 7.42f, .8f), new Vector3(.15f, .36f, 16.6f), white, false);
        foreach (float z in new[] { -6.8f, -4.3f, -1.8f, .7f, 3.2f, 5.7f, 8.2f })
            Box("Roof terrace railing post", new Vector3(-12.9f, 7.87f, z), new Vector3(.06f, .70f, .06f), frame, false);
        Box("Roof terrace handrail", new Vector3(-12.9f, 8.2f, .8f), new Vector3(.06f, .07f, 16f), frame, false);
        var lightObject = new GameObject("Villa entrance illumination");
        lightObject.transform.SetParent(transform, false);
        lightObject.transform.position = NeonExactPoiLayout.Home(new Vector3(-11.5f, 3.1f, 2f));
        var light = lightObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, .76f, .52f);
        light.intensity = 5f;
        light.range = 11f;
        light.shadows = LightShadows.None;
    }

    // Rendering-only landscaping: the existing terrain and passage colliders
    // remain authoritative. Rounded narrow leaves avoid block-shaped palms.
    private void BuildPalm(Vector3 ground, float height, Material bark, Material leaves, Material highlights)
    {
        const int segments = 7;
        for (int i = 0; i < segments; i++)
        {
            float t = (i + .5f) / segments;
            var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.name = "Villa palm trunk";
            trunk.transform.SetParent(transform, false);
            trunk.transform.position = NeonExactPoiLayout.Home(ground + new Vector3(.14f * t, height * t, 0f));
            float radius = Mathf.Lerp(.22f, .13f, t);
            trunk.transform.localScale = new Vector3(radius * 2f, height / segments * .505f, radius * 2f);
            trunk.GetComponent<Renderer>().sharedMaterial = bark;
            Destroy(trunk.GetComponent<Collider>());
        }
        Vector3 crown = ground + new Vector3(.14f, height, 0f);
        for (int i = 0; i < 10; i++)
        {
            float angle = i * Mathf.PI * 2f / 10f;
            Vector3 direction = new Vector3(Mathf.Cos(angle), .18f, Mathf.Sin(angle)).normalized;
            var leaf = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            leaf.name = "Villa palm frond";
            leaf.transform.SetParent(transform, false);
            leaf.transform.position = NeonExactPoiLayout.Home(crown + direction * .72f);
            leaf.transform.rotation = Quaternion.FromToRotation(Vector3.up, direction);
            leaf.transform.localScale = new Vector3(.25f, .8f, .075f);
            leaf.GetComponent<Renderer>().sharedMaterial = (i % 3 == 0) ? highlights : leaves;
            Destroy(leaf.GetComponent<Collider>());
        }
    }

    private void FrameWindow(float x, float y, float z, float height, float width, Material frame, int divisions)
    {
        foreach (float side in new[] { -1f, 1f })
        {
            Box("Window vertical frame", new Vector3(x, y, z + side * width * .5f), new Vector3(.08f, height + .14f, .10f), frame, false);
            Box("Window horizontal frame", new Vector3(x, y + side * height * .5f, z), new Vector3(.08f, .10f, width), frame, false);
        }
        for (int i = 1; i <= divisions; i++)
            Box("Window mullion", new Vector3(x, y, z - width * .5f + width * i / (divisions + 1)), new Vector3(.08f, height, .06f), frame, false);
    }

    private GameObject Box(string name, Vector3 position, Vector3 scale, Material material, bool collider)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        part.transform.SetParent(transform, false);
        part.transform.SetPositionAndRotation(NeonExactPoiLayout.Home(position), Quaternion.identity);
        part.transform.localScale = scale;
        part.GetComponent<Renderer>().sharedMaterial = material;
        if (!collider) Destroy(part.GetComponent<Collider>());
        return part;
    }

    private void OnDestroy()
    {
        foreach (var material in materials) if (material != null) Destroy(material);
    }
}

using UnityEngine;
using UnityEngine.SceneManagement;

// Adds a walkable extension to the existing workshop in the open-world scene.
// The original road entrance and the original floor (used by tuning) stay intact.
public sealed class NeonGarageExtension : MonoBehaviour
{
    public static readonly Vector3 LiftCenter = new Vector3(-18f, 0.035f, 2f);
    public static readonly Vector3 DynoCenter = new Vector3(-42f, 0.035f, 2f);

    // The former open workshop extension is kept for reference; the villa now uses a separate interior.
    private static void Install()
    {
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        if (GameObject.Find("Garage floor") == null || FindFirstObjectByType<NeonGarageExtension>() != null) return;
        new GameObject("Home garage extension").AddComponent<NeonGarageExtension>();
    }

    private void Awake()
    {
        GameObject floor = GameObject.Find("Garage floor");
        GameObject rearWall = GameObject.Find("Workshop back wall");
        GameObject sideWall = GameObject.Find("Workshop south wall");
        GameObject roof = GameObject.Find("Garage roof");
        if (floor == null || rearWall == null || sideWall == null || roof == null)
        {
            Debug.LogWarning("Garage extension requires the original workshop geometry.");
            return;
        }
        Material floorMaterial = floor.GetComponent<Renderer>().sharedMaterial;
        Material wallMaterial = sideWall.GetComponent<Renderer>().sharedMaterial;
        Material roofMaterial = roof.GetComponent<Renderer>().sharedMaterial;
        GameObject cabinetDoor = GameObject.Find("Cabinet door");
        Material steelMaterial = cabinetDoor != null ? cabinetDoor.GetComponent<Renderer>().sharedMaterial : roofMaterial;
        GameObject line = GameObject.Find("Bay floor line");
        Material stripeMaterial = line != null ? line.GetComponent<Renderer>().sharedMaterial : steelMaterial;
        GameObject ceilingStrip = GameObject.Find("Ceiling strip");
        Material lightMaterial = ceilingStrip != null ? ceilingStrip.GetComponent<Renderer>().sharedMaterial : steelMaterial;
        GameObject storefrontWindow = GameObject.Find("Storefront window");
        Material windowMaterial = storefrontWindow != null ? storefrontWindow.GetComponent<Renderer>().sharedMaterial : steelMaterial;

        // Clear the old back wall and move its existing cupboards to the new rear.
        // Keep their relative positions and colliders, leaving the central drive aisle open.
        Transform originalRoot = rearWall.transform.parent;
        if (originalRoot != null)
        {
            foreach (Transform part in originalRoot.GetComponentsInChildren<Transform>(true))
            {
                if ((part.name == "Cabinet" || part.name == "Cabinet door" || part.name == "Cabinet handle") &&
                    part.position.x < -23f && part.position.x > -24.5f)
                    part.position += Vector3.left * 23f;
            }
        }
        rearWall.SetActive(false);

        Box("Extension floor", new Vector3(-36.25f, -0.015f, 2f), new Vector3(23.5f, 0.1f, 18f), floorMaterial, true);
        Box("Extension south wall", new Vector3(-36.25f, 2.6f, -7f), new Vector3(23.5f, 5.2f, 0.35f), wallMaterial, true);
        // An open doorway at x=-35..-31 connects the workshop and living room.
        Box("Extension north wall west", new Vector3(-41.5f, 2.6f, 11f), new Vector3(13f, 5.2f, 0.35f), wallMaterial, true);
        Box("Extension north wall east", new Vector3(-27.75f, 2.6f, 11f), new Vector3(6.5f, 5.2f, 0.35f), wallMaterial, true);
        Box("Living room doorway lintel", new Vector3(-33f, 3.8f, 11f), new Vector3(4f, 2.8f, 0.35f), wallMaterial, true);
        Box("Extension rear wall", new Vector3(-48f, 2.6f, 2f), new Vector3(0.35f, 5.2f, 18f), wallMaterial, true);
        Box("Extension roof", new Vector3(-36.25f, 5.25f, 2f), new Vector3(23.5f, 0.30f, 18.4f), roofMaterial, true);
        BuildLivingRoom(floorMaterial, wallMaterial, roofMaterial, steelMaterial, lightMaterial, windowMaterial);

        // Parking outlines are flush to the floor and don't obstruct wheels or feet.
        foreach (float x in new[] { -30f, -37f, -44f })
        foreach (float z in new[] { -3f, 7f })
        {
            Box("Parking bay side", new Vector3(x - 1.45f, 0.041f, z), new Vector3(0.045f, 0.01f, 4.8f), stripeMaterial, false);
            Box("Parking bay side", new Vector3(x + 1.45f, 0.041f, z), new Vector3(0.045f, 0.01f, 4.8f), stripeMaterial, false);
            Box("Parking bay end", new Vector3(x, 0.041f, z + (z < 2f ? -2.4f : 2.4f)), new Vector3(2.9f, 0.01f, 0.045f), stripeMaterial, false);
        }

        var lift = new GameObject("Garage Lift Area");
        lift.transform.SetParent(transform, false);
        lift.transform.position = LiftCenter;
        var dyno = new GameObject("Garage Dyno Area");
        dyno.transform.SetParent(transform, false);
        dyno.transform.position = DynoCenter;
        // A shallow, flush test bed is visual-only: a driven car can cross it.
        Box("Dyno test bed", new Vector3(-42f, 0.038f, 2f), new Vector3(5.8f, 0.006f, 2.7f), roofMaterial, false);
        foreach (float x in new[] { -43.25f, -40.75f })
        foreach (float z in new[] { 1.15f, 2.85f })
            Box("Dyno roller", new Vector3(x, 0.045f, z), new Vector3(0.6f, 0.008f, 0.65f), steelMaterial, false);
        foreach (float z in new[] { 0.55f, 3.45f })
            Box("Dyno safety line", new Vector3(-42f, 0.041f, z), new Vector3(5.8f, 0.01f, 0.08f), stripeMaterial, false);

        foreach (float x in new[] { -28f, -35f, -42f })
        {
            foreach (float z in new[] { -3f, 2f, 7f })
                Box("Extension ceiling strip", new Vector3(x, 5.03f, z), new Vector3(4f, 0.035f, 0.16f), lightMaterial, false);
            var lamp = new GameObject("Extension fill light");
            lamp.transform.SetParent(transform, false);
            lamp.transform.position = new Vector3(x, 4.3f, 2f);
            var illumination = lamp.AddComponent<Light>();
            illumination.type = LightType.Point;
            illumination.color = new Color(1f, 0.94f, 0.8f);
            illumination.intensity = 18f;
            illumination.range = 15f;
            illumination.shadows = LightShadows.None;
        }
    }

    private void BuildLivingRoom(Material floor, Material wall, Material dark, Material metal, Material lampMaterial, Material glass)
    {
        // The room adjoins the north side of the extension. Its entrance is
        // between parking bays, and all furnishings stay clear of that opening.
        Box("Living room floor", new Vector3(-36.25f, -0.015f, 16f), new Vector3(23.5f, 0.1f, 10f), floor, true);
        Box("Living room west wall", new Vector3(-48f, 2.6f, 16f), new Vector3(0.35f, 5.2f, 10f), wall, true);
        Box("Living room east wall", new Vector3(-24.5f, 2.6f, 16f), new Vector3(0.35f, 5.2f, 10f), wall, true);
        // The large recess and surrounding frame suggest a window on the far wall.
        Box("Living room rear wall west", new Vector3(-45.5f, 2.6f, 21f), new Vector3(5f, 5.2f, 0.35f), wall, true);
        Box("Living room rear wall east", new Vector3(-31.25f, 2.6f, 21f), new Vector3(13.5f, 5.2f, 0.35f), wall, true);
        Box("Living room window sill", new Vector3(-40.5f, 0.6f, 21f), new Vector3(5f, 1.2f, 0.35f), wall, true);
        Box("Living room window lintel", new Vector3(-40.5f, 4.25f, 21f), new Vector3(5f, 1.9f, 0.35f), wall, true);
        Box("Living room window", new Vector3(-40.5f, 2.25f, 21f), new Vector3(5f, 2.1f, 0.12f), glass, true);
        Box("Living room roof", new Vector3(-36.25f, 5.25f, 16f), new Vector3(23.5f, 0.3f, 10.3f), dark, true);

        Box("Sofa seat", new Vector3(-43f, 0.45f, 15f), new Vector3(3.7f, 0.65f, 1.25f), dark, true);
        Box("Sofa back", new Vector3(-43f, 1.0f, 15.55f), new Vector3(3.7f, 0.75f, 0.25f), dark, true);
        Box("Sofa left arm", new Vector3(-44.75f, 0.75f, 15f), new Vector3(0.2f, 0.8f, 1.25f), dark, false);
        Box("Sofa right arm", new Vector3(-41.25f, 0.75f, 15f), new Vector3(0.2f, 0.8f, 1.25f), dark, false);
        Box("Coffee table top", new Vector3(-43f, 0.55f, 13.2f), new Vector3(2f, 0.12f, 0.9f), metal, true);
        foreach (float x in new[] { -43.75f, -42.25f })
            Box("Coffee table leg", new Vector3(x, 0.27f, 13.2f), new Vector3(0.1f, 0.54f, 0.7f), dark, false);
        Box("Living room media console", new Vector3(-46.9f, 0.5f, 18.5f), new Vector3(0.75f, 1f, 2.7f), dark, true);
        Box("Living room screen", new Vector3(-47.75f, 1.85f, 18.5f), new Vector3(0.08f, 1.3f, 2.3f), dark, false);
        Box("Living room shelf", new Vector3(-25.1f, 1.0f, 18.3f), new Vector3(0.9f, 1.9f, 3f), dark, true);
        for (int i = 0; i < 3; i++)
            Box("Shelf edge", new Vector3(-25.58f, 0.55f + i * 0.55f, 18.3f), new Vector3(0.05f, 0.08f, 2.8f), metal, false);

        foreach (float x in new[] { -43f, -34f, -27f })
            Box("Living room ceiling strip", new Vector3(x, 5.03f, 16f), new Vector3(3.5f, 0.035f, 0.16f), lampMaterial, false);
        var lightObject = new GameObject("Living room warm light");
        lightObject.transform.SetParent(transform, false);
        lightObject.transform.position = new Vector3(-36f, 4.35f, 16f);
        var light = lightObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.83f, 0.65f);
        light.intensity = 24f;
        light.range = 18f;
        light.shadows = LightShadows.None;
    }

    private void Box(string name, Vector3 position, Vector3 size, Material material, bool collider)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        part.transform.SetParent(transform, false);
        part.transform.position = position;
        part.transform.localScale = size;
        part.GetComponent<Renderer>().sharedMaterial = material;
        if (!collider) Destroy(part.GetComponent<Collider>());
    }
}

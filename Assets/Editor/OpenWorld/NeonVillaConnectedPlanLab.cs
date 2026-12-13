#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// EDITOR LAB ONLY. Uses the actual existing villa and furniture in a new,
// unsaved isolated scene. It does not alter gameplay, streaming, saves or the
// authored scene. The candidate is not a verified Sa-Cala reconstruction.
[InitializeOnLoad]
public static class NeonVillaConnectedPlanLab
{
    private const string Flag = "NeonVillaConnectedPlanLab.Running";
    static NeonVillaConnectedPlanLab() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("A graphics device is required for the diagnostic screenshots.");
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception error)
        {
            Debug.LogError("VILLA CONNECTED LAB NOT STARTED: " + error);
            if (SessionState.GetBool(Flag, false))
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                { NeonPhase5AIsolatedPrefs.Complete(Flag, false); return; }
                NeonPhase5AIsolatedPrefs.End(Flag);
            }
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP unsaved villa floorplan laboratory").AddComponent<NeonVillaConnectedPlanLabRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool pass) { NeonPhase5AIsolatedPrefs.Complete(Flag, pass); }
}

public sealed class NeonVillaConnectedPlanLabRunner : MonoBehaviour
{
    private static readonly string[] VehicleIds = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
    private IEnumerator Start()
    {
        if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false) || SceneManager.GetActiveScene().path != "" ||
            FindFirstObjectByType<NeonSaveSystem>() != null)
        { Debug.LogError("VILLA CONNECTED LAB FAIL: Scene or save isolation missing."); NeonVillaConnectedPlanLab.Finish(false); yield break; }
        VillaInteriorEnvironment villa = null;
        bool initialized = false;
        try
        {
            villa = VillaInteriorEnvironment.EnsureCreated();
            new GameObject("TEMP source exterior for actual door and facade diagnostics").AddComponent<NeonVillaExterior>();
            initialized = true;
        }
        catch (Exception error)
        {
            Debug.LogError("VILLA CONNECTED LAB INITIALIZATION FAIL: " + error);
            NeonVillaConnectedPlanLab.Finish(false);
        }
        if (!initialized || villa == null) yield break;
        for (int i = 0; i < 6; i++) yield return null;
        yield return new WaitForFixedUpdate();
        try
        {
            if (villa == null || villa.GarageFloor == null) throw new InvalidOperationException("Original garage missing.");
            Transform root = villa.transform;
            Transform exterior = FindFirstObjectByType<NeonVillaExterior>().transform;
            Transform originalDoor = DirectOrChild(exterior, "Villa front door");
            if (originalDoor == null || originalDoor.GetComponent<BoxCollider>() == null)
                throw new InvalidOperationException("The actual exterior door and collider are required.");
            Physics.SyncTransforms();
            Transform wing = RelocateExistingHouse(root);
            BuildOpeningsAndFoyer(root, originalDoor, out Transform entryHinge);
            Physics.SyncTransforms();
            CheckExistingModels(wing);
            ValidateActualBayEnvelopes(villa);
            TestRoutes(root, entryHinge);
            CaptureViews(root);
            ReportUnresolvedFacade(exterior);
            Debug.Log("VILLA CONNECTED LAB PASS: actual furnished rooms and garage rearranged only in an unsaved isolated Playmode scene. Candidate doorway, passages, pedestrian routes and four vehicle envelopes checked. This is not production gameplay, a live exterior, a drive test, save compatibility or Sa-Cala geometric verification.");
            NeonVillaConnectedPlanLab.Finish(true);
        }
        catch (Exception error)
        { Debug.LogError("VILLA CONNECTED LAB FAIL: " + error); NeonVillaConnectedPlanLab.Finish(false); }
    }

    private static Transform RelocateExistingHouse(Transform root)
    {
        // This old experimental layout was measured for a 24 m garage with
        // two columns of parking. A wider production showroom invalidates its
        // hard-coded walls and paths; abort until a fresh plan is measured.
        Transform eastWall = DirectOrChild(root, "Garage east wall");
        if (eastWall == null || Mathf.Abs(eastWall.localPosition.x - 12f) > .01f)
            throw new InvalidOperationException("Connected-plan laboratory needs remeasurement for the widened production garage; no candidate may be certified from the old geometry.");
        VillaInteriorEnvironment villa = root.GetComponent<VillaInteriorEnvironment>();
        Transform wing = villa != null ? villa.HouseWingRoot : null;
        if (wing == null || wing.parent != root || wing.localPosition != Vector3.zero ||
            wing.localRotation != Quaternion.identity || wing.localScale != Vector3.one)
            throw new InvalidOperationException("Production house wing missing or unexpectedly transformed.");
        // Test the same grouped furniture and door hinges used by the game.
        Transform left = DirectOrChild(wing, "House passage left hinge");
        Transform right = DirectOrChild(wing, "House passage right hinge");
        if (left == null || right == null) throw new InvalidOperationException("Original house/garage door hinges missing from house wing.");
        var door = root.GetComponent<NeonVillaDoor>();
        if (door == null) throw new InvalidOperationException("Existing house/garage door component missing.");
        door.enabled = false;
        wing.localPosition = new Vector3(-2f, 0f, 0f);
        wing.localRotation = Quaternion.Euler(0f, 90f, 0f);
        // The original garage-to-house door is temporarily opened for this
        // geometry experiment only; no automatic interaction is simulated.
        left.localRotation = Quaternion.Euler(0f, 90f, 0f);
        right.localRotation = Quaternion.Euler(0f, -90f, 0f);
        Debug.Log("VILLA CONNECTED LAB: complete existing house wing rigidly transformed (x,z)->(z-2,-x), no scale. Original garage and six bays stay fixed. This is an unapproved proposal.");
        return wing;
    }

    private static void BuildOpeningsAndFoyer(Transform root, Transform originalDoor, out Transform entryHinge)
    {
        Transform east = DirectOrChild(root, "Garage east wall");
        Transform front = DirectOrChild(root, "Garage entrance right");
        Transform backLeft = DirectOrChild(root, "Garage dividing wall left");
        if (east == null || front == null || backLeft == null) throw new InvalidOperationException("Original garage walls missing.");
        Material sideMaterial = RequireMaterial(east);
        Material frontMaterial = RequireMaterial(front);
        Material backMaterial = RequireMaterial(backLeft);
        // Only in this unsaved scene, replace existing uninterrupted wall
        // surfaces with matching-material pieces around two real openings.
        east.gameObject.SetActive(false);
        front.gameObject.SetActive(false);
        Piece(root, "TEMP original east wall segment", new Vector3(12f, 2.75f, -12.75f), new Vector3(.3f, 5.5f, 2.5f), sideMaterial);
        Piece(root, "TEMP original east wall segment", new Vector3(12f, 2.75f, -6f), new Vector3(.3f, 5.5f, 6f), sideMaterial);
        Piece(root, "TEMP original east wall segment", new Vector3(12f, 2.75f, 8.5f), new Vector3(.3f, 5.5f, 11f), sideMaterial);
        Piece(root, "TEMP foyer east opening lintel", new Vector3(12f, 4.25f, -10.25f), new Vector3(.3f, 2.5f, 2.5f), sideMaterial);
        Piece(root, "TEMP garage-house opening lintel", new Vector3(12f, 4.25f, 0f), new Vector3(.3f, 2.5f, 6f), sideMaterial);
        Piece(root, "TEMP original front wall segment", new Vector3(5.675f, 2.75f, -14f), new Vector3(3.35f, 5.5f, .3f), frontMaterial);
        Piece(root, "TEMP original front wall segment", new Vector3(10.775f, 2.75f, -14f), new Vector3(2.45f, 5.5f, .3f), frontMaterial);
        Piece(root, "TEMP entrance front lintel", new Vector3(8.45f, 4.25f, -14f), new Vector3(2.2f, 2.5f, .3f), frontMaterial);
        Piece(root, "TEMP close old unconnected house passage", new Vector3(0f, 1.5f, 14f), new Vector3(6f, 3f, .3f), backMaterial);
        Piece(root, "TEMP foyer side partition", new Vector3(6.0f, 1.6f, -12.75f), new Vector3(.2f, 3.2f, 2.5f), frontMaterial);
        Piece(root, "TEMP foyer back partition", new Vector3(8f, 1.6f, -11.5f), new Vector3(4f, 3.2f, .2f), frontMaterial);
        foreach (Transform child in root)
        {
            // Avoid visual-only panels lying across the temporarily opened gaps.
            bool rightFront = child.localPosition.x > 4f &&
                (child.name == "Sa Cala entry-end red panel" || child.name == "Showroom entrance feature" ||
                 child.name == "Showroom entrance inset" || child.name == "Showroom entrance light");
            Renderer panel = child.GetComponent<Renderer>();
            bool rightGallery = child.name.StartsWith("Gallery ", StringComparison.Ordinal) && child.localPosition.x > 11f &&
                panel != null && ((panel.bounds.max.z > -3f && panel.bounds.min.z < 3f) ||
                                  (panel.bounds.max.z > -11.5f && panel.bounds.min.z < -9f));
            bool rightTrim = child.name == "Showroom wall lower trim" && child.localPosition.x > 11f;
            if (!rightFront && !rightGallery && !rightTrim) continue;
            foreach (Renderer renderer in child.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
        }
        // The old capped vehicle vestibule would sit outside the gate after
        // the proposed world transform; suppress it only in this lab.
        foreach (string n in new[] { "Exit vestibule left", "Exit vestibule right", "Exit vestibule ceiling", "Exit vestibule end wall", "Exit vestibule light" })
        {
            Transform item = DirectOrChild(root, n);
            if (item == null) throw new InvalidOperationException("Missing original vestibule piece: " + n);
            item.gameObject.SetActive(false);
        }
        entryHinge = new GameObject("TEMP candidate real exterior door hinge").transform;
        entryHinge.SetParent(root, false);
        entryHinge.localPosition = new Vector3(7.54f, 0f, -12.99f);
        // Clone exactly the existing exterior door geometry/material/collider.
        GameObject leaf = Instantiate(originalDoor.gameObject, entryHinge, false);
        leaf.name = "TEMP candidate actual exterior door leaf";
        leaf.transform.localPosition = new Vector3(.91f, 1.52f, 0f);
        leaf.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
        leaf.transform.localScale = originalDoor.localScale;
        entryHinge.localRotation = Quaternion.Euler(0f, 90f, 0f);
        Vector3 mapped = NeonVillaAnchorProposal.LocalToProposedWorld(new Vector3(8.45f, 1.52f, -12.99f));
        float gap = Vector2.Distance(new Vector2(mapped.x, mapped.z), new Vector2(originalDoor.position.x, originalDoor.position.z));
        Debug.Log("VILLA CONNECTED LAB: candidate door center=" + mapped.ToString("F3") + ", original=" + originalDoor.position.ToString("F3") + ", horizontal mismatch=" + gap.ToString("F3") + " m. New openings and modified wall pieces exist only in the unsaved test scene.");
        if (gap > .02f) throw new InvalidOperationException("Candidate door mapping is not aligned with the original exterior door.");
    }

    private static Material RequireMaterial(Transform item)
    {
        Renderer renderer = item.GetComponent<Renderer>();
        if (renderer == null || renderer.sharedMaterial == null) throw new InvalidOperationException("Original wall material missing: " + item.name);
        return renderer.sharedMaterial;
    }
    private static void Piece(Transform root, string label, Vector3 position, Vector3 scale, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = label;
        part.transform.SetParent(root, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;
        part.GetComponent<Renderer>().sharedMaterial = material;
    }
    private static Transform DirectOrChild(Transform root, string name)
    {
        foreach (Transform item in root.GetComponentsInChildren<Transform>(true)) if (item.name == name) return item;
        return null;
    }
    private static void CheckExistingModels(Transform wing)
    {
        foreach (string required in new[] { "Villa living floor", "Private wing floor", "Bedroom bed frame", "Bathroom vanity", "Dining tabletop", "Ibiza terrace floor", "Sa Cala detailed bed", "Sa Cala detailed sofa section" })
            if (DirectOrChild(wing, required) == null) throw new InvalidOperationException("Original furnished element not preserved in wing: " + required);
    }
    private static void ValidateActualBayEnvelopes(VillaInteriorEnvironment villa)
    {
        MethodInfo create = typeof(VillaVehicleSelection).GetMethod("CreateModel", BindingFlags.Static | BindingFlags.NonPublic);
        if (create == null || VillaInteriorEnvironment.ParkingPlaces.Length != 6) throw new InvalidOperationException("Existing car measurement or six bays unavailable.");
        foreach (string id in VehicleIds)
        {
            string path = "GarageVehicles/" + (id == "bmw_m4_f82" ? "bmw_m4_f82_vorsteiner" : id);
            GameObject source = Resources.Load<GameObject>(path);
            if (source == null) throw new InvalidOperationException("Missing actual vehicle source " + path);
            GameObject holder = (GameObject)create.Invoke(null, new object[] { source, 0f, "TEMP vehicle envelope " + id, id });
            if (holder == null) throw new InvalidOperationException("Could not measure " + id);
            try
            {
                Renderer[] rs = holder.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0) throw new InvalidOperationException("No renderer " + id);
                Bounds model = rs[0].bounds; foreach (Renderer r in rs) model.Encapsulate(r.bounds);
                for (int i = 0; i < 6; i++)
                {
                    Vector3 center = model.center + VillaInteriorEnvironment.ParkingPlaces[i];
                    Vector3 half = model.extents - Vector3.one * .02f;
                    foreach (Collider c in Physics.OverlapBox(center, half, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        if (c != null && c.enabled && c != villa.GarageFloor && c.transform.IsChildOf(villa.transform))
                            throw new InvalidOperationException(id + " bay " + (i + 1) + " intersects candidate collider " + c.name);
                }
                Debug.Log("VILLA CONNECTED LAB BAY ENVELOPES: " + id + " measured at all six fixed anchors (static only).");
            }
            finally { Destroy(holder); }
        }
    }
    private static void TestRoutes(Transform root, Transform entryHinge)
    {
        var person = new GameObject("TEMP candidate CharacterController");
        var controller = person.AddComponent<CharacterController>();
        controller.height = 1.8f; controller.radius = .3f; controller.center = new Vector3(0f,.9f,0f); controller.skinWidth = .04f;
        person.transform.position = root.TransformPoint(new Vector3(8.45f,.06f,-13.65f));
        Physics.SyncTransforms();
        try
        {
            Walk(controller, root, new Vector2(8.45f, -12.45f), "through open candidate front door");
            Walk(controller, root, new Vector2(10.9f, -12.45f), "foyer to side passage");
            Walk(controller, root, new Vector2(10.9f, -10.25f), "foyer bend");
            Walk(controller, root, new Vector2(13.35f, -10.25f), "foyer into living wing");
            Walk(controller, root, new Vector2(13.5f, -8.8f), "past kitchen entry");
            Walk(controller, root, new Vector2(18f, -8.8f), "living area approach");
            Walk(controller, root, new Vector2(18f, 0f), "living circulation");
            Walk(controller, root, new Vector2(32f, 0f), "private hallway");
            Walk(controller, root, new Vector2(34.5f, 0f), "private room door approaches");
            Walk(controller, root, new Vector2(34.5f, 4f), "bedroom");
            Walk(controller, root, new Vector2(34.5f, 0f), "return to hallway");
            Walk(controller, root, new Vector2(34.5f, -4f), "bathroom");
            Walk(controller, root, new Vector2(34.5f, 0f), "return from bathroom");
            Walk(controller, root, new Vector2(18f, 0f), "return to living");
            Walk(controller, root, new Vector2(10f, 0f), "living through original house-garage door");
            Walk(controller, root, new Vector2(0f, 0f), "garage center");
            foreach (float z in new[] { -7f, 0f, 7f })
            foreach (float side in new[] { -1f, 1f })
            {
                Walk(controller, root, new Vector2(0f, z), "garage aisle");
                Walk(controller, root, new Vector2(side * 6f, z), "approach fixed bay");
                Walk(controller, root, new Vector2(0f, z), "return from bay");
            }
            Walk(controller, root, new Vector2(0f, -12f), "garage vehicle opening approach");
            Debug.Log("VILLA CONNECTED LAB ROUTES: candidate foyer, living, hallway, bedroom, bathroom, garage and six bay approaches walked by simulated CharacterController; no exterior terrain, key input, driving or production portal tested.");
        }
        finally { person.SetActive(false); Destroy(person); }
    }
    private static void Walk(CharacterController controller, Transform root, Vector2 target, string leg)
    {
        for (int i = 0; i < 1000; i++)
        {
            Vector3 local = root.InverseTransformPoint(controller.transform.position);
            Vector2 delta = target - new Vector2(local.x, local.z);
            if (delta.magnitude <= .08f) return;
            Vector2 step = Vector2.ClampMagnitude(delta, .08f);
            Vector3 before = controller.transform.position;
            CollisionFlags flags = controller.Move(root.TransformDirection(new Vector3(step.x, -.03f, step.y)));
            Vector3 after = controller.transform.position;
            if (after.y < VillaInteriorEnvironment.Level - .4f || after.y > VillaInteriorEnvironment.Level + .6f)
                throw new InvalidOperationException(leg + " left existing interior floor: " + after);
            if ((new Vector2(after.x - before.x, after.z - before.z)).magnitude < .004f)
                throw new InvalidOperationException(leg + " blocked at " + root.InverseTransformPoint(after) + ", " + flags);
        }
        throw new InvalidOperationException(leg + " did not reach " + target);
    }
    private static void CaptureViews(Transform root)
    {
        string folder = Path.Combine("Projektmaterial", "Vorschauen", "VillaGrundrissLabor_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var cameraObject = new GameObject("TEMP candidate plan camera");
        var camera = cameraObject.AddComponent<Camera>();
        camera.fieldOfView = 65f; camera.nearClipPlane = .08f; camera.farClipPlane = 150f;
        var hidden = new List<Renderer>();
        try
        {
            Capture(camera, Path.Combine(folder, "foyer-nur-labor.png"), root.TransformPoint(new Vector3(8.45f, 1.7f, -13.8f)), root.TransformPoint(new Vector3(11.8f, 1.6f, -10.2f)), false);
            Capture(camera, Path.Combine(folder, "garage-zum-wohnfluegel-nur-labor.png"), root.TransformPoint(new Vector3(8f, 1.7f, 0f)), root.TransformPoint(new Vector3(17f, 1.6f, 0f)), false);
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
                if (r.enabled && r.bounds.min.y > VillaInteriorEnvironment.Level + 2.6f) { r.enabled = false; hidden.Add(r); }
            camera.orthographic = true; camera.orthographicSize = 23f;
            Capture(camera, Path.Combine(folder, "gesamtgrundriss-dach-ausgeblendet-nur-labor.png"), root.TransformPoint(new Vector3(14f, 45f, -4f)), root.TransformPoint(new Vector3(14f, 0f, -4f)), true);
        }
        finally { foreach (Renderer r in hidden) if (r != null) r.enabled = true; Destroy(cameraObject); }
        Debug.Log("VILLA CONNECTED LAB SCREENSHOTS: isolated unsaved candidate, no terrain or complete outer facade, roof hidden only in plan: " + Path.GetFullPath(folder));
    }
    private static void Capture(Camera camera, string path, Vector3 position, Vector3 target, bool topDown)
    {
        camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, topDown ? Vector3.forward : Vector3.up));
        RenderTexture previous = RenderTexture.active;
        var texture = new RenderTexture(1280, 720, 24); Texture2D image = null;
        try
        {
            camera.targetTexture = texture; camera.Render(); RenderTexture.active = texture;
            image = new Texture2D(1280, 720, TextureFormat.RGB24, false); image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply();
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write)) { byte[] data = image.EncodeToPNG(); stream.Write(data, 0, data.Length); }
        }
        finally { camera.targetTexture = null; RenderTexture.active = previous; if (image != null) Destroy(image); Destroy(texture); }
    }
    private static void ReportUnresolvedFacade(Transform exterior)
    {
        foreach (var volume in new[] {
            new { Label = "garage", Center = new Vector3(0f,1.5f,0f), Half = new Vector3(11.9f,1.4f,13.9f) },
            new { Label = "side wing", Center = new Vector3(21f,1.5f,0f), Half = new Vector3(8.9f,1.4f,11.9f) },
            new { Label = "foyer", Center = new Vector3(9f,1.5f,-12.5f), Half = new Vector3(2.9f,1.4f,1.4f) },
            new { Label = "relocated terrace", Center = new Vector3(24f,1.5f,-18f), Half = new Vector3(5.9f,1.4f,5.9f) }
        })
        {
            Vector3 center = NeonVillaAnchorProposal.LocalToProposedWorld(volume.Center);
            int count = 0;
            foreach (Collider c in Physics.OverlapBox(center, volume.Half, NeonVillaAnchorProposal.ProposedRotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (c != null && c.enabled && c.transform.IsChildOf(exterior)) { count++; Debug.Log("VILLA CONNECTED LAB FACADE CONFLICT [" + volume.Label + "]: " + c.name); }
            Debug.Log("VILLA CONNECTED LAB FACADE COUNT [" + volume.Label + "]: " + count + "; existing exterior remains untouched. Terrain/roads/streaming/saves not loaded or approved.");
        }
    }
}
#endif

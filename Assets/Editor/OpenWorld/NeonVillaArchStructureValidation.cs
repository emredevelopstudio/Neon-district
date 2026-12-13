#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Isolated Playmode geometry test: direct API interactions and simulated
// CharacterController movement, no physical keyboard or manual driving.
[InitializeOnLoad]
public static class NeonVillaArchStructureValidation
{
    private const string Flag = "NeonVillaArchStructureValidation.Running";
    static NeonVillaArchStructureValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception error)
        {
            Debug.LogError("VILLA ARCH TEST NOT STARTED: " + error);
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
            new GameObject("TEMP villa arch structure validation").AddComponent<NeonVillaArchStructureValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool pass) { NeonPhase5AIsolatedPrefs.Complete(Flag, pass); }
}

public sealed class NeonVillaArchStructureValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        IEnumerator test = RunTest();
        while (true)
        {
            bool more = false;
            Exception failure = null;
            try { more = test.MoveNext(); } catch (Exception error) { failure = error; }
            if (failure != null)
            {
                Debug.LogError("VILLA ARCH FAIL: " + failure);
                NeonVillaArchStructureValidation.Finish(false);
                yield break;
            }
            if (!more) yield break;
            yield return test.Current;
        }
    }

    private IEnumerator RunTest()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("PlayerPrefs isolation unavailable.");
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        if (collection == null || !collection.TryAddOwnedVehicle("bugatti_chiron") || !collection.TryAddOwnedVehicle("lamborghini_svj"))
            throw new InvalidOperationException("Six isolated test-owned vehicles unavailable.");
        if (transition == null || walker == null || !transition.EnterVilla() || !walker.IsOnFoot)
            throw new InvalidOperationException("Could not enter the existing villa.");
        yield return null;
        yield return new WaitForFixedUpdate();
        Physics.SyncTransforms();

        var interior = FindFirstObjectByType<VillaInteriorEnvironment>();
        if (interior == null) throw new InvalidOperationException("Garage interior missing.");
        List<BoxCollider> supports = CheckSupports(interior);
        CheckOverheadFrame(interior);
        var hinge = GameObject.Find("House passage left hinge");
        var leafObject = GameObject.Find("House passage left door");
        var door = FindFirstObjectByType<NeonVillaDoor>();
        if (hinge == null || leafObject == null || door == null || GameObject.Find("House passage right door") != null)
            throw new InvalidOperationException("Automatic single house-garage door missing or old double door remains.");
        foreach (BoxCollider support in supports)
            CheckDoorSweep(support, hinge.transform, leafObject.GetComponent<Collider>());

        // Use the actual production normalization and all six existing models
        // at every bay, including standing clearance at both vehicle ends.
        var bayValidation = typeof(NeonVillaSixBayValidationRunner).GetMethod("Validate", BindingFlags.Static | BindingFlags.NonPublic);
        if (bayValidation == null) throw new InvalidOperationException("Six-model bay geometry validation missing.");
        bayValidation.Invoke(null, null);
        // The measurement holders are destroyed at the end of the frame.
        yield return null;
        yield return new WaitForFixedUpdate();
        Physics.SyncTransforms();

        var character = walker.PlayerTransform != null ? walker.PlayerTransform.GetComponent<CharacterController>() : null;
        if (character == null || !character.enabled) throw new InvalidOperationException("Walking controller unavailable.");
        if (!walker.TryTransferFoot(VillaInteriorEnvironment.LocalToWorld(new Vector3(0f,.12f,12f)), VillaInteriorEnvironment.WorldRotation))
            throw new InvalidOperationException("Safe garage route setup failed.");
        Physics.SyncTransforms();
        for (int i = 0; i < VillaInteriorEnvironment.ParkingPlaces.Length; i++)
        {
            Vector3 target = VillaInteriorEnvironment.ParkingPlaces[i] + VillaInteriorEnvironment.ParkingRotation(i) * new Vector3(0f, 0f, 3.15f);
            Vector3 local = VillaInteriorEnvironment.WorldToLocal(target);
            Navigate(character, interior, new Vector2(local.x, local.z), "vehicle approach " + (i + 1));
        }
        Navigate(character, interior, new Vector2(0f, -12f), "garage exit approach");
        foreach (BoxCollider support in supports)
        {
            Vector3 center = support.transform.localPosition;
            float direction = Mathf.Sign(center.x);
            Navigate(character, interior, new Vector2(center.x - direction * .9f, center.z + .2f),
                "support approach " + center.ToString("F1"));
            bool blocked = false;
            for (int i = 0; i < 15; i++)
            {
                CollisionFlags flags = character.Move(VillaInteriorEnvironment.WorldRotation * Vector3.right * (direction * .05f) + Vector3.down * .02f);
                float signedOffset = (VillaInteriorEnvironment.WorldToLocal(character.transform.position).x - center.x) * direction;
                if (signedOffset > -.58f)
                    throw new InvalidOperationException("Player passed through support at " + center + ": " + character.transform.position);
                if ((flags & CollisionFlags.Sides) != 0) { blocked = true; break; }
            }
            if (!blocked) throw new InvalidOperationException("Support did not stop the CharacterController at " + center);
        }
        IEnumerator capture = CapturePlayerViews(walker, character, interior);
        while (capture.MoveNext()) yield return capture.Current;
        Debug.Log("VILLA ARCH PASS: two solid front-row supports, four transverse overhead branches within 3.77–5.40 m, rear row removed, no longitudinal branches or crossings, house-door sweep against both supports, six normalized models at all available bays; continuous simulated CharacterController paths to all available bay approaches, exit and each support, with two support collision checks; isolated test ownership and automatic player-camera captures where graphics are available, no keyboard or manual driving test.");
        NeonVillaArchStructureValidation.Finish(true);
    }

    private static List<BoxCollider> CheckSupports(VillaInteriorEnvironment interior)
    {
        var supports = new List<BoxCollider>();
        foreach (Transform part in interior.GetComponentsInChildren<Transform>())
        {
            if ((part.name == "Sa Cala freestanding structural support" ||
                 part.name == "Sa Cala rounded structural support casing") &&
                Mathf.Abs(part.localPosition.z - 4.8f) > .01f)
                throw new InvalidOperationException("A removed rear-row support remains at " + part.localPosition);
            if (part.name != "Sa Cala freestanding structural support") continue;
            var collider = part.GetComponent<BoxCollider>();
            if (collider == null || !collider.enabled || collider.isTrigger)
                throw new InvalidOperationException("A freestanding support has no solid physical collider.");
            if (part.localScale.x < .69f || part.localScale.x > .71f ||
                part.localScale.z < .69f || part.localScale.z > .71f)
                throw new InvalidOperationException("A support differs from its visible 0.7 m footprint.");
            supports.Add(collider);
        }
        if (supports.Count != 2) throw new InvalidOperationException("Expected two front-row structural supports; found " + supports.Count);
        foreach (float x in new[] { -4.4f, 4.4f })
        {
            const float z = 4.8f;
            int count = 0;
            foreach (BoxCollider support in supports)
            {
                Vector3 center = support.transform.localPosition;
                if (Mathf.Abs(center.x - x) < .01f && Mathf.Abs(center.z - z) < .01f) count++;
            }
            if (count != 1) throw new InvalidOperationException("Expected one solid support at " + new Vector2(x, z));
        }
        return supports;
    }

    private static void CheckOverheadFrame(VillaInteriorEnvironment interior)
    {
        int branches = 0, longitudinal = 0;
        foreach (MeshRenderer renderer in interior.GetComponentsInChildren<MeshRenderer>())
        {
            if (renderer.name == "Sa Cala longitudinal wall junction")
                throw new InvalidOperationException("A removed longitudinal wall bearing remains.");
            if (renderer.name == "Sa Cala arch wall junction" &&
                Mathf.Abs(renderer.transform.localPosition.z - 4.8f) > .01f)
                throw new InvalidOperationException("A removed rear-row wall bearing remains.");
            if (!renderer.name.StartsWith("Sa Cala ", StringComparison.Ordinal) ||
                !renderer.name.Contains("arch branch")) continue;
            if (Mathf.Abs(renderer.transform.localPosition.z - 4.8f) > .01f)
                throw new InvalidOperationException("A removed rear-row branch remains: " + renderer.name);
            var meshFilter = renderer.GetComponent<MeshFilter>();
            if (!renderer.enabled || meshFilter == null || meshFilter.sharedMesh == null)
                throw new InvalidOperationException("An overhead branch has no visible mesh: " + renderer.name);
            Vector3 axis = interior.transform.InverseTransformDirection(renderer.transform.right);
            if (Mathf.Abs(axis.z) > .001f || Mathf.Abs(axis.x) < .999f)
                throw new InvalidOperationException("Only transverse X branches are allowed; a crossing Z branch remains: " + renderer.name);
            foreach (Vector3 vertex in meshFilter.sharedMesh.vertices)
            {
                Vector3 local = interior.transform.InverseTransformPoint(renderer.transform.TransformPoint(vertex));
                if (local.y < 3.77f || local.y > 5.401f)
                    throw new InvalidOperationException("Branch leaves checked overhead clearance: " + renderer.name + " at " + local);
            }
            branches++;
            if (renderer.name.Contains("longitudinal")) longitudinal++;
        }
        if (branches != 4 || longitudinal != 0)
            throw new InvalidOperationException("Expected four front-row transverse branches and zero longitudinal branches; found " + branches + "/" + longitudinal);
    }

    private static IEnumerator CapturePlayerViews(GarageFirstPerson walker, CharacterController character,
                                                  VillaInteriorEnvironment interior)
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            Debug.Log("VILLA ARCH CAPTURE SKIPPED: no graphics device; collider and walking checks still ran.");
            yield break;
        }
        string folder = Path.Combine("Projektmaterial", "Vorschauen", "GarageStuetzwerk_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        Vector2[] positions = { new Vector2(0f, 12f), new Vector2(1.5f, 6.5f) };
        Vector3[] targets = { new Vector3(0f, 3.2f, -3f), new Vector3(4.4f, 4.0f, 4.8f) };
        string[] names = { "garage-gesamtes-tragwerk.png", "garage-y-stuetze-spielerblick.png" };
        for (int i = 0; i < positions.Length; i++)
        {
            Vector3 target = VillaInteriorEnvironment.LocalToWorld(targets[i]);
            Navigate(character, interior, positions[i], "structural preview " + (i + 1));
            yield return null;
            yield return new WaitForFixedUpdate();
            Camera camera = walker.PlayerTransform.GetComponentInChildren<Camera>(true);
            if (camera == null || !camera.isActiveAndEnabled || camera != Camera.main)
                throw new InvalidOperationException("Active first-person gameplay camera unavailable for structural preview.");
            Quaternion beforePlayer = walker.PlayerTransform.rotation;
            Quaternion beforeCamera = camera.transform.localRotation;
            try
            {
                Vector3 direction = target - camera.transform.position;
                walker.PlayerTransform.rotation = Quaternion.Euler(0f,
                    Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg, 0f);
                camera.transform.localRotation = Quaternion.Euler(-Mathf.Atan2(direction.y,
                    new Vector2(direction.x, direction.z).magnitude) * Mathf.Rad2Deg, 0f, 0f);
                Capture(camera, Path.Combine(folder, names[i]));
            }
            finally
            {
                walker.PlayerTransform.rotation = beforePlayer;
                camera.transform.localRotation = beforeCamera;
            }
        }
    }

    private static void Capture(Camera camera, string path)
    {
        RenderTexture beforeTarget = camera.targetTexture, beforeActive = RenderTexture.active;
        float beforeAspect = camera.aspect;
        var target = new RenderTexture(1920, 1080, 24);
        Texture2D image = null;
        try
        {
            camera.targetTexture = target;
            camera.aspect = 16f / 9f;
            camera.Render();
            RenderTexture.active = target;
            image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
            Debug.Log("VILLA ARCH PLAYER CAMERA: " + Path.GetFullPath(path) + "; actual walking camera at a collision-checked test pose, temporary aim and 16:9 output, unchanged field of view, no IMGUI HUD.");
        }
        finally
        {
            camera.targetTexture = beforeTarget;
            camera.aspect = beforeAspect;
            RenderTexture.active = beforeActive;
            if (image != null) Destroy(image);
            Destroy(target);
        }
    }

    // Find a route around the actual vehicle and building colliders, then
    // traverse it with the same CharacterController used by the player.
    private static void Navigate(CharacterController character, VillaInteriorEnvironment interior, Vector2 target, string leg)
    {
        const int width = 61, height = 53;
        const float step = .5f;
        int Cell(float value, float origin) => Mathf.RoundToInt((value - origin) / step);
        Vector3 startLocal = VillaInteriorEnvironment.WorldToLocal(character.transform.position);
        int sx = Cell(startLocal.x, -15f), sz = Cell(startLocal.z, -13f);
        int gx = Cell(target.x, -15f), gz = Cell(target.y, -13f);
        if (sx < 0 || sx >= width || sz < 0 || sz >= height || gx < 0 || gx >= width || gz < 0 || gz >= height)
            throw new InvalidOperationException(leg + " outside navigation sample");
        int[] previous = new int[width * height];
        for (int i = 0; i < previous.Length; i++) previous[i] = -1;
        var queue = new System.Collections.Generic.Queue<int>();
        int start = sz * width + sx, goal = gz * width + gx;
        previous[start] = start; queue.Enqueue(start);
        int[] dx = { 1, -1, 0, 0 }, dz = { 0, 0, 1, -1 };
        while (queue.Count > 0 && previous[goal] < 0)
        {
            int current = queue.Dequeue(), x = current % width, z = current / width;
            for (int n = 0; n < 4; n++)
            {
                int nx = x + dx[n], nz = z + dz[n];
                if (nx < 0 || nx >= width || nz < 0 || nz >= height) continue;
                int next = nz * width + nx;
                if (previous[next] >= 0) continue;
                Vector3 point = VillaInteriorEnvironment.LocalToWorld(new Vector3(-15f + nx * step, VillaInteriorEnvironment.Level + .04f, -13f + nz * step));
                bool blocked = false;
                foreach (Collider c in Physics.OverlapCapsule(point + Vector3.up * .35f, point + Vector3.up * 1.45f, .34f,
                             Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    if (c == null || !c.enabled || c == interior.GarageFloor || c.transform.IsChildOf(character.transform)) continue;
                    if (c.bounds.max.y <= VillaInteriorEnvironment.Level + .08f) continue;
                    blocked = true; break;
                }
                if (blocked) continue;
                previous[next] = current; queue.Enqueue(next);
            }
        }
        if (previous[goal] < 0) throw new InvalidOperationException(leg + " has no walkable route to " + target);
        var route = new System.Collections.Generic.List<int>();
        for (int at = goal; at != start; at = previous[at]) route.Add(at);
        route.Reverse();
        foreach (int cell in route) Walk(character, new Vector2(-15f + (cell % width) * step, -13f + (cell / width) * step), leg);
        Debug.Log("VILLA WALK ROUTE PASS: " + leg + " to " + target + ", " + route.Count + " sampled steps");
    }

    private static void CheckDoorSweep(Collider support, Transform hinge, Collider leaf)
    {
        if (leaf == null) throw new InvalidOperationException("Door collider missing.");
        Quaternion before = hinge.localRotation;
        try
        {
            for (int angle = -90; angle <= 90; angle += 5)
            {
                hinge.localRotation = Quaternion.Euler(0f, angle, 0f);
                Physics.SyncTransforms();
                if (Overlaps(support, leaf))
                    throw new InvalidOperationException("Support intersects the house-garage door sweep at " + angle + " degrees.");
            }
        }
        finally { hinge.localRotation = before; Physics.SyncTransforms(); }
    }

    private static bool Overlaps(Collider a, Collider b)
    {
        return Physics.ComputePenetration(a, a.transform.position, a.transform.rotation,
                                          b, b.transform.position, b.transform.rotation,
                                          out Vector3 direction, out float distance);
    }

    private static void Walk(CharacterController controller, Vector2 target, string leg)
    {
        for (int i = 0; i < 700; i++)
        {
            Vector3 before = controller.transform.position;
            Vector3 beforeLocal = VillaInteriorEnvironment.WorldToLocal(before);
            Vector2 delta = target - new Vector2(beforeLocal.x, beforeLocal.z);
            if (delta.magnitude <= .06f) return;
            Vector2 step = Vector2.ClampMagnitude(delta, .08f);
            CollisionFlags flags = controller.Move(VillaInteriorEnvironment.WorldRotation * new Vector3(step.x, -.03f, step.y));
            Vector3 after = controller.transform.position;
            if (after.y < VillaInteriorEnvironment.Level - .4f || after.y > VillaInteriorEnvironment.Level + .6f)
                throw new InvalidOperationException(leg + " left the floor at " + after);
            if (new Vector2(after.x - before.x, after.z - before.z).magnitude < .004f)
                throw new InvalidOperationException(leg + " blocked at " + after + ", collision=" + flags);
        }
        throw new InvalidOperationException(leg + " did not reach " + target);
    }
}
#endif

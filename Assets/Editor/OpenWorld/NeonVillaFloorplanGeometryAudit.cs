#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Read-only geometry audit in an isolated Playmode session. No proposed wall,
// floor, vehicle, save state or building position is applied to the game.
[InitializeOnLoad]
public static class NeonVillaFloorplanGeometryAudit
{
    private const string Flag = "NeonVillaFloorplanGeometryAudit.Running";
    static NeonVillaFloorplanGeometryAudit() { EditorApplication.playModeStateChanged += Changed; }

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
            Debug.LogError("VILLA FLOORPLAN AUDIT NOT STARTED: " + error);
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
            new GameObject("TEMP villa floorplan diagnostic").AddComponent<NeonVillaFloorplanGeometryAuditRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }

    public static void Finish(bool success) { NeonPhase5AIsolatedPrefs.Complete(Flag, success); }
}

public sealed class NeonVillaFloorplanGeometryAuditRunner : MonoBehaviour
{
    private static readonly string[] VehicleIds = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };

    private IEnumerator Start()
    {
        // Wait for procedural exterior startup. The isolated interior is built
        // in place at its existing y=1000; neither it nor the car is moved.
        yield return null;
        yield return null;
        yield return new WaitForFixedUpdate();
        VillaInteriorEnvironment interior = null;
        try
        {
            if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
                throw new InvalidOperationException("PlayerPrefs/save isolation was not enabled.");
            if (FindFirstObjectByType<NeonVillaExterior>() == null)
                throw new InvalidOperationException("Existing exterior did not start in the real scene.");
            interior = VillaInteriorEnvironment.EnsureCreated();
            if (interior == null || interior.GarageFloor == null)
                throw new InvalidOperationException("Existing interior and garage floor are unavailable.");
        }
        catch (Exception error)
        { Debug.LogError("VILLA FLOORPLAN AUDIT ERROR: " + error); NeonVillaFloorplanGeometryAudit.Finish(false); yield break; }

        // Destroy() of visual-only primitives completes at the end of frame.
        yield return null;
        yield return new WaitForFixedUpdate();
        try
        {
            RunAudit(interior);
            Debug.Log("VILLA FLOORPLAN AUDIT COMPLETED: proposal conflicts are reported, not approved; no physical layout, saved state, vehicle or scene was changed. This is not a walking or driving test.");
            NeonVillaFloorplanGeometryAudit.Finish(true);
        }
        catch (Exception error)
        { Debug.LogError("VILLA FLOORPLAN AUDIT ERROR: " + error); NeonVillaFloorplanGeometryAudit.Finish(false); }
    }

    private static void RunAudit(VillaInteriorEnvironment interior)
    {
        Physics.SyncTransforms();
        var exterior = FindFirstObjectByType<NeonVillaExterior>();
        var exteriorFloor = GameObject.Find("Garage floor");
        var floorCollider = exteriorFloor != null ? exteriorFloor.GetComponent<Collider>() : null;
        var exteriorDoor = GameObject.Find("Villa front door");
        if (exterior == null || floorCollider == null || exteriorDoor == null)
            throw new InvalidOperationException("Existing exterior shell, garage floor or front door missing.");
        Debug.Log("VILLA FLOORPLAN REAL EXTERIOR FLOOR: " + Describe(floorCollider));
        Debug.Log("VILLA FLOORPLAN REAL INTERIOR FLOOR: " + Describe(interior.GarageFloor));

        float innerX = PrivateConstant("InnerX");
        float innerZ = PrivateConstant("InnerZ");
        Vector3 innerDoor = new Vector3(innerX, 0f, innerZ);
        Vector3 mappedDoor = NeonVillaAnchorProposal.LocalToProposedWorld(innerDoor);
        Vector3 actualDoor = exteriorDoor.transform.position;
        float previousGap = HorizontalDistance(mappedDoor, actualDoor);
        Vector3 lobbyEntry = NeonVillaAnchorProposal.LocalToProposedWorld(new Vector3(8.45f, 0f, -14f));
        Vector3 oldDoorLocal = NeonVillaAnchorProposal.ProposedWorldToLocal(actualDoor);
        Collider actualLeaf = exteriorDoor.GetComponent<Collider>();
        if (actualLeaf == null) throw new InvalidOperationException("Existing front-door leaf collider missing.");
        float leafWidth = actualLeaf.bounds.size.z;
        float approximateDepth = -11f - oldDoorLocal.z;
        Debug.Log("VILLA FLOORPLAN DOOR-SWING WARNING: actual front leaf width=" + leafWidth.ToString("F2") +
                  " m, straight candidate lobby depth from old leaf to back=" + approximateDepth.ToString("F2") +
                  " m; naive residual=" + (approximateDepth - leafWidth).ToString("F2") +
                  " m. This is not a sweep or person-clearance test; the swing and entry could be blocked.");
        GameObject existingVestibule = GameObject.Find("Exit vestibule end wall");
        Collider vestibuleCollider = existingVestibule != null ? existingVestibule.GetComponent<Collider>() : null;
        if (vestibuleCollider == null) throw new InvalidOperationException("Existing exit vestibule wall missing.");
        Vector3 wallLocal = NeonVillaAnchorProposal.InteriorWorldToLocal(vestibuleCollider.bounds.center);
        Vector3 proposedWall = NeonVillaAnchorProposal.LocalToProposedWorld(wallLocal);
        Debug.Log("VILLA FLOORPLAN DRIVEWAY WARNING: actual interior vestibule wall=" + Describe(vestibuleCollider) +
                  "; under existing anchor proposal its center becomes " + proposedWall.ToString("F2") +
                  ", i.e. in front of the exterior gate. No wall has been moved or removed.");
        Debug.Log("VILLA FLOORPLAN ACTUAL FRONT DOOR: " + actualDoor.ToString("F3") +
                  "; previous proposed interior door=" + mappedDoor.ToString("F3") +
                  "; horizontal gap=" + previousGap.ToString("F2") + " m.");
        Debug.Log("VILLA FLOORPLAN SIDE-WING CANDIDATE: new lobby front=" + lobbyEntry.ToString("F3") +
                  "; horizontal mismatch from actual door=" + HorizontalDistance(lobbyEntry, actualDoor).ToString("F2") +
                  " m. A door opening and all connecting walls still need design; no plan is approved.");

        Vector3[] bays = VillaInteriorEnvironment.ParkingPlaces;
        if (bays == null || bays.Length != 6) throw new InvalidOperationException("Expected six existing parking anchors.");
        for (int i = 0; i < bays.Length; i++)
        {
            Vector3 local = NeonVillaAnchorProposal.InteriorWorldToLocal(bays[i]);
            Vector3 hypothetical = NeonVillaAnchorProposal.LocalToProposedWorld(local);
            Debug.Log("VILLA FLOORPLAN BAY " + (i + 1) + ": current=" + bays[i].ToString("F3") +
                      "; proposed=" + hypothetical.ToString("F3") + "; no vehicle moved.");
        }

        // All volumes are query boxes, never constructed scene geometry. Open
        // floor slices avoid counting the floor itself as a wall obstruction.
        QueryActual(exterior, "existing proposal garage lower", new Vector3(0f, 1.50f, 0f), new Vector3(11.90f, 1.40f, 13.90f));
        QueryActual(exterior, "existing proposal garage upper", new Vector3(0f, 4.05f, 0f), new Vector3(11.90f, 1.10f, 13.90f));
        QueryActual(exterior, "existing proposal house lower", new Vector3(0f, 1.50f, 23f), new Vector3(11.90f, 1.40f, 8.90f));
        // Hypothetical compact wing touches but does not overlap the garage in
        // local x/z; it still conflicts with existing shell and the proposed
        // entrance lobby uses part of the garage footprint.
        QueryActual(exterior, "side-wing candidate lower", new Vector3(21f, 1.50f, 0f), new Vector3(8.90f, 1.40f, 13.90f));
        QueryActual(exterior, "side-wing candidate upper", new Vector3(21f, 4.05f, 0f), new Vector3(8.90f, 1.10f, 13.90f));
        QueryActual(exterior, "side-lobby candidate", new Vector3(9f, 1.50f, -12.5f), new Vector3(2.90f, 1.40f, 1.40f));
        QueryActual(exterior, "proposed vestibule wall in driveway", new Vector3(0f, 1.50f, -19f), new Vector3(3.90f, 1.40f, .10f));

        // Measure vehicle bounds using production's existing normalization,
        // one resource at a time, as in NeonVillaSixBayValidation. This is a
        // static renderer-envelope measurement; open doors, vehicle paths and
        // collisions cannot be inferred from it.
        MeasureLobbyClearance(bays);
        Debug.Log("VILLA FLOORPLAN LIMIT: volumes test current static geometry only; exact grade, door swings, traffic, six occupied bays, streamed chunks, saves, light and gameplay need separate tests. Side-wing/lobby dimensions and its non-overlap are an unapproved proposal, not an actual building.");
    }

    private static float PrivateConstant(string name)
    {
        FieldInfo field = typeof(NeonVillaPedestrianAccess).GetField(name, BindingFlags.NonPublic | BindingFlags.Static);
        if (field == null || !field.IsLiteral) throw new InvalidOperationException("Missing original pedestrian anchor " + name);
        return (float)field.GetRawConstantValue();
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    { return Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z)); }

    private static void QueryActual(NeonVillaExterior exterior, string label, Vector3 localCenter, Vector3 half)
    {
        Vector3 center = NeonVillaAnchorProposal.LocalToProposedWorld(localCenter);
        Collider[] hits = Physics.OverlapBox(center, half, NeonVillaAnchorProposal.ProposedRotation,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        int facade = 0, other = 0, dynamicCount = 0;
        var seen = new HashSet<Collider>();
        foreach (Collider item in hits)
        {
            if (item == null || !item.enabled || !seen.Add(item)) continue;
            if (item.attachedRigidbody != null) { dynamicCount++; continue; }
            if (item.transform.IsChildOf(exterior.transform))
            {
                facade++;
                Debug.Log("VILLA FLOORPLAN CONFLICT [" + label + "] facade: " + Describe(item));
            }
            else
            {
                other++;
                string hierarchy = Hierarchy(item.transform);
                if (other <= 20 || hierarchy.IndexOf("tree", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    hierarchy.IndexOf("trunk", StringComparison.OrdinalIgnoreCase) >= 0)
                    Debug.Log("VILLA FLOORPLAN HIT [" + label + "] other static: " + Describe(item) + " path=" + hierarchy);
            }
        }
        Debug.Log("VILLA FLOORPLAN QUERY [" + label + "]: local center=" + localCenter.ToString("F2") +
                  ", half=" + half.ToString("F2") + ", world center=" + center.ToString("F2") +
                  "; facade colliders=" + facade + ", other static=" + other +
                  ", dynamic omitted=" + dynamicCount + ". Query overlaps are diagnostic, not a final collision design.");
    }

    private static string Hierarchy(Transform item)
    {
        string result = "";
        for (int i = 0; item != null && i < 8; i++, item = item.parent)
            result = "/" + item.name + result;
        return result;
    }

    private static string Describe(Collider collider)
    {
        Bounds b = collider.bounds;
        return collider.name + " (" + collider.GetType().Name + ") center=" + b.center.ToString("F2") + " size=" + b.size.ToString("F2");
    }

    private static void MeasureLobbyClearance(Vector3[] bays)
    {
        MethodInfo create = typeof(VillaVehicleSelection).GetMethod("CreateModel", BindingFlags.Static | BindingFlags.NonPublic);
        if (create == null) throw new InvalidOperationException("Production vehicle normalization not found.");
        Vector3 bay = NeonVillaAnchorProposal.InteriorWorldToLocal(bays[1]);
        const float lobbyNorthEdge = -11f; // Candidate only, no new wall exists.
        foreach (string id in VehicleIds)
        {
            string path = "GarageVehicles/" + (id == "bmw_m4_f82" ? "bmw_m4_f82_vorsteiner" : id);
            GameObject source = Resources.Load<GameObject>(path);
            if (source == null) throw new InvalidOperationException("Missing vehicle visual resource " + path);
            GameObject holder = (GameObject)create.Invoke(null, new object[] { source, 0f, "TEMP floorplan car " + id, id });
            if (holder == null) throw new InvalidOperationException("Cannot measure vehicle " + id);
            try
            {
                Renderer[] renderers = holder.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0) throw new InvalidOperationException("No vehicle renderers for " + id);
                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                float minZ = bay.z + b.min.z;
                float gap = minZ - lobbyNorthEdge;
                Debug.Log("VILLA FLOORPLAN LOBBY GAP " + id + ": normalized rendered bounds=" + b.size.ToString("F2") +
                          ", frontmost bay z=" + minZ.ToString("F2") + ", candidate lobby edge z=" + lobbyNorthEdge.ToString("F2") +
                          ", longitudinal gap=" + gap.ToString("F2") + " m; no clearance/door-swing approval.");
            }
            finally { Destroy(holder); }
        }
    }
}
#endif

#if UNITY_EDITOR
using System;
using UnityEngine;

// Batch: -batchmode -quit -projectPath <villa-worktree>
//        -executeMethod NeonVillaAnchorProposalValidation.Run
// Mathematics only: never opens a scene or reads/writes PlayerPrefs/saves.
public static class NeonVillaAnchorProposalValidation
{
    private const float Epsilon = .0003f;

    public static void Run()
    {
        // Geometry mouth z=-14, distinct from GarageExitCenter at z=-13.
        Vector3 gate = new Vector3(0f, 0f, -14f);
        Point(gate, new Vector3(-12f, -.005f, 2f), "garage mouth");
        Point(NeonVillaAnchorProposal.InteriorWorldToLocal(VillaInteriorEnvironment.GarageExitCenter),
              new Vector3(-13f, -.005f, 2f), "garage exit center");

        Vector3[] expected = {
            new Vector3(-19f, .035f, -6f), new Vector3(-19f, .035f, 10f),
            new Vector3(-26f, .035f, -6f), new Vector3(-26f, .035f, 10f),
            new Vector3(-33f, .035f, -6f), new Vector3(-33f, .035f, 10f)
        };
        Vector3[] places = VillaInteriorEnvironment.ParkingPlaces;
        Check(places != null && places.Length == 6, "Expected exactly six existing parking anchors.");
        for (int i = 0; i < places.Length; i++)
        {
            Vector3 local = NeonVillaAnchorProposal.InteriorWorldToLocal(places[i]);
            Equal(NeonVillaAnchorProposal.LocalToInteriorWorld(local), places[i], "interior coordinate round trip " + i);
            Point(local, expected[i], "parking place " + i);
        }
        Point(NeonVillaAnchorProposal.InteriorWorldToLocal(VillaInteriorEnvironment.HouseSpawn),
              new Vector3(-46f, .055f, 2f), "house spawn");

        Vector3 innerDoor = new Vector3(-11.82f, 0f, 18.8f);
        Vector3 mappedDoor = new Vector3(-44.8f, -.005f, -9.82f);
        Point(innerDoor, mappedDoor, "interior front door");
        Vector3 exteriorDoor = new Vector3(-13.01f, 0f, 10.45f);
        float gap = Vector2.Distance(new Vector2(mappedDoor.x, mappedDoor.z), new Vector2(exteriorDoor.x, exteriorDoor.z));
        Check(gap > 37.6f && gap < 37.8f, "Documented door separation changed: " + gap);
        Debug.Log("VILLA ANCHOR PROPOSAL: interior/exterior doors differ by " + gap.ToString("F2") +
                  " m horizontally; unresolved, no physical connection proven.");

        Direction(Vector3.forward, Vector3.left, "+Z");
        Direction(Vector3.right, Vector3.forward, "+X");
        Direction(Vector3.up, Vector3.up, "+Y");
        Quaternion orientation = Quaternion.Euler(13f, 27f, -8f);
        Quaternion mapped = NeonVillaAnchorProposal.LocalRotationToProposed(orientation);
        Check(Quaternion.Angle(orientation, NeonVillaAnchorProposal.ProposedRotationToLocal(mapped)) < .03f,
              "Orientation round trip.");

        var box = new NeonVillaAnchorProposal.OrientedBox(new Vector3(2f, 1f, -14f),
            new Vector3(1.2f, 1.4f, 3.3f), Quaternion.Euler(0f, 23f, 0f));
        var transformed = NeonVillaAnchorProposal.LocalBoxToProposed(box);
        var restored = NeonVillaAnchorProposal.ProposedBoxToLocal(transformed);
        Equal(box.Center, restored.Center, "box center");
        Equal(box.HalfExtents, restored.HalfExtents, "box extents");
        Check(Quaternion.Angle(box.Rotation, restored.Rotation) < .03f, "Box orientation round trip.");
        for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 offset = Vector3.Scale(box.HalfExtents, new Vector3(x, y, z));
                    Vector3 localCorner = box.Center + box.Rotation * offset;
                    Vector3 proposedCorner = transformed.Center + transformed.Rotation * offset;
                    Equal(NeonVillaAnchorProposal.LocalToProposedWorld(localCorner), proposedCorner, "oriented box corner");
                }
        Reject(() => NeonVillaAnchorProposal.LocalToProposedWorld(new Vector3(float.NaN, 0f, 0f)));
        Reject(() => NeonVillaAnchorProposal.LocalDirectionToProposed(new Vector3(0f, float.PositiveInfinity, 0f)));
        Reject(() => new NeonVillaAnchorProposal.OrientedBox(Vector3.zero, Vector3.zero, Quaternion.identity));
        Reject(() => NeonVillaAnchorProposal.LocalRotationToProposed(new Quaternion(0f, 0f, 0f, 0f)));
        Debug.Log("VILLA ANCHOR PROPOSAL PASS: rigid point/direction/rotation and oriented-box mathematics only; no scene, vehicle, collision, terrain, streaming, save, or gameplay verified.");
    }

    private static void Point(Vector3 local, Vector3 expected, string label)
    {
        Vector3 mapped = NeonVillaAnchorProposal.LocalToProposedWorld(local);
        Equal(mapped, expected, label + " map");
        Equal(NeonVillaAnchorProposal.ProposedWorldToLocal(mapped), local, label + " round trip");
    }
    private static void Direction(Vector3 local, Vector3 expected, string label)
    {
        Vector3 mapped = NeonVillaAnchorProposal.LocalDirectionToProposed(local);
        Equal(mapped, expected, label + " direction");
        Equal(NeonVillaAnchorProposal.ProposedDirectionToLocal(mapped), local, label + " direction round trip");
    }
    private static void Equal(Vector3 actual, Vector3 expected, string label)
    {
        Check((actual - expected).sqrMagnitude <= Epsilon * Epsilon,
            label + ": expected " + expected + ", got " + actual);
    }
    private static void Reject(Action action)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("Invalid input was not rejected.");
    }
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("VILLA ANCHOR PROPOSAL FAIL: " + message);
    }
}
#endif

using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Isolated parametric bridge and lower road for integration experiments.
/// The two roads cross in X/Z but never share a graph node or movement.
/// Nothing is registered in the existing world, streaming or terrain systems.
/// </summary>
public static class NeonPhase5AGradeSeparation
{
    public const float DeckThickness = .4f;
    public const float MaximumRampGrade = .06f;
    public const float MinimumClearance = 4.5f;

    public sealed class Result
    {
        public readonly NeonPhase5ARoadNetwork.Network Network;
        public readonly GameObject Root;
        public readonly float ClearHeight;
        internal Result(NeonPhase5ARoadNetwork.Network network, GameObject root, float height)
        { Network = network; Root = root; ClearHeight = height; }
    }

    /// <summary>
    /// Creates four independent end ports, two two-way roads, and no turning
    /// movements at the crossing. The upper centerline runs along Z and the
    /// lower centerline along X. crossing.y is lower carriageway height.
    /// </summary>
    public static NeonPhase5ARoadNetwork.Network BuildNetwork(Vector3 crossing,
        float elevation = 5.2f, float deckLength = 60f, float rampLength = 150f,
        float upperWidth = 11f, float lowerWidth = 11f, float lowerHalfLength = 110f)
    {
        Validate(crossing, elevation, deckLength, rampLength, upperWidth, lowerWidth, lowerHalfLength);
        var nodes = new List<NeonPhase5ARoadNetwork.Node>();
        var roads = new List<NeonPhase5ARoadNetwork.Road>();
        var lanes = new List<NeonPhase5ARoadNetwork.Lane>();
        var movements = new List<NeonPhase5ARoadNetwork.Movement>();
        float halfDeck = deckLength * .5f;
        float extent = halfDeck + rampLength;
        var south = Node(nodes, "p5a:bridge:port:s", crossing + Vector3.back * extent);
        var north = Node(nodes, "p5a:bridge:port:n", crossing + Vector3.forward * extent);
        var west = Node(nodes, "p5a:under:port:w", crossing + Vector3.left * lowerHalfLength);
        var east = Node(nodes, "p5a:under:port:e", crossing + Vector3.right * lowerHalfLength);
        var bridge = new List<Vector3>();
        const int rampSteps = 48;
        for (int i = 0; i <= rampSteps; i++)
        {
            float t = i / (float)rampSteps;
            bridge.Add(crossing + new Vector3(0f, elevation * Smooth(t), -extent + rampLength * t));
        }
        bridge.Add(crossing + new Vector3(0f, elevation, halfDeck));
        for (int i = 1; i <= rampSteps; i++)
        {
            float t = i / (float)rampSteps;
            bridge.Add(crossing + new Vector3(0f, elevation * (1f - Smooth(t)), halfDeck + rampLength * t));
        }
        bridge[0] = south.Position; bridge[bridge.Count - 1] = north.Position;
        AddRoad(roads, lanes, "p5a:bridge:upper", south, north, upperWidth, bridge.ToArray());
        AddRoad(roads, lanes, "p5a:bridge:lower", west, east, lowerWidth, new[] { west.Position, east.Position });
        return new NeonPhase5ARoadNetwork.Network(nodes, roads, lanes, movements);
    }

    /// <summary>
    /// Builds the road surfaces, two separate levels and a collidable flat
    /// bridge slab. Parent must have identity world transform. The result has
    /// no terrain cut, supports, barriers, motorway merge or chunk streaming.
    /// Do not integrate the upper/lower crossing as a level road intersection.
    /// Destroy Result.Root to release generated meshes.
    /// </summary>
    public static Result Build(Transform parent, Material asphalt, Material pavement, Material marking,
        Vector3 crossing, float elevation = 5.2f, float deckLength = 60f, float rampLength = 150f,
        float upperWidth = 11f, float lowerWidth = 11f, float lowerHalfLength = 110f)
    {
        var network = BuildNetwork(crossing, elevation, deckLength, rampLength, upperWidth, lowerWidth, lowerHalfLength);
        GameObject root = NeonPhase5ARoadMeshes.Build(network, parent, asphalt, pavement, marking);
        root.name = "Phase 5A isolated grade separation";
        try
        {
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = "Bridge slab";
            slab.transform.SetParent(root.transform, false);
            // Leave the asphalt collider as the uppermost surface. The .02 m
            // spacing prevents coincident slab/road triangles at deck height.
            slab.transform.position = crossing + new Vector3(0f, elevation - DeckThickness * .5f - .02f, 0f);
            slab.transform.localScale = new Vector3(upperWidth, DeckThickness, deckLength);
            slab.GetComponent<MeshRenderer>().sharedMaterial = pavement;
            return new Result(network, root, elevation - DeckThickness - .02f);
        }
        catch
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(root); else UnityEngine.Object.DestroyImmediate(root);
            throw;
        }
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);
    private static void Validate(Vector3 p, float elevation, float deckLength, float rampLength,
        float upperWidth, float lowerWidth, float lowerHalfLength)
    {
        if (!Finite(p.x) || !Finite(p.y) || !Finite(p.z) || !Finite(elevation) ||
            !Finite(deckLength) || !Finite(rampLength) || !Finite(upperWidth) || !Finite(lowerWidth) || !Finite(lowerHalfLength))
            throw new ArgumentException("Bridge dimensions must be finite.");
        if (elevation - DeckThickness - .02f < MinimumClearance)
            throw new ArgumentException("Bridge does not provide the minimum clear height.");
        if (rampLength <= 0f || 1.5f * elevation / rampLength > MaximumRampGrade)
            throw new ArgumentException("Bridge ramp is too steep.");
        if (upperWidth < NeonPhase5ARoadNetwork.LaneWidth * 2f || lowerWidth < NeonPhase5ARoadNetwork.LaneWidth * 2f ||
            deckLength < lowerWidth + 8f || lowerHalfLength < upperWidth * .5f + 8f)
            throw new ArgumentException("Bridge and approach widths or lengths are too small.");
    }
    private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    private static NeonPhase5ARoadNetwork.Node Node(List<NeonPhase5ARoadNetwork.Node> nodes, string id, Vector3 position)
    {
        var n = new NeonPhase5ARoadNetwork.Node(id, position, NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort);
        nodes.Add(n); return n;
    }
    private static void AddRoad(List<NeonPhase5ARoadNetwork.Road> roads, List<NeonPhase5ARoadNetwork.Lane> lanes,
        string id, NeonPhase5ARoadNetwork.Node start, NeonPhase5ARoadNetwork.Node end, float width, Vector3[] samples)
    {
        var road = new NeonPhase5ARoadNetwork.Road(id, start, end,
            NeonPhase5ARoadNetwork.RoadKind.Local, width, 1, false, samples);
        roads.Add(road);
        foreach (bool forward in new[] { true, false })
        {
            var points = new Vector3[samples.Length];
            for (int i = 0; i < samples.Length; i++)
            {
                int n = forward ? i : samples.Length - 1 - i;
                int a = Mathf.Max(0, n - 1), b = Mathf.Min(samples.Length - 1, n + 1);
                Vector3 direction = samples[b] - samples[a]; direction.y = 0f; direction.Normalize();
                if (!forward) direction = -direction;
                Vector3 right = new Vector3(direction.z, 0f, -direction.x);
                points[i] = samples[n] + right * (NeonPhase5ARoadNetwork.LaneWidth * .5f);
            }
            lanes.Add(new NeonPhase5ARoadNetwork.Lane(id + (forward ? ":f:0" : ":r:0"), road, forward, 0, points));
        }
    }
}

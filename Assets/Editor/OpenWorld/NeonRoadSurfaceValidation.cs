#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class NeonRoadSurfaceValidation
{
    public static void Run() { Audit(true); }
    public static void BindingsOnly() { Audit(false); }
    static void Audit(bool includeTraffic)
    {
        NeonRoadSurfaceAssets.ValidateMaterial();
        Material common = NeonRoadSurface.Shared;
        if (NeonCity40.Material("Asphalt") != common || NeonCity50Materials.Get("Asphalt") != common ||
            NeonCity40.Material("AsphaltPatch") != common) throw new InvalidOperationException("City variants bypass common asphalt");
        var streamer = UnityEngine.Object.FindFirstObjectByType<NeonWorldStreamer>();
        if (streamer == null || streamer.roadMaterial != common) throw new InvalidOperationException("Serialized streamer reference differs");
        Material paint = streamer.markingMaterial;
        var byKind = new SortedDictionary<string,int>();
        int chunks = 0, surfaces = 0;
        for (int z = 0; z < 10; z++) for (int x = 0; x < 10; x++)
        {
            var parent = new GameObject("Temporary common asphalt audit");
            try
            {
                GameObject root = NeonOpenWorldRoads.BuildChunk(parent.transform, x, z, common, paint);
                NeonPhase5A3ResidentialRoads.BuildChunk(parent.transform, x, z, common, streamer.cityConcreteMaterial, paint);
                if (x == NeonPhase5AIntegration.ChunkX && z == NeonPhase5AIntegration.ChunkZ)
                    NeonPhase5ARoadMeshes.Build(NeonPhase5AIntegration.PilotNetwork,parent.transform,common,streamer.cityConcreteMaterial,paint,true);
                if (root.GetComponent<MeshRenderer>().sharedMaterial != common) throw new InvalidOperationException("Chunk base asphalt differs");
                foreach (MeshRenderer renderer in parent.GetComponentsInChildren<MeshRenderer>(true))
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (NeonRoadSurface.IsLegacyAsphalt(material)) throw new InvalidOperationException("Legacy public material remains: " + renderer.name);
                    bool road = renderer.name.StartsWith("Roads ") || renderer.name.StartsWith("Regional road ") ||
                        renderer.name == "Mountain roadway" || renderer.name == "Motorway carriageways and ramps" ||
                        renderer.name.StartsWith("Motorway 2.0 connected ramp ") || renderer.name == "Motorway emergency bay" ||
                        renderer.name == "Phase 5A road surface";
                    if (road && material != common) throw new InvalidOperationException("Road factory bypass: " + renderer.name);
                    if (material == common)
                    {
                        surfaces++;
                        string kind = renderer.name.StartsWith("Roads ") ? "Grid/intersections/workshop corners" :
                            renderer.name.StartsWith("Motorway 2.0 connected ramp ") ? "Motorway ramps" : renderer.name;
                        byKind[kind] = byKind.TryGetValue(kind, out int n) ? n + 1 : 1;
                        var filter = renderer.GetComponent<MeshFilter>();
                        if (filter == null || filter.sharedMesh == null) throw new InvalidOperationException("Road mesh missing");
                        foreach (Vector3 vertex in filter.sharedMesh.vertices)
                        {
                            Vector3 world = filter.transform.TransformPoint(vertex);
                            if (!float.IsFinite(world.x) || !float.IsFinite(world.y) || !float.IsFinite(world.z))
                                throw new InvalidOperationException("Nonfinite public surface position");
                        }
                    }
                }
                chunks++;
            }
            finally { UnityEngine.Object.DestroyImmediate(parent); }
        }
        if (includeTraffic) NeonEuropeanTrafficValidation.Run();
        string summary = "COMMON ASPHALT VALIDATION PASS: chunks=" + chunks + "; commonSurfaceRenderers=" + surfaces +
            "; original Autobahn material and maps; worldMetresPerTile=" + NeonRoadSurface.MetresPerTile +
            (includeTraffic ? "; complete European lane/physical regression.\n" : "; shared-material binding audit.\n");
        foreach (var kind in byKind) summary += kind.Key + "=" + kind.Value + "\n";
        File.WriteAllText(NeonRoadSurfaceAssets.ReportFolder + (includeTraffic ? "/Validierung.txt" : "/Materialvalidierung-Autobahn.txt"), summary);
        Debug.Log(summary);
    }
}
#endif

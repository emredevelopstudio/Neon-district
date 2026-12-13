using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonDistrict.LivingCity
{
    public sealed partial class CityVehiclePresentation
    {
        struct DistancePart
        {
            public MeshFilter filter;
            public Mesh original, reduced;
        }

        DistancePart[] distanceParts = Array.Empty<DistancePart>();
        bool usingDistanceMeshes;
        static int distanceCameraFrame = -1;
        static Camera distanceCamera;
        static readonly Dictionary<CityTrafficVehicleSpec, Dictionary<Mesh, Mesh>> distanceModels = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetDistanceModels()
        {
            distanceModels.Clear();
            distanceCameraFrame = -1;
            distanceCamera = null;
        }

        void PrepareDistanceMeshes()
        {
            if (!civilian) return;
            if (!distanceModels.TryGetValue(definition, out var meshes))
            {
                meshes = new Dictionary<Mesh, Mesh>();
                var bank = Resources.Load<NeonVehicleMeshLodBank>("TrafficVehicles/" + ModelId + "_distance");
                if (bank)
                    foreach (var prefabFilter in definition.Prefab.GetComponentsInChildren<MeshFilter>(true))
                    {
                        var original = prefabFilter.sharedMesh;
                        if (!original || meshes.ContainsKey(original)) continue;
                        var entry = bank.Find(original);
                        if (entry != null && entry.lod && entry.lod.subMeshCount==original.subMeshCount) meshes.Add(original, entry.lod);
                    }
                distanceModels.Add(definition, meshes);
            }
            if (meshes.Count == 0) return;
            var parts = new List<DistancePart>();
            var emitters = new HashSet<Renderer>();
            foreach (var lamp in lamps) emitters.Add(lamp.Renderer);
            foreach (var filter in GetComponentsInChildren<MeshFilter>(true))
            {
                var source = filter.sharedMesh;
                if (source && meshes.TryGetValue(source, out var reduced) && !emitters.Contains(filter.GetComponent<MeshRenderer>()))
                    parts.Add(new DistancePart { filter = filter, original = source, reduced = reduced });
            }
            distanceParts = parts.ToArray();
        }

        void UpdateDistanceMeshes()
        {
            if (distanceParts.Length == 0) return;
            if (distanceCameraFrame != Time.frameCount)
            {
                distanceCameraFrame = Time.frameCount;
                distanceCamera = Camera.main;
            }
            // Hysteresis avoids resubmitting meshes as a car crosses a distance boundary.
            float radius = usingDistanceMeshes ? 40f : 50f;
            bool distant = distanceCamera &&
                (transform.position - distanceCamera.transform.position).sqrMagnitude > radius * radius;
            if (distant == usingDistanceMeshes) return;
            foreach (var part in distanceParts)
                if (part.filter) part.filter.sharedMesh = distant ? part.reduced : part.original;
            foreach (var rotor in brakeRotors) if(rotor)rotor.enabled=!distant;
            usingDistanceMeshes = distant;
        }
    }
}

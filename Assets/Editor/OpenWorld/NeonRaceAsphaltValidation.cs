#if UNITY_EDITOR
using System;
using UnityEngine;

public static class NeonRaceAsphaltValidation
{
    public static void Run()
    {
        Material publicRoad = NeonRoadSurface.Shared;
        Material shared = NeonCircuitSurface.Asphalt;
        GameObject ringRoot = new GameObject("Temporary Ring asphalt audit");
        GameObject ridgeRoot = new GameObject("Temporary Ridge asphalt audit");
        GameObject suzukaRoot = new GameObject("Temporary Suzuka asphalt audit");
        int sectors = 0, ridgeSurfaces = 0, suzukaSectors = 0, rays = 0;
        try
        {
            var ring = ringRoot.AddComponent<NeonRingCircuit>(); ring.Build(shared);
            var ridge = ridgeRoot.AddComponent<NeonRidgeCircuit>(); ridge.Build(shared, new Vector3(0,2500,0));
            foreach (var renderer in ringRoot.GetComponentsInChildren<MeshRenderer>())
            {
                if (renderer.name.StartsWith("Ring surface sector "))
                {
                    var slots = renderer.sharedMaterials;
                    Require(slots.Length == 3 && slots[0] == shared && slots[1] != shared && slots[2] != shared,
                        "Ring asphalt/curb submeshes changed: " + renderer.name);
                    sectors++;
                }
                if (renderer.name == "Ring access road") Require(renderer.sharedMaterial == shared, "Ring approach differs");
            }
            Require(sectors > 20, "Incomplete Ring sector audit");
            foreach (string name in new[] { "Road", "Pit lane", "Paddock floor" })
            {
                var part = ridgeRoot.transform.Find(name);
                Require(part != null && part.GetComponent<MeshRenderer>().sharedMaterial == shared, "Ridge surface differs: " + name);
                Require(part.GetComponent<MeshCollider>() != null, "Ridge collider lost: " + name);
                ridgeSurfaces++;
            }
            foreach (string name in new[] { "Left curb paint red", "Left curb paint white", "Right curb paint red", "Right curb paint white" })
                Require(ridgeRoot.transform.Find(name).GetComponent<MeshRenderer>().sharedMaterial != shared, "Ridge curb paint replaced");
            var suzuka=suzukaRoot.AddComponent<NeonSuzukaCircuit>();suzuka.Build();
            foreach(var r in suzukaRoot.GetComponentsInChildren<MeshRenderer>())
                if(r.name.StartsWith("Suzuka racing surface "))
                {Require(r.sharedMaterial==shared && r.sharedMaterials[1]!=shared && r.sharedMaterials[2]!=shared,"Suzuka asphalt/kerb material mismatch");suzukaSectors++;}
            Require(suzukaSectors>20,"Incomplete Suzuka surface audit");
            foreach(string name in new[]{"Suzuka pit lane","Suzuka access road"})
                Require(suzukaRoot.transform.Find(name).GetComponent<MeshRenderer>().sharedMaterial==shared,"Suzuka ancillary surface mismatch");
            Physics.SyncTransforms();
            for (int i=0;i<32;i++) foreach (float lateral in new[]{-4f,0f,4f})
            {
                CheckSupport(NeonSuzukaCircuit.Surface(NeonSuzukaCircuit.Length*i/32f,lateral),suzukaRoot.transform); rays++;
                CheckSupport(NeonRingCircuit.Surface(NeonRingCircuit.Length*i/32f,lateral),ringRoot.transform); rays++;
                int n=i*NeonRidgeCircuit.Samples/32;
                Vector3 forward=ridge.Forward(n);forward.y=0;forward.Normalize();
                CheckSupport(ridge.Point(n)+new Vector3(-forward.z,0,forward.x)*lateral,ridgeRoot.transform); rays++;
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(ringRoot); UnityEngine.Object.DestroyImmediate(ridgeRoot); UnityEngine.Object.DestroyImmediate(suzukaRoot); }
        Require(shared != null && NeonCircuitSurface.Asphalt == shared && NeonRoadSurface.Shared == publicRoad,
            "Unloading a circuit destroyed a shared material");
        Debug.Log($"RACE ASPHALT PASS Ring sectors={sectors}; Ridge surfaces={ridgeSurfaces}; Suzuka sectors={suzukaSectors}; collider probes={rays}; separate kerb paints retained; shared material survives unload");
    }
    static void CheckSupport(Vector3 p,Transform root)
    {
        foreach(var hit in Physics.RaycastAll(p+Vector3.up*.5f,Vector3.down,1f,~0,QueryTriggerInteraction.Ignore))
            if(hit.collider.transform.IsChildOf(root)&&Mathf.Abs(hit.point.y-p.y)<.05f)return;
        throw new Exception("Circuit collision support missing at "+p);
    }
    static void Require(bool okay,string message){if(!okay)throw new Exception(message);}
}
#endif

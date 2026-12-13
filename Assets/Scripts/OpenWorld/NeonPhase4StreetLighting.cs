using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// A small night-time treatment for the workshop-side street. Two nearest
// unshadowed point lights affect nearby objects. Soft additive meshes suggest
// light on the large vertex-lit road; they are not physical illumination.
// No collision, global pipeline asset or other scene is changed.
public sealed class NeonPhase4StreetLighting : MonoBehaviour
{
    private readonly List<Vector3> fixtures = new List<Vector3>();
    private readonly Light[] lights = new Light[2];
    private NeonCityLighting dayNight;
    private Transform player;
    private MeshRenderer pools;
    private Mesh poolMesh;
    private Material poolMaterial;
    private bool suppressPoolsForTest, suppressRealLightsForTest;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(NeonMapRebuildMode.Enabled)return;
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        if (FindFirstObjectByType<NeonPhase4StreetLighting>() != null) return;
        new GameObject("Workshop street night lighting").AddComponent<NeonPhase4StreetLighting>();
    }

    private void Start()
    {
        if(NeonMapRebuildMode.Enabled){enabled=false;return;}
        var args = System.Environment.GetCommandLineArgs();
        suppressPoolsForTest = System.Array.IndexOf(args, "-neon-phase43-disable-light-pools") >= 0;
        suppressRealLightsForTest = System.Array.IndexOf(args, "-neon-phase43-disable-real-lights") >= 0;
        dayNight = FindFirstObjectByType<NeonCityLighting>();
        var car = FindFirstObjectByType<PrototypeCarController>();
        if (car != null) player = car.transform;
        // Existing authored lamps on the east side of the workshop street.
        foreach (float z in new[] { 5f, 25f, 45f }) fixtures.Add(new Vector3(8.45f, 4.98f, z));
        // Only add lights at these positions if the documented imported 3D
        // lamps are available; never silently replace an absent asset by boxes.
        var lamp = Resources.Load<GameObject>("Phase4StreetLamp/street_lamp_01_1k");
        if (lamp != null)
        {
            foreach (float z in new[] { 65f, 85f, 115f })
            {
                var instance = Instantiate(lamp, new Vector3(9.65f, .06f, z), Quaternion.identity, transform);
                instance.name = "Poly Haven street lamp " + z;
                // Imported prefabs may contain inactive children that are
                // enabled later; decoration must never obstruct the road.
                foreach (var collider in instance.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                fixtures.Add(new Vector3(9.65f, 3.33f, z));
            }
        }
        else Debug.LogWarning("PHASE4 LIGHTING: street lamp asset unavailable; new street lamps and their light pools omitted.");

        for (int i = 0; i < lights.Length; i++)
        {
            var lightObject = new GameObject("Workshop street pooled light " + i);
            lightObject.transform.SetParent(transform, false);
            lights[i] = lightObject.AddComponent<Light>();
            lights[i].type = LightType.Point;
            lights[i].color = new Color(1f, .79f, .57f);
            lights[i].intensity = 8f;
            lights[i].range = 16f;
            lights[i].shadows = LightShadows.None;
            lights[i].enabled = false;
        }
        var shader = Resources.Load<Shader>("NeonPhase4LightPool");
        if (shader == null) { Debug.LogWarning("PHASE4 LIGHTING: pool shader unavailable"); return; }
        poolMaterial = new Material(shader) { name = "Workshop street subtle night light pools" };
        poolMesh = BuildPools(fixtures);
        var poolObject = new GameObject("Workshop street light pool illusion");
        poolObject.transform.SetParent(transform, false);
        poolObject.AddComponent<MeshFilter>().sharedMesh = poolMesh;
        pools = poolObject.AddComponent<MeshRenderer>();
        pools.sharedMaterial = poolMaterial;
        pools.shadowCastingMode = ShadowCastingMode.Off;
        pools.receiveShadows = false;
        pools.enabled = false;
    }

    private void LateUpdate()
    {
        bool nearby = dayNight != null && dayNight.IsNight && player != null &&
            Mathf.Abs(player.position.x) < 65f && player.position.z > -30f && player.position.z < 160f;
        if (pools != null) pools.enabled = nearby && !suppressPoolsForTest;
        int first = -1, second = -1;
        float firstDist = float.MaxValue, secondDist = float.MaxValue;
        if (nearby)
            for (int i = 0; i < fixtures.Count; i++)
            {
                float distance = (fixtures[i] - player.position).sqrMagnitude;
                if (distance < firstDist) { secondDist = firstDist; second = first; firstDist = distance; first = i; }
                else if (distance < secondDist) { secondDist = distance; second = i; }
            }
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i] == null) continue;
            int index = i == 0 ? first : second;
            lights[i].enabled = nearby && !suppressRealLightsForTest && index >= 0 && (fixtures[index] - player.position).sqrMagnitude < 45f * 45f;
            if (lights[i].enabled) lights[i].transform.position = fixtures[index];
        }
    }

    private static Mesh BuildPools(List<Vector3> positions)
    {
        var vertices = new List<Vector3>(); var colors = new List<Color>(); var triangles = new List<int>();
        const int sectors = 24;
        // Pools are clipped to the 14 m carriageway and rendered below paint.
        // The nested rings softly fade to transparent at the edge.
        foreach (var lamp in positions)
        {
            int start = vertices.Count;
            for (int ring = 0; ring <= 4; ring++)
            {
                float radius = ring / 4f;
                // The URP asset uses vertex-lit additional lights and the road
                // has long triangles, so its real point lights alone are almost
                // invisible on the asphalt. A restrained warm overlay keeps the
                // lane readable; the paint remains rendered above it.
                float alpha = .22f * (1f - radius) * (1f - radius);
                for (int i = 0; i < sectors; i++)
                {
                    float angle = Mathf.PI * 2f * i / sectors;
                    float x = Mathf.Clamp(1f + Mathf.Cos(angle) * radius * 5.8f, -6.9f, 6.9f);
                    float z = lamp.z + Mathf.Sin(angle) * radius * 9f;
                    vertices.Add(new Vector3(x, NeonOpenWorldRoads.RoadHeight + .004f, z));
                    colors.Add(new Color(1f, .68f, .37f, alpha));
                    if (ring == 0) continue;
                    int current = start + ring * sectors + i;
                    int next = start + ring * sectors + (i + 1) % sectors;
                    int prev = current - sectors, prevNext = next - sectors;
                    triangles.Add(prev); triangles.Add(current); triangles.Add(next);
                    triangles.Add(prev); triangles.Add(next); triangles.Add(prevNext);
                }
            }
        }
        var mesh = new Mesh { name = "Workshop street night light pool illusion" };
        mesh.SetVertices(vertices); mesh.SetColors(colors); mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds();
        return mesh;
    }

    private void OnDestroy()
    {
        if (poolMesh != null) Destroy(poolMesh);
        if (poolMaterial != null) Destroy(poolMaterial);
    }
}

using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Parked display meshes only. The chassis, selectable display and its materials
// retain their original owners. Close inspection restores the source geometry.
public sealed class NeonParkedVehicleDetail : MonoBehaviour
{
    public const string BundleName = "parked-native-lods";
    static AssetBundle bundle;
    static bool loadAttempted;
    static int users;
    static readonly Dictionary<string, Dictionary<string, Mesh>> banks = new Dictionary<string, Dictionary<string, Mesh>>();
    readonly List<MeshFilter> filters = new List<MeshFilter>();
    readonly List<Mesh> originals = new List<Mesh>(), reduced = new List<Mesh>();
    Camera view;
    float nextCheck;
    bool far;

    public static string Key(Mesh mesh)
    {
        Bounds b = mesh.bounds;
        return mesh.name + "|" + mesh.vertexCount + "|" + mesh.subMeshCount + "|" + mesh.GetIndexCount(0) +
               "|" + b.center.GetHashCode() + "|" + b.size.GetHashCode();
    }

    public void Configure(string vehicle)
    {
        // The F82 has a separate visual LOD owner and batched display meshes.
        if(vehicle=="bmw_m4_f82"){enabled=false;return;}
        var displayFilters=GetComponentsInChildren<MeshFilter>(true);
        // Some imported cars already use a compact game mesh. Keep their
        // original body panels and wheel silhouettes at showroom distances.
        long triangleCount=0;
        foreach(var filter in displayFilters)
        {
            var source=filter.sharedMesh;
            if(!source)continue;
            for(int sub=0;sub<source.subMeshCount;sub++)triangleCount+=source.GetIndexCount(sub)/3;
            if(triangleCount>=100000)break;
        }
        if(triangleCount<100000){enabled=false;return;}
        if (!loadAttempted)
        {
            loadAttempted = true;
            string path = Path.Combine(Application.streamingAssetsPath, "GarageDetail", BundleName);
            if (File.Exists(path)) bundle = AssetBundle.LoadFromFile(path);
        }
        if (!bundle || !bundle.Contains(vehicle)){enabled=false;return;}
        if (!banks.TryGetValue(vehicle, out var bank))
        {
            bank = new Dictionary<string, Mesh>();
            foreach (var mesh in bundle.LoadAssetWithSubAssets<Mesh>(vehicle))
                if (mesh && mesh.vertexCount > 0) bank[mesh.name] = mesh;
            banks.Add(vehicle,bank);
        }
        foreach(var filter in displayFilters)
        {
            var mesh = filter.sharedMesh;
            if (!mesh || mesh.subMeshCount == 0 || !bank.TryGetValue(Key(mesh),out var low)) continue;
            filters.Add(filter); originals.Add(mesh); reduced.Add(low);
        }
        if (NeonSaveSystem.IsDiagnosticRun) Debug.Log("GARAGE DISPLAY LOD "+vehicle+" assigned="+filters.Count);
        enabled = filters.Count > 0;
    }

    void Awake(){ users++; }
    void LateUpdate()
    {
        if(Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + .12f;
        if(!view || !view.isActiveAndEnabled) view=Camera.main;
        if(!view) return;
        float distanceSquared=(view.transform.position-transform.position).sqrMagnitude;
        // Use hysteresis at walking speed. Near the open door, paint, wheels and
        // cockpit are always taken from the original imported model.
        bool next=NeonGraphicsPresentation.NativeBudgetLevel >= 0 && distanceSquared>(far?12.25f:20.25f);
        if(next!=far) SetFar(next);
    }
    void SetFar(bool next)
    {
        for(int i=0;i<filters.Count;i++)
        {
            var filter=filters[i];
            if(filter && filter.sharedMesh==(far?reduced[i]:originals[i]))
                filter.sharedMesh=next?reduced[i]:originals[i];
        }
        far=next;
    }
    void OnDisable(){ if(far) SetFar(false); }
    void OnDestroy()
    {
        if(--users!=0)return;
        banks.Clear();
        if(bundle) bundle.Unload(true);
        bundle=null; loadAttempted=false;
    }
}

using System;
using UnityEngine;

/// <summary>Offline-baked, licensed real model palette. No procedural building
/// fallback and no live network/download dependency in the player.</summary>
public sealed class NeonMapExternalBuildingBank : ScriptableObject
{
    public const string ResourcePath="NeonMapExternal/Buildings";
    public static string ActiveResourcePath => NeonReferenceWorldRevision.Enabled ? "NeonReferenceWorld/ModernBuildings" : ResourcePath;
    public const int CurrentFormat=2;
    public int Format=CurrentFormat;
    public string BakeHash,SourceManifestHash;
    public Entry[] Entries=Array.Empty<Entry>();
    [Serializable] public sealed class Entry
    {
        public string Id,SourceSha256,GeometrySha256,License="CC0-1.0";
        public string OriginalSha256,LicenseURL,SourceUrl;
        public string[] Profiles;public int MaxInstances;public float MinimumSameTypeDistance;
        public string[] LodMeshHashes;
        public GameObject Prefab;
        public Vector3 Size,BoundsCenter,Front=Vector3.forward;
        public int[] LodTriangles;
        public int MaterialCount;
    }
    static NeonMapExternalBuildingBank cached;
    static string cachedResource;
    public static void ResetCached(){cached=null;cachedResource=null;}
    public static bool ValidReferenceLicense(Entry e)
    {
        if(e==null||string.IsNullOrEmpty(e.SourceUrl))return false;
        if((e.License=="royalty_free"||e.License=="cc_zero")&&e.LicenseURL=="https://www.blendkit.com/docs/licenses/"&&e.SourceUrl.StartsWith("https://www.blendkit.com/asset-gallery-detail/",StringComparison.Ordinal))return true;
        return e.License=="CC0-1.0"&&e.LicenseURL=="https://polyhaven.com/license"&&e.SourceUrl.StartsWith("https://polyhaven.com/a/",StringComparison.Ordinal);
    }
    public static NeonMapExternalBuildingBank Load()
    {
        string resource=ActiveResourcePath;
        if(cached!=null&&cachedResource==resource)return cached;
        var bank=Resources.Load<NeonMapExternalBuildingBank>(resource);
        if(NeonReferenceWorldRevision.Enabled)
        {
            if(bank==null||bank.Format!=3||string.IsNullOrEmpty(bank.BakeHash)||string.IsNullOrEmpty(bank.SourceManifestHash)||bank.Entries==null||bank.Entries.Length<3)throw new InvalidOperationException("Measured modern reference palette missing");
            int registeredLods=bank.Entries[0]?.LodTriangles?.Length??0;if(registeredLods!=3&&registeredLods!=4)throw new InvalidOperationException("Reference palette requires original threeLOD or reviewed fourLOD contract");
            var ids=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            foreach(var e in bank.Entries)if(e==null||!ids.Add(e.Id)||e.Prefab==null||!ValidReferenceLicense(e)||string.IsNullOrEmpty(e.OriginalSha256)||string.IsNullOrEmpty(e.SourceSha256)||string.IsNullOrEmpty(e.SourceUrl)||string.IsNullOrEmpty(e.GeometrySha256)||e.Profiles==null||e.Profiles.Length==0||e.MaxInstances<=0||!float.IsFinite(e.MinimumSameTypeDistance)||e.MinimumSameTypeDistance<0||e.Front!=Vector3.forward||e.Size.x<=0||e.Size.y<=0||e.Size.z<=0||e.LodTriangles==null||e.LodTriangles.Length!=registeredLods||e.LodMeshHashes==null||e.LodMeshHashes.Length!=registeredLods||e.Prefab.GetComponent<LODGroup>()==null||e.Prefab.GetComponent<LODGroup>().GetLODs().Length!=registeredLods||e.Id=="old_european_house"||e.Id=="compact_factory_freepoly"||e.Id=="game_ready_house")throw new InvalidOperationException("Invalid modern source palette entry");
            cachedResource=resource;return cached=bank;
        }
        if(bank==null)return null;
        if((bank.Format<1||bank.Format>CurrentFormat)||string.IsNullOrEmpty(bank.BakeHash)||bank.Entries==null||bank.Entries.Length<3)throw new InvalidOperationException("External building bank has not passed its offline bake.");
        foreach(var entry in bank.Entries)if(entry==null||entry.Prefab==null||string.IsNullOrEmpty(entry.GeometrySha256)||entry.LodMeshHashes==null||entry.LodMeshHashes.Length!=3||entry.License!="CC0-1.0"||entry.Size.x<=0||entry.Size.y<=0||entry.Size.z<=0||entry.LodTriangles==null||entry.LodTriangles.Length!=3)throw new InvalidOperationException("Incomplete external building entry.");
        cachedResource=resource;return cached=bank;
    }
}

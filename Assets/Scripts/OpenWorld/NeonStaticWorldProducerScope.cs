#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;

// Static world metadata only. Full Windows compilation/package identity still
// binds every source. Root-approved role data cannot approve geometry or FPS.
public static class NeonStaticWorldProducerScope
{
    public const string PolicyId="reference-static-world-exact-five-reviewed-roles-v2";
    public const string ApprovalPath="Tools/WorldReference20261115/StaticProducerScope02/Approved-Offline-Roles.json";
    public const string AmgPresentation="Assets/Scripts/OpenWorld/MercedesAmgGt63Visuals.cs";
    public const string AmgWindowsDiagnostic="Assets/Scripts/OpenWorld/NeonAmgGt63WindowsQa.cs";
    public const string AmgExhaust="Assets/Scripts/OpenWorld/MercedesAmgGt63Exhaust.cs";
    public const string AmgEngineAudio="Assets/Scripts/OpenWorld/MercedesAmgGt63EngineAudio.cs";
    public const string VehicleLighting="Assets/Scripts/OpenWorld/NeonVehicleLightingSystem.cs";
    static Dictionary<string,string> RoleCatalog()=>new Dictionary<string,string>(StringComparer.Ordinal)
    {
        {AmgPresentation,"AMG_INSTANCE_PRESENTATION"},
        {AmgWindowsDiagnostic,"EXPLICIT_WINDOWS_AMG_DIAGNOSTIC"},
        {AmgExhaust,"AMG_EXHAUST"},
        {AmgEngineAudio,"AMG_ENGINE_AUDIO"},
        {VehicleLighting,"VEHICLE_LIGHTING"}
    };
    [Serializable] sealed class Role{public string path,sha256,role;}
    [Serializable] sealed class Approval
    {
        public int format;public string policyId,approvalKind,reviewedBy,reviewEvidencePath,reviewEvidenceSha256;
        public bool rootApproved;public Role[] files;
    }
    static string Normalize(string path)
    {if(path==null)throw new ArgumentNullException(nameof(path));return path.Replace('\\','/');}
    internal static bool IsRolePath(string path)
    {string p=Normalize(path);return p==AmgPresentation||p==AmgWindowsDiagnostic||p==AmgExhaust||p==AmgEngineAudio||p==VehicleLighting;}
    static void Need(bool value,string message)
    {if(!value)throw new InvalidOperationException("Static-world source role review required: "+message);}
    static string Hash(string path)
    {Need(File.Exists(path),"File missing: "+path);using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    internal static void ValidateRoles(string approvalPath)
    {
        Need(File.Exists(approvalPath),"Root-owned approval missing: "+approvalPath);
        var a=JsonUtility.FromJson<Approval>(File.ReadAllText(approvalPath));
        Need(a!=null&&a.format==1&&a.policyId==PolicyId&&a.rootApproved&&a.reviewedBy=="root"&&
            a.approvalKind=="EDITMODE_STATIC_WORLD_NONPARTICIPATION"&&a.files!=null&&a.files.Length==5,
            "Explicit current-policy Root approval of the exact five roles required");
        Need(!string.IsNullOrEmpty(a.reviewEvidencePath)&&a.reviewEvidencePath.Replace('\\','/').StartsWith("Tools/WorldReference20261115/",StringComparison.Ordinal),"Project-owned independent review evidence required");
        string full=Path.GetFullPath(a.reviewEvidencePath),allowed=Path.GetFullPath("Tools/WorldReference20261115")+Path.DirectorySeparatorChar;
        Need(full.StartsWith(allowed,StringComparison.OrdinalIgnoreCase)&&Hash(full)==a.reviewEvidenceSha256,"Pinned independent role review changed");
        var remaining=RoleCatalog();
        foreach(var f in a.files)
        {
            Need(f!=null,"Missing role record");string p=Normalize(f.path);
            Need(remaining.TryGetValue(p,out string expectedRole),"Unexpected or repeated excluded source path: "+p);
            remaining.Remove(p);Need(f.role==expectedRole,"Role identity differs: "+p);
            Need(Hash(p)==f.sha256,"Unreviewed source bytes: "+p+"; obtain a new independent role review and explicit Root approval");
        }
        Need(remaining.Count==0,"Complete exact five-role approval required");
    }
    public static void RequireCurrentRoles()
    {if(NeonReferenceWorldRevision.Enabled)ValidateRoles(ApprovalPath);}
    public static bool Includes(string path)=>Includes(path,NeonReferenceWorldRevision.Enabled,ApprovalPath);
    // Internal overload only supports bounded managed contract controls with a
    // private synthetic approval. Production always uses the fixed Root path.
    internal static bool Includes(string path,bool referenceWorld,string approvalPath)
    {
        if(!referenceWorld)return true;
        if(!IsRolePath(path))return true;
        ValidateRoles(approvalPath);return false;
    }
}
#endif

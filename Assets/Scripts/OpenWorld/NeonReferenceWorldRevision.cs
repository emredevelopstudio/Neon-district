using System;
using System.Security.Cryptography;
using UnityEngine;

// The user's new reference is a prospective world revision. It never validates
// a bank or an old geometry report merely by enabling this policy.
public static class NeonReferenceWorldRevision
{
    public const string Revision="reference-20261115-v1";
    [Serializable] public sealed class Definition
    {public int format;public string revision,referenceSha256,currentMapSha256;public bool retainExistingCircuits,retainImportantSites;}
    static bool? enabled;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()=>enabled=null;
#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
    static void Watch(){UnityEditor.EditorApplication.projectChanged-=Reset;UnityEditor.EditorApplication.projectChanged+=Reset;}
#endif
    public static bool Enabled
    {
        get
        {
            if(enabled.HasValue)return enabled.Value;
            var source=Resources.Load<TextAsset>("NeonReferenceWorld/Definition");
            if(source==null)return(enabled=false).Value;
            var d=JsonUtility.FromJson<Definition>(source.text);
            if(d==null||d.format!=1||d.revision!=Revision||!d.retainExistingCircuits||!d.retainImportantSites||!ValidHash(d.referenceSha256)||!ValidHash(d.currentMapSha256))
                throw new InvalidOperationException("Invalid reference-world authority document.");
            var map=Resources.Load<TextAsset>("NeonMap/MasterPlan");
            if(map==null)throw new InvalidOperationException("Reference-world map data missing.");
            using(var hash=SHA256.Create())
                if(BitConverter.ToString(hash.ComputeHash(map.bytes)).Replace("-","").ToLowerInvariant()!=d.currentMapSha256)
                    throw new InvalidOperationException("Reference-world definition does not bind the actual map.");
            return(enabled=true).Value;
        }
    }
    static bool ValidHash(string value)
    {if(value==null||value.Length!=64)return false;foreach(char c in value)if(!((c>='0'&&c<='9')||(c>='a'&&c<='f')))return false;return true;}
}

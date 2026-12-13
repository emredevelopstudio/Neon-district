#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;

// User authorized integration into the main project. Bind the actual project
// contents instead of requiring the temporary roads workspace folder name.
public static class NeonMapEditorProjectGuard
{
    public static void Require()
    {
        string root=Directory.GetParent(Application.dataPath).FullName;
        if(!File.Exists(Path.Combine(root,"ProjectSettings/ProjectVersion.txt"))||
           !File.Exists(Path.Combine(root,"Assets/OpenWorld/NeonDistrictOpenWorld.unity")))
            throw new InvalidOperationException("Neon District Unity project and actual world scene required");
        string source=Path.Combine(root,"Assets/Resources/NeonMap/MasterPlan.txt");
        if(!File.Exists(source))throw new InvalidOperationException("Original binding world map missing");
        string digest;
        using(var sha=SHA256.Create())digest=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(source))).Replace("-","").ToLowerInvariant();
        if(digest!=NeonExactRoadLayout.Shared.SourceMapSha256)
            throw new InvalidOperationException("Actual project map differs from the exact shared source binding");
    }
}
#endif

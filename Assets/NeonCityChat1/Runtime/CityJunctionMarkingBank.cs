using System;
using System.Security.Cryptography;
using UnityEngine;

namespace NeonDistrict.CityBuild
{
    // Independent additive city layer. It owns no road, terrain or vegetation.
    public sealed class CityJunctionMarkingBank : ScriptableObject
    {
        public const string ResourcePath = "NeonCityChat1/JunctionMarkings/Bank";
        public const string AssetPath = "Assets/Resources/NeonCityChat1/JunctionMarkings/Bank.asset";
        public const string CandidatePath = "Assets/NeonCityChat1/Editor/Generated/Bank.candidate.asset";
        public const int CurrentFormat = 2;
        [Serializable] public sealed class Chunk
        {
            public int x, z, triangles;
            public Vector3 origin;
            public Bounds worldBounds;
            public Mesh mesh;
        }
        public int format = CurrentFormat;
        public string mapSha256, referenceSha256, profileDocumentSha256, geometrySha256;
        public int crosswalks, arrows, junctions, nativeRaycasts, sidewalkLandings;
        public bool actualAsphaltClipped, actualColliderReviewed, actualSidewalkLandingsReviewed, runtimeApproved;
        public string nativeProofSha256, visualProofSha256;
        public Chunk[] chunks = Array.Empty<Chunk>();

        public static string ResourceHash(string path)
        {
            var source = Resources.Load<TextAsset>(path);
            if (source == null) return "absent";
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(source.bytes)).Replace("-", "").ToLowerInvariant();
        }
        public bool MatchesCurrentMap()
        {
            if (format != CurrentFormat || !actualAsphaltClipped || !actualColliderReviewed || !actualSidewalkLandingsReviewed || sidewalkLandings != crosswalks*2 ||
                string.IsNullOrEmpty(geometrySha256) || chunks == null || chunks.Length == 0 || crosswalks <= 0 || nativeRaycasts <= 0)
                return false;
            if (mapSha256 != ResourceHash("NeonMap/MasterPlan") || referenceSha256 != ResourceHash("NeonReferenceWorld/Definition") ||
                profileDocumentSha256 != ResourceHash(NeonExactRoadProfiles.ResourcePath)) return false;
            foreach (var c in chunks)
                if (c == null || c.mesh == null || c.triangles <= 0 || c.mesh.subMeshCount != 1 ||
                    c.mesh.GetIndexCount(0) != (uint)c.triangles * 3 || !c.worldBounds.Contains(c.origin + c.mesh.bounds.center)) return false;
            return true;
        }
        static bool Hash(string text)
        { if(text==null||text.Length!=64)return false;foreach(char c in text)if(!((c>='0'&&c<='9')||(c>='a'&&c<='f')))return false;return true; }
        public bool ReadyForRuntime() => runtimeApproved && Hash(nativeProofSha256) && Hash(visualProofSha256) && MatchesCurrentMap();
    }
}

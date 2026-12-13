#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using D = NeonDistrict.CityBuild.CityPaintGeometry.Point;

namespace NeonDistrict.CityBuild.Editor
{
    public static class CityJunctionMarkingBake
    {
        const string Folder = "Assets/NeonCityChat1/Generated/JunctionMarkings";
        const float PaintLift = .014f;
        [Serializable] public sealed class Pin { public string path, sha256; }
        [Serializable] public sealed class Attempt { public string id, district, kind, reason; public Vector2 center; public bool accepted; }
        [Serializable] public sealed class District { public string name; public int crosswalks, arrows; }
        [Serializable] public sealed class Report
        {
            public string utc, finishedUtc, error, assetPath, mapSha256, geometrySha256;
            public string candidateAssetSha256;
            public bool publishedForRuntime = false, actualSidewalkLandingsReviewed;
            public bool passed, actualAsphaltTriangleClipping, actualNativeColliderRays, sourceInputsUnchanged, roadCoordinatesUnchanged;
            public bool vegetationModified = false, actualVehicleDrive = false, windowsBuilt = false, fpsMeasured = false, wholeWorldComplete = false;
            public int proposedFeatures, acceptedCrosswalks, acceptedArrows, rejectedFeatures, junctions, chunks, triangles, nativeRaycasts;
            public int sidewalkLandings, sidewalkNativeRaycasts;
            public string scope = "Additive city road pigment clipped to actual canonical asphalt triangles and independently raycast against their native MeshColliders. No road, building, navigation, collider, material or vegetation replacement. Native Editor validation only.";
            public List<Pin> inputs = new List<Pin>(); public List<Attempt> attempts = new List<Attempt>(); public List<District> districts = new List<District>();
            public List<Pin> artifacts = new List<Pin>();
            public List<string> controls = new List<string>();
        }
        sealed class Triangle
        {
            public Vector3 a, b, c; public Surface surface;
            public double Area => Math.Abs(Cross(new D(a.x, a.z), new D(b.x, b.z), new D(c.x, c.z))) * .5;
            public float Height(D p)
            {
                return (float)CityPaintGeometry.PlaneHeight(p, new D(a.x, a.z), a.y, new D(b.x, b.z), b.y, new D(c.x, c.z), c.y);
            }
        }
        sealed class Surface
        {
            public int x, z; public Vector3 origin; public Mesh mesh; public GameObject owner; public MeshCollider collider;
            public readonly Dictionary<Vector2Int, List<Triangle>> bins = new Dictionary<Vector2Int, List<Triangle>>();
            public readonly List<Vector3> vertices = new List<Vector3>(); public readonly List<int> indices = new List<int>();
        }
        sealed class Fragment { public Triangle triangle; public List<D> polygon; }
        static readonly Dictionary<Vector3Int, Surface> surfaces = new Dictionary<Vector3Int, Surface>();
        static Report report;
        static string Arg(string name) { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
        static void Need(bool value, string error) { if (!value) throw new InvalidOperationException(error); }
        static string Hash(string path) { using (var hash = SHA256.Create()) using (var file = File.OpenRead(path)) return BitConverter.ToString(hash.ComputeHash(file)).Replace("-", "").ToLowerInvariant(); }
        static double Cross(D a, D b, D p) => (b.x - a.x) * (p.z - a.z) - (b.z - a.z) * (p.x - a.x);
        static double SignedArea(List<D> p) => CityPaintGeometry.SignedArea(p);
        static Vector2Int Bin(double x, double z) => new Vector2Int((int)Math.Floor(x / 16), (int)Math.Floor(z / 16));
        static List<D> Clip(List<D> input, Triangle triangle)
        {
            return CityPaintGeometry.ClipToTriangle(input, new D(triangle.a.x, triangle.a.z), new D(triangle.b.x, triangle.b.z), new D(triangle.c.x, triangle.c.z));
        }
        static Surface GetSurface(int x, int z, bool sidewalk = false)
        {
            var cell = new Vector3Int(x, z, sidewalk?1:0); if (surfaces.TryGetValue(cell, out var found)) return found;
            var data = NeonExactRoadWorld.CreateMeshData(x, z);
            var surface = new Surface { x = x, z = z, origin = data.Origin };
            var source=sidewalk?data.Sidewalks:data.Asphalt;
            if(source==null||source.Triangles.Length==0){surfaces.Add(cell,surface);return surface;}
            var mesh = new Mesh { name = "TEMP actual "+(sidewalk?"sidewalk":"asphalt")+" surface " + x + "," + z, indexFormat = IndexFormat.UInt32 };
            mesh.vertices = source.Vertices; mesh.triangles = source.Triangles; mesh.RecalculateBounds(); surface.mesh = mesh;
            surface.owner = new GameObject(mesh.name) { hideFlags = HideFlags.HideAndDontSave };
            surface.owner.transform.position = data.Origin; surface.collider = surface.owner.AddComponent<MeshCollider>(); surface.collider.sharedMesh = mesh;
            Physics.SyncTransforms();
            for (int i = 0; i < source.Triangles.Length; i += 3)
            {
                var tri = new Triangle { a = data.Origin + source.Vertices[source.Triangles[i]], b = data.Origin + source.Vertices[source.Triangles[i + 1]], c = data.Origin + source.Vertices[source.Triangles[i + 2]], surface = surface };
                if (tri.Area < 1e-10) continue;
                var lo = Bin(Math.Min(tri.a.x, Math.Min(tri.b.x, tri.c.x)), Math.Min(tri.a.z, Math.Min(tri.b.z, tri.c.z)));
                var hi = Bin(Math.Max(tri.a.x, Math.Max(tri.b.x, tri.c.x)), Math.Max(tri.a.z, Math.Max(tri.b.z, tri.c.z)));
                for (int bz = lo.y; bz <= hi.y; bz++) for (int bx = lo.x; bx <= hi.x; bx++)
                { var key = new Vector2Int(bx, bz); if (!surface.bins.TryGetValue(key, out var list)) surface.bins.Add(key, list = new List<Triangle>()); list.Add(tri); }
            }
            surfaces.Add(cell, surface); return surface;
        }
        static bool Project(CityJunctionMarkingPlan.Feature feature, out List<Fragment> fragments, out string reason, bool sidewalk = false)
        {
            fragments = new List<Fragment>(); reason = null;
            foreach (var polygon in feature.polygons)
            {
                var original = polygon.Select(p => new D(p.x, p.y)).ToList(); double expected = Math.Abs(SignedArea(original));
                var supportPolygons = new List<IReadOnlyList<D>>();
                if (expected < .00001) { reason = "degenerate marking polygon"; return false; }
                double x0 = original.Min(p => p.x), x1 = original.Max(p => p.x), z0 = original.Min(p => p.z), z1 = original.Max(p => p.z);
                int cx0 = (int)Math.Floor((x0 + 5000) / 1000), cx1 = (int)Math.Floor((x1 + 5000) / 1000);
                int cz0 = (int)Math.Floor((z0 + 5000) / 1000), cz1 = (int)Math.Floor((z1 + 5000) / 1000);
                var seen = new HashSet<Triangle>(); var lo = Bin(x0, z0); var hi = Bin(x1, z1);
                for (int cz = cz0; cz <= cz1; cz++) for (int cx = cx0; cx <= cx1; cx++)
                {
                    if (!NeonWorldBounds.StreamsChunk(cx, cz)) continue;
                    var surface = GetSurface(cx, cz, sidewalk);
                    for (int bz = lo.y; bz <= hi.y; bz++) for (int bx = lo.x; bx <= hi.x; bx++)
                        if (surface.bins.TryGetValue(new Vector2Int(bx, bz), out var list)) foreach (var triangle in list)
                        {
                            if (!seen.Add(triangle)) continue; var clipped = Clip(new List<D>(original), triangle);
                            double area = Math.Abs(SignedArea(clipped)); if (clipped.Count < 3 || area < 1e-9) continue;
                            supportPolygons.Add(clipped); fragments.Add(new Fragment { triangle = triangle, polygon = clipped });
                        }
                }
                if (!CityPaintGeometry.ProvesCompleteCoverage(original, supportPolygons, out reason)) return false;
            }
            foreach (var fragment in fragments)
                for (int i = 1; i + 1 < fragment.polygon.Count; i++)
                {
                    var a = fragment.polygon[0]; var b = fragment.polygon[i]; var c = fragment.polygon[i + 1];
                    if (Math.Abs(Cross(a, b, c)) < 1e-8) continue;
                    foreach (var p in new[] { new D((a.x + b.x + c.x) / 3, (a.z + b.z + c.z) / 3), new D((a.x + b.x) / 2, (a.z + b.z) / 2), new D((b.x + c.x) / 2, (b.z + c.z) / 2), new D((a.x + c.x) / 2, (a.z + c.z) / 2) })
                    {
                        float y = fragment.triangle.Height(p); report.nativeRaycasts++;
                        if(sidewalk)report.sidewalkNativeRaycasts++;
                        if (!fragment.triangle.surface.collider.Raycast(new Ray(new Vector3((float)p.x, y + .3f, (float)p.z), Vector3.down), out var hit, .6f) || Math.Abs(hit.point.y - y) > .003f)
                        { reason = "actual native "+(sidewalk?"sidewalk landing":"asphalt paint")+" MeshCollider rejected support"; return false; }
                    }
                }
            return fragments.Count > 0;
        }
        static void Append(List<Fragment> fragments)
        {
            foreach (var fragment in fragments)
            {
                var surface = fragment.triangle.surface; var p = fragment.polygon;
                for (int i = 1; i + 1 < p.Count; i++)
                {
                    D a = p[0], b = p[i], c = p[i + 1]; double cross = Cross(a, b, c); if (Math.Abs(cross) < 1e-8) continue;
                    if (cross > 0) { var swap = b; b = c; c = swap; }
                    int offset = surface.vertices.Count;
                    foreach (var v in new[] { a, b, c }) surface.vertices.Add(new Vector3((float)v.x, fragment.triangle.Height(v) + PaintLift, (float)v.z) - surface.origin);
                    surface.indices.Add(offset); surface.indices.Add(offset + 1); surface.indices.Add(offset + 2);
                }
            }
        }
        static void Controls(CityJunctionMarkingBank bank, CityJunctionMarkingPlan.Feature accepted)
        {
            Need(CityJunctionMarkingPlan.Intersection(new Vector2(-10, 0), new Vector2(10, 0), new Vector2(0, -10), new Vector2(0, 10), out var intersection) && intersection == Vector2.zero, "True centerline intersection control failed");
            Need(!CityJunctionMarkingPlan.Intersection(Vector2.zero, Vector2.right, Vector2.up, Vector2.one, out _), "Parallel roads must not create a junction");
            report.controls.Add("true-crossing-and-parallel-negative:PASS");
            var representative = surfaces.Values.First(s => s.indices.Count > 0); bool rejectedActualOffRoad = false;
            for (int i = 0; i < 8 && !rejectedActualOffRoad; i++)
            {
                var p = new Vector2(representative.origin.x + 2 + i * 113, representative.origin.z + 2);
                var outside = new CityJunctionMarkingPlan.Feature(); outside.polygons.Add(new[] { p, p + Vector2.right, p + Vector2.one, p + Vector2.up });
                rejectedActualOffRoad = !Project(outside, out _, out _);
            }
            Need(rejectedActualOffRoad, "No actual off-road negative was rejected"); report.controls.Add("actual-off-asphalt-negative:PASS");
            var source = bank.mapSha256; bank.mapSha256 = new string('0', 64); Need(!bank.MatchesCurrentMap(), "Stale map not rejected"); bank.mapSha256 = source;
            source = bank.profileDocumentSha256; bank.profileDocumentSha256 = new string('0', 64); Need(!bank.MatchesCurrentMap(), "Stale height profile not rejected"); bank.profileDocumentSha256 = source;
            report.controls.Add("stale-map-and-profile-negatives:PASS"); Need(bank.MatchesCurrentMap(), "Published mesh bank does not match actual map/profile");
        }
        public static void Run()
        {
            string output = Arg("-neon-city-marking-output"); int exit = 1;
            report = new Report { utc = DateTime.UtcNow.ToString("o"), assetPath = CityJunctionMarkingBank.CandidatePath };
            try
            {
                string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                Need(Path.GetFullPath(Arg("-neon-city-marking-project") ?? "missing") == root, "Explicit current independent Unity project path required");
                Need(output != null && Path.GetFullPath(output).StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), "Output must be inside this independent worktree");
                Directory.CreateDirectory(output); Need(!File.Exists(Path.Combine(output, "Report.json")), "Fresh native evidence directory required");
                string[] pins = { "Assets/Resources/NeonMap/MasterPlan.txt", "Assets/Resources/NeonReferenceWorld/Definition.json", "Assets/Scripts/OpenWorld/NeonExactRoadWorld.cs", "Assets/Scripts/OpenWorld/NeonExactRoadLayout.cs", "Assets/Scripts/OpenWorld/NeonExactRoadProfiles.cs", "Assets/NeonCityChat1/Editor/CityJunctionMarkingPlan.cs", "Assets/NeonCityChat1/Editor/CityJunctionMarkingBake.cs", "Assets/NeonCityChat1/Runtime/CityJunctionMarkingBank.cs", "Assets/NeonCityChat1/Runtime/CityJunctionMarkings.cs", "Assets/NeonCityChat1/Runtime/CityPaintGeometry.cs" };
                foreach (var pin in pins) report.inputs.Add(new Pin { path = pin, sha256 = Hash(pin) });
                foreach(string path in Directory.GetFiles("Assets/NeonCityChat1","*.cs",SearchOption.AllDirectories).OrderBy(p=>p,StringComparer.Ordinal))
                    if(!report.inputs.Any(p=>p.path.Replace('\\','/')==path.Replace('\\','/')))report.inputs.Add(new Pin{path=path.Replace('\\','/'),sha256=Hash(path)});
                Need(!File.Exists(CityJunctionMarkingBank.CandidatePath), "Existing marking candidate must be retained before an explicit new bake");
                NeonExactRoadProfiles.PrepareAcceptedBake();
                var features = CityJunctionMarkingPlan.Build(out var nodes); report.proposedFeatures = features.Count;
                Need(features.Count > 0, "No authored urban junction features found");
                var acceptedNodes = new HashSet<string>(); CityJunctionMarkingPlan.Feature acceptedExample = null;
                foreach (var feature in features)
                {
                    var attempt = new Attempt { id = feature.id, center = feature.center, kind = feature.kind, district = feature.district };
                    attempt.accepted = Project(feature, out var fragments, out attempt.reason); report.attempts.Add(attempt);
                    if(attempt.accepted && feature.kind=="crosswalk")
                    {
                        if(feature.sidewalkLandings.Count!=2){attempt.accepted=false;attempt.reason="two actual sidewalk landings required";}
                        else
                        {
                            var landing=new CityJunctionMarkingPlan.Feature();landing.polygons.AddRange(feature.sidewalkLandings);
                            if(!Project(landing,out var landingPieces,out string landingError,true)){attempt.accepted=false;attempt.reason="sidewalk landing: "+landingError;}
                            else foreach(var piece in landingPieces)foreach(var p in piece.polygon)
                            {
                                float rise=piece.triangle.Height(p)-NeonExactRoadWorld.Height(new Vector2((float)p.x,(float)p.z));
                                if(rise<.05f||rise>.22f){attempt.accepted=false;attempt.reason="sidewalk landing height differs from the source road profile";break;}
                            }
                        }
                    }
                    if (!attempt.accepted) { report.rejectedFeatures++; continue; }
                    Append(fragments); acceptedNodes.Add(feature.nodeId); acceptedExample = acceptedExample ?? feature;
                    var district = report.districts.Find(d => d.name == feature.district); if (district == null) { district = new District { name = feature.district }; report.districts.Add(district); }
                    if (feature.kind == "crosswalk") { report.acceptedCrosswalks++; report.sidewalkLandings+=2; district.crosswalks++; } else { report.acceptedArrows++; district.arrows++; }
                }
                Need(report.acceptedCrosswalks > 0, "No complete crosswalk passed actual asphalt coverage/physics");
                Directory.CreateDirectory(Folder); AssetDatabase.Refresh();
                var bank = ScriptableObject.CreateInstance<CityJunctionMarkingBank>(); bank.name = "Exact-map urban crossing markings";
                bank.mapSha256 = CityJunctionMarkingBank.ResourceHash("NeonMap/MasterPlan"); bank.referenceSha256 = CityJunctionMarkingBank.ResourceHash("NeonReferenceWorld/Definition");
                bank.profileDocumentSha256 = CityJunctionMarkingBank.ResourceHash(NeonExactRoadProfiles.ResourcePath);
                var digest = new StringBuilder(bank.mapSha256).Append('|').Append(bank.referenceSha256).Append('|').Append(bank.profileDocumentSha256);
                var chunks = new List<CityJunctionMarkingBank.Chunk>();
                foreach (var pair in surfaces.OrderBy(s => s.Key.y).ThenBy(s => s.Key.x))
                {
                    var s = pair.Value; if (s.indices.Count == 0) continue;
                    var mesh = new Mesh { name = "City crossing paint " + s.x + "," + s.z, indexFormat = IndexFormat.UInt32 };
                    mesh.SetVertices(s.vertices); mesh.SetTriangles(s.indices, 0); mesh.SetUVs(0, s.vertices.Select(v => new Vector2(v.x, v.z)).ToList()); mesh.RecalculateNormals(); mesh.RecalculateBounds();
                    string path = Folder + "/Paint-" + s.x + "-" + s.z + ".asset"; Need(!File.Exists(path), "Fresh independently owned chunk mesh required"); AssetDatabase.CreateAsset(mesh, path);
                    var bounds = mesh.bounds; bounds.center += s.origin; bounds.Expand(.02f);
                    chunks.Add(new CityJunctionMarkingBank.Chunk { x = s.x, z = s.z, origin = s.origin, worldBounds = bounds, mesh = mesh, triangles = s.indices.Count / 3 });
                    digest.Append('|').Append(s.x).Append(',').Append(s.z); foreach (var v in s.vertices) digest.Append('|').Append(NeonExactRoadLayout.Bits(v.x)).Append(',').Append(NeonExactRoadLayout.Bits(v.y)).Append(',').Append(NeonExactRoadLayout.Bits(v.z));
                    report.triangles += s.indices.Count / 3;
                }
                bank.chunks = chunks.ToArray(); bank.geometrySha256 = NeonMapUrbanLayout.BakeSha256(digest.ToString());
                bank.crosswalks = report.acceptedCrosswalks; bank.arrows = report.acceptedArrows; bank.junctions = acceptedNodes.Count;
                bank.nativeRaycasts = report.nativeRaycasts; bank.actualAsphaltClipped = bank.actualColliderReviewed = true;
                bank.sidewalkLandings=report.sidewalkLandings;bank.actualSidewalkLandingsReviewed=bank.sidewalkLandings==2*bank.crosswalks;bank.runtimeApproved=false;
                Controls(bank, acceptedExample);
                foreach (var pin in report.inputs) Need(Hash(pin.path) == pin.sha256, "A source input changed during native construction: " + pin.path);
                Directory.CreateDirectory(Path.GetDirectoryName(CityJunctionMarkingBank.CandidatePath));AssetDatabase.Refresh();
                AssetDatabase.CreateAsset(bank, CityJunctionMarkingBank.CandidatePath); AssetDatabase.SaveAssets();
                Need(AssetDatabase.LoadAssetAtPath<CityJunctionMarkingBank>(CityJunctionMarkingBank.CandidatePath).MatchesCurrentMap(), "Actual serialized marking candidate failed reload");
                report.candidateAssetSha256=Hash(CityJunctionMarkingBank.CandidatePath);
                foreach(var chunk in bank.chunks){string path=AssetDatabase.GetAssetPath(chunk.mesh);report.artifacts.Add(new Pin{path=path,sha256=Hash(path)});}
                report.actualSidewalkLandingsReviewed=bank.actualSidewalkLandingsReviewed;
                report.mapSha256 = bank.mapSha256; report.geometrySha256 = bank.geometrySha256; report.junctions = bank.junctions; report.chunks = chunks.Count;
                report.actualAsphaltTriangleClipping = report.actualNativeColliderRays = report.sourceInputsUnchanged = report.roadCoordinatesUnchanged = report.passed = true;
                Debug.Log("CHAT1 CITY MARKINGS PASS crosswalks=" + report.acceptedCrosswalks + " arrows=" + report.acceptedArrows + " junctions=" + report.junctions + " triangles=" + report.triangles);
                exit = 0;
            }
            catch (Exception e) { report.error = e.ToString(); Debug.LogException(e); }
            finally
            {
                foreach (var s in surfaces.Values) { if (s.owner != null) Object.DestroyImmediate(s.owner); if (s.mesh != null) Object.DestroyImmediate(s.mesh); } surfaces.Clear();
                report.finishedUtc = DateTime.UtcNow.ToString("o");
                if (output != null) { Directory.CreateDirectory(output); File.WriteAllText(Path.Combine(output, "Report.json"), JsonUtility.ToJson(report, true)); }
                if (Application.isBatchMode) EditorApplication.Exit(exit);
            }
        }
    }
}
#endif

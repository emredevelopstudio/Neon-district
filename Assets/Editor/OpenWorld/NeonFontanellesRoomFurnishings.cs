#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Editor authoring only, before Fontanelles' combined near-geometry bake.
// Imported original PBR materials are retained. Original collision and gameplay
// owners remain; only explicitly selected unbatched MeshRenderers are removed.
public static class NeonFontanellesRoomFurnishings
{
    const string RootName = "Licensed Fontanelles room furnishings R2";
    const float Epsilon = .0002f;
    static readonly string[] MainSofaNames = { "Sofa foot", "Sofa wooden plinth", "Sofa upholstered base", "Sofa cushion", "Sofa back cushion", "Sofa rounded arm", "Sofa scatter pillow" };
    static readonly string[] ChairNames = { "Dining chair seat", "Green chair pad", "High wood chair back", "Chair leg" };
    static readonly string[] BedNames = { "Bed timber frame", "Bed mattress", "Warm beige bed cover", "Wooden headboard", "Bed pillow" };
    static Proof lastProof;

    [Serializable] public sealed class Fit
    {
        public string label, resource, sourceAsset, sourceGuid;
        public float uniformScale;
        public Bounds originalAllowedOrientedBounds, fittedOrientedBounds;
        public Vector3 frameOriginInHouse, frameEulerInHouse;
        public int originalRenderers, replacementRenderers, meshTriangles;
        public string[] originalMaterialPins;
    }
    [Serializable] public sealed class Proof
    {
        public bool completed, nativeExecuted, originalTransformsUnchanged, originalCollidersUnchanged;
        public bool originalMaterialsRetained, authoringOnly = true, sourceAssetsModified = false;
        public bool visualAcceptance = false, wholeInteriorFinished = false, wholeWorldFinished = false;
        public string failure, retainedChaise = "Original four-part L-return remains; this source is a straight sofa, never claimed to be a matching detailed chaise.";
        public int originalTransforms, originalColliders, removedLegacyRenderers, placedInstances;
        public List<Fit> fits = new List<Fit>();
    }
    struct Frame
    {
        public Transform house;
        public Vector3 origin;
        public Quaternion rotation;
        public Matrix4x4 ToWorld => house.localToWorldMatrix * Matrix4x4.TRS(origin, rotation, Vector3.one);
        public Matrix4x4 FromWorld => ToWorld.inverse;
    }
    sealed class OriginalState
    {
        readonly Dictionary<Transform, Matrix4x4> poses = new Dictionary<Transform, Matrix4x4>();
        readonly Dictionary<Collider, string> colliders = new Dictionary<Collider, string>();
        public OriginalState(Transform house)
        {
            foreach (var node in house.GetComponentsInChildren<Transform>(true)) poses.Add(node, node.localToWorldMatrix);
            foreach (var collider in house.GetComponentsInChildren<Collider>(true)) colliders.Add(collider, EditorJsonUtility.ToJson(collider));
        }
        public void Assert(Proof proof)
        {
            foreach (var row in poses)
                if (row.Key == null || row.Key.localToWorldMatrix != row.Value) throw new InvalidOperationException("An original house/furniture/interaction transform changed");
            foreach (var row in colliders)
                if (row.Key == null || EditorJsonUtility.ToJson(row.Key) != row.Value) throw new InvalidOperationException("An original collider changed or was removed");
            proof.originalTransforms = poses.Count; proof.originalColliders = colliders.Count;
            proof.originalTransformsUnchanged = proof.originalCollidersUnchanged = true;
        }
    }

    public static void Apply(GameObject house)
    {
        if (Application.isPlaying || house == null || house.GetComponent<NeonFontanellesHouse>() == null || house.transform.Find(RootName) != null)
            throw new InvalidOperationException("Fresh explicit Fontanelles authoring root required");
        if ((house.transform.lossyScale - Vector3.one).sqrMagnitude > 1e-10f)
            throw new InvalidOperationException("Physical footprint fixture requires original unit-scale authoring house");
        var state = new OriginalState(house.transform);
        var proof = lastProof = new Proof { nativeExecuted = true };
        var owned = new GameObject(RootName); owned.transform.SetParent(house.transform, false);
        var remove = new HashSet<MeshRenderer>();
        try
        {
            var sofa = Select(house.transform, MainSofaNames, 17);
            var sofaBase = Unique(sofa, "Sofa upholstered base");
            var sofaFrame = new Frame { house = house.transform, origin = sofaBase.transform.localPosition - Vector3.up * .36f,
                rotation = Quaternion.Inverse(house.transform.rotation) * sofaBase.transform.rotation };
            var sofaAll = BoundsIn(sofa, sofaFrame.FromWorld);
            // Reserve the actual long base rectangle, not the larger L-shaped
            // aggregate AABB spanning the coffee-table/walking-space notch.
            var sofaFloor = BoundsIn(new[] { sofaBase }, sofaFrame.FromWorld);
            var sofaAllowed = BoundsMinMax(new Vector3(sofaFloor.min.x, sofaAll.min.y, sofaFloor.min.z),
                new Vector3(sofaFloor.max.x, sofaAll.max.y, sofaFloor.max.z));
            Place(owned.transform, sofaFrame, sofaAllowed, sofa, "VillaCompletion/tuxedo_sofa", "Fontanelles tailored modern straight sofa",
                -90f, new Vector3(.80f, .88f, .65f), proof, remove);

            foreach (float x in new[] { -5.45f, -4.4f, -3.35f })
                foreach (float z in new[] { -3.95f, -1.65f })
                {
                    var chair = SelectChair(house.transform, x, z);
                    var frame = new Frame { house = house.transform, origin = new Vector3(x, NeonFontanellesHouse.ApartmentLevel, z), rotation = Quaternion.identity };
                    var allowed = BoundsIn(chair, frame.FromWorld);
                    // The actual glTF's upper back vertices lie at negative Z;
                    // this installed glTFast importer mirrors X, preserving Z.
                    // Match each original back sign, not the table's world AABB.
                    Place(owned.transform, frame, allowed, chair, "SaCalaFurniture/dining_chair_02/dining_chair_02_1k",
                        "Fontanelles Poly Haven dining chair " + x.ToString("R", CultureInfo.InvariantCulture) + "," + z.ToString("R", CultureInfo.InvariantCulture),
                        z < -2.8f ? 0f : 180f, new Vector3(.70f, .70f, .90f), proof, remove);
                }

            var bed = Select(house.transform, BedNames, 6);
            var bedFrame = new Frame { house = house.transform, origin = new Vector3(-6, NeonFontanellesHouse.ApartmentLevel, 5), rotation = Quaternion.identity };
            var bedAll = BoundsIn(bed, bedFrame.FromWorld);
            var bedBase = BoundsIn(new[] { Unique(bed, "Bed timber frame") }, bedFrame.FromWorld);
            // Keep the bed's real width; only its original headboard reservation
            // extends beyond the platform in Z. Bedside tables/lamps stay intact.
            var bedAllowed = BoundsMinMax(new Vector3(bedBase.min.x, bedAll.min.y, bedAll.min.z),
                new Vector3(bedBase.max.x, bedAll.max.y, bedAll.max.z));
            Place(owned.transform, bedFrame, bedAllowed, bed, "SaCalaBedroom/king_bed", "Fontanelles upholstered detailed king bed",
                180f, new Vector3(.85f, .88f, .85f), proof, remove);

            if (proof.fits.Count != 8 || remove.Count != 65) throw new InvalidOperationException("Exact six-chair/one-sofa/one-bed authoring cohort required");
            state.Assert(proof);
            // Commit after ALL imported models/physical fits pass. Removing only
            // these visual components prevents their old faces entering batches.
            foreach (var renderer in remove) UnityEngine.Object.DestroyImmediate(renderer);
            state.Assert(proof);
            proof.removedLegacyRenderers = remove.Count; proof.placedInstances = proof.fits.Count;
            proof.originalMaterialsRetained = proof.completed = true;
            Debug.Log("FONTANELLES ROOM FURNISHINGS R2: " + JsonUtility.ToJson(proof));
        }
        catch (Exception error)
        {
            proof.failure = error.ToString();
            UnityEngine.Object.DestroyImmediate(owned);
            throw;
        }
    }

    static void Place(Transform owner, Frame frame, Bounds allowed, List<MeshRenderer> original, string resource,
        string label, float yaw, Vector3 minimumCoverage, Proof proof, HashSet<MeshRenderer> remove)
    {
        var source = Resources.Load<GameObject>(resource);
        if (source == null) throw new InvalidOperationException("Actual licensed furnishing resource absent: " + resource);
        var model = PrefabUtility.InstantiatePrefab(source, owner) as GameObject;
        if (model == null) throw new InvalidOperationException("Imported furnishing instantiation failed: " + resource);
        model.name = label;
        model.transform.position = frame.ToWorld.MultiplyPoint3x4(Vector3.zero);
        model.transform.rotation = frame.house.rotation * frame.rotation * Quaternion.Euler(0, yaw, 0);
        ValidateStaticClone(model);
        var renderers = model.GetComponentsInChildren<MeshRenderer>(true);
        var materials = new Dictionary<MeshRenderer, Material[]>();
        var materialPins = new HashSet<string>(); int triangles = 0;
        foreach (var renderer in renderers)
        {
            var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy || mesh == null || renderer.sharedMaterials.Length == 0)
                throw new InvalidOperationException("Every imported renderer must be active with an original mesh/material");
            materials.Add(renderer, renderer.sharedMaterials);
            foreach (var material in renderer.sharedMaterials)
            {
                if (material == null || material.shader == null || material.shader.name.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0)
                    throw new InvalidOperationException("Original PBR material or valid shader absent");
                string guid; long localId;
                if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(material, out guid, out localId))
                    throw new InvalidOperationException("Imported PBR material has no persistent source identity");
                materialPins.Add(guid + ":" + localId.ToString(CultureInfo.InvariantCulture) + ":" + material.name);
            }
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
                if (mesh.GetTopology(sub) == MeshTopology.Triangles) triangles += checked((int)mesh.GetIndexCount(sub) / 3);
        }
        if (renderers.Length == 0) throw new InvalidOperationException("No original static renderers: " + resource);
        var before = BoundsIn(renderers, frame.FromWorld);
        float scale = Mathf.Min(allowed.size.x / before.size.x, Mathf.Min(allowed.size.y / before.size.y, allowed.size.z / before.size.z));
        if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0) throw new InvalidOperationException("Invalid uniform physical fit");
        model.transform.localScale *= scale;
        var fitted = BoundsIn(renderers, frame.FromWorld);
        Vector3 delta = new Vector3(allowed.center.x, allowed.min.y + fitted.extents.y, allowed.center.z) - fitted.center;
        model.transform.position += frame.ToWorld.MultiplyVector(delta);
        fitted = BoundsIn(renderers, frame.FromWorld);
        AssertInside(fitted, allowed);
        if (fitted.size.x < allowed.size.x * minimumCoverage.x || fitted.size.y < allowed.size.y * minimumCoverage.y || fitted.size.z < allowed.size.z * minimumCoverage.z)
            throw new InvalidOperationException("Resource aspect cannot visibly fill the original footprint without distortion: " + resource);
        foreach (var row in materials)
        {
            var actual = row.Key.sharedMaterials;
            if (actual.Length != row.Value.Length) throw new InvalidOperationException("Original PBR assignments changed");
            for (int i = 0; i < actual.Length; i++) if (actual[i] != row.Value[i]) throw new InvalidOperationException("Original PBR material changed");
        }
        foreach (var renderer in original) if (!remove.Add(renderer)) throw new InvalidOperationException("Overlapping original visual groups");
        proof.fits.Add(new Fit { label = label, resource = resource, sourceAsset = AssetDatabase.GetAssetPath(source),
            sourceGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)), uniformScale = scale,
            originalAllowedOrientedBounds = allowed, fittedOrientedBounds = fitted, frameOriginInHouse = frame.origin,
            frameEulerInHouse = frame.rotation.eulerAngles, originalRenderers = original.Count, replacementRenderers = renderers.Length,
            meshTriangles = triangles, originalMaterialPins = new List<string>(materialPins).ToArray() });
    }

    static void ValidateStaticClone(GameObject model)
    {
        if (model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length != 0) throw new InvalidOperationException("Static furnishing must not contain skins");
        var poses = new Dictionary<Transform, Matrix4x4>();
        foreach (var node in model.GetComponentsInChildren<Transform>(true)) poses.Add(node, node.localToWorldMatrix);
        // As in Root's installed cabinet fix: remove only decorative imported
        // Animator components on this owned static clone, preserving default pose.
        foreach (var animator in model.GetComponentsInChildren<Animator>(true)) UnityEngine.Object.DestroyImmediate(animator);
        foreach (var row in poses) if (row.Key == null || row.Key.localToWorldMatrix != row.Value) throw new InvalidOperationException("Static-clone animator removal changed a default pose");
        foreach (var component in model.GetComponentsInChildren<Component>(true))
        {
            if (component == null) throw new InvalidOperationException("Missing source component");
            // A fail-closed whitelist; no imported behaviour is silently stripped.
            if (!(component is Transform) && !(component is MeshFilter) && !(component is MeshRenderer) && !(component is Collider))
                throw new InvalidOperationException("Nonvisual imported furnishing component: " + component.GetType().Name);
        }
        foreach (var collider in model.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(collider);
    }

    static List<MeshRenderer> Select(Transform house, string[] names, int expected)
    {
        var result = new List<MeshRenderer>();
        foreach (Transform node in house)
            if (Array.IndexOf(names, node.name) >= 0)
            {
                var renderer = node.GetComponent<MeshRenderer>();
                if (renderer == null || !renderer.enabled || !node.gameObject.activeInHierarchy || node.GetComponent<MeshFilter>()?.sharedMesh == null)
                    throw new InvalidOperationException("Exact unbatched original visual required: " + node.name);
                result.Add(renderer);
            }
        if (result.Count != expected) throw new InvalidOperationException("Original visual group count mismatch: " + string.Join(",", names) + " actual=" + result.Count + " expected=" + expected);
        return result;
    }
    static List<MeshRenderer> SelectChair(Transform house, float x, float z)
    {
        var result = new List<MeshRenderer>();
        foreach (Transform node in house)
            if (Array.IndexOf(ChairNames, node.name) >= 0 && Mathf.Abs(node.localPosition.x - x) < .30f && Mathf.Abs(node.localPosition.z - z) < .34f)
            {
                var renderer = node.GetComponent<MeshRenderer>();
                if (renderer == null || !renderer.enabled || !node.gameObject.activeInHierarchy || node.GetComponent<MeshFilter>()?.sharedMesh == null)
                    throw new InvalidOperationException("Exact original chair visual missing");
                result.Add(renderer);
            }
        if (result.Count != 7) throw new InvalidOperationException("Exact original chair seven-part group required");
        Unique(result, "Dining chair seat"); Unique(result, "Green chair pad"); Unique(result, "High wood chair back");
        return result;
    }
    static MeshRenderer Unique(List<MeshRenderer> group, string name)
    {
        MeshRenderer found = null;
        foreach (var renderer in group) if (renderer.name == name) { if (found != null) throw new InvalidOperationException("Ambiguous original " + name); found = renderer; }
        if (found == null) throw new InvalidOperationException("Original " + name + " absent");
        return found;
    }
    static Bounds BoundsIn(IReadOnlyList<MeshRenderer> renderers, Matrix4x4 worldToFrame)
    {
        Bounds result = default; bool found = false;
        foreach (var renderer in renderers)
        {
            var bounds = renderer.GetComponent<MeshFilter>().sharedMesh.bounds;
            var matrix = worldToFrame * renderer.transform.localToWorldMatrix;
            for (int corner = 0; corner < 8; corner++)
            {
                var point = matrix.MultiplyPoint3x4(bounds.center + Vector3.Scale(bounds.extents, new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1)));
                if (!Finite(point.x) || !Finite(point.y) || !Finite(point.z)) throw new InvalidOperationException("Nonfinite mesh bounds");
                if (!found) { result = new Bounds(point, Vector3.zero); found = true; } else result.Encapsulate(point);
            }
        }
        if (!found || result.size.x <= 0 || result.size.y <= 0 || result.size.z <= 0) throw new InvalidOperationException("Nonempty physical mesh envelope required");
        return result;
    }
    static Bounds BoundsMinMax(Vector3 min, Vector3 max) { var result = new Bounds(); result.SetMinMax(min, max); return result; }
    static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    static void AssertInside(Bounds actual, Bounds allowed)
    {
        if (actual.min.x < allowed.min.x - Epsilon || actual.min.y < allowed.min.y - Epsilon || actual.min.z < allowed.min.z - Epsilon ||
            actual.max.x > allowed.max.x + Epsilon || actual.max.y > allowed.max.y + Epsilon || actual.max.z > allowed.max.z + Epsilon)
            throw new InvalidOperationException("Replacement escapes original oriented physical furniture reservation");
    }

    // Optional fresh native fixture. Never publishes a prefab, changes scenes on
    // disk, runs gameplay, or turns successful geometry checks into visual proof.
    public static void Validate()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Editor-only validation");
        string output = null; var args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-fontanellesRoomsProof") output = args[i + 1];
        if (string.IsNullOrWhiteSpace(output)) throw new InvalidOperationException("Explicit fresh -fontanellesRoomsProof path required");
        output = Path.GetFullPath(output);
        var tools = Path.GetFullPath(Path.Combine(Application.dataPath, "../Tools/CityCompletion20261114/NextUpgrade/Root/"));
        if (!output.StartsWith(tools, StringComparison.OrdinalIgnoreCase) || File.Exists(output)) throw new InvalidOperationException("Fresh Root Tools proof path required");
        lastProof = null;
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var house = new GameObject("Fontanelles R2 actual authoring fixture"); SceneManager.MoveGameObjectToScene(house, scene);
            house.AddComponent<NeonFontanellesHouse>().BuildArchitecture();
            NeonFontanellesLicensedFurnishing.Apply(house);
            if (lastProof == null || !lastProof.completed || lastProof.fits.Count != 8) throw new InvalidOperationException("Actual full authoring fixture did not complete");
        }
        catch (Exception error) { if (lastProof == null) lastProof = new Proof { nativeExecuted = true }; lastProof.failure = error.ToString(); throw; }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            File.WriteAllText(output, JsonUtility.ToJson(lastProof, true));
        }
    }
}
#endif

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Explicitly installed by the owner of the active G82 visual. This class has no
// Update, scene discovery or effects on any other car. Its mask and luminance
// remain subject to visual acceptance in the target player.
public sealed class NeonG82OriginalLightGuides : IDisposable
{
    public enum State { Off, Daytime, LowBeam, HighBeam, Parking }

    private sealed class Group
    {
        public readonly List<int> offsets = new List<int>();
        public Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        public Vector2 uvMin = Vector2.positiveInfinity, uvMax = Vector2.negativeInfinity;
    }

    private MeshFilter filter;
    private Renderer target;
    private Mesh originalMesh, ownedMesh;
    private Material[] originalMaterials, installedMaterials;
    private readonly List<Material> observedMaterials = new List<Material>(4);
    private Material ownedMaterial, ownedLowProjectorMaterial, ownedHighProjectorMaterial;
    private Texture2D ownedMask, ownedProjectorMask;
    // Optical role is pending BMW manual verification. Physical geometry is
    // always selected by its measured inner/outer bounds, never by this flag.
    private static readonly bool LowBeamUsesInnerProjector = true;
    private string emissionProperty;
    private State state;
    private bool installed, disposed;
    private int guideSlot = -1, innerProjectorSlot = -1, outerProjectorSlot = -1;

    // A partial installation controls only independently validated original
    // surfaces. Unidentified surfaces keep their exact original material.
    public bool GuidesInstalled => installed && !disposed && guideSlot >= 0;
    public bool ProjectorsInstalled => installed && !disposed && innerProjectorSlot >= 0;
    public string InstallationNotice { get; private set; }

    // model must be the active selected G82 visual, chassis its direct parent.
    // Failure has no persistent effect. Call once per model build, not per frame.
    public static bool TryCreate(Transform chassis, Transform model,
        out NeonG82OriginalLightGuides guides, out string error)
    {
        guides = null;
        error = null;
        var candidate = new NeonG82OriginalLightGuides();
        try
        {
            if (!candidate.Prepare(chassis, model, out error))
            {
                candidate.Dispose();
                return false;
            }
            guides = candidate;
            return true;
        }
        catch (Exception ex)
        {
            error = "G82 guide setup failed: " + ex.Message;
            candidate.Dispose();
            return false;
        }
    }

    private bool Prepare(Transform chassis, Transform model, out string error)
    {
        error = null;
        if (chassis == null || model == null || model.parent != chassis ||
            model.name != "Selected car - bmw_m4_g82" || !model.gameObject.activeInHierarchy)
            return Fail(out error, "active selected G82 model unavailable");
        MeshFilter sourceFilter = null;
        foreach (MeshFilter item in model.GetComponentsInChildren<MeshFilter>())
        {
            if (!string.Equals(item.name, "Object_11", StringComparison.OrdinalIgnoreCase)) continue;
            if (sourceFilter != null) return Fail(out error, "Object_11 is ambiguous");
            sourceFilter = item;
        }
        if (sourceFilter == null || sourceFilter.sharedMesh == null ||
            !sourceFilter.sharedMesh.isReadable || !sourceFilter.gameObject.activeInHierarchy)
            return Fail(out error, "readable active Object_11 not found");
        Renderer sourceRenderer = sourceFilter.GetComponent<Renderer>();
        if (sourceRenderer == null || !sourceRenderer.enabled)
            return Fail(out error, "source renderer unavailable");
        Mesh source = sourceFilter.sharedMesh;
        Material[] materials = sourceRenderer.sharedMaterials;
        if (source.subMeshCount != 1 || materials.Length != 1 || materials[0] == null ||
            materials[0].name.IndexOf("csr2_light", StringComparison.OrdinalIgnoreCase) < 0 ||
            source.GetTopology(0) != MeshTopology.Triangles)
            return Fail(out error, "source material or topology changed");
        Vector3[] local = source.vertices;
        Vector2[] uv = source.uv;
        if (local.Length == 0 || uv.Length != local.Length)
            return Fail(out error, "UV0 or vertices missing");
        Matrix4x4 matrix = chassis.worldToLocalMatrix * sourceFilter.transform.localToWorldMatrix;
        Vector3[] vertices = new Vector3[local.Length];
        for (int i = 0; i < local.Length; ++i) vertices[i] = matrix.MultiplyPoint3x4(local[i]);
        int[] indices = source.GetTriangles(0);
        bool haveGuides = TryFindGuides(indices, vertices, uv, out Group[,] chosen, out string guideError);
        bool haveProjectors = TryFindProjectors(indices, vertices, uv, out Group[,] projectors, out string projectorError);
        if (!haveGuides && !haveProjectors)
            return Fail(out error, guideError + "; " + projectorError);
        InstallationNotice = haveGuides && haveProjectors ? null :
            haveProjectors ? "original projectors installed; light guides unchanged: " + guideError :
            "original light guides installed; main projectors unchanged: " + projectorError;

        Material baseMaterial = materials[0];
        string colorProperty = baseMaterial.HasProperty("emissiveFactor") ? "emissiveFactor" :
            baseMaterial.HasProperty("_EmissionColor") ? "_EmissionColor" : null;
        string textureProperty = baseMaterial.HasProperty("emissiveTexture") ? "emissiveTexture" :
            baseMaterial.HasProperty("_EmissionMap") ? "_EmissionMap" : null;
        if (colorProperty != "emissiveFactor" || textureProperty != "emissiveTexture" ||
            (baseMaterial.HasProperty("emissiveTexture_texCoord") &&
             !Mathf.Approximately(baseMaterial.GetFloat("emissiveTexture_texCoord"), 0f)))
            return Fail(out error, "source shader does not expose supported UV0 emission");
        Vector2 scale = baseMaterial.GetTextureScale(textureProperty);
        Vector2 offsetUV = baseMaterial.GetTextureOffset(textureProperty);
        if ((scale - Vector2.one).sqrMagnitude > 1e-8f || offsetUV.sqrMagnitude > 1e-8f ||
            (baseMaterial.HasProperty("emissiveTexture_Rotation") &&
             baseMaterial.GetVector("emissiveTexture_Rotation").sqrMagnitude > 1e-8f))
            return Fail(out error, "unsupported emission texture transform");
        HashSet<int> selected = new HashSet<int>();
        List<int> guideIndices = new List<int>();
        if (haveGuides)
        {
            for (int side = 0; side < 2; ++side)
            for (int part = 0; part < 2; ++part)
            foreach (int index in chosen[side, part].offsets)
            {
                if (!selected.Add(index)) return Fail(out error, "overlapping candidate triangles");
                guideIndices.Add(indices[index]); guideIndices.Add(indices[index + 1]); guideIndices.Add(indices[index + 2]);
            }
        }
        List<int>[] projectorIndices = { new List<int>(), new List<int>() };
        if (haveProjectors)
        {
            for (int side = 0; side < 2; ++side)
            for (int part = 0; part < 2; ++part)
            foreach (int index in projectors[side, part].offsets)
            {
                if (!selected.Add(index)) return Fail(out error, "overlapping guide/projector triangles");
                projectorIndices[part].Add(indices[index]);
                projectorIndices[part].Add(indices[index + 1]);
                projectorIndices[part].Add(indices[index + 2]);
            }
            if (projectorIndices[0].Count != 2 * 82 * 3 || projectorIndices[1].Count != 2 * 116 * 3)
                return Fail(out error, "unexpected projector triangle count");
        }
        List<int> remaining = new List<int>(indices.Length - guideIndices.Count -
            projectorIndices[0].Count - projectorIndices[1].Count);
        for (int i = 0; i + 2 < indices.Length; i += 3)
            if (!selected.Contains(i)) { remaining.Add(indices[i]); remaining.Add(indices[i + 1]); remaining.Add(indices[i + 2]); }

        string emissionKeyword = colorProperty == "emissiveFactor" ? "_EMISSIVE" : "_EMISSION";
        int slotCount = 1;
        if (haveGuides)
        {
            ownedMask = MakeMask(baseMaterial.GetTexture(textureProperty), chosen[0, 0].uvMin.y, chosen[0, 0].uvMax.y);
            if (ownedMask == null) return Fail(out error, "source emission atlas unavailable");
            ownedMaterial = new Material(baseMaterial) { name = baseMaterial.name + " (G82 guide instance)" };
            ownedMaterial.SetTexture(textureProperty, ownedMask);
            ownedMaterial.EnableKeyword(emissionKeyword);
            guideSlot = slotCount++;
        }
        if (haveProjectors)
        {
            ownedProjectorMask = MakeProjectorMask(baseMaterial.GetTexture(textureProperty));
            if (ownedProjectorMask == null) return Fail(out error, "source projector atlas unavailable");
            ownedLowProjectorMaterial = new Material(baseMaterial) { name = baseMaterial.name + " (G82 low projector)" };
            ownedHighProjectorMaterial = new Material(baseMaterial) { name = baseMaterial.name + " (G82 high projector)" };
            ownedLowProjectorMaterial.SetTexture(textureProperty, ownedProjectorMask);
            ownedHighProjectorMaterial.SetTexture(textureProperty, ownedProjectorMask);
            ownedLowProjectorMaterial.EnableKeyword(emissionKeyword);
            ownedHighProjectorMaterial.EnableKeyword(emissionKeyword);
            // Neutral RGB at the preceding factors' Rec.709 luminance. Keep
            // the source atlas detail; the measured 1.35 optical factor raises the lens core without changing guides.
            const float lowWhite = .2126f * 2.31f + .7152f * 2.508f + .0722f * 2.64f;
            const float highWhite = .2126f * 2.97f + .7152f * 3.201f + .0722f * 3.366f;
            ownedLowProjectorMaterial.SetColor(colorProperty, new Color(lowWhite * 1.35f, lowWhite * 1.35f, lowWhite * 1.35f, 1f));
            ownedHighProjectorMaterial.SetColor(colorProperty, new Color(highWhite * 1.35f, highWhite * 1.35f, highWhite * 1.35f, 1f));
            innerProjectorSlot = slotCount++;
            outerProjectorSlot = slotCount++;
        }
        ownedMesh = UnityEngine.Object.Instantiate(source);
        ownedMesh.name = source.name + " (G82 guide instance)";
        ownedMesh.subMeshCount = slotCount;
        ownedMesh.SetTriangles(remaining, 0, false);
        if (haveGuides) ownedMesh.SetTriangles(guideIndices, guideSlot, false);
        if (haveProjectors)
        {
            ownedMesh.SetTriangles(projectorIndices[0], innerProjectorSlot, false);
            ownedMesh.SetTriangles(projectorIndices[1], outerProjectorSlot, false);
        }
        ownedMesh.RecalculateBounds();

        // Re-check before installing; no source assets or shared material are mutated.
        if (sourceFilter.sharedMesh != source || !Same(sourceRenderer.sharedMaterials, materials))
            return Fail(out error, "source changed during setup");
        filter = sourceFilter; target = sourceRenderer; originalMesh = source;
        originalMaterials = materials; emissionProperty = colorProperty;
        installedMaterials = new Material[slotCount];
        for (int i = 0; i < installedMaterials.Length; ++i) installedMaterials[i] = materials[0]; // Exact source in Off.
        filter.sharedMesh = ownedMesh;
        try { target.sharedMaterials = installedMaterials; }
        catch { filter.sharedMesh = originalMesh; throw; }
        installed = true;
        state = State.Off;
        return true;
    }

    // Call after the owner's light-state update. False reports a renderer/mesh
    // conflict; the caller must stop using this instance and suppress retries.
    public bool Apply(State next)
    {
        if (disposed || !installed || filter == null || target == null ||
            filter.sharedMesh != ownedMesh || !MatchesInstalledMaterials()) return false;
        if (next == state) return true;
        if (next != State.Off && next != State.Daytime && next != State.LowBeam && next != State.HighBeam && next != State.Parking)
            return false;
        // The four U-shaped groups are taken from the original source mesh.
        // Switch only their private emission material: keeping the source
        // material in every state made the actual guides invisible at night.
        Material sourceMaterial = originalMaterials[0];
        Material desired = sourceMaterial;
        if (guideSlot >= 0 && next != State.Off)
        {
            float strength = next == State.Parking ? .35f : next == State.Daytime ? 1.8f : 1.2f;
            ownedMaterial.SetColor(emissionProperty, new Color(strength*.96f, strength*.98f, strength, 1f));
            desired = ownedMaterial;
        }
        Material inner = sourceMaterial, outer = sourceMaterial;
        if (innerProjectorSlot >= 0 && (next == State.LowBeam || next == State.HighBeam))
        {
            if (LowBeamUsesInnerProjector) inner = ownedLowProjectorMaterial;
            else outer = ownedLowProjectorMaterial;
        }
        if (innerProjectorSlot >= 0 && next == State.HighBeam)
        {
            if (LowBeamUsesInnerProjector) outer = ownedHighProjectorMaterial;
            else inner = ownedHighProjectorMaterial;
        }
        bool changedGuides = guideSlot >= 0 && installedMaterials[guideSlot] != desired;
        bool changedProjectors = innerProjectorSlot >= 0 &&
            (installedMaterials[innerProjectorSlot] != inner || installedMaterials[outerProjectorSlot] != outer);
        if (changedGuides || changedProjectors)
        {
            Material[] changed = (Material[])installedMaterials.Clone();
            if (guideSlot >= 0) changed[guideSlot] = desired;
            if (innerProjectorSlot >= 0)
            {
                changed[innerProjectorSlot] = inner;
                changed[outerProjectorSlot] = outer;
            }
            target.sharedMaterials = changed;
            installedMaterials = changed;
        }
        state = next;
        return true;
    }

    // Restores only an intact installation. If another system replaced either
    // reference, retain owned resources rather than invalidate its renderer.
    // The warning makes the ownership conflict visible for integration.
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        bool safeToDestroy = true;
        if (installed)
        {
            if (filter != null && target != null && filter.sharedMesh == ownedMesh && Same(target.sharedMaterials, installedMaterials))
            {
                filter.sharedMesh = originalMesh;
                target.sharedMaterials = originalMaterials;
            }
            else
            {
                bool meshUsed = filter != null && filter.sharedMesh == ownedMesh;
                Material[] current = target != null ? target.sharedMaterials : null;
                bool materialUsed = Contains(current, ownedMaterial) ||
                    Contains(current, ownedLowProjectorMaterial) || Contains(current, ownedHighProjectorMaterial);
                safeToDestroy = !meshUsed && !materialUsed;
                Debug.LogWarning("G82 light guide ownership conflict; external renderer changes were preserved" +
                    (safeToDestroy ? "." : "; owned resources were retained to avoid invalid references."));
            }
        }
        installed = false;
        if (!safeToDestroy) return;
        if (ownedMesh != null) UnityEngine.Object.Destroy(ownedMesh);
        if (ownedMaterial != null) UnityEngine.Object.Destroy(ownedMaterial);
        if (ownedLowProjectorMaterial != null) UnityEngine.Object.Destroy(ownedLowProjectorMaterial);
        if (ownedHighProjectorMaterial != null) UnityEngine.Object.Destroy(ownedHighProjectorMaterial);
        if (ownedMask != null) UnityEngine.Object.Destroy(ownedMask);
        if (ownedProjectorMask != null) UnityEngine.Object.Destroy(ownedProjectorMask);
    }

    private bool MatchesInstalledMaterials()
    {
        observedMaterials.Clear();
        target.GetSharedMaterials(observedMaterials);
        if (installedMaterials == null || observedMaterials.Count != installedMaterials.Length) return false;
        for (int i = 0; i < observedMaterials.Count; ++i)
            if (observedMaterials[i] != installedMaterials[i]) return false;
        return true;
    }

    private static bool Same(Material[] a, Material[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; ++i) if (a[i] != b[i]) return false;
        return true;
    }
    private static bool Contains(Material[] a, Material value)
    {
        if (value == null || a == null) return false;
        foreach (Material item in a) if (item == value) return true;
        return false;
    }
    private static bool Fail(out string error, string message) { error = message; return false; }

    private static Texture2D MakeMask(Texture source, float vMin, float vMax)
    {
        if (source == null || source.dimension != TextureDimension.Tex2D ||
            source.width != 512 || source.height != 512)
            return null;
        RenderTexture previous = RenderTexture.active;
        RenderTexture temp = null;
        Texture2D result = null;
        try
        {
            temp = RenderTexture.GetTemporary(source.width, source.height, 0,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
            Graphics.Blit(source, temp);
            RenderTexture.active = temp;
            result = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false, false)
            {
                name = "G82 guide narrow emission mask",
                wrapModeU = source.wrapModeU, wrapModeV = source.wrapModeV,
                filterMode = source.filterMode, anisoLevel = source.anisoLevel
            };
            result.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            Color[] pixels = result.GetPixels();
            for (int y = 0; y < result.height; ++y)
            {
                float v = (y + .5f) / result.height;
                float across = (v - vMin) / (vMax - vMin);
                float edge = Mathf.Min(across, 1f - across);
                float t = Mathf.Clamp01((edge - .15f) / .20f);
                float weight = t * t * (3f - 2f * t);
                for (int x = 0; x < result.width; ++x)
                {
                    int i = y * result.width + x;
                    Color p = pixels[i];
                    p.r *= weight;
                    p.g *= weight;
                    p.b *= weight;
                    pixels[i] = p;
                }
            }
            result.SetPixels(pixels);
            result.Apply(false, true);
            return result;
        }
        catch
        {
            if (result != null) UnityEngine.Object.Destroy(result);
            throw;
        }
        finally
        {
            RenderTexture.active = previous;
            if (temp != null) RenderTexture.ReleaseTemporary(temp);
        }
    }

    private static Texture2D MakeProjectorMask(Texture source)
    {
        if (source == null || source.dimension != TextureDimension.Tex2D ||
            source.width != 512 || source.height != 512) return null;
        RenderTexture previous = RenderTexture.active;
        RenderTexture temp = null;
        Texture2D result = null;
        try
        {
            temp = RenderTexture.GetTemporary(source.width, source.height, 0,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
            Graphics.Blit(source, temp);
            RenderTexture.active = temp;
            result = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false, false)
            {
                name = "G82 projector atlas emission mask x2.5",
                wrapModeU = source.wrapModeU, wrapModeV = source.wrapModeV,
                filterMode = source.filterMode, anisoLevel = source.anisoLevel
            };
            result.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            Color32[] pixels = result.GetPixels32();
            for (int i = 0; i < pixels.Length; ++i)
            {
                Color32 c = pixels[i];
                c.r = (byte)Mathf.Min(255, Mathf.RoundToInt(c.r * 2.5f));
                c.g = (byte)Mathf.Min(255, Mathf.RoundToInt(c.g * 2.5f));
                c.b = (byte)Mathf.Min(255, Mathf.RoundToInt(c.b * 2.5f));
                // Only the owned projector emission atlas is neutralized.
                // Preserve linear luminance, texture detail, alpha, original glass and reflectors.
                Color linear = ((Color)c).linear;
                float luminance = .2126f * linear.r + .7152f * linear.g + .0722f * linear.b;
                byte neutral = (byte)Mathf.RoundToInt(Mathf.LinearToGammaSpace(luminance) * 255f);
                c.r = c.g = c.b = neutral;
                pixels[i] = c;
            }
            result.SetPixels32(pixels);
            result.Apply(false, true);
            return result;
        }
        catch
        {
            if (result != null) UnityEngine.Object.Destroy(result);
            throw;
        }
        finally
        {
            RenderTexture.active = previous;
            if (temp != null) RenderTexture.ReleaseTemporary(temp);
        }
    }

    // Component-specific rejection must not disable another validated lamp.
    // Source, atlas, topology and ownership guards still reject the entire
    // installation. Each component requires both sides, never one-sided light.
    private static bool TryFindGuides(int[] indices, Vector3[] vertices, Vector2[] uv,
        out Group[,] chosen, out string error)
    {
        chosen = new Group[2, 2]; error = null;
        for (int side = 0; side < 2; ++side)
        {
            List<Group> groups = Groups(indices, vertices, uv, side == 0 ? -1 : 1);
            for (int part = 0; part < 2; ++part)
            {
                Group group = FindCandidate(groups, part);
                if (group == null) return Fail(out error, "front surface missing or ambiguous");
                chosen[side, part] = group;
                foreach (int offset in group.offsets)
                {
                    Vector3 a = vertices[indices[offset]], b = vertices[indices[offset + 1]], c = vertices[indices[offset + 2]];
                    Vector3 normal = Vector3.Cross(b - a, c - a);
                    if (normal.sqrMagnitude < 1e-12f || Mathf.Abs(normal.normalized.z) < .35f)
                        return Fail(out error, "front surface normal guard failed");
                }
            }
        }
        for (int part = 0; part < 2; ++part)
        {
            Group l = chosen[0, part], r = chosen[1, part];
            if (l.offsets.Count != r.offsets.Count || Vector3.Distance(l.min, r.min) > .004f ||
                Vector3.Distance(l.max, r.max) > .004f || Vector2.Distance(l.uvMin, r.uvMin) > .003f ||
                Vector2.Distance(l.uvMax, r.uvMax) > .003f)
                return Fail(out error, "left/right source symmetry guard failed");
        }
        float vMin = chosen[0, 0].uvMin.y, vMax = chosen[0, 0].uvMax.y;
        if (Mathf.Abs(vMin - chosen[0, 1].uvMin.y) > .003f ||
            Mathf.Abs(vMax - chosen[0, 1].uvMax.y) > .003f ||
            vMin < .01f || vMax > .99f || vMax - vMin < .08f || vMax - vMin > .11f)
            return Fail(out error, "unexpected emission UV band");
        return true;
    }

    private static bool TryFindProjectors(int[] indices, Vector3[] vertices, Vector2[] uv,
        out Group[,] projectors, out string error)
    {
        projectors = new Group[2, 2]; error = null;
        for (int side = 0; side < 2; ++side)
        {
            List<Group> groups = Groups(indices, vertices, uv, side == 0 ? -1 : 1, true);
            for (int part = 0; part < 2; ++part)
            {
                projectors[side, part] = FindProjector(groups, part);
                if (projectors[side, part] == null)
                    return Fail(out error, "projector surface missing or ambiguous");
            }
        }
        for (int part = 0; part < 2; ++part)
        {
            Group l = projectors[0, part], r = projectors[1, part];
            if (l.offsets.Count != r.offsets.Count || Vector3.Distance(l.min, r.min) > .004f ||
                Vector3.Distance(l.max, r.max) > .004f || Vector2.Distance(l.uvMin, r.uvMin) > .002f ||
                Vector2.Distance(l.uvMax, r.uvMax) > .002f)
                return Fail(out error, "left/right projector symmetry guard failed");
        }
        return true;
    }

    private static List<Group> Groups(int[] indices, Vector3[] vertices, Vector2[] uv, int sign, bool projector = false)
    {
        int[] parent = new int[vertices.Length];
        for (int i = 0; i < parent.Length; ++i) parent[i] = i;
        List<int> offsets = new List<int>();
        for (int i = 0; i + 2 < indices.Length; i += 3)
        {
            int a = indices[i], b = indices[i + 1], c = indices[i + 2];
            Vector3 p = (vertices[a] + vertices[b] + vertices[c]) / 3f;
            float x = p.x * sign;
            if (projector)
            {
                if (p.z < 1.55f || p.z > 2.5f || x < .2f || x > 1.02f || p.y < -.38f || p.y > .48f) continue;
            }
            else if (x < .38f || x > .84f || p.y < -.13f || p.y > .05f || p.z < 1.70f || p.z > 2.20f) continue;
            offsets.Add(i); Union(parent, a, b); Union(parent, a, c);
        }
        Dictionary<int, Group> groups = new Dictionary<int, Group>();
        foreach (int index in offsets)
        {
            int root = Find(parent, indices[index]);
            if (!groups.TryGetValue(root, out Group group)) groups[root] = group = new Group();
            group.offsets.Add(index);
            for (int j = 0; j < 3; ++j)
            {
                int vertex = indices[index + j]; Vector3 p = vertices[vertex]; p.x = Mathf.Abs(p.x);
                group.min = Vector3.Min(group.min, p); group.max = Vector3.Max(group.max, p);
                group.uvMin = Vector2.Min(group.uvMin, uv[vertex]); group.uvMax = Vector2.Max(group.uvMax, uv[vertex]);
            }
        }
        return new List<Group>(groups.Values);
    }
    private static Group FindCandidate(List<Group> groups, int part)
    {
        int[] counts = { 31, 32 };
        Vector3[] mins = { new Vector3(.4810f, -.1081f, 1.9950f), new Vector3(.6355f, -.0939f, 1.8826f) };
        Vector3[] maxs = { new Vector3(.6301f, -.0243f, 2.0907f), new Vector3(.7866f, -.0029f, 2.0106f) };
        Group found = null;
        foreach (Group group in groups)
        {
            bool sourceV = group.uvMin.y > .46f && group.uvMin.y < .47f && group.uvMax.y > .55f && group.uvMax.y < .57f;
            bool flippedV = group.uvMin.y > .43f && group.uvMin.y < .45f && group.uvMax.y > .53f && group.uvMax.y < .54f;
            if (group.offsets.Count != counts[part] || Vector3.Distance(group.min, mins[part]) > .008f ||
                Vector3.Distance(group.max, maxs[part]) > .008f || group.uvMin.x > .05f ||
                group.uvMax.x < .98f || !(sourceV || flippedV)) continue;
            if (found != null) return null;
            found = group;
        }
        return found;
    }
    private static Group FindProjector(List<Group> groups, int part)
    {
        bool outer = part == 1;
        Group found = null;
        foreach (Group g in groups)
        {
            bool match = g.offsets.Count == (outer ? 116 : 82) &&
                Near(g.min.x, outer ? .6703f : .5172f, .007f) && Near(g.max.x, outer ? .7294f : .5764f, .007f) &&
                Near(g.min.y, outer ? -.0436f : -.0572f, .007f) && Near(g.max.y, outer ? -.0192f : -.0332f, .007f) &&
                Near(g.min.z, outer ? 1.9276f : 2.0322f, .007f) && Near(g.max.z, outer ? 1.9423f : 2.0459f, .007f) &&
                Near(g.uvMin.x, outer ? .3262f : .3311f, .002f) && Near(g.uvMin.y, outer ? .0317f : .0161f, .002f) &&
                Near(g.uvMax.x, outer ? .6841f : .6895f, .002f) && Near(g.uvMax.y, outer ? .1616f : .1899f, .002f);
            if (!match) continue;
            if (found != null) return null;
            found = g;
        }
        return found;
    }
    private static bool Near(float a, float b, float tolerance) => Mathf.Abs(a - b) <= tolerance;

    private static int Find(int[] parent, int x)
    {
        while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; }
        return x;
    }
    private static void Union(int[] parent, int a, int b)
    {
        int ra = Find(parent, a), rb = Find(parent, b);
        if (ra != rb) parent[ra] = rb;
    }
}

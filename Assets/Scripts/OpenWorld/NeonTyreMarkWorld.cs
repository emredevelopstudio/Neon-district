using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Scene-owned spatial pool survives streamed road chunk destruction.
public sealed class NeonTyreMarkWorld : MonoBehaviour
{
    public const int MaxChunks = 48, SegmentsPerChunk = 256;
    private const float CellSize = 64f, Step = .28f, Lifetime = 240f, PressureFade = 5f;
    public sealed class Trail
    {
        public bool valid;
        public Vector3 point, left, right, normal, side;
        public Collider surface;
        public float uv, alpha, nextStamp;
    }
    private sealed class Chunk
    {
        public GameObject root;
        public Mesh mesh;
        public MeshRenderer renderer;
        public Vector2Int cell;
        public int count;
        public float newest, retire = -1f;
        public bool dirty;
        public readonly Vector3[] positions = new Vector3[SegmentsPerChunk * 4];
        public readonly Vector2[] uvs = new Vector2[SegmentsPerChunk * 4];
        public readonly Vector2[] times = new Vector2[SegmentsPerChunk * 4];
        public readonly Color32[] colours = new Color32[SegmentsPerChunk * 4];
    }
    private readonly Chunk[] chunks = new Chunk[MaxChunks];
    private MaterialPropertyBlock properties;
    private Material material;
    private float nextSweep;
    private readonly System.Random variation = new System.Random(270);
    public int VisibleSegments { get { int n = 0; foreach (var c in chunks) if (c != null && c.root.activeSelf) n += c.count; return n; } }
    public int DroppedSegments { get; private set; }
    public static NeonTyreMarkWorld ForScene(Scene scene)
    {
        foreach (var existing in FindObjectsByType<NeonTyreMarkWorld>(FindObjectsSortMode.None))
            if (existing.gameObject.scene == scene) return existing;
        var root = new GameObject("Tyre marks (spatial pool)"); SceneManager.MoveGameObjectToScene(root,scene);
        return root.AddComponent<NeonTyreMarkWorld>();
    }
    private void Awake()
    {
        properties = new MaterialPropertyBlock();
        material = Resources.Load<Material>("TyreVfx/TyreRubber");
    }
    public void Add(Trail trail, WheelHit hit, float width, float alpha)
    {
        Vector3 normal = hit.normal.normalized;
        Vector3 side = Vector3.ProjectOnPlane(hit.sidewaysDir,normal).normalized * (width * .5f);
        Vector3 point = hit.point;
        float distance = trail.valid ? Vector3.Distance(trail.point,point) : 0f;
        if (trail.valid && (distance > 4f || Vector3.Dot(trail.normal,normal) < .65f)) trail.valid = false;
        if (!trail.valid)
        {
            trail.point = point; trail.normal = normal; trail.side = side; trail.surface = hit.collider;
            trail.left = point - side + normal * .008f; trail.right = point + side + normal * .008f;
            trail.alpha = 0f; trail.uv = (float)variation.NextDouble() * 40f; trail.valid = true; return;
        }
        if (distance < .065f)
        {
            if (alpha > .15f && Time.time >= trail.nextStamp)
            {
                Vector3 along = hit.forwardDir * .14f;
                if (Project(point-side-along,normal,hit.collider,null,out Vector3 a) &&
                    Project(point+side-along,normal,hit.collider,null,out Vector3 b) &&
                    Project(point-side+along,normal,hit.collider,null,out Vector3 c) &&
                    Project(point+side+along,normal,hit.collider,null,out Vector3 d))
                    Write(a,b,c,d,trail.uv,trail.uv+.28f/3.7f,alpha*.55f,alpha*.55f,true);
                trail.nextStamp = Time.time + .8f;
            }
            return;
        }
        int subdivisions = Mathf.Max(1,Mathf.CeilToInt(distance / Step));
        Vector3 start = trail.point, startSide = trail.side, startNormal = trail.normal;
        for (int k = 1; k <= subdivisions; k++)
        {
            float t = k / (float)subdivisions;
            Vector3 p = Vector3.Lerp(start,point,t), n = Vector3.Slerp(startNormal,normal,t).normalized;
            Vector3 s = Vector3.Lerp(startSide,side,t);
            if (!Project(p - s,n,hit.collider,trail.surface,out Vector3 left) ||
                !Project(p + s,n,hit.collider,trail.surface,out Vector3 right)) { trail.valid = false; return; }
            float uvNext = trail.uv + Vector3.Distance(trail.point,p) / 3.7f;
            Write(trail.left,trail.right,left,right,trail.uv,uvNext,trail.alpha,alpha);
            trail.left = left; trail.right = right; trail.point = p; trail.uv = uvNext; trail.alpha = alpha;
        }
        trail.side = side; trail.normal = normal; trail.surface = hit.collider;
    }
    private static bool Project(Vector3 p, Vector3 normal, Collider surface, Collider previous, out Vector3 projected)
    {
        Ray ray = new Ray(p + normal * .35f,-normal);
        if ((surface != null && surface.Raycast(ray,out RaycastHit hit,.7f)) ||
            (previous != null && previous.Raycast(ray,out hit,.7f)))
        {
            if (Vector3.Dot(hit.normal,normal) > .65f) { projected = hit.point + hit.normal * .008f; return true; }
        }
        projected = p; return false;
    }
    private void Write(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float uv0, float uv1, float alpha0, float alpha1, bool patch = false)
    {
        if (material == null) return;
        Vector3 centre = (a + b + c + d) * .25f;
        var cell = new Vector2Int(Mathf.FloorToInt(centre.x / CellSize),Mathf.FloorToInt(centre.z / CellSize));
        Chunk target = null, free = null, oldest = null; int freeCount = 0, retiringCount = 0, freeSlot = -1;
        for (int i = 0; i < MaxChunks; i++)
        {
            var chunk = chunks[i];
            if (chunk == null || !chunk.root.activeSelf)
            { freeCount++; if (freeSlot < 0) { freeSlot = i; free = chunk; } continue; }
            if (chunk.retire < 0f && (oldest == null || chunk.newest < oldest.newest)) oldest = chunk;
            if (chunk.retire >= 0f) retiringCount++;
            if (chunk.cell == cell && chunk.count < SegmentsPerChunk && chunk.retire < 0f) target = chunk;
        }
        if (freeCount + retiringCount < 5 && oldest != null && oldest != target) Retire(oldest);
        if (target == null)
        {
            if (freeSlot < 0) { DroppedSegments++; return; }
            target = free ?? (chunks[freeSlot] = CreateChunk());
            target.cell = cell; target.count = 0; target.retire = -1f;
            target.root.transform.position = new Vector3(cell.x * CellSize,0f,cell.y * CellSize);
            target.root.SetActive(true);
            properties.Clear(); properties.SetFloat("_RetireTime",-1f); target.renderer.SetPropertyBlock(properties);
        }
        int v = target.count * 4; Vector3 origin = target.root.transform.position;
        target.positions[v] = a - origin; target.positions[v+1] = b - origin;
        target.positions[v+2] = c - origin; target.positions[v+3] = d - origin;
        target.uvs[v] = new Vector2(0,uv0); target.uvs[v+1] = new Vector2(1,uv0);
        target.uvs[v+2] = new Vector2(0,uv1); target.uvs[v+3] = new Vector2(1,uv1);
        for (int j = 0; j < 4; j++)
        {
            target.times[v+j] = new Vector2(Time.time,patch ? (j < 2 ? 0f : 1f) : -1f);
            target.colours[v+j] = new Color(1f,1f,1f,j < 2 ? alpha0 : alpha1);
        }
        target.count++; target.newest = Time.time; target.dirty = true;
    }
    private Chunk CreateChunk()
    {
        var c = new Chunk { root = new GameObject("Rubber strip chunk"), mesh = new Mesh { name = "Bounded rubber strips" } };
        c.root.transform.SetParent(transform,false); c.root.SetActive(false); c.mesh.MarkDynamic();
        c.mesh.vertices = c.positions; c.mesh.uv = c.uvs; c.mesh.uv2 = c.times; c.mesh.colors32 = c.colours;
        var triangles = new int[SegmentsPerChunk * 6];
        for (int i = 0; i < SegmentsPerChunk; i++)
        {
            int t = i * 6, v = i * 4;
            triangles[t] = v; triangles[t+1] = v+2; triangles[t+2] = v+1;
            triangles[t+3] = v+2; triangles[t+4] = v+3; triangles[t+5] = v+1;
        }
        c.mesh.triangles = triangles;
        c.root.AddComponent<MeshFilter>().sharedMesh = c.mesh;
        c.renderer = c.root.AddComponent<MeshRenderer>(); c.renderer.sharedMaterial = material;
        c.renderer.shadowCastingMode = ShadowCastingMode.Off;
        return c;
    }
    private void Retire(Chunk c)
    {
        c.retire = Time.time; properties.Clear(); properties.SetFloat("_RetireTime",c.retire); c.renderer.SetPropertyBlock(properties);
    }
    private void LateUpdate()
    {
        bool sweep = Time.time >= nextSweep; if (sweep) nextSweep = Time.time + .5f;
        foreach (var c in chunks)
        {
            if (c == null || !c.root.activeSelf) continue;
            if (sweep && ((c.retire >= 0f && Time.time - c.retire > PressureFade) || Time.time - c.newest > Lifetime))
            { c.root.SetActive(false); continue; }
            if (!c.dirty) continue;
            c.mesh.SetVertices(c.positions); c.mesh.SetUVs(0,c.uvs); c.mesh.SetUVs(1,c.times); c.mesh.SetColors(c.colours);
            c.mesh.SetSubMesh(0,new SubMeshDescriptor(0,c.count * 6),MeshUpdateFlags.DontRecalculateBounds);
            c.mesh.RecalculateBounds(); c.dirty = false;
        }
    }
    private void OnDestroy() { foreach (var c in chunks) if (c != null) Destroy(c.mesh); }
}

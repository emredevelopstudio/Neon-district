using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Experimental.Rendering;

[Serializable]
public sealed class NeonCartographyManifest
{
    public int version, worldCells, columns, rows;
    public float minX, minZ, width, height, cellSize;
    public string overview, sourceDigest, capturedUtc;
    public NeonCartographyTile[] tiles;
    public Rect Bounds => new Rect(minX, minZ, width, height);
}

[Serializable]
public sealed class NeonCartographyTile
{
    public int x, z, pixels, renderers, vertices;
    public float minX, minZ, size, gutter;
    public string medium, detail;
    public Rect Core => new Rect(minX, minZ, size, size);
    public Rect Capture => new Rect(minX - gutter, minZ - gutter, size + 2 * gutter, size + 2 * gutter);
}

// One shared, bounded texture cache for the full map and rotating minimap.
// All pixels are captured from the real scene by the editor-only atlas baker.
public sealed class NeonCartographyAtlas : IDisposable
{
    public const long Budget = 128L * 1024 * 1024;
    public readonly NeonCartographyManifest manifest;
    public readonly Texture2D overview;
    public bool Ready => overview != null && manifest != null;
    public long ResidentBytes { get; private set; }
    public int ResidentTiles { get; private set; }
    public int Requests { get; private set; }
    public int Missing { get; private set; }
    public bool Settled { get; private set; }
    public int LastDraws { get; private set; }
    public int LoadCount { get; private set; }
    readonly List<NeonCartographyTile> visible = new List<NeonCartographyTile>(24);
    readonly Dictionary<string, Slot> cache = new Dictionary<string, Slot>(64);
    readonly List<string> removals = new List<string>(32);
    readonly Action<Texture2D, Rect, float> draw;
    bool high, disposed;
    int lastFrame = -1;
    long overviewBytes;
    sealed class Slot
    {
        public Texture2D texture;
        public ResourceRequest request;
        public long bytes;
        public long reserved;
        public float touched, loaded;
        public bool wanted, failed;
    }

    public NeonCartographyAtlas(Action<Texture2D, Rect, float> drawTexture)
    {
        draw = drawTexture;
        var json = Resources.Load<TextAsset>("NeonMap/Cartography/Manifest");
        if (json == null) return;
        try { manifest = JsonUtility.FromJson<NeonCartographyManifest>(json.text); }
        finally { Resources.UnloadAsset(json); }
        if (manifest == null || manifest.version != 1 || manifest.worldCells != 100 || manifest.tiles == null)
            throw new InvalidOperationException("Invalid cartography atlas manifest");
        overview = Resources.Load<Texture2D>(manifest.overview);
        if (overview == null) throw new InvalidOperationException("Cartography overview missing");
        overviewBytes = TextureBytes(overview);
        ResidentBytes = overviewBytes;
    }

    public void Prepare(Vector2 center, float span, float aspectHeight, bool large, float heading)
    {
        if (!Ready || disposed || lastFrame == Time.frameCount) return;
        lastFrame = Time.frameCount;
        float now = Time.unscaledTime;
        high = large && span <= 850f;
        visible.Clear();
        foreach (var entry in cache.Values) entry.wanted = false;
        // Medium tiles resolve a metre, already finer than a minimap screen pixel.
        if (span <= 3400f || !large)
        {
            float w = span, h = span * aspectHeight;
            if (!large)
            {
                float angle = heading * Mathf.Deg2Rad;
                w = h = span * (Mathf.Abs(Mathf.Cos(angle)) + Mathf.Abs(Mathf.Sin(angle)));
            }
            var view = new Rect(center.x - w * .5f - 25, center.y - h * .5f - 25, w + 50, h + 50);
            foreach (var tile in manifest.tiles)
            {
                if (!tile.Core.Overlaps(view)) continue;
                visible.Add(tile);
                Want(tile.medium, now, 1024);
                if (high) Want(tile.detail, now, tile.pixels);
            }
        }
        Requests = 0; Missing = 0; ResidentTiles = 0; ResidentBytes = overviewBytes;
        foreach (var entry in cache.Values)
        {
            if (entry.request != null && entry.request.isDone)
            {
                entry.texture = entry.request.asset as Texture2D;
                entry.request = null; entry.failed = entry.texture == null; entry.loaded = now;
                if (entry.texture != null)
                { entry.bytes = TextureBytes(entry.texture); LoadCount++; }
                else Debug.LogWarning("Cartography tile missing; overview remains available");
            }
            if (entry.request != null) Requests++;
            if (entry.wanted && entry.failed) Missing++;
            if (entry.texture != null) { ResidentTiles++; ResidentBytes += entry.bytes; }
        }
        // Bound GPU uploads: at most two outstanding resource requests.
        foreach (var tile in visible)
        {
            Start(tile.medium);
            if (high) Start(tile.detail);
        }
        Settled = true;
        foreach (var entry in cache.Values)
            if (entry.wanted && (entry.request != null || entry.texture == null)) Settled = false;
        removals.Clear();
        foreach (var pair in cache)
            if (!pair.Value.wanted && pair.Value.request == null && now - pair.Value.touched > 8)
                removals.Add(pair.Key);
        foreach (string key in removals) Remove(key);
        while (ResidentBytes > Budget)
        {
            string oldest = null; float age = float.PositiveInfinity;
            foreach (var pair in cache)
                if (!pair.Value.wanted && pair.Value.request == null && pair.Value.touched < age)
                { age = pair.Value.touched; oldest = pair.Key; }
            if (oldest == null) break;
            Remove(oldest);
        }
    }
    void Want(string path, float now, int pixels)
    {
        if (!cache.TryGetValue(path, out var slot)) { slot = new Slot(); cache.Add(path, slot); }
        slot.wanted = true; slot.touched = now;
        // BC7 is one byte per pixel; reserve the complete mip chain and native
        // object overhead before starting a request, including in-flight loads.
        slot.reserved = (long)pixels * pixels * 4 / 3 + 65536;
    }
    static long TextureBytes(Texture2D texture)
    {
        // The profiler API returns zero in ordinary non-development players.
        // Count actual format blocks and ALL mip levels instead. This also
        // handles platform decompression without pretending compressed sizes.
        int blockWidth=(int)GraphicsFormatUtility.GetBlockWidth(texture.graphicsFormat);
        int blockHeight=(int)GraphicsFormatUtility.GetBlockHeight(texture.graphicsFormat);
        int blockSize=(int)GraphicsFormatUtility.GetBlockSize(texture.graphicsFormat);
        int width=texture.width,height=texture.height;long bytes=0;
        for(int mip=0;mip<texture.mipmapCount;mip++)
        {
            bytes+=(long)((width+blockWidth-1)/blockWidth)*((height+blockHeight-1)/blockHeight)*blockSize;
            width=Mathf.Max(1,width/2);height=Mathf.Max(1,height/2);
        }
        return Math.Max(bytes,Profiler.GetRuntimeMemorySizeLong(texture))+65536;
    }
    void Start(string path)
    {
        var slot = cache[path];
        if (Requests >= 2 || slot.texture != null || slot.request != null || slot.failed) return;
        long pending = 0;
        foreach (var entry in cache.Values) if (entry.request != null) pending += entry.reserved;
        while (ResidentBytes + pending + slot.reserved > Budget)
        {
            string oldest = null; float age = float.PositiveInfinity;
            foreach (var pair in cache)
                if (!pair.Value.wanted && pair.Value.texture != null && pair.Value.touched < age)
                { oldest = pair.Key; age = pair.Value.touched; }
            if (oldest == null) return;
            Remove(oldest);
        }
        slot.request = Resources.LoadAsync<Texture2D>(path); Requests++;
    }
    void Remove(string key)
    {
        var slot = cache[key];
        if (slot.texture != null) { ResidentBytes -= slot.bytes; ResidentTiles--; Resources.UnloadAsset(slot.texture); }
        cache.Remove(key);
    }
    public void Draw()
    {
        if (!Ready) return;
        LastDraws = 1; draw(overview, manifest.Bounds, 1);
        foreach (var tile in visible)
        {
            if (cache.TryGetValue(tile.medium, out var medium) && medium.texture != null)
            { draw(medium.texture, tile.Capture, Mathf.Clamp01((Time.unscaledTime - medium.loaded) / .18f)); LastDraws++; }
            if (high && cache.TryGetValue(tile.detail, out var detail) && detail.texture != null)
            { draw(detail.texture, tile.Capture, Mathf.Clamp01((Time.unscaledTime - detail.loaded) / .18f)); LastDraws++; }
        }
    }
    public string Statistics => $"tiles={ResidentTiles}; GPU/cache bytes={ResidentBytes}; requests={Requests}; draws={LastDraws}; loads={LoadCount}; missing={Missing}; settled={Settled}";
    public void ReleaseHiddenDetails()
    {
        if(cache.Count==0)return;
        foreach(var slot in cache.Values)
        {
            if(slot.texture!=null)Resources.UnloadAsset(slot.texture);
            else if(slot.request!=null)
            {
                var pending=slot.request;
                pending.completed+=_=>{if(pending.asset!=null)Resources.UnloadAsset(pending.asset);};
            }
        }
        cache.Clear();visible.Clear();ResidentBytes=overviewBytes;ResidentTiles=Requests=Missing=0;
        Settled=true;lastFrame=-1;
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        foreach (var slot in cache.Values)
        {
            if (slot.texture != null) Resources.UnloadAsset(slot.texture);
            else if (slot.request != null)
            {
                var pending = slot.request;
                pending.completed += _ => { if (pending.asset != null) Resources.UnloadAsset(pending.asset); };
            }
        }
        cache.Clear(); if (overview != null) Resources.UnloadAsset(overview);
    }
}

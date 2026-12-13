#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Offline photograph of the CURRENT procedural scene, never a second gameplay
// renderer. Output is staged outside Assets, and published only after all cells.
[InitializeOnLoad]
public static class NeonCartographyBake
{
    const string Flag = "Neon.CartographyBake.Active", Output = "Neon.CartographyBake.Output";
    public static string Folder => SessionState.GetString(Output, "");
    static NeonCartographyBake() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        var args = Environment.GetCommandLineArgs(); int arg = Array.IndexOf(args, "-neon-cartography-output");
        if (arg < 0 || arg + 1 >= args.Length || !Path.IsPathRooted(args[arg + 1])) throw new Exception("Absolute bake output required");
        string folder = args[arg + 1]; Directory.CreateDirectory(folder);
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false)) throw new Exception("Another isolated editor session is active");
        NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetString(Output, folder); SessionState.SetBool(Flag, true);
        File.WriteAllText(Path.Combine(folder, "Sources-before.json"), SourceSnapshot());
        string[] scenes = Directory.GetFiles("Assets/OpenWorld/Baked/Scenes", "Chunk_??_??.unity").OrderBy(p => p).ToArray();
        if (scenes.Length != 100) throw new Exception("Expected all 100 authored chunk scene files");
        File.WriteAllLines(Path.Combine(folder, "Existing-chunk-inventory.txt"), scenes.Select(p => p + " bytes=" + new FileInfo(p).Length));
        EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity", OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    [Serializable] sealed class SourceList { public string digest; public SourceFile[] files; }
    [Serializable] sealed class SourceFile { public string path, sha256; }
    public static string SourceSnapshot()
    {
        // Fingerprint the spatial generators and authored root scene. Their
        // real materials/models/textures are photographed by the live renderer.
        var paths = Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Replace('\\','/').Contains("/Editor/") &&
                (Path.GetFileName(p).StartsWith("OpenWorld") || Path.GetFileName(p).StartsWith("NeonLandscape") ||
                 Path.GetFileName(p).StartsWith("NeonCityBuilding") || Path.GetFileName(p).StartsWith("NeonPhase5") ||
                 Path.GetFileName(p).StartsWith("NeonOpenWorldRoad") || Path.GetFileName(p).StartsWith("NeonEastLink") ||
                 Path.GetFileName(p).StartsWith("NeonDestinations") || Path.GetFileName(p).StartsWith("NeonFontanellesHouse") ||
                 Path.GetFileName(p).StartsWith("NeonVillaExterior") || Path.GetFileName(p).StartsWith("NeonNaturePresentation") ||
                 Path.GetFileName(p).StartsWith("NeonRing") || Path.GetFileName(p).StartsWith("NeonSuzuka")))
            .Concat(new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"})
            .OrderBy(p => p, StringComparer.Ordinal).ToArray();
        using var sha = SHA256.Create();
        var files = paths.Select(p => new SourceFile {path=p.Replace('\\','/'),sha256=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(p))).Replace("-","")}).ToArray();
        string combined=string.Join("\n",files.Select(f=>f.path+":"+f.sha256));
        return JsonUtility.ToJson(new SourceList {digest=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(combined))).Replace("-",""),files=files},true);
    }
    public static string Digest(string snapshot) => JsonUtility.FromJson<SourceList>(snapshot).digest;
    static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("Offline real-world cartography").AddComponent<NeonCartographyBakeRunner>();
        if (state != PlayModeStateChange.EnteredEditMode) return;
        string folder = Folder;
        SessionState.SetBool(Flag, false); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false); NeonEditorTestPlayerPrefs.ClearMemory();
        EditorApplication.delayCall += () => Publish(folder);
    }
    static void Publish(string folder)
    {
        try
        {
            if (!File.Exists(Path.Combine(folder, "CAPTURE-COMPLETE.txt"))) throw new Exception("Capture did not complete; existing atlas retained");
            string after = SourceSnapshot(); File.WriteAllText(Path.Combine(folder, "Sources-after.json"), after);
            if (after != File.ReadAllText(Path.Combine(folder,"Sources-before.json"))) throw new Exception("Spatial sources changed during capture; rebake required");
            const string destination = "Assets/Resources/NeonMap/Cartography";
            Directory.CreateDirectory(destination);
            foreach (string file in Directory.GetFiles(folder, "*.png").Where(p=>!Path.GetFileName(p).StartsWith("Probe_")).Concat(Directory.GetFiles(folder,"Manifest.json")))
                File.Copy(file, Path.Combine(destination,Path.GetFileName(file)),true);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (string file in Directory.GetFiles(destination,"*.png"))
            {
                string path=file.Replace('\\','/'); var importer=(TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType=TextureImporterType.Default; importer.sRGBTexture=true; importer.alphaSource=TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency=false; importer.isReadable=false; importer.mipmapEnabled=true; importer.npotScale=TextureImporterNPOTScale.None;
                importer.wrapMode=TextureWrapMode.Clamp; importer.filterMode=FilterMode.Bilinear; importer.anisoLevel=1;
                importer.textureCompression=TextureImporterCompression.CompressedHQ; importer.maxTextureSize=4096;
                var platform=importer.GetPlatformTextureSettings("Standalone"); platform.name="Standalone"; platform.overridden=true;
                platform.format=TextureImporterFormat.BC7; platform.maxTextureSize=4096; platform.compressionQuality=100;
                importer.SetPlatformTextureSettings(platform); importer.SaveAndReimport();
            }
            AssetDatabase.SaveAssets(); File.WriteAllText(Path.Combine(folder,"PUBLISHED.txt"), DateTime.UtcNow.ToString("o"));
            Debug.Log("CARTOGRAPHY ATLAS PUBLISHED"); EditorApplication.Exit(0);
        }
        catch(Exception e) { File.WriteAllText(Path.Combine(folder,"FAILED.txt"),e.ToString()); Debug.LogException(e); EditorApplication.Exit(1); }
    }
}

public sealed class NeonCartographyBakeRunner : MonoBehaviour
{
    string folder; Camera camera; int mask; NeonWorldStreamer streamer;
    UniversalRenderPipelineAsset pipeline; RenderPipelineAsset previousDefault, previousQuality;
    Texture2D overview; Color32[] overviewPixels; const int OverviewWidth=4096, OverviewHeight=4096;
    readonly List<NeonCartographyTile> tiles=new List<NeonCartographyTile>();
    IEnumerator Start()
    {
        folder=NeonCartographyBake.Folder;
        var stack=new Stack<IEnumerator>(); stack.Push(Capture());
        while(stack.Count>0)
        {
            bool more=false; object next=null; Exception error=null;
            try { more=stack.Peek().MoveNext(); if(more)next=stack.Peek().Current; } catch(Exception e){error=e;}
            if(error!=null) { File.WriteAllText(Path.Combine(folder,"FAILED.txt"),error.ToString()); Debug.LogException(error); Finish(); yield break; }
            if(!more){stack.Pop();continue;} if(next is IEnumerator child){stack.Push(child);continue;} yield return next;
        }
        Finish();
    }
    IEnumerator Capture()
    {
        Application.runInBackground=true; QualitySettings.vSyncCount=0; Application.targetFrameRate=60;
        float deadline=Time.realtimeSinceStartup+240;
        while(NeonWorldLoading.IsLoading && Time.realtimeSinceStartup<deadline)yield return null;
        if(NeonWorldLoading.IsLoading)throw new Exception("Startup timeout");
        streamer=FindFirstObjectByType<NeonWorldStreamer>(); camera=Camera.main;
        if(streamer==null||camera==null)throw new Exception("Active world streamer/camera missing");
        foreach(var follow in FindObjectsByType<PrototypeFollowCamera>(FindObjectsSortMode.None))follow.enabled=false;
        var map=FindFirstObjectByType<NeonWorldMap>(); if(map!=null)map.enabled=false;
        foreach(var car in FindObjectsByType<PrototypeCarController>(FindObjectsSortMode.None))car.enabled=false;
        Time.timeScale=0;
        streamer.player=new GameObject("Offline cell observation anchor").transform; streamer.loadRadius=1;streamer.unloadRadius=2;
        mask=camera.cullingMask; camera.cullingMask=0;camera.orthographic=true;camera.nearClipPlane=.1f;camera.farClipPlane=1600;
        camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear; camera.allowHDR=false;camera.allowMSAA=false;
        var data=camera.GetUniversalAdditionalCameraData();data.renderPostProcessing=false;data.antialiasing=AntialiasingMode.None;
        RenderSettings.fog=false;
        previousDefault=GraphicsSettings.defaultRenderPipeline;previousQuality=QualitySettings.renderPipeline;
        var original=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        // The cartographic atlas records surfaces, not long 3D cast shadows.
        // Those shadows were previously indistinguishable from buildings and
        // roads when classified by the runtime map shader.
        if(original!=null){pipeline=Instantiate(original);pipeline.shadowDistance=0;GraphicsSettings.defaultRenderPipeline=pipeline;QualitySettings.renderPipeline=pipeline;}
        overviewPixels=new Color32[OverviewWidth*OverviewHeight];
        // Three early views make shader/geometry failures reviewable before the full bake.
        foreach(var cell in new[]{new Vector2Int(5,5),new Vector2Int(1,8),new Vector2Int(8,8)})yield return CaptureCell(cell.x,cell.y,true);
        File.WriteAllText(Path.Combine(folder,"PROBES-READY.txt"),"Review probe images, then create continue.flag");
        deadline=Time.realtimeSinceStartup+1800;
        while(!File.Exists(Path.Combine(folder,"continue.flag")) && Time.realtimeSinceStartup<deadline)yield return null;
        if(!File.Exists(Path.Combine(folder,"continue.flag")))throw new Exception("Probe review timeout");
        for(int z=0;z<10;z++) for(int col=0;col<13;col++)
        { int x=z%2==0?col:12-col; yield return CaptureCell(x,z,false); }
        overview=new Texture2D(OverviewWidth,OverviewHeight,TextureFormat.RGBA32,false,false);overview.SetPixels32(overviewPixels);overview.Apply();
        File.WriteAllBytes(Path.Combine(folder,"Overview.png"),overview.EncodeToPNG());Destroy(overview);overviewPixels=null;
        var manifest=new NeonCartographyManifest{version=1,worldCells=100,columns=13,rows=10,minX=-5000,minZ=-5000,width=13000,height=10000,cellSize=1000,
            overview="NeonMap/Cartography/Overview",sourceDigest=NeonCartographyBake.Digest(File.ReadAllText(Path.Combine(folder,"Sources-before.json"))),capturedUtc=DateTime.UtcNow.ToString("o"),tiles=tiles.ToArray()};
        File.WriteAllText(Path.Combine(folder,"Manifest.json"),JsonUtility.ToJson(manifest,true));
        File.WriteAllText(Path.Combine(folder,"CAPTURE-COMPLETE.txt"),"100 real world cells + 30 transparent circuit extension cells; no invented terrain");
    }
    IEnumerator CaptureCell(int x,int z,bool probe)
    {
        Vector3 center=new Vector3(-4500+x*1000,0,-4500+z*1000);
        streamer.player.position=new Vector3(Mathf.Min(center.x,4500),0,center.z);
        camera.transform.SetPositionAndRotation(new Vector3(center.x,1000,center.z),Quaternion.Euler(90,0,0));
        float until=Time.realtimeSinceStartup+180;
        // Always let the streamer observe the new anchor before consulting readiness.
        for(int i=0;i<4;i++)yield return null;
        while((!streamer.NeighborhoodReadyAt(streamer.player.position,1)||streamer.HasPendingBuild)&&Time.realtimeSinceStartup<until)yield return null;
        if(!streamer.NeighborhoodReadyAt(streamer.player.position,1))throw new Exception("Chunk readiness timeout "+x+","+z);
        for(int i=0;i<8;i++)yield return null;
        foreach(var group in FindObjectsByType<LODGroup>(FindObjectsSortMode.None))group.ForceLOD(0);
        // Dynamic actors are never baked into the navigation ground image.
        foreach(var body in FindObjectsByType<Rigidbody>(FindObjectsSortMode.None))foreach(var renderer in body.GetComponentsInChildren<Renderer>())renderer.forceRenderingOff=true;
        foreach(var renderer in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None))renderer.forceRenderingOff=true;
        bool city=x>=4&&x<=5&&z>=4&&z<=5;
        bool important=city || (x==3&&z==6) || (x>=6&&x<=8&&z<=2) || (x>=10&&z>=3&&z<=6);
        int pixels=important?4096:2048;
        const float gutter=16; camera.orthographicSize=516;camera.aspect=1;
        var rt=RenderTexture.GetTemporary(pixels,pixels,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);rt.antiAliasing=1;
        var image=new Texture2D(pixels,pixels,TextureFormat.RGBA32,false,false);
        try
        {
            camera.cullingMask=mask;
            RenderPipeline.SubmitRenderRequest(camera,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});
            camera.cullingMask=0;
            var old=RenderTexture.active;RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,pixels,pixels),0,0,false);image.Apply();RenderTexture.active=old;
            string id=x.ToString("00")+"_"+z.ToString("00");
            if(probe){File.WriteAllBytes(Path.Combine(folder,"Probe_"+id+".png"),image.EncodeToPNG());yield break;}
            File.WriteAllBytes(Path.Combine(folder,"Detail_"+id+".png"),image.EncodeToPNG());
            var colors=image.GetPixels32();
            var mid=new Texture2D(1024,1024,TextureFormat.RGBA32,false,false);var midColors=new Color32[1024*1024];int scale=pixels/1024;
            for(int py=0;py<1024;py++)for(int px=0;px<1024;px++)midColors[py*1024+px]=colors[(py*scale+scale/2)*pixels+px*scale+scale/2];
            mid.SetPixels32(midColors);mid.Apply();File.WriteAllBytes(Path.Combine(folder,"Medium_"+id+".png"),mid.EncodeToPNG());Destroy(mid);
            int ox0=Mathf.CeilToInt(x*1000f/13000*OverviewWidth),ox1=Mathf.CeilToInt((x+1)*1000f/13000*OverviewWidth);
            int oy0=Mathf.CeilToInt(z*1000f/10000*OverviewHeight),oy1=Mathf.CeilToInt((z+1)*1000f/10000*OverviewHeight);
            for(int oy=oy0;oy<oy1;oy++)for(int ox=ox0;ox<ox1;ox++)
            {
                float localX=(ox+.5f)/OverviewWidth*13000-x*1000,localZ=(oy+.5f)/OverviewHeight*10000-z*1000;
                int px=Mathf.Clamp((int)((localX+gutter)/1032*pixels),0,pixels-1),py=Mathf.Clamp((int)((localZ+gutter)/1032*pixels),0,pixels-1);
                overviewPixels[oy*OverviewWidth+ox]=colors[py*pixels+px];
            }
            var bounds=new Bounds(center,new Vector3(1032,2000,1032));int renderers=0,vertices=0;
            foreach(var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))if(r.enabled&&!r.forceRenderingOff&&bounds.Intersects(r.bounds))
            {renderers++;var filter=r.GetComponent<MeshFilter>();if(filter!=null&&filter.sharedMesh!=null)vertices+=filter.sharedMesh.vertexCount;}
            tiles.Add(new NeonCartographyTile{x=x,z=z,pixels=pixels,minX=center.x-500,minZ=center.z-500,size=1000,gutter=gutter,renderers=renderers,vertices=vertices,
                medium="NeonMap/Cartography/Medium_"+id,detail="NeonMap/Cartography/Detail_"+id});
            File.AppendAllText(Path.Combine(folder,"Progress.txt"),DateTime.UtcNow.ToString("o")+" "+id+" pixels="+pixels+" renderers="+renderers+" vertices="+vertices+"\n");
            Debug.Log("CARTOGRAPHY CAPTURE "+tiles.Count+"/130 "+id);
        }
        finally {camera.cullingMask=0;RenderTexture.ReleaseTemporary(rt);Destroy(image);}
        if(tiles.Count%10==0){GC.Collect();yield return Resources.UnloadUnusedAssets();}
    }
    void Finish()
    {
        Time.timeScale=1;
        if(pipeline!=null){GraphicsSettings.defaultRenderPipeline=previousDefault;QualitySettings.renderPipeline=previousQuality;Destroy(pipeline);}
        EditorApplication.isPlaying=false;
    }
}
#endif

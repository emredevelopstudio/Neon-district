#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

// Actual current surveyed arrays and actual production cache/guard methods.
// No GL instrumentation or production geometry/route API changes.
public static class NeonMapReferenceCullValidation
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    const string ExpectedPinsSha256="a2f4d15ef8ccb12ab0990a34fdb72de10740ed87f75623ff6d5e7f09a522aaae";
    static readonly string[] Ids={"existing:neon-ring:centerline","existing:neon-ring:access","existing:suzuka:centerline","existing:suzuka:access"};
    [Serializable] public sealed class Reference
    {public string id,xyzSha256;public int points,floatBitComparisons,guardCases;public bool nativeBitsEqual,cachedRawExtremaEqual,passed;}
    [Serializable] public sealed class Report
    {
        public string utc,pinsFile,pinsSha256,runtimeSourceSha256;
        public string scope="Actual current four surveyed circuit/link array objects versus immutable native Unity archive XYZ float bits, production initialization/cache/whole-bound guard, exact border +/-1ULP and unknown-array fallback. Captured-GL equality is a separate portable proof; this native test does not claim framebuffer or Windows FPS acceptance.";
        public bool passed,initializedBeforeRepaint,initializationBounded,unknownArraysUncached;
        public int nativeFloatBitComparisons,borderCases,unknownArrayCases;
        public List<Reference> references=new List<Reference>();public List<string> failures=new List<string>();
    }
    sealed class Pin{public string id;public Vector3[] points;}
    public static void Run(){try{var r=Export();if(Application.isBatchMode)EditorApplication.Exit(r.passed?0:1);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static Report Export()
    {
        var report=new Report{utc=DateTime.UtcNow.ToString("o")};GameObject root=null;Scene preview=default;
        try
        {
            Require(!Application.isPlaying,"Explicit Editor data validation required");report.pinsFile=Input();report.pinsSha256=HashFile(report.pinsFile);Require(report.pinsSha256==ExpectedPinsSha256,"Immutable native reference pins bytes differ; do not regenerate/infer a passing archive");
            report.runtimeSourceSha256=HashFile("Assets/Scripts/OpenWorld/NeonWorldMap.MasterPlan.cs");var pins=ReadPins(report.pinsFile);
            var actual=new IReadOnlyList<Vector3>[] {NeonRingCircuit.Centerline,NeonRingCircuit.AccessLine,NeonSuzukaCircuit.Centerline,NeonSuzukaCircuit.AccessLine};
            Require(pins.Count==4,"Exactly four original reference IDs required");
            preview=EditorSceneManager.NewPreviewScene();root=new GameObject("TEMP actual minimap reference cache validation");SceneManager.MoveGameObjectToScene(root,preview);var map=root.AddComponent<NeonWorldMap>();
            var initialize=typeof(NeonWorldMap).GetMethod("InitializeMasterPlan",Hidden);var guard=typeof(NeonWorldMap).GetMethod("CullPlanReference",Hidden);var field=typeof(NeonWorldMap).GetField("planReferenceBounds",Hidden);
            Require(initialize!=null&&guard!=null&&field!=null,"Production initializer/cache/guard missing");initialize.Invoke(map,null);var cache=(IDictionary)field.GetValue(map);
            report.initializedBeforeRepaint=typeof(NeonWorldMap).GetField("plan",Hidden).GetValue(map)!=null&&cache.Count==4;Require(report.initializedBeforeRepaint,"Four reference bounds must exist during initialization, before any repaint");
            for(int source=0;source<4;source++)
            {
                var row=new Reference{id=Ids[source],points=actual[source].Count};report.references.Add(row);var pin=pins[source];Require(pin.id==Ids[source],"Native reference ID/order differs");Require(pin.points.Length==actual[source].Count,"Actual native array shape differs: "+pin.id);
                using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
                {
                    for(int p=0;p<pin.points.Length;p++)
                    {
                        var a=actual[source][p];var b=pin.points[p];foreach(int axis in new[]{0,1,2}){float x=a[axis],y=b[axis];Require(BitConverter.SingleToInt32Bits(x)==BitConverter.SingleToInt32Bits(y),pin.id+" native float bits differ at point"+p+" axis"+axis);writer.Write(x);row.floatBitComparisons++;report.nativeFloatBitComparisons++;}
                    }
                    row.xyzSha256=Hash(stream.ToArray());
                }
                row.nativeBitsEqual=true;Require(cache.Contains(actual[source]),"Actual surveyed object is not the initialized cache key: "+pin.id);var bounds=(Vector4)cache[actual[source]];
                float x0=actual[source][0].x,x1=x0,z0=actual[source][0].z,z1=z0;foreach(var p in actual[source]){x0=Mathf.Min(x0,p.x);x1=Mathf.Max(x1,p.x);z0=Mathf.Min(z0,p.z);z1=Mathf.Max(z1,p.z);}
                row.cachedRawExtremaEqual=Bits(bounds.x)==Bits(x0)&&Bits(bounds.y)==Bits(z0)&&Bits(bounds.z)==Bits(x1)&&Bits(bounds.w)==Bits(z1);Require(row.cachedRawExtremaEqual,"Cached raw source extrema differ");
                foreach(float width in new[]{0f,14f,38f,128f})for(int side=0;side<4;side++)for(int delta=-1;delta<=1;delta++)
                {
                    float half=width*.5f;bool positive=side==1||side==3;float edge=side==0?x0-half:side==1?x1+half:side==2?z0-half:z1+half;float at=delta==0?edge:Next(edge,delta>0);
                    Rect world=side<2?new Rect(at,z0-half-100,0,z1-z0+2*half+200):new Rect(x0-half-100,at,x1-x0+2*half+200,0);
                    bool culled=(bool)guard.Invoke(map,new object[]{actual[source],width,world});bool outside=positive?delta>0:delta<0;
                    Require(culled==outside,"Actual guard exact edge +/-1ULP result differs: "+pin.id+" side"+side+" delta"+delta+" width"+width);
                    if(culled)Require(!LegacyHasCandidate(actual[source],width,world),"Whole-source guard removed an actual legacy segment/join candidate");
                    row.guardCases++;report.borderCases++;
                }
                row.passed=true;
            }
            // Distinct arrays must use unchanged per-segment fallback, even
            // when their coordinates equal a known source or lie far outside.
            for(int n=0;n<100;n++)
            {
                IReadOnlyList<Vector3> unknown=n==0?(Vector3[])pins[0].points.Clone():new[]{new Vector3(1e6f+n,0,1e6f),new Vector3(1e6f+n+10,0,1e6f)};
                bool culled=(bool)guard.Invoke(map,new object[]{unknown,38f,new Rect(-200,-200,400,400)});Require(!culled&&!cache.Contains(unknown),"Unknown/mutable array was cached or culled");report.unknownArrayCases++;
            }
            report.unknownArraysUncached=cache.Count==4;Require(report.unknownArraysUncached,"Per-call key retention expanded the four-source cache");
            initialize.Invoke(map,null);report.initializationBounded=cache.Count==4;foreach(var line in actual)report.initializationBounded&=cache.Contains(line);Require(report.initializationBounded,"Reinitialization retained unrelated or stale cache entries");
            report.passed=report.references.Count==4&&report.unknownArraysUncached&&report.initializedBeforeRepaint&&report.initializationBounded;
        }
        catch(Exception e){report.failures.Add(e.ToString());}
        finally
        {
            if(root!=null)UnityEngine.Object.DestroyImmediate(root);if(preview.IsValid())EditorSceneManager.ClosePreviewScene(preview);string output=Output();Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"Actual-Minimap-Reference-Cull-Proof.json"),JsonUtility.ToJson(report,true));
        }
        Debug.Log("ACTUAL MINIMAP REFERENCE CULL "+(report.passed?"PASS":"FAIL")+" nativeBits="+report.nativeFloatBitComparisons+" borders="+report.borderCases+" unknown="+report.unknownArrayCases);return report;
    }
    static bool LegacyHasCandidate(IReadOnlyList<Vector3> points,float width,Rect world)
    {
        float half=width*.5f;for(int i=1;i<points.Count;i++){var a=points[i-1];var b=points[i];if(!(Mathf.Max(a.x,b.x)+half<world.xMin||Mathf.Min(a.x,b.x)-half>world.xMax||Mathf.Max(a.z,b.z)+half<world.yMin||Mathf.Min(a.z,b.z)-half>world.yMax))return true;}return false;
    }
    [Serializable] public sealed class PixelCase
    {public string name,baselineSha256,optimizedSha256,baselinePng,optimizedPng;public Vector2 center;public float heading,span;public bool large,identical;public int baselineNonzeroPixels,optimizedNonzeroPixels;}
    [Serializable] public sealed class PixelReport
    {
        public string utc,scope="Actual production DrawMasterPlan, real current native geometry/placed-building inputs and original map material settings, native GL triangles/pass into an owned RT. Baseline clears ONLY the new four-key cache; optimized invokes actual initializer. No substitute map renderer. GUI badges/frame/GPS overlay are unchanged and excluded. Pixel readbacks/images are not FPS measurements.";
        public bool passed,nativeReferencesPassed,whitePositiveControlPassed,windowsPerformanceMeasured=false;
        public string gpu,api,sceneFileSha256Before,sceneFileSha256After;public bool actualSceneOpenedAdditively,previousSceneStateRestored,sceneFileUnchanged;public int loadedScenesBefore,loadedScenesAfter;
        public int positiveControlNonzeroPixels;public List<PixelCase> cases=new List<PixelCase>();public List<string> failures=new List<string>();
    }
    public static void RunPixels(){try{var r=ExportPixels();if(Application.isBatchMode)EditorApplication.Exit(r.passed?0:1);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static PixelReport ExportPixels()
    {
        var report=new PixelReport{utc=DateTime.UtcNow.ToString("o")};GameObject root=null;Scene preview=default;Material material=null;ActualMapSceneContext context=null;bool force=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;string output=Output();Directory.CreateDirectory(output);
        try
        {
            var native=Export();report.nativeReferencesPassed=native.passed;Require(native.passed,"Actual current native reference arrays must pass before pixel comparison");Require(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null,"Real graphics device required; no -nographics");
            report.gpu=SystemInfo.graphicsDeviceName;report.api=SystemInfo.graphicsDeviceType.ToString();NeonExactRoadWorld.AuditForce=NeonExactPoiLayout.AuditForce=true;NeonExactRoadProfiles.PrepareAcceptedBake();NeonMapUrbanLayout.Prepare();
            context=new ActualMapSceneContext(report);context.Open();
            // Read the actual scene while its regular scene context is active.
            // NewPreviewScene switches the Editor preview context; the real
            // factory must run before entering that separate preview context.
            context.MakeActive();Require(NeonWorldMapGeometry.TryCreate(out var geometry,out string reason),"Actual native map geometry unavailable: "+reason);
            preview=EditorSceneManager.NewPreviewScene();root=new GameObject("TEMP actual GL master plan pixel comparison");SceneManager.MoveGameObjectToScene(root,preview);var map=root.AddComponent<NeonWorldMap>();
            typeof(NeonWorldMap).GetField("geometry",Hidden).SetValue(map,geometry);
            var sites=(List<NeonCityBuildings.BuildingSite>)typeof(NeonWorldMap).GetField("citySites",Hidden).GetValue(map);foreach(var b in NeonMapUrbanLayout.Shared.Buildings)if(b.Placed){var actual=NeonMapBuildingPhysicalEnvelope.For(b);sites.Add(new NeonCityBuildings.BuildingSite{center=actual.Center,width=actual.Size.x,depth=actual.Size.y,height=actual.Height,front=actual.Front,sourceId=b.Id});}
            var initialize=typeof(NeonWorldMap).GetMethod("InitializeMasterPlan",Hidden);var draw=typeof(NeonWorldMap).GetMethod("DrawMasterPlan",Hidden);var cache=(IDictionary)typeof(NeonWorldMap).GetField("planReferenceBounds",Hidden).GetValue(map);initialize.Invoke(map,null);typeof(NeonWorldMap).GetMethod("PrepareMapDrawIndices",Hidden).Invoke(map,null);
            var shader=Shader.Find("Universal Render Pipeline/Particles/Unlit");Require(shader!=null&&shader.isSupported,"Original production map shader unavailable");material=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
            // Exact settings from current NeonWorldMap.Start's map material.
            material.SetFloat("_Surface",1f);material.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);material.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);material.SetInt("_SrcBlendAlpha",(int)BlendMode.One);material.SetInt("_DstBlendAlpha",(int)BlendMode.OneMinusSrcAlpha);material.SetInt("_ZWrite",0);material.SetInt("_ZTest",(int)CompareFunction.Always);material.SetInt("_Cull",(int)CullMode.Off);material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");material.SetOverrideTag("RenderType","Transparent");material.renderQueue=(int)RenderQueue.Transparent;material.SetTexture("_BaseMap",Texture2D.whiteTexture);
            var control=CapturePixels(map,draw,material,new Vector2(0,600),320,false,0,true);report.positiveControlNonzeroPixels=Nonzero(control);report.whitePositiveControlPassed=report.positiveControlNonzeroPixels>50000;Require(report.whitePositiveControlPassed,"Native GL white positive control is empty; do not infer a passing all-black map comparison");
            var lines=new IReadOnlyList<Vector3>[] {NeonRingCircuit.Centerline,NeonRingCircuit.AccessLine,NeonSuzukaCircuit.Centerline,NeonSuzukaCircuit.AccessLine};var poses=new List<(string,Vector2)>{("City",new Vector2(0,600))};
            for(int i=0;i<lines.Length;i++)poses.Add(("Reference"+i,new Vector2(lines[i][lines[i].Count/2].x,lines[i][lines[i].Count/2].z)));
            foreach(var pose in poses)foreach(float heading in new[]{0f,37f,90f})Compare(pose.Item1+"-"+heading,pose.Item2,320,false,heading,true);
            foreach(int source in new[]{0,2})
            {
                var b=(Vector4)cache[lines[source]];Compare("WorldCullEdge"+source,new Vector2(b.z+19+320*1.5f*.75f,(b.y+b.w)*.5f),320,false,37,false);
            }
            Compare("Overview",new Vector2(3000,-1000),13000,true,0,true);Compare("CircuitOverview",new Vector2(5900,-3100),7000,true,0,true);
            report.passed=report.nativeReferencesPassed&&report.whitePositiveControlPassed&&report.cases.Count==19&&report.failures.Count==0;
            void Compare(string name,Vector2 center,float span,bool large,float heading,bool requireContent)
            {
                cache.Clear();var baseline=CapturePixels(map,draw,material,center,span,large,heading,false);initialize.Invoke(map,null);Require(cache.Count==4,"Actual optimized initializer must restore four keys");var optimized=CapturePixels(map,draw,material,center,span,large,heading,false);
                var row=new PixelCase{name=name,center=center,span=span,large=large,heading=heading,baselineSha256=Hash(baseline),optimizedSha256=Hash(optimized),baselineNonzeroPixels=Nonzero(baseline),optimizedNonzeroPixels=Nonzero(optimized)};row.identical=row.baselineSha256==row.optimizedSha256;report.cases.Add(row);
                row.baselinePng=Path.Combine(output,name+"-Baseline.png");row.optimizedPng=Path.Combine(output,name+"-Optimized.png");WritePng(baseline,large,row.baselinePng);WritePng(optimized,large,row.optimizedPng);Require(row.identical,"Actual native master-plan framebuffer pixels differ: "+name);if(requireContent)Require(row.baselineNonzeroPixels>100,"Visible native map positive case is empty: "+name);
            }
        }
        catch(Exception e){report.failures.Add(e.ToString());}
        finally
        {
            try{if(root!=null)UnityEngine.Object.DestroyImmediate(root);if(preview.IsValid())EditorSceneManager.ClosePreviewScene(preview);if(material!=null)UnityEngine.Object.DestroyImmediate(material);}
            finally
            {
                try{context?.Restore();}catch(Exception e){report.failures.Add("Actual scene context restoration: "+e);report.passed=false;}
                NeonExactRoadWorld.AuditForce=force;NeonExactPoiLayout.AuditForce=poi;
                if(context!=null)report.passed&=report.previousSceneStateRestored&&report.sceneFileUnchanged;
                File.WriteAllText(Path.Combine(output,"Actual-Minimap-Reference-Pixel-Proof.json"),JsonUtility.ToJson(report,true));
            }
        }
        Debug.Log("ACTUAL MINIMAP REFERENCE GPU PIXELS "+(report.passed?"PASS":"FAIL")+" pairs="+report.cases.Count+"; no FPS claim");return report;
    }
    // The factory's existing active-scene/real-streamer/real-floor guards remain
    // untouched. Open only the actual asset, additively and without saving.
    sealed class ActualMapSceneContext
    {
        const string Path="Assets/OpenWorld/NeonDistrictOpenWorld.unity";
        readonly PixelReport report;readonly Scene previousActive;
        readonly List<(ulong handle,string path,bool loaded)> previous=new List<(ulong,string,bool)>();
        Scene actual;bool opened,existedBefore;ulong originalHandle;
        public ActualMapSceneContext(PixelReport report)
        {
            this.report=report;previousActive=SceneManager.GetActiveScene();report.loadedScenesBefore=SceneManager.sceneCount;
            for(int i=0;i<SceneManager.sceneCount;i++){var s=SceneManager.GetSceneAt(i);previous.Add((s.handle.GetRawData(),s.path,s.isLoaded));}
            report.sceneFileSha256Before=HashFile(Path);
        }
        public void Open()
        {
            actual=SceneManager.GetSceneByPath(Path);existedBefore=actual.IsValid();originalHandle=existedBefore?actual.handle.GetRawData():0;
            if(!actual.IsValid()||!actual.isLoaded){actual=EditorSceneManager.OpenScene(Path,OpenSceneMode.Additive);opened=true;report.actualSceneOpenedAdditively=true;}
            MakeActive();
        }
        public void MakeActive()
        {
            Require(actual.IsValid()&&actual.isLoaded&&actual.path==Path,"Actual source scene could not be loaded additively");if(SceneManager.GetActiveScene().handle!=actual.handle)Require(SceneManager.SetActiveScene(actual),"Could not activate actual source scene");Require(SceneManager.GetActiveScene().path==Path,"Actual source scene must remain active for the unchanged geometry factory");
        }
        public void Restore()
        {
            try
            {
                if(previousActive.IsValid()&&previousActive.isLoaded&&SceneManager.GetActiveScene().handle!=previousActive.handle)Require(SceneManager.SetActiveScene(previousActive),"Could not restore previous active scene");
                if(opened&&actual.IsValid()&&actual.isLoaded)
                {
                    // Preserve a pre-existing unloaded hierarchy entry. Only
                    // a scene newly introduced by this context is removed.
                    bool remove=!existedBefore||actual.handle.GetRawData()!=originalHandle;
                    Require(EditorSceneManager.CloseScene(actual,remove),"Could not close/unload owned temporary source-scene context without save");
                }
            }
            finally
            {
                report.sceneFileSha256After=HashFile(Path);report.sceneFileUnchanged=report.sceneFileSha256Before==report.sceneFileSha256After;report.loadedScenesAfter=SceneManager.sceneCount;
                bool same=report.loadedScenesAfter==previous.Count;
                foreach(var before in previous)
                {
                    bool found=false;for(int i=0;i<SceneManager.sceneCount;i++){var current=SceneManager.GetSceneAt(i);if(current.handle.GetRawData()==before.handle){found=current.path==before.path&&current.isLoaded==before.loaded;break;}}same&=found;
                }
                same&=!previousActive.IsValid()||SceneManager.GetActiveScene().handle==previousActive.handle;report.previousSceneStateRestored=same;
                Require(report.sceneFileUnchanged,"Actual source scene FILE changed during read-only pixel validation");Require(same,"Previous active/loaded scene state was not exactly restored");
            }
        }
    }
    static byte[] CapturePixels(NeonWorldMap map,MethodInfo draw,Material material,Vector2 center,float span,bool large,float heading,bool control)
    {
        int width=large?1024:256,height=large?640:256;var rt=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);var texture=new Texture2D(width,height,TextureFormat.RGBA32,false,true);var previous=RenderTexture.active;bool matrix=false,begun=false;
        try
        {
            Graphics.SetRenderTarget(rt);RenderTexture.active=rt;GL.Clear(true,true,Color.clear);GL.PushMatrix();matrix=true;GL.LoadPixelMatrix(0,width,height,0);GL.modelview=Matrix4x4.identity;Require(material.SetPass(0),"Actual production map material pass unavailable");GL.Begin(GL.TRIANGLES);begun=true;
            if(control){GL.Color(Color.white);GL.Vertex3(0,0,0);GL.Vertex3(0,height,0);GL.Vertex3(width,height,0);GL.Vertex3(0,0,0);GL.Vertex3(width,height,0);GL.Vertex3(width,0,0);}
            else
            {
                typeof(NeonWorldMap).GetField("miniSin",Hidden).SetValue(map,Mathf.Sin(heading*Mathf.Deg2Rad));typeof(NeonWorldMap).GetField("miniCos",Hidden).SetValue(map,Mathf.Cos(heading*Mathf.Deg2Rad));var viewport=large?new Rect(20,20,width-40,height-40):new Rect(18,18,220,220);typeof(NeonWorldMap).GetField("miniClipRadius",Hidden).SetValue(map,viewport.width*.47f*Mathf.Cos(Mathf.PI/32));float radius=span*(large?Mathf.Max(1f,viewport.height/viewport.width):1.5f)*.75f;var world=Rect.MinMaxRect(center.x-radius,center.y-radius,center.x+radius,center.y+radius);draw.Invoke(map,new object[]{viewport,center,span,large,world});
            }
            GL.End();begun=false;GL.PopMatrix();matrix=false;GL.Flush();texture.ReadPixels(new Rect(0,0,width,height),0,0,false);texture.Apply(false,false);return texture.GetRawTextureData<byte>().ToArray();
        }
        finally
        {
            if(begun)GL.End();if(matrix)GL.PopMatrix();GL.Color(Color.white);Graphics.SetRenderTarget(previous);RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);UnityEngine.Object.DestroyImmediate(texture);
        }
    }
    static int Nonzero(byte[] rgba){int n=0;for(int i=0;i+3<rgba.Length;i+=4)if(rgba[i]!=0||rgba[i+1]!=0||rgba[i+2]!=0)n++;return n;}
    static void WritePng(byte[] rgba,bool large,string path)
    {
        var texture=new Texture2D(large?1024:256,large?640:256,TextureFormat.RGBA32,false,true);try{texture.LoadRawTextureData(rgba);texture.Apply(false,false);File.WriteAllBytes(path,texture.EncodeToPNG());}finally{UnityEngine.Object.DestroyImmediate(texture);}
    }
    static float Next(float value,bool up){if(value==0)return up?float.Epsilon:-float.Epsilon;int bits=Bits(value);bits+=(value>0)==up?1:-1;return BitConverter.Int32BitsToSingle(bits);}
    static int Bits(float value)=>BitConverter.SingleToInt32Bits(value);
    static List<Pin> ReadPins(string file)
    {
        var rows=new List<Pin>();using(var reader=new BinaryReader(File.OpenRead(file))){int count=reader.ReadInt32();Require(count==4,"Four immutable pin records required");for(int i=0;i<count;i++){int length=reader.ReadInt32();string id=System.Text.Encoding.UTF8.GetString(reader.ReadBytes(length));var points=new Vector3[reader.ReadInt32()];for(int p=0;p<points.Length;p++)points[p]=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());rows.Add(new Pin{id=id,points=points});}Require(reader.BaseStream.Position==reader.BaseStream.Length,"Unexpected trailing reference pin data");}return rows;
    }
    static string Input(){var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-neon-map-reference-pins");Require(at>=0&&at+1<args.Length&&Path.IsPathRooted(args[at+1]),"Explicit absolute -neon-map-reference-pins file required");return args[at+1];}
    static string Output(){var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-neon-upgrade-proof-output");if(at>=0&&at+1<args.Length){Require(Path.IsPathRooted(args[at+1]),"Absolute proof output expected");return args[at+1];}return "Projektmaterial/Strassenausbau/Stadtverbesserung20261112/Pruefungen";}
    static void Require(bool condition,string reason){if(!condition)throw new InvalidOperationException(reason);}
    static string HashFile(string file)=>Hash(File.ReadAllBytes(file));
    static string Hash(byte[] bytes){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
}
#endif

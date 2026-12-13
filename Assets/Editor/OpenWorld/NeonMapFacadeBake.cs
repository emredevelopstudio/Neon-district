#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Offline visual palette only. Original imported assets, native building poses,
// source LODs, collision geometry and the accepted external bank are read-only.
public static partial class NeonMapFacadeBake
{
    const string Root="Assets/Resources/NeonMapFacade";
    const string ReportFolder="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Fassaden-Nacht";
    static readonly string[] Labels={"NEON","CAFE","WERK","STUDIO","LOFTS","MARKT","HOTEL","NOVA"};
    static readonly string[] Keys={"BrickRed","BrickPale","StoneWarm","StoneCool","PlasterCream","PlasterSage","Granite","MetalDark","Bronze","GlassBlue","GlassSlate","GlassWarm","ShopGlass","Wood","SignDark"};
    [Serializable] public sealed class BindingProof {public string source,path,sourceSha256,role,finishKey,replacement;public int texturesChecked,propertiesChecked;}
    [Serializable] public sealed class SocketProof {public string buildingId,result;public Vector3 localCenter,worldCenter,normal;public float width,height,offset;public int supportingRays;}
    [Serializable] public sealed class Report
    {
        public string utc,mapSha256,buildingSha256,sourceBankSha256,policyHash;
        public bool sourceAssetsUnchanged,geometryAndLodsUnchanged,materialPropertyCopiesPass,shaderImportPass,reviewedForGeometryBinding;
        public bool windowsPerformanceMeasured=false,nightVisualAccepted=false;
        public int sourceMaterials,sharedReplacements,geometryFixtures,signCandidates,acceptedSigns,maxVisibleSigns=NeonMapFacadeSigns.MaximumVisible,signDrawCalls=1,additionalRealtimeLights=0,perBuildingMaterialClones=0;
        public string scope="Shared material replacements inside native building roots only. Existing PBR textures/normals and scalar properties retained after the exact existing runtime finish. World/UV anchored emission and restrained masonry variation; no object-origin seed. Native source poses, mesh/index/UV data, body colliders and all LOD renderer references preserved. Sparse signs use five actual coplanar opaque wall rays per socket and remain inside the existing footprint margin. Native shader compilation, pixel review and Windows performance are separate checks; this report does not certify FPS or visual parity.";
        public List<CompletionDetailProof> completionDetails=new List<CompletionDetailProof>();public string completionDetailLibrarySha256;
        public List<BindingProof> bindings=new List<BindingProof>();public List<SocketProof> sockets=new List<SocketProof>();public List<string> failures=new List<string>();
    }
    static readonly Dictionary<Material,string> sources=new Dictionary<Material,string>();
    static readonly Dictionary<string,string> sourceHashes=new Dictionary<string,string>(StringComparer.Ordinal);
    static Report report;
    [MenuItem("Neon/Map/Prepare shared facade and night bank")]
    public static void Run(){try{var r=Bake();if(Application.isBatchMode)EditorApplication.Exit(r.reviewedForGeometryBinding?0:1);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static Report Bake()
    {
        if(Application.isPlaying)throw new InvalidOperationException("Facade bank production is an offline Editor step");
        bool force=NeonExactRoadWorld.AuditForce,bypass=NeonMapFacadeTreatment.AuditBypass;
        report=new Report{utc=DateTime.UtcNow.ToString("o")};sources.Clear();sourceHashes.Clear();Directory.CreateDirectory(ReportFolder);Directory.CreateDirectory(Root+"/Materials");
        try
        {
            NeonExactRoadWorld.AuditForce=true;NeonMapFacadeTreatment.AuditBypass=true;NeonExactRoadProfiles.PrepareAcceptedBake();NeonMapUrbanLayout.Prepare();
            PrepareCompletionDetailSources();
            var layout=NeonMapUrbanLayout.Shared;var original=NeonMapExternalBuildingBank.Load();
            report.mapSha256=layout.MapSha256;report.buildingSha256=layout.BuildingSha256;report.sourceBankSha256=original.BakeHash;
            Pin("Assets/Resources/NeonMap/MasterPlan.txt");Pin(AssetDatabase.GetAssetPath(original));
            foreach(var entry in original.Entries)
            {
                Pin(AssetDatabase.GetAssetPath(entry.Prefab));
                foreach(var renderer in entry.Prefab.GetComponentsInChildren<Renderer>(true))foreach(var material in renderer.sharedMaterials)Consider(material,null);
            }
            foreach(string key in Keys)
            {
                Consider(Resources.Load<Material>("NeonCity50/"+key),key);
                if(key.StartsWith("Glass",StringComparison.Ordinal)||key=="ShopGlass")Consider(Resources.Load<Material>("NeonCity50/"+key+"Lit"),key);
                Consider(Resources.Load<Material>("NeonCity40/"+key),null);
            }
            Pin("Assets/Scripts/OpenWorld/NeonCity50Materials.cs");Pin("Assets/Shaders/NeonCity50Interior.shader");Pin("Assets/Resources/NeonCity50/FacadeWindows.shader");
            Shader pbr=ShaderAt("MapFacadePbr"),rooms=ShaderAt("MapFacadeInterior"),distant=ShaderAt("MapFacadeDistantWindows"),signShader=ShaderAt("MapFacadeSigns");
            var bindings=new List<NeonMapFacadeBank.MaterialBinding>();var ordered=new List<Material>(sources.Keys);ordered.Sort((a,b)=>StringComparer.Ordinal.Compare(AssetDatabase.GetAssetPath(a),AssetDatabase.GetAssetPath(b)));
            foreach(var source in ordered)
            {
                string key=sources[source],path=AssetDatabase.GetAssetPath(source);bool interior=source.shader.name=="NeonDistrict/City50Interior",room=interior||source.name.IndexOf("FakeInterior",StringComparison.OrdinalIgnoreCase)>=0||IsWindowKey(key)||source.name.StartsWith("Glass",StringComparison.Ordinal)||source.name=="ShopGlass";
                var effective=new Material(source);Material replacement=null;
                try
                {
                    // The production getter applies precisely this finish in PlayMode.
                    // Apply it to an offline TEMP copy, never to the original asset.
                    if(!string.IsNullOrEmpty(key))typeof(NeonCity50Materials).GetMethod("ApplyFinish",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{key,effective});
                    replacement=new Material(effective){name="Native facade shared / "+source.name,shader=interior?rooms:pbr,enableInstancing=source.enableInstancing};
                    if(room&&!interior)replacement.EnableKeyword("_NEON_FACADE_ROOM");else replacement.DisableKeyword("_NEON_FACADE_ROOM");
                    var proof=new BindingProof{source=source.name,path=path,sourceSha256=sourceHashes[path],role=interior?"box-projected original room atlas":room?"original opaque room texture":"original opaque PBR",finishKey=key??""};
                    ApplyCompletionDetail(source,key,room,replacement);
                    CheckCopiedProperties(effective,replacement,proof);string asset=Root+"/Materials/"+HashText(path).Substring(0,16)+".mat";replacement=Save(replacement,asset);proof.replacement=asset;
                    report.bindings.Add(proof);bindings.Add(new NeonMapFacadeBank.MaterialBinding{source=source,replacement=replacement,sourceAsset=path,sourceHash=sourceHashes[path],role=proof.role,finishKey=key??""});
                }
                finally{UnityEngine.Object.DestroyImmediate(effective);}
            }
            var far=Save(new Material(distant){name="Native shared distant pane variation"},Root+"/DistantWindows.mat");
            var atlas=BuildGlyphAtlas();var signMaterial=new Material(signShader){name="Native shared restrained neon labels",enableInstancing=true};signMaterial.SetTexture("_BaseMap",atlas);signMaterial=Save(signMaterial,Root+"/Signs.mat");
            var signMesh=Save(SignQuad(),Root+"/Signs.asset");
            var bank=ScriptableObject.CreateInstance<NeonMapFacadeBank>();bank.bindings=bindings.ToArray();bank.distantWindowMaterial=far;bank.signMaterial=signMaterial;bank.signMesh=signMesh;bank.mapSha256=layout.MapSha256;bank.buildingSha256=layout.BuildingSha256;bank.sourceBankSha256=original.BakeHash;
            bank.signs=BuildSigns(layout,original);report.sourceMaterials=sources.Count;report.sharedReplacements=bindings.Count;
            report.geometryAndLodsUnchanged=CheckGeometryFixtures(layout,original,bank);
            report.sourceAssetsUnchanged=true;foreach(var pin in sourceHashes)if(HashAsset(pin.Key)!=pin.Value){report.sourceAssetsUnchanged=false;report.failures.Add("Original source asset/dependency changed: "+pin.Key);}
            AssetDatabase.SaveAssets();
            var digest=new StringBuilder("NativeFacadeNight-v2-boundedNearPhotographs-sourcePropertiesPreserved").Append(report.completionDetailLibrarySha256).Append('|').Append(bank.mapSha256).Append('|').Append(bank.buildingSha256).Append('|').Append(bank.sourceBankSha256);
            foreach(var binding in bindings)digest.Append('|').Append(binding.sourceAsset).Append('|').Append(binding.sourceHash).Append('|').Append(AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(binding.replacement)));
            foreach(var file in Directory.GetFiles(Root,"*.*",SearchOption.AllDirectories)){if(file.EndsWith(".shader",StringComparison.Ordinal)||file.EndsWith(".hlsl",StringComparison.Ordinal))digest.Append('|').Append(file.Replace('\\','/')).Append('|').Append(HashFile(file));}
            digest.Append("|glyphMesh|").Append(AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(signMesh)));
            foreach(var sign in bank.signs)digest.Append('|').Append(sign.id).Append('|').Append(JsonUtility.ToJson(sign));
            report.policyHash=bank.policyHash=HashText(digest.ToString());report.materialPropertyCopiesPass=report.failures.Count==0;report.shaderImportPass=true;
            foreach(var shader in new[]{pbr,rooms,distant,signShader})foreach(var message in ShaderUtil.GetShaderMessages(shader))if(message.severity==UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error){report.failures.Add(shader.name+": "+message.message);report.shaderImportPass=false;}
            report.reviewedForGeometryBinding=report.sourceAssetsUnchanged&&report.geometryAndLodsUnchanged&&report.materialPropertyCopiesPass&&report.shaderImportPass&&report.acceptedSigns>0&&report.failures.Count==0;
            bank.reviewed=report.reviewedForGeometryBinding;Save(bank,Root+"/Treatment.asset");AssetDatabase.SaveAssets();
        }
        finally
        {
            NeonMapFacadeTreatment.AuditBypass=bypass;NeonExactRoadWorld.AuditForce=force;
            File.WriteAllText(ReportFolder+"/Fassadenbank-Pruefung.json",JsonUtility.ToJson(report,true));
        }
        Debug.Log("NATIVE FACADE bank reviewed="+report.reviewedForGeometryBinding+" shared="+report.sharedReplacements+" signs="+report.acceptedSigns+" source assets/geometry="+report.sourceAssetsUnchanged+"/"+report.geometryAndLodsUnchanged+"; night image and Windows performance pending");return report;
    }
    static bool IsWindowKey(string key)=>key=="GlassBlue"||key=="GlassSlate"||key=="GlassWarm"||key=="ShopGlass";
    static void Consider(Material material,string finish)
    {
        if(material==null||material.shader==null||material.renderQueue>=2450||material.HasProperty("_Surface")&&material.GetFloat("_Surface")>.5f)return;
        string shader=material.shader.name;if(shader!="Universal Render Pipeline/Lit"&&shader!="NeonDistrict/City50Interior")return;
        if(!sources.ContainsKey(material))sources.Add(material,finish);else if(finish!=null)sources[material]=finish;
        Pin(AssetDatabase.GetAssetPath(material));
    }
    static Shader ShaderAt(string name){var s=AssetDatabase.LoadAssetAtPath<Shader>(Root+"/"+name+".shader");if(s==null)throw new InvalidOperationException("Import own shader before baking: "+name);return s;}
    static T Save<T>(T value,string path)where T:UnityEngine.Object
    {var old=AssetDatabase.LoadAssetAtPath<T>(path);if(old==null){AssetDatabase.CreateAsset(value,path);return value;}EditorUtility.CopySerialized(value,old);EditorUtility.SetDirty(old);UnityEngine.Object.DestroyImmediate(value);return old;}
    static void CheckCopiedProperties(Material a,Material b,BindingProof proof)
    {
        for(int i=0;i<a.shader.GetPropertyCount();i++)
        {
            string name=a.shader.GetPropertyName(i);if(!b.HasProperty(name)){report.failures.Add(a.name+": missing original property "+name);continue;}proof.propertiesChecked++;
            switch(a.shader.GetPropertyType(i))
            {
                case ShaderPropertyType.Texture:
                    proof.texturesChecked++;if(a.GetTexture(name)!=b.GetTexture(name)||a.GetTextureScale(name)!=b.GetTextureScale(name)||a.GetTextureOffset(name)!=b.GetTextureOffset(name))report.failures.Add(a.name+": texture/UV changed "+name);break;
                case ShaderPropertyType.Color:if(a.GetColor(name)!=b.GetColor(name))report.failures.Add(a.name+": color changed "+name);break;
                case ShaderPropertyType.Vector:if(a.GetVector(name)!=b.GetVector(name))report.failures.Add(a.name+": vector changed "+name);break;
                default:if(a.GetFloat(name)!=b.GetFloat(name))report.failures.Add(a.name+": scalar changed "+name);break;
            }
        }
        if(a.renderQueue!=b.renderQueue||a.doubleSidedGI!=b.doubleSidedGI||a.globalIlluminationFlags!=b.globalIlluminationFlags)report.failures.Add(a.name+": original material render state changed");
    }
    static void Pin(string path){if(string.IsNullOrEmpty(path))throw new InvalidOperationException("Persistent source required");if(!sourceHashes.ContainsKey(path))sourceHashes.Add(path,HashAsset(path));}
    static string HashAsset(string path)
    {
        // Primary downloaded sources in Tools are ordinary verified files,
        // not imported Unity assets. Only genuine asset paths have a native
        // dependency hash; their existing digest contract remains identical.
        bool asset=path.StartsWith("Assets/",StringComparison.Ordinal)||path.StartsWith("Packages/",StringComparison.Ordinal);
        return HashText(HashFile(path)+"|"+(asset?AssetDatabase.GetAssetDependencyHash(path).ToString():"file-only-v1"));
    }
    static string HashFile(string path){using(var sha=SHA256.Create())return Hex(sha.ComputeHash(File.ReadAllBytes(path)));}
    static string HashText(string text){using(var sha=SHA256.Create())return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(text)));}
    static string Hex(byte[] bytes)=>BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
    static Mesh SignQuad()
    {
        var m=new Mesh{name="Native facade label quad / four vertices"};m.vertices=new[]{new Vector3(-.5f,-.5f,0),new Vector3(.5f,-.5f,0),new Vector3(.5f,.5f,0),new Vector3(-.5f,.5f,0)};m.normals=new[]{Vector3.forward,Vector3.forward,Vector3.forward,Vector3.forward};m.uv=new[]{Vector2.right,Vector2.zero,Vector2.up,Vector2.one};m.triangles=new[]{0,1,2,0,2,3};m.RecalculateBounds();return m;
    }
    static Texture2D BuildGlyphAtlas()
    {
        // Original five-by-seven pixel letterforms; no external font/download.
        var letters=new Dictionary<char,string>{
            ['A']="01110100011000111111100011000110001",['C']="01111100001000010000100001000001111",['D']="11110100011000110001100011000111110",['E']="11111100001000011110100001000011111",['F']="11111100001000011110100001000010000",['H']="10001100011000111111100011000110001",['I']="11111001000010000100001000010011111",['K']="10001100101010011000101001001010001",['L']="10000100001000010000100001000011111",['M']="10001110111010110101100011000110001",['N']="10001110011010110011100011000110001",['O']="01110100011000110001100011000101110",['R']="11110100011000111110101001001010001",['S']="01111100001000001110000010000111110",['T']="11111001000010000100001000010000100",['U']="10001100011000110001100011000101110",['V']="10001100011000110001100010101000100",['W']="10001100011000110101101011010101010"};
        var texture=new Texture2D(256,256,TextureFormat.RGBA32,true,true){name="Original NEON CAFE WERK STUDIO LOFTS MARKT HOTEL NOVA glyphs",filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp};var pixels=new Color32[256*256];for(int i=0;i<pixels.Length;i++)pixels[i]=new Color32(0,0,0,255);
        for(int label=0;label<Labels.Length;label++)
        {
            string text=Labels[label];int start=(256-(text.Length*6-1)*3)/2;
            for(int c=0;c<text.Length;c++)for(int y=0;y<7;y++)for(int x=0;x<5;x++)if(letters[text[c]][y*5+x]=='1')for(int dy=0;dy<3;dy++)for(int dx=0;dx<3;dx++)pixels[(label*32+5+(6-y)*3+dy)*256+start+c*18+x*3+dx]=new Color32(255,255,255,255);
        }
        texture.SetPixels32(pixels);texture.Apply(true,false);return Save(texture,Root+"/OriginalGlyphs.asset");
    }
    sealed class Face{public Vector3 a,b,c,normal;public bool wall;}
    static NeonMapFacadeBank.Sign[] BuildSigns(NeonMapUrbanLayout layout,NeonMapExternalBuildingBank original)
    {
        var entries=new Dictionary<string,NeonMapExternalBuildingBank.Entry>();foreach(var e in original.Entries)entries.Add(e.Id,e);
        var selected=new List<NeonMapUrbanLayout.Building>();foreach(var b in layout.Buildings)if(b.Placed&&NeonMapBuildingPhysicalEnvelope.For(b).Size.x>=7&&NeonMapBuildingPhysicalEnvelope.For(b).Height>=5&&b.FootprintMargin>=.3f)selected.Add(b);
        selected.Sort((a,b)=>Stable(a.Id).CompareTo(Stable(b.Id)));var signs=new List<NeonMapFacadeBank.Sign>();var cells=new Dictionary<Vector2Int,int>();
        foreach(var b in selected)
        {
            var physical=NeonMapBuildingPhysicalEnvelope.For(b);var localCenter=(physical.Min+physical.Max)*.5f;
            var cell=new Vector2Int(b.ChunkX,b.ChunkZ);cells.TryGetValue(cell,out int accepted);if(accepted>=4)continue;
            if(report.signCandidates>=128||signs.Count>=72)break;report.signCandidates++;
            GameObject preview=BuildPreview(b,entries);try
            {
                var faces=WallFaces(preview);Vector3 center=default;bool fit=false;float width=Mathf.Min(2.8f,physical.Size.x*.38f),height=.42f;
                foreach(float y in new[]{3.3f,4.1f,2.65f}){foreach(float x in new[]{localCenter.x,localCenter.x-physical.Size.x*.22f,localCenter.x+physical.Size.x*.22f})if(TrySocket(faces,x,y,width,height,physical.Shared?physical.Max.z*2:physical.Size.y,out center)){fit=true;break;}if(fit)break;}
                if(!fit){report.sockets.Add(new SocketProof{buildingId=b.Id,result="no five-ray coplanar opaque front wall socket; no sign placed"});continue;}
                var rotation=Quaternion.Euler(0,b.Yaw,0);float ground=Ground(b);Vector3 world=new Vector3(b.Center.x,ground,b.Center.y)+rotation*(center+Vector3.forward*.035f);
                // Every sign vertex remains inside the already road-reviewed
                // original oriented footprint plus its existing safety margin.
                if(center.x-width*.5f<physical.Min.x-b.FootprintMargin+.1f||center.x+width*.5f>physical.Max.x+b.FootprintMargin-.1f||center.z+.035f>physical.Max.z+b.FootprintMargin-.1f){report.sockets.Add(new SocketProof{buildingId=b.Id,result="original footprint margin rejected"});continue;}
                int label=(int)(Stable(b.Id)%8);if(b.SourceStyle.kind==NeonCityBuildings.BuildingKind.Workshop||b.SourceStyle.kind==NeonCityBuildings.BuildingKind.Warehouse)label=2;
                signs.Add(new NeonMapFacadeBank.Sign{id=b.Id+"/facade-label",buildingId=b.Id,center=world,matrix=Matrix4x4.TRS(world,rotation,new Vector3(width,height,1)),chunkX=b.ChunkX,chunkZ=b.ChunkZ,label=label,radius=Mathf.Sqrt(width*width+height*height)*.5f+.04f});cells[cell]=accepted+1;
                report.sockets.Add(new SocketProof{buildingId=b.Id,result="five actual coplanar opaque wall triangles; source footprint margin retained",localCenter=center,worldCenter=world,normal=rotation*Vector3.forward,width=width,height=height,offset=.035f,supportingRays=5});
            }
            finally{UnityEngine.Object.DestroyImmediate(preview);}
        }
        report.acceptedSigns=signs.Count;return signs.ToArray();
    }
    static float Ground(NeonMapUrbanLayout.Building b)
    {
        return NeonMapBuildingPhysicalEnvelope.Ground(b,out _);
    }
    static GameObject BuildPreview(NeonMapUrbanLayout.Building b,Dictionary<string,NeonMapExternalBuildingBank.Entry> entries)
    {
        if(NeonMapBuildingVariants.TryGet(b,out var replacement,out var assignment))
        {var actual=UnityEngine.Object.Instantiate(replacement.Prefab);actual.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);actual.transform.localScale=Vector3.one*assignment.Scale;return actual;}
        if(b.ExternalModel){var clone=UnityEngine.Object.Instantiate(entries[b.SourceAssetId].Prefab);clone.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);clone.transform.localScale=Vector3.one*b.UniformScale;return clone;}
        var root=new GameObject("TEMP original native facade source "+b.Id);var local=b.SourceStyle;local.center=Vector2.zero;local.width=b.Size.x;local.depth=b.Size.y;local.height=b.Height;local.front=Vector2.up;local.districtFrontage=false;NeonCity40Architecture.BuildMapSite(root.transform,local,0,b.PaletteSeed);return root;
    }
    static List<Face> WallFaces(GameObject preview)
    {
        var near=new HashSet<Renderer>();var lodMembers=new HashSet<Renderer>();foreach(var lod in preview.GetComponentsInChildren<LODGroup>(true)){var levels=lod.GetLODs();if(levels.Length>0)foreach(var r in levels[0].renderers)near.Add(r);foreach(var level in levels)foreach(var r in level.renderers)lodMembers.Add(r);}
        var faces=new List<Face>();foreach(var filter in preview.GetComponentsInChildren<MeshFilter>(true))
        {
            var renderer=filter.GetComponent<Renderer>();var mesh=filter.sharedMesh;if(renderer==null||mesh==null||lodMembers.Contains(renderer)&&!near.Contains(renderer))continue;
            var materials=renderer.sharedMaterials;var vertices=mesh.vertices;var matrix=preview.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
            // The external root scale belongs to the actual source instance.
            if(preview.transform.localScale!=Vector3.one)matrix=Matrix4x4.Scale(preview.transform.localScale)*matrix;
            for(int sub=0;sub<mesh.subMeshCount;sub++)
            {
                if(sub>=materials.Length||materials[sub]==null)continue;var material=materials[sub];bool opaque=material.renderQueue<2450&&material.name.IndexOf("Glass",StringComparison.OrdinalIgnoreCase)<0&&material.name.IndexOf("Interior",StringComparison.OrdinalIgnoreCase)<0;
                var indices=mesh.GetIndices(sub);for(int i=0;i+2<indices.Length;i+=3){var a=matrix.MultiplyPoint3x4(vertices[indices[i]]);var b=matrix.MultiplyPoint3x4(vertices[indices[i+1]]);var c=matrix.MultiplyPoint3x4(vertices[indices[i+2]]);var normal=Vector3.Cross(b-a,c-a).normalized;faces.Add(new Face{a=a,b=b,c=c,normal=normal,wall=opaque&&normal.z>.96f&&Mathf.Abs(normal.y)<.08f});}
            }
        }
        return faces;
    }
    static bool TrySocket(List<Face> faces,float x,float y,float width,float height,float depth,out Vector3 center)
    {
        center=default;var samples=new[]{new Vector2(x,y),new Vector2(x-width*.5f,y-height*.5f),new Vector2(x+width*.5f,y-height*.5f),new Vector2(x+width*.5f,y+height*.5f),new Vector2(x-width*.5f,y+height*.5f)};float plane=0;
        for(int i=0;i<samples.Length;i++){var origin=new Vector3(samples[i].x,samples[i].y,depth*.5f+3);float closest=float.PositiveInfinity;Face visible=null;foreach(var face in faces)if(RayTriangle(origin,Vector3.back,face,out float d)&&d<closest){closest=d;visible=face;}if(visible==null||!visible.wall)return false;float z=origin.z-closest;if(i==0)plane=z;else if(Mathf.Abs(z-plane)>.005f)return false;}
        center=new Vector3(x,y,plane);return true;
    }
    static bool RayTriangle(Vector3 origin,Vector3 direction,Face f,out float d)
    {
        d=0;var e1=f.b-f.a;var e2=f.c-f.a;var p=Vector3.Cross(direction,e2);double determinant=Vector3.Dot(e1,p);if(Math.Abs(determinant)<1e-9)return false;double inv=1/determinant;var t=origin-f.a;double u=Vector3.Dot(t,p)*inv;if(u<-.000001||u>1.000001)return false;var q=Vector3.Cross(t,e1);double v=Vector3.Dot(direction,q)*inv;if(v<-.000001||u+v>1.000001)return false;double hit=Vector3.Dot(e2,q)*inv;if(hit<0)return false;d=(float)hit;return true;
    }
    static uint Stable(string text){unchecked{uint h=2166136261;foreach(char c in text){h^=c;h*=16777619;}return h;}}
    static bool CheckGeometryFixtures(NeonMapUrbanLayout layout,NeonMapExternalBuildingBank original,NeonMapFacadeBank bank)
    {
        var entries=new Dictionary<string,NeonMapExternalBuildingBank.Entry>();foreach(var e in original.Entries)entries.Add(e.Id,e);var tested=new HashSet<string>();bool ok=true;
        foreach(var b in layout.Buildings)
        {
            if(!b.Placed)continue;string key=b.ExternalModel?b.SourceAssetId:b.DistrictProfile+"/"+b.SourceStyle.kind+"/"+(b.PaletteSeed&1);if(!tested.Add(key))continue;var root=BuildPreview(b,entries);
            try
            {
                string before=GeometryFingerprint(root);var references=GeometryReferences(root);NeonMapFacadeTreatment.AuditApply(root.transform,bank);
                string after=GeometryFingerprint(root);var current=GeometryReferences(root);bool same=references.Count==current.Count;for(int i=0;same&&i<references.Count;i++)same=ReferenceEquals(references[i],current[i]);report.geometryFixtures++;if(before!=after||!same){ok=false;report.failures.Add("Material substitution altered real geometry/transform/LOD/collider: "+key);}
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
        return ok&&report.geometryFixtures>=original.Entries.Length;
    }
    // Hash actual transformed vertices, index/UV data, source transforms,
    // collider shape and LOD renderer paths. Materials deliberately excluded.
    static string GeometryFingerprint(GameObject root)
    {
        var text=new StringBuilder();foreach(var t in root.GetComponentsInChildren<Transform>(true))text.Append('|').Append(Path(t,root.transform)).Append(JsonUtility.ToJson(new PoseRecord{p=t.localPosition,r=t.localRotation,s=t.localScale}));
        foreach(var f in root.GetComponentsInChildren<MeshFilter>(true))
        {
            text.Append(Path(f.transform,root.transform));var m=f.sharedMesh;if(m==null)continue;foreach(var v in m.vertices)text.Append(v.x.ToString("R",CultureInfo.InvariantCulture)).Append(',').Append(v.y.ToString("R",CultureInfo.InvariantCulture)).Append(',').Append(v.z.ToString("R",CultureInfo.InvariantCulture)).Append(';');foreach(var n in m.normals)text.Append(JsonUtility.ToJson(new VectorRecord{v=n}));foreach(var tangent in m.tangents)text.Append(tangent.ToString("R"));for(int sub=0;sub<m.subMeshCount;sub++){text.Append(m.GetTopology(sub));foreach(int i in m.GetIndices(sub))text.Append(i).Append(',');}var channel=new List<Vector4>();for(int ch=0;ch<8;ch++){m.GetUVs(ch,channel);foreach(var uv in channel)text.Append(uv.ToString("R"));}foreach(var color in m.colors32)text.Append(color.r).Append(',').Append(color.g).Append(',').Append(color.b).Append(',').Append(color.a).Append(';');text.Append(JsonUtility.ToJson(new BoxRecord{center=m.bounds.center,size=m.bounds.size}));
        }
        foreach(var c in root.GetComponentsInChildren<Collider>(true)){text.Append(Path(c.transform,root.transform)).Append(c.GetType().FullName).Append(c.enabled).Append(c.isTrigger);if(c is BoxCollider box)text.Append(JsonUtility.ToJson(new BoxRecord{center=box.center,size=box.size}));else throw new InvalidOperationException("Unreviewed source collider type "+c.GetType().Name);}
        foreach(var g in root.GetComponentsInChildren<LODGroup>(true)){text.Append(g.enabled).Append(g.size.ToString("R",CultureInfo.InvariantCulture)).Append(g.fadeMode);foreach(var l in g.GetLODs()){text.Append(l.screenRelativeTransitionHeight.ToString("R",CultureInfo.InvariantCulture)).Append(l.fadeTransitionWidth.ToString("R",CultureInfo.InvariantCulture));foreach(var r in l.renderers)text.Append(Path(r.transform,root.transform));}}
        return HashText(text.ToString());
    }
    [Serializable]sealed class PoseRecord{public Vector3 p,s;public Quaternion r;}
    [Serializable]sealed class VectorRecord{public Vector3 v;}
    [Serializable]sealed class BoxRecord{public Vector3 center,size;}
    static string Path(Transform t,Transform root){string p=t.name;while(t!=root&&t.parent!=null){t=t.parent;p=t.name+"/"+p;}return p;}
    static List<UnityEngine.Object> GeometryReferences(GameObject root)
    {
        var objects=new List<UnityEngine.Object>();foreach(var t in root.GetComponentsInChildren<Transform>(true))objects.Add(t);foreach(var f in root.GetComponentsInChildren<MeshFilter>(true)){objects.Add(f);objects.Add(f.sharedMesh);}foreach(var c in root.GetComponentsInChildren<Collider>(true))objects.Add(c);foreach(var g in root.GetComponentsInChildren<LODGroup>(true)){objects.Add(g);foreach(var lod in g.GetLODs())foreach(var r in lod.renderers)objects.Add(r);}return objects;
    }
}
#endif

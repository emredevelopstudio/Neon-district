#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class NeonMatureTreeBake
{
    public const string Source="Assets/Art/NeonMatureTrees20261113";
    const string Folder="Assets/Resources/NeonMatureTrees";
    const string BankPath=Folder+"/Bank.asset";
    [Serializable] public sealed class Model
    {
        public string id,label,author,source,license,path,originalSourceSha256,nearSha256,middleSha256,colliderSha256,nearDataSha256,middleDataSha256,colliderDataSha256;
        public string[] materialNames;
        public bool eligibleForParkCandidate;
        public int nearTriangles,middleTriangles,colliderTriangles;
        public float height,radius;
        public string farSha256,farDataSha256,farOriginalSourceSha256,farMode;public int farTriangles;public float farStartMetres=90,actualNearRadius;public Projection[] projections;
        public int renderUv,leafMaterial,leafImage;public string alphaSha256;public CpuView[] cpuViews;
    }
    [Serializable] public sealed class Projection{public int view;public Vector4 rect;public Vector3 offset;public string albedoFile,normalFile,albedoSha256,normalSha256;}
    [Serializable] public sealed class CpuView{public string path,sha256,sourceGlbSha256;public int view;public string lod;}
    [Serializable] public sealed class Models{public int format;public Model[] models;}
    [Serializable] public sealed class Pin{public string path,sha256;}
    [Serializable] public sealed class Pins{public int format=1;public Pin[] files;}
    [Serializable] public sealed class Review
    {
        public bool nativeFixturePassed,sourceViewsReviewed,sourceAlphaCoveragePassed,farGpuProjectionPassed,windowsPassed;
        public string geometrySha256,sourceInputsSha256,basePoseSha256,windowsBuildSha256,fixtureProducer;
        public string[] screenshotPaths,screenshotSha256;
    }
    [Serializable] public sealed class Proof
    {
        public string utc,scope,geometrySha256,sourceInputsSha256,basePoseSha256,forestPoseSha256;
        public int originalPlacements,overrides,forestTrees,asphaltFaces,sidewalkFaces;
        public bool sourceAttributesVerified,oldPlacementArrayUnchanged,approvedForRuntime;
    }
    public static string[] CurrentFiles()
    {
        var paths=new HashSet<string>(StringComparer.Ordinal);
        foreach(var root in new[]{Source,"Assets/Scripts/OpenWorld","Assets/Editor/OpenWorld"})
            foreach(var p in Directory.GetFiles(root,"*",SearchOption.AllDirectories))
                if((root==Source&&!p.Contains(".asset")&&Path.GetFileName(p)!="Native-Candidate-Proof.json")||Path.GetFileName(p).StartsWith("NeonMature",StringComparison.Ordinal)||Path.GetFileName(p).StartsWith("NeonMapNaturalAssets.",StringComparison.Ordinal)||Path.GetFileName(p).StartsWith("NeonMapGreenWindowsQa.",StringComparison.Ordinal)||Path.GetFileName(p).StartsWith("NeonCityQa",StringComparison.Ordinal)||Path.GetFileName(p).StartsWith("NeonWorldShaderWarmup.NativeMap.",StringComparison.Ordinal))paths.Add(p.Replace('\\','/'));
        var original=Resources.Load<NeonMapNaturalAssetBank>(NeonMapNaturalAssetBank.Resource);
        if(original==null)throw new InvalidOperationException("Publish final Nature bank before separate mature bank");
        foreach(var p in AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(original),true))if(File.Exists(p)){paths.Add(p);if(File.Exists(p+".meta"))paths.Add(p+".meta");}
        foreach(var p in new[]{"Assets/Resources/NeonMapNaturalAssets/SourceInputs.json","Packages/manifest.json","Packages/packages-lock.json"})if(File.Exists(p))paths.Add(p);
        return paths.OrderBy(p=>p,StringComparer.Ordinal).ToArray();
    }
    static string Hash(string path)=>NeonMatureTreeBank.Hash(File.ReadAllBytes(path));
    static void AssertHash(string path,string expected)
    {if(string.IsNullOrEmpty(expected)||Hash(path)!=expected)throw new InvalidOperationException("Mature exact source pin changed: "+path);}
    static string Inputs()
    {return JsonUtility.ToJson(new Pins{files=CurrentFiles().Select(p=>new Pin{path=p,sha256=Hash(p)}).ToArray()},true)+"\n";}
    public static string CurrentInputsSha256()=>NeonMatureTreeBank.Hash(Encoding.UTF8.GetBytes(Inputs()));
    public static void Run(){try{Bake();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    [MenuItem("Neon/Mature trees/Bake separate park candidate after Nature")]
    public static void Bake()
    {
        if(Application.isPlaying)throw new InvalidOperationException("Offline mature candidate bake required");
        var original=Resources.Load<NeonMapNaturalAssetBank>(NeonMapNaturalAssetBank.Resource);
        if(original==null||!original.geometryReviewed||original.geometrySha256!=NeonMapNaturalAssetValidation.GeometryHash(original))throw new InvalidOperationException("Actual final reviewed Nature geometry required in its original cold context; currentPipeline="+(RenderPipelineManager.currentPipeline?.GetType().FullName??"null")+" globalRenderPipeline="+Shader.globalRenderPipeline+". Invoke a cold batch before mature URP initialization; never skip/rebind the original Nature hash guard.");
        if(RenderPipelineManager.currentPipeline!=null||!string.IsNullOrEmpty(Shader.globalRenderPipeline))throw new InvalidOperationException("Mature bake requires original Nature validation in its cold producer context before its owned URP initialization; use a fresh cold batch.");
        InitializeMaturePipelineContext();
        string poses=NeonMatureTreeBank.PoseHash(original.placements),oldFile=AssetDatabase.GetAssetPath(original),oldHash=Hash(oldFile);
        var rows=JsonUtility.FromJson<Models>(File.ReadAllText(Source+"/ModelSources.json"));if(rows.format!=1||rows.models.Length!=2)throw new InvalidOperationException("Exact two-family source manifest required");
        Directory.CreateDirectory(Folder);AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var candidate=ScriptableObject.CreateInstance<NeonMatureTreeBank>();candidate.name="Separate reviewed mature park candidates";
        // Build independently. No asset in the original forest/nature bank is
        // deleted, modified, rescaled, republished or moved by this producer.
        string path=Source+"/Mature.candidate-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff",CultureInfo.InvariantCulture)+".asset";
        AssetDatabase.CreateAsset(candidate,path);
        try
        {
            var palette=new List<NeonMapNaturalAssetBank.Species>();var proofs=new List<NeonMatureTreeBank.SourceProof>();
            foreach(var row in rows.models)
            {
                string folder=Source+"/"+row.path;
                AssertHash(folder+"/Far.glb",row.farSha256);AssertHash(folder+"/Far.nmt.bytes",row.farDataSha256);AssertHash(folder+"/Near.glb",row.nearSha256);AssertHash(folder+"/Middle.glb",row.middleSha256);AssertHash(folder+"/StemCollider.glb",row.colliderSha256);
                AssertHash(folder+"/Near.nmt.bytes",row.nearDataSha256);AssertHash(folder+"/Middle.nmt.bytes",row.middleDataSha256);AssertHash(folder+"/StemCollider.nmt.bytes",row.colliderDataSha256);
                var imported=AssetDatabase.LoadAllAssetsAtPath(folder+"/Near.glb").OfType<Material>().ToArray();
                var materials=row.materialNames.Select(name=>
                {
                    var source=imported.SingleOrDefault(m=>m.name==name);if(source==null)throw new InvalidOperationException("Actual imported glTF PBR material missing: "+name);
                    var clone=new Material(source){name=source.name};clone.CopyPropertiesFromMaterial(source);clone.shaderKeywords=source.shaderKeywords;clone.renderQueue=source.renderQueue;clone.doubleSidedGI=source.doubleSidedGI;clone.globalIlluminationFlags=source.globalIlluminationFlags;
                    if(NeonMapNaturalAssetValidation.MaterialAppearanceHash(clone)!=NeonMapNaturalAssetValidation.MaterialAppearanceHash(source))throw new InvalidOperationException("Mature PBR clone differs before instancing");
                    clone.enableInstancing=true;AssetDatabase.AddObjectToAsset(clone,candidate);return clone;
                }).ToArray();
                var near=ReadMesh(folder+"/Near.nmt.bytes",candidate,materials,row.renderUv);var middle=ReadMesh(folder+"/Middle.nmt.bytes",candidate,materials,row.renderUv);var collider=ReadMesh(folder+"/StemCollider.nmt.bytes",candidate,materials,0);
                var farMaterials=FarMaterials(row,folder,candidate);var far=ReadMesh(folder+"/Far.nmt.bytes",candidate,farMaterials,row.farMode=="OBJECT_NORMAL_IMPOSTOR"?0:row.renderUv);
                if(row.farMode=="OBJECT_NORMAL_IMPOSTOR")foreach(var part in far)part.mesh.bounds=new Bounds(new Vector3(0,8,0),new Vector3(7.6f,16.6f,7.6f));
                long Count(NeonMapNaturalAssetBank.Part[] parts)=>parts.Sum(p=>(long)p.mesh.GetIndexCount(0)/3);
                if(Count(near)!=row.nearTriangles||Count(middle)!=row.middleTriangles||Count(collider)!=row.colliderTriangles||Count(far)!=row.farTriangles)throw new InvalidOperationException("Actual native triangle count differs from manifest");
                var bounds=near[0].mesh.bounds;foreach(var p in near.Skip(1))bounds.Encapsulate(p.mesh.bounds);
                float radius=near.Concat(middle).Max(p=>p.mesh.vertices.Max(v=>new Vector2(v.x,v.z).magnitude));
                if(Mathf.Abs(bounds.size.y-row.height)>.0001f||Mathf.Abs(radius-row.actualNearRadius)>.0001f||row.radius+1e-5f<radius)throw new InvalidOperationException("Native normalization bounds/radius differ");
                palette.Add(new NeonMapNaturalAssetBank.Species{id=row.id,source=row.source,license=row.license,tree=true,near=near,middle=middle,far=far,trunk=collider.Single().mesh,bounds=bounds,actualVertexRadius=row.radius,triangles=new[]{Count(near),Count(middle),Count(far)}});
                proofs.Add(new NeonMatureTreeBank.SourceProof{sourceId=row.id,originalSourceSha256=row.originalSourceSha256,farStartMetres=row.farStartMetres,colliderSha256=MeshHash(collider.Single().mesh),meshes=near.Concat(middle).Concat(far).SelectMany(p=>p.materials.Select((m,index)=>new NeonMatureTreeBank.MeshProof{mesh=p.mesh,material=m,submesh=index,originalSourceSha256=far.Contains(p)?row.farOriginalSourceSha256:row.originalSourceSha256,meshSha256=MeshHash(p.mesh),pbrSha256=NeonMapNaturalAssetValidation.MaterialAppearanceHash(m)})).ToArray()});
            }
            candidate.species=palette.ToArray();candidate.proofs=proofs.ToArray();candidate.overrides=NeonMatureParkClearance.Review(original,candidate.species,rows.models.Select(r=>r.eligibleForParkCandidate).ToArray()).ToArray();
            if(candidate.overrides.Length==0)throw new InvalidOperationException("No actual safe existing park roots; retain original bank");
            if(poses!=NeonMatureTreeBank.PoseHash(original.placements)||oldHash!=Hash(oldFile))throw new InvalidOperationException("Original bank/pose input was modified");
            candidate.baseGeometrySha256=original.geometrySha256;candidate.basePoseSha256=poses;candidate.mapSha256=original.mapSha256;candidate.terrainGeometrySha256=original.terrainGeometrySha256;candidate.profileHash=original.profileHash;candidate.buildingSha256=original.buildingSha256;candidate.parcelGeometrySha256=original.parcelGeometrySha256;candidate.urbanProducerPinsSha256=original.urbanProducerPinsSha256;candidate.poiRevision=original.poiRevision;
            candidate.geometrySha256=GeometryHash(candidate);candidate.approvedForRuntime=false;
            // Candidate .asset is derived output, never a producer input.
            var inputs=Inputs();File.WriteAllText(Folder+"/SourceInputs.json",inputs,new UTF8Encoding(false));candidate.sourceInputsSha256=NeonMatureTreeBank.Hash(Encoding.UTF8.GetBytes(inputs));EditorUtility.SetDirty(candidate);AssetDatabase.SaveAssets();
            // Existing separate mature bank may be replaced only; this never
            // targets the original Nature/Forest bank paths.
            if(AssetDatabase.LoadAssetAtPath<NeonMatureTreeBank>(BankPath)!=null&&!AssetDatabase.DeleteAsset(BankPath))throw new IOException("Could not replace separate mature candidate");
            var error=AssetDatabase.MoveAsset(path,BankPath);if(!string.IsNullOrEmpty(error))throw new IOException(error);
            AssetDatabase.SaveAssets();AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var proof=new Proof{utc=DateTime.UtcNow.ToString("o"),scope="Native source geometry/attributes and full road/forest/park clearance only; production review gate remains false; no Windows/FPS or all-world claim",geometrySha256=candidate.geometrySha256,sourceInputsSha256=candidate.sourceInputsSha256,basePoseSha256=poses,forestPoseSha256=NeonMatureParkClearance.ForestPoseSha256,originalPlacements=original.placements.Length,overrides=candidate.overrides.Length,forestTrees=NeonMatureParkClearance.ForestTreeCount,asphaltFaces=NeonMatureParkClearance.RoadFaces,sidewalkFaces=NeonMatureParkClearance.SidewalkFaces,sourceAttributesVerified=true,oldPlacementArrayUnchanged=true,approvedForRuntime=false};
            File.WriteAllText(Source+"/Native-Candidate-Proof.json",JsonUtility.ToJson(proof,true)+"\n");Debug.Log("MATURE_CANDIDATE_SOURCE_PASS "+JsonUtility.ToJson(proof));
        }
        catch{if(AssetDatabase.GetAssetPath(candidate)==path)AssetDatabase.DeleteAsset(path);throw;}
    }
    [Serializable] sealed class ProjectionBufferView{public int buffer,byteOffset,byteLength;}
    [Serializable] sealed class ProjectionImage{public int bufferView=-1;public string mimeType;}
    [Serializable] sealed class ProjectionTexture{public int source=-1;}
    [Serializable] sealed class ProjectionTextureInfo{public int index=-1,texCoord;}
    [Serializable] sealed class ProjectionPbr{public ProjectionTextureInfo baseColorTexture;}
    [Serializable] sealed class ProjectionMaterial{public string name,alphaMode;public float alphaCutoff;public ProjectionPbr pbrMetallicRoughness;}
    [Serializable] sealed class ProjectionGltf{public ProjectionBufferView[] bufferViews;public ProjectionImage[] images;public ProjectionTexture[] textures;public ProjectionMaterial[] materials;}
    static byte[] ProjectionEmbeddedAlbedo(string path,Projection projection)
    {
        using(var reader=new BinaryReader(File.OpenRead(path)))
        {
            if(reader.ReadUInt32()!=0x46546c67||reader.ReadInt32()!=2)throw new InvalidDataException("Projection GLB2 header required");int total=reader.ReadInt32(),jsonBytes=reader.ReadInt32();if(total!=reader.BaseStream.Length||jsonBytes<=0||reader.ReadUInt32()!=0x4e4f534a)throw new InvalidDataException("Projection GLB JSON bounds");
            var json=JsonUtility.FromJson<ProjectionGltf>(Encoding.UTF8.GetString(reader.ReadBytes(jsonBytes)));int binBytes=reader.ReadInt32();if(binBytes<=0||reader.ReadUInt32()!=0x004e4942)throw new InvalidDataException("Projection GLB binary chunk");var bin=reader.ReadBytes(binBytes);if(bin.Length!=binBytes||reader.BaseStream.Position!=total)throw new InvalidDataException("Projection GLB binary bounds");
            var material=json.materials.Single(m=>m.name=="View"+projection.view);var texture=material.pbrMetallicRoughness?.baseColorTexture;
            if(material.alphaMode!="MASK"||Mathf.Abs(material.alphaCutoff-.5f)>1e-7f||texture==null||texture.texCoord!=0||texture.index<0||texture.index>=json.textures.Length)throw new InvalidDataException("Actual projection source material/UV/alpha binding differs");
            int index=json.textures[texture.index].source;if(index<0||index>=json.images.Length)throw new InvalidDataException("Projection source image missing");var image=json.images[index];if(image.mimeType!="image/png"||image.bufferView<0||image.bufferView>=json.bufferViews.Length)throw new InvalidDataException("Projection source embedded PNG required");var view=json.bufferViews[image.bufferView];
            if(view.buffer!=0||view.byteOffset<0||view.byteLength<=0||(long)view.byteOffset+view.byteLength>bin.Length)throw new InvalidDataException("Projection image buffer bounds");var bytes=new byte[view.byteLength];Buffer.BlockCopy(bin,view.byteOffset,bytes,0,bytes.Length);
            if(NeonMatureTreeBank.Hash(bytes)!=projection.albedoSha256)throw new InvalidDataException("Far GLB embedded albedo differs from declared original projection PNG");return bytes;
        }
    }
    static Texture2D ProjectionTextureAsset(string path,bool srgb)
    {
        var importer=AssetImporter.GetAtPath(path) as TextureImporter;if(importer==null)throw new InvalidOperationException("Declared projection PNG importer missing: "+path);
        // Preserve albedo coverage and all normalXYZ/roughnessRGBA channels.
        // Normal data is a linear Default texture, never a Unity normal-map
        // conversion. RGB padding was already authored without alpha dilation.
        if(importer.textureShape!=TextureImporterShape.Texture2D||importer.npotScale!=TextureImporterNPOTScale.None||importer.sRGBTexture!=srgb||importer.textureType!=TextureImporterType.Default||importer.wrapMode!=TextureWrapMode.Clamp||importer.alphaSource!=TextureImporterAlphaSource.FromInput||importer.alphaIsTransparency||importer.textureCompression!=TextureImporterCompression.Uncompressed)
        {importer.npotScale=TextureImporterNPOTScale.None;importer.sRGBTexture=srgb;importer.textureType=TextureImporterType.Default;importer.textureShape=TextureImporterShape.Texture2D;importer.wrapMode=TextureWrapMode.Clamp;importer.alphaSource=TextureImporterAlphaSource.FromInput;importer.alphaIsTransparency=false;importer.textureCompression=TextureImporterCompression.Uncompressed;importer.SaveAndReimport();}
        importer=AssetImporter.GetAtPath(path) as TextureImporter;var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if(importer==null||texture==null||importer.textureShape!=TextureImporterShape.Texture2D||importer.npotScale!=TextureImporterNPOTScale.None||importer.sRGBTexture!=srgb||importer.textureType!=TextureImporterType.Default||importer.alphaSource!=TextureImporterAlphaSource.FromInput||!importer.DoesSourceTextureHaveAlpha()||importer.alphaIsTransparency||importer.textureCompression!=TextureImporterCompression.Uncompressed||importer.wrapMode!=TextureWrapMode.Clamp)throw new InvalidOperationException("Actual projection PNG color-space/alpha/data import differs: "+path+" mainAssetType="+(AssetDatabase.LoadMainAssetAtPath(path)?.GetType().FullName??"null")+" texture2D="+(texture!=null)+" importer="+(importer!=null?"shape="+importer.textureShape+",type="+importer.textureType+",npot="+importer.npotScale+",sRGB="+importer.sRGBTexture+",alpha="+importer.alphaSource+",sourceAlpha="+importer.DoesSourceTextureHaveAlpha()+",alphaIsTransparency="+importer.alphaIsTransparency+",compression="+importer.textureCompression+",wrap="+importer.wrapMode:"null"));return texture;
    }
    static void VerifyProjectionPngData(byte[] albedoBytes,string normalPath,Texture2D albedo,Texture2D normal,int view)
    {
        // These are raw declared PNG bytes, independent of a provider shader's
        // property spelling. Their identical GLB/standalone hash is checked
        // above. Native imported dimensions/alpha are checked against decode.
        var color=new Texture2D(2,2,TextureFormat.RGBA32,false,true);var data=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
        try
        {
            if(!ImageConversion.LoadImage(color,albedoBytes,false)||!ImageConversion.LoadImage(data,File.ReadAllBytes(normalPath),false)||color.width!=albedo.width||color.height!=albedo.height||data.width!=normal.width||data.height!=normal.height||color.width!=data.width||color.height!=data.height)throw new InvalidDataException("Actual projection RGBA dimensions/decode differ");
            var pixels=color.GetPixels32();int empty=0,covered=0;foreach(var p in pixels){if(p.a==0)empty++;if(p.a>0)covered++;}if(empty==0||covered==0)throw new InvalidDataException("Source projection coverage is empty or became an opaque rectangle");
            if(data.GetPixels32().Length!=pixels.Length)throw new InvalidDataException("Source normalXYZ/roughnessRGBA channel count differs");
            Debug.Log("MATURE_FAR_TEXTURE_BINDING_PASS view="+view+" embeddedAlbedoSha256="+NeonMatureTreeBank.Hash(albedoBytes)+" normalSha256="+Hash(normalPath)+" size="+color.width+"x"+color.height+" alphaZero="+empty+" alphaCovered="+covered+" albedoSrgb=True normalLinearDefault=True alphaFromInput=True uncompressedRGBA=True");
        }
        finally{UnityEngine.Object.DestroyImmediate(color);UnityEngine.Object.DestroyImmediate(data);}
    }

    static Material[] FarMaterials(Model row,string folder,UnityEngine.Object owner)
    {
        var imported=AssetDatabase.LoadAllAssetsAtPath(folder+"/Far.glb").OfType<Material>().ToArray();var materials=new List<Material>();
        if(row.farMode=="OBJECT_NORMAL_IMPOSTOR")
        {
            var shader=AssetDatabase.LoadAssetAtPath<Shader>(Source+"/MatureTreeFar.shader");if(shader==null||!shader.isSupported||row.projections==null||row.projections.Length!=4)throw new InvalidOperationException("Actual owned relit projection shader/source cases missing");
            foreach(var view in row.projections.OrderBy(p=>p.view))
            {
                AssertHash(folder+"/"+view.albedoFile,view.albedoSha256);AssertHash(folder+"/"+view.normalFile,view.normalSha256);
                var embedded=ProjectionEmbeddedAlbedo(folder+"/Far.glb",view);
                var albedo=ProjectionTextureAsset(folder+"/"+view.albedoFile,true);var normal=ProjectionTextureAsset(folder+"/"+view.normalFile,false);
                VerifyProjectionPngData(embedded,folder+"/"+view.normalFile,albedo,normal,view.view);
                float bound=new Vector2(view.offset.x,view.offset.z).magnitude+Mathf.Max(Mathf.Abs(view.rect.x),Mathf.Abs(view.rect.y));if(bound>row.radius||view.rect.z<-.3f||view.rect.w>16.3f)throw new InvalidOperationException("All-camera rotated projection vertices exceed reviewed3.8m/height envelope");
                var m=new Material(shader){name=row.label+" SourceProjection"+view.view,enableInstancing=true};m.SetTexture("_BaseMap",albedo);m.SetTexture("_NormalMap",normal);m.SetVector("_Rect",view.rect);m.SetVector("_CrownOffset",view.offset);m.SetFloat("_ViewIndex",view.view);AssetDatabase.AddObjectToAsset(m,owner);materials.Add(m);
            }
        }
        else foreach(string name in row.materialNames){var source=imported.Single(item=>item.name==name);var m=new Material(source){name=source.name};m.CopyPropertiesFromMaterial(source);m.shaderKeywords=source.shaderKeywords;m.renderQueue=source.renderQueue;m.doubleSidedGI=source.doubleSidedGI;m.globalIlluminationFlags=source.globalIlluminationFlags;m.enableInstancing=true;AssetDatabase.AddObjectToAsset(m,owner);materials.Add(m);}
        return materials.ToArray();
    }
    static NeonMapNaturalAssetBank.Part[] ReadMesh(string path,UnityEngine.Object owner,Material[] materials,int renderUv)
    {
        var parts=new List<NeonMapNaturalAssetBank.Part>();
        using(var reader=new BinaryReader(File.OpenRead(path)))
        {
            if(Encoding.ASCII.GetString(reader.ReadBytes(4))!="NMT1"||reader.ReadInt32()!=1)throw new InvalidDataException("Invalid exact mesh sidecar");int count=reader.ReadInt32();if(count<1||count>4)throw new InvalidDataException();
            for(int part=0;part<count;part++)
            {
                int material=reader.ReadInt32(),indices=reader.ReadInt32(),attributes=reader.ReadInt32();if(material<0||material>=materials.Length||indices<=0||indices%3!=0||attributes<1||attributes>8)throw new InvalidDataException();
                var triangles=new int[indices];for(int i=0;i<indices;i++)triangles[i]=reader.ReadInt32();for(int i=0;i<indices;i+=3){int v=triangles[i+1];triangles[i+1]=triangles[i+2];triangles[i+2]=v;}
                var data=new Dictionary<string,(int,float[])>(StringComparer.Ordinal);
                for(int a=0;a<attributes;a++){int length=reader.ReadInt32();if(length<1||length>32)throw new InvalidDataException();string semantic=Encoding.UTF8.GetString(reader.ReadBytes(length));int components=reader.ReadInt32(),bytes=reader.ReadInt32();if(components<2||components>4||bytes<=0||bytes>128000000||bytes%4!=0)throw new InvalidDataException();var raw=reader.ReadBytes(bytes);if(raw.Length!=bytes)throw new EndOfStreamException();var values=new float[bytes/4];Buffer.BlockCopy(raw,0,values,0,bytes);data.Add(semantic,(components,values));}
                var p=data["POSITION"].Item2;int vertices=p.Length/3;if(vertices==0||triangles.Any(i=>i<0||i>=vertices))throw new InvalidDataException();
                var mesh=new Mesh{name=Path.GetFileName(path)+" Part"+part,indexFormat=IndexFormat.UInt32};mesh.vertices=Enumerable.Range(0,vertices).Select(i=>new Vector3(-p[3*i],p[3*i+1],p[3*i+2])).ToArray();
                foreach(var pair in data)
                {
                    string semantic=pair.Key;int comp=pair.Value.Item1;var v=pair.Value.Item2;if(v.Length/comp!=vertices)throw new InvalidDataException("Attribute count mismatch");
                    if(semantic=="NORMAL")mesh.normals=Enumerable.Range(0,vertices).Select(i=>new Vector3(-v[3*i],v[3*i+1],v[3*i+2])).ToArray();
                    // Installed glTFast Jobs.cs uses this tangent conversion.
                    else if(semantic=="TANGENT")mesh.tangents=Enumerable.Range(0,vertices).Select(i=>new Vector4(v[4*i],v[4*i+1],-v[4*i+2],v[4*i+3])).ToArray();
                    else if(semantic.StartsWith("TEXCOORD_",StringComparison.Ordinal)){int channel=int.Parse(semantic.Substring(9),CultureInfo.InvariantCulture);var uv=Enumerable.Range(0,vertices).Select(i=>new Vector2(v[2*i],1-v[2*i+1])).ToList();mesh.SetUVs(channel,uv);if(channel==0)mesh.SetUVs(2,uv);if(channel==renderUv)mesh.SetUVs(0,uv);}
                    else if(semantic=="COLOR_0")mesh.colors=Enumerable.Range(0,vertices).Select(i=>new Color(v[comp*i],v[comp*i+1],v[comp*i+2],comp==4?v[comp*i+3]:1)).ToArray();
                    // Unity has one color channel. Preserve COLOR_1 verbatim in
                    // UV7 float4 (unused by this PBR), plus raw source sidecar.
                    else if(semantic=="COLOR_1")mesh.SetUVs(7,Enumerable.Range(0,vertices).Select(i=>new Vector4(v[comp*i],v[comp*i+1],v[comp*i+2],comp==4?v[comp*i+3]:1)).ToList());
                    else if(semantic!="POSITION")throw new InvalidDataException("Unhandled source channel "+semantic);
                }
                mesh.SetTriangles(triangles,0,false);if(!data.ContainsKey("NORMAL"))mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.AddObjectToAsset(mesh,owner);parts.Add(new NeonMapNaturalAssetBank.Part{mesh=mesh,materials=new[]{materials[material]}});
                // Every field must survive serialization and readback exactly.
                var uv1=new List<Vector2>();mesh.GetUVs(1,uv1);if(data.ContainsKey("TEXCOORD_1")&&uv1.Count!=vertices)throw new InvalidDataException("UV1 dropped");var color1=new List<Vector4>();mesh.GetUVs(7,color1);if(data.ContainsKey("COLOR_1")&&color1.Count!=vertices)throw new InvalidDataException("COLOR_1 dropped");
                foreach(var channel in data)
                {
                    var v=channel.Value.Item2;int comp=channel.Value.Item1;
                    if(channel.Key.StartsWith("TEXCOORD_",StringComparison.Ordinal)){int index=int.Parse(channel.Key.Substring(9),CultureInfo.InvariantCulture);var actual=new List<Vector2>();mesh.GetUVs(index==0?2:index,actual);for(int i=0;i<vertices;i++)if(!actual[i].Equals(new Vector2(v[2*i],1-v[2*i+1])))throw new InvalidDataException("Source UV value changed");}
                    else if(channel.Key=="COLOR_1"){for(int i=0;i<vertices;i++)if(!color1[i].Equals(new Vector4(v[comp*i],v[comp*i+1],v[comp*i+2],comp==4?v[comp*i+3]:1)))throw new InvalidDataException("COLOR_1 value changed");}
                    else if(channel.Key=="COLOR_0"){var actual=mesh.colors;for(int i=0;i<vertices;i++)if(!actual[i].Equals(new Color(v[comp*i],v[comp*i+1],v[comp*i+2],comp==4?v[comp*i+3]:1)))throw new InvalidDataException("COLOR_0 value changed");}
                    else if(channel.Key=="TANGENT"){var actual=mesh.tangents;for(int i=0;i<vertices;i++)if(!actual[i].Equals(new Vector4(v[4*i],v[4*i+1],-v[4*i+2],v[4*i+3])))throw new InvalidDataException("Tangent/sign value changed");}
                }
            }
            if(reader.BaseStream.Position!=reader.BaseStream.Length)throw new InvalidDataException("Trailing mesh data");
        }return parts.ToArray();
    }
    // Diagnostic reads only. Paste inside NeonMatureTreeBake; this never updates
    // a mesh, material, stored proof hash, keyword, render pipeline or asset.
    static string ExactFloat(float value)
    {
        return "0x"+BitConverter.ToUInt32(BitConverter.GetBytes(value),0).ToString("x8",System.Globalization.CultureInfo.InvariantCulture);
    }
    static string ExactNumber(long value)=>value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    static string ExactVector(Vector2 value)=>ExactFloat(value.x)+","+ExactFloat(value.y);
    static string ExactVector(Vector3 value)=>ExactFloat(value.x)+","+ExactFloat(value.y)+","+ExactFloat(value.z);
    static string ExactVector(Vector4 value)=>ExactFloat(value.x)+","+ExactFloat(value.y)+","+ExactFloat(value.z)+","+ExactFloat(value.w);
    static void ExactWrite(BinaryWriter writer,Vector3 value){writer.Write(value.x);writer.Write(value.y);writer.Write(value.z);}
    static void ExactWrite(BinaryWriter writer,Vector4 value){writer.Write(value.x);writer.Write(value.y);writer.Write(value.z);writer.Write(value.w);}
    static void ExactWrite(BinaryWriter writer,Color value){writer.Write(value.r);writer.Write(value.g);writer.Write(value.b);writer.Write(value.a);}
    static string ExactFieldHash(Action<BinaryWriter> serialize)
    {
        using(var bytes=new MemoryStream())using(var writer=new BinaryWriter(bytes))
        {serialize(writer);writer.Flush();return NeonMatureTreeBank.Hash(bytes.ToArray());}
    }
    static string ExactObservedHash(Func<string> readHash)
    {
        // An identity failure is itself diagnostic state, not an acceptance.
        try{return readHash();}catch(Exception error){return "ERROR|"+error.GetType().FullName+"|"+error.Message;}
    }
    static void ExactObjectState(Dictionary<string,string> state,string prefix,UnityEngine.Object value)
    {
        state[prefix+".null"]=(value==null).ToString();
        if(value==null)return;
        state[prefix+".name"]=value.name;
        state[prefix+".type"]=value.GetType().FullName;
        state[prefix+".entityId"]=value.GetEntityId().ToString();
        string path=AssetDatabase.GetAssetPath(value);
        state[prefix+".assetPath"]=path??"";
        state[prefix+".assetPathGuid"]=string.IsNullOrEmpty(path)?"":AssetDatabase.AssetPathToGUID(path);
        bool persistent=AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long localId);
        state[prefix+".persistent"]=persistent.ToString();
        state[prefix+".guidLocalId"]=persistent?guid+"/"+ExactNumber(localId):"NONPERSISTENT";
    }
    static Dictionary<string,string> ExactBindingState(NeonMatureTreeBank.MeshProof binding)
    {
        var state=new Dictionary<string,string>(StringComparer.Ordinal);
        state["binding.null"]=(binding==null).ToString();
        if(binding==null)return state;
        state["binding.submesh"]=ExactNumber(binding.submesh);
        state["binding.storedMeshSha256"]=binding.meshSha256??"";
        state["binding.storedPbrSha256"]=binding.pbrSha256??"";
        state["binding.originalSourceSha256"]=binding.originalSourceSha256??"";
        var mesh=binding.mesh;
        ExactObjectState(state,"mesh",mesh);
        if(mesh!=null)
        {
            state["mesh.hash"]=ExactObservedHash(()=>MeshHash(mesh));
            state["mesh.vertexCount"]=ExactNumber(mesh.vertexCount);
            state["mesh.indexFormat"]=ExactNumber((int)mesh.indexFormat);
            state["mesh.subMeshCount"]=ExactNumber(mesh.subMeshCount);
            var bounds=mesh.bounds;
            state["mesh.bounds.center"]=ExactVector(bounds.center);
            state["mesh.bounds.size"]=ExactVector(bounds.size);
            state["mesh.bounds.sha256"]=ExactFieldHash(writer=>{ExactWrite(writer,bounds.center);ExactWrite(writer,bounds.size);});
            var positions=mesh.vertices;
            state["mesh.positions.count"]=ExactNumber(positions.Length);
            state["mesh.positions.sha256"]=ExactFieldHash(writer=>{writer.Write(positions.Length);foreach(var value in positions)ExactWrite(writer,value);});
            var indices=mesh.triangles;
            state["mesh.indices.count"]=ExactNumber(indices.Length);
            state["mesh.indices.sha256"]=ExactFieldHash(writer=>{writer.Write(indices.Length);foreach(int value in indices)writer.Write(value);});
            for(int sub=0;sub<mesh.subMeshCount;sub++)
            {
                string prefix="mesh.submesh."+ExactNumber(sub);
                state[prefix+".topology"]=ExactNumber((int)mesh.GetTopology(sub));
                state[prefix+".baseVertex"]=ExactNumber(mesh.GetBaseVertex(sub));
                var subIndices=mesh.GetIndices(sub);
                state[prefix+".indices.count"]=ExactNumber(subIndices.Length);
                state[prefix+".indices.sha256"]=ExactFieldHash(writer=>{writer.Write(subIndices.Length);foreach(int value in subIndices)writer.Write(value);});
            }
            var normals=mesh.normals;
            state["mesh.normals.count"]=ExactNumber(normals.Length);
            state["mesh.normals.sha256"]=ExactFieldHash(writer=>{writer.Write(normals.Length);foreach(var value in normals)ExactWrite(writer,value);});
            var tangents=mesh.tangents;
            state["mesh.tangents.count"]=ExactNumber(tangents.Length);
            state["mesh.tangents.sha256"]=ExactFieldHash(writer=>{writer.Write(tangents.Length);foreach(var value in tangents)ExactWrite(writer,value);});
            var colors=mesh.colors;
            state["mesh.colors.count"]=ExactNumber(colors.Length);
            state["mesh.colors.sha256"]=ExactFieldHash(writer=>{writer.Write(colors.Length);foreach(var value in colors)ExactWrite(writer,value);});
            foreach(int channel in new[]{0,1,2,7})
            {
                var values=new List<Vector4>();mesh.GetUVs(channel,values);
                string prefix="mesh.uv"+ExactNumber(channel);
                state[prefix+".count"]=ExactNumber(values.Count);
                state[prefix+".sha256"]=ExactFieldHash(writer=>{writer.Write(values.Count);foreach(var value in values)ExactWrite(writer,value);});
            }
            var descriptors=mesh.GetVertexAttributes();
            state["mesh.vertexAttributes.sha256"]=ExactFieldHash(writer=>{writer.Write(descriptors.Length);foreach(var value in descriptors){writer.Write((int)value.attribute);writer.Write((int)value.format);writer.Write(value.dimension);writer.Write(value.stream);}});
        }
        var material=binding.material;
        ExactObjectState(state,"material",material);
        if(material==null)return state;
        state["material.hash"]=ExactObservedHash(()=>NeonMapUrbanGeometryCacheBake.MaterialHash(material));
        state["material.appearanceHash"]=ExactObservedHash(()=>NeonMapNaturalAssetValidation.MaterialAppearanceHash(material));
        state["material.renderQueue"]=ExactNumber(material.renderQueue);
        state["material.enableInstancing"]=material.enableInstancing.ToString();
        state["material.doubleSidedGI"]=material.doubleSidedGI.ToString();
        state["material.globalIlluminationFlags"]=ExactNumber((int)material.globalIlluminationFlags);
        // Sort a copied array; never assign shaderKeywords back to the material.
        var keywords=material.shaderKeywords.ToArray();Array.Sort(keywords,StringComparer.Ordinal);
        state["material.keywords.count"]=ExactNumber(keywords.Length);
        for(int i=0;i<keywords.Length;i++)state["material.keyword."+ExactNumber(i)]=keywords[i];
        state["material.keywords.sha256"]=ExactFieldHash(writer=>{writer.Write(keywords.Length);foreach(string keyword in keywords)writer.Write(keyword);});
        var shader=material.shader;
        ExactObjectState(state,"material.shader",shader);
        if(shader!=null)
        {
            int count=shader.GetPropertyCount();state["material.shader.propertyCount"]=ExactNumber(count);
            for(int i=0;i<count;i++)
            {
                string name=shader.GetPropertyName(i),prefix="material.property."+ExactNumber(i)+"."+name;
                var type=shader.GetPropertyType(i);state[prefix+".name"]=name;state[prefix+".type"]=ExactNumber((int)type);
                if(type==ShaderPropertyType.Texture)
                {
                    ExactObjectState(state,prefix+".texture",material.GetTexture(name));
                    state[prefix+".scale"]=ExactVector(material.GetTextureScale(name));
                    state[prefix+".offset"]=ExactVector(material.GetTextureOffset(name));
                }
                else if(type==ShaderPropertyType.Color||type==ShaderPropertyType.Vector)state[prefix+".value"]=ExactVector(material.GetVector(name));
                else if(type==ShaderPropertyType.Int)state[prefix+".value"]=ExactNumber(material.GetInteger(name));
                else state[prefix+".value"]=ExactFloat(material.GetFloat(name));
            }
        }
        int passes=material.passCount;state["material.passCount"]=ExactNumber(passes);
        for(int i=0;i<passes;i++)
        {
            string name=material.GetPassName(i),prefix="material.pass."+ExactNumber(i);
            state[prefix+".name"]=name;state[prefix+".enabled"]=material.GetShaderPassEnabled(name).ToString();
        }
        foreach(string tag in new[]{"RenderPipeline","RenderType","DisableBatching","Queue","IgnoreProjector"})
        {state["material.tag."+tag+".direct"]=material.GetTag(tag,false,"");state["material.tag."+tag+".fallback"]=material.GetTag(tag,true,"");}
        return state;
    }

    [Serializable] sealed class BindingDiagnosticField{public string name,value;}
    [Serializable] sealed class BindingDiagnosticRow{public string sourceId,lod,mesh,material,expectedMeshSha256,actualMeshSha256,expectedPbrSha256,actualPbrSha256;public bool meshMatches,pbrMatches;public BindingDiagnosticField[] fields;}
    [Serializable] sealed class BindingDiagnosticPoint{public string label,pipelineType,globalRenderPipeline;public bool pipelineExists;public BindingDiagnosticRow[] bindings;}
    [Serializable] sealed class BindingDiagnosticChange{public string point,sourceId,lod,mesh,material,field,before,after;}
    [Serializable] sealed class PipelineContextDiagnostic
    {public string utc,scope="Diagnostic only: immutable unapproved source-bank binding state before/after real tiny empty-camera pipeline initialization and actual instanced binding draws. No bake, hash refresh, approval, source/pixel/FPS acceptance.",bankPath,bankFileShaBefore,bankFileShaAfter,sourceSha256,error;public bool completed,bankFileUnchanged,approvedBefore,approvedAfter;public int actualBindingApiCalls;public List<BindingDiagnosticPoint> points=new List<BindingDiagnosticPoint>();public List<BindingDiagnosticChange> changes=new List<BindingDiagnosticChange>();}
    static string BindingLod(NeonMatureTreeBank bank,string sourceId,NeonMatureTreeBank.MeshProof binding)
    {
        var species=bank.species.Single(s=>s.id==sourceId);var levels=new[]{species.near,species.middle,species.far};var names=new[]{"Near","Middle","Far"};
        for(int lod=0;lod<levels.Length;lod++)for(int part=0;part<levels[lod].Length;part++)if(levels[lod][part].mesh==binding.mesh&&levels[lod][part].materials.Contains(binding.material))return names[lod]+"Part"+part;return "unbound";
    }
    static BindingDiagnosticPoint BindingPoint(NeonMatureTreeBank bank,string label)
    {
        var rows=new List<BindingDiagnosticRow>();foreach(var proof in bank.proofs)foreach(var b in proof.meshes)
        {string mesh=MeshHash(b.mesh),pbr=NeonMapNaturalAssetValidation.MaterialAppearanceHash(b.material);rows.Add(new BindingDiagnosticRow{sourceId=proof.sourceId,lod=BindingLod(bank,proof.sourceId,b),mesh=b.mesh.name,material=b.material.name,expectedMeshSha256=b.meshSha256,actualMeshSha256=mesh,expectedPbrSha256=b.pbrSha256,actualPbrSha256=pbr,meshMatches=mesh==b.meshSha256,pbrMatches=pbr==b.pbrSha256,fields=ExactBindingState(b).OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>new BindingDiagnosticField{name=p.Key,value=p.Value}).ToArray()});}
        return new BindingDiagnosticPoint{label=label,pipelineExists=RenderPipelineManager.currentPipeline!=null,pipelineType=RenderPipelineManager.currentPipeline?.GetType().FullName??"null",globalRenderPipeline=Shader.globalRenderPipeline,bindings=rows.ToArray()};
    }
    static void AddBindingPoint(PipelineContextDiagnostic report,NeonMatureTreeBank bank,string label)
    {
        var point=BindingPoint(bank,label);if(report.points.Count>0)
        {
            var baseline=report.points[0];for(int i=0;i<point.bindings.Length;i++)
            {var a=baseline.bindings[i];var b=point.bindings[i];var old=a.fields.ToDictionary(p=>p.name,p=>p.value,StringComparer.Ordinal);var current=b.fields.ToDictionary(p=>p.name,p=>p.value,StringComparer.Ordinal);foreach(string key in old.Keys.Union(current.Keys).OrderBy(p=>p,StringComparer.Ordinal))if(!old.TryGetValue(key,out string prior)||!current.TryGetValue(key,out string after)||prior!=after)report.changes.Add(new BindingDiagnosticChange{point=label,sourceId=b.sourceId,lod=b.lod,mesh=b.mesh,material=b.material,field=key,before=old.TryGetValue(key,out string x)?x:"<missing>",after=current.TryGetValue(key,out string y)?y:"<missing>"});}
        }
        report.points.Add(point);Debug.Log("MATURE_BINDING_CONTEXT_POINT "+label+" pipeline="+point.pipelineType+" meshMismatches="+point.bindings.Count(b=>!b.meshMatches)+" pbrMismatches="+point.bindings.Count(b=>!b.pbrMatches)+" changedFields="+report.changes.Count);
    }
    public static void RunDiagnosePipelineContext()
    {
        string output="Tools/CityCompletion20261113/Green/MatureBindingDiagnostics/"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff",CultureInfo.InvariantCulture);Directory.CreateDirectory(output);var report=new PipelineContextDiagnostic{utc=DateTime.UtcNow.ToString("o"),bankPath=BankPath,sourceSha256=Hash("Assets/Editor/OpenWorld/NeonMatureTreeBake.cs")};
        try
        {
            if(Application.isPlaying||!Application.isBatchMode||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)throw new InvalidOperationException("Actual cold batch Editor/GPU diagnostic required");var bank=AssetDatabase.LoadAssetAtPath<NeonMatureTreeBank>(BankPath);if(bank==null||bank.approvedForRuntime)throw new InvalidOperationException("Existing unapproved bank required; diagnostic cannot approve it");report.bankFileShaBefore=Hash(BankPath);report.approvedBefore=bank.approvedForRuntime;
            AddBindingPoint(report,bank,"before-any-render-request");
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();var go=new GameObject("TEMP binding context empty camera");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,scene);var camera=go.AddComponent<Camera>();camera.cullingMask=0;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.nearClipPlane=.1f;camera.farClipPlane=500;camera.transform.SetPositionAndRotation(new Vector3(0,8,-50),Quaternion.identity);go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>().renderPostProcessing=false;var texture=new RenderTexture(2,2,24,RenderTextureFormat.ARGB32);texture.Create();camera.targetTexture=texture;
            NeonMatureTreeBank.MeshProof drawBinding=null;var matrix=new[]{Matrix4x4.identity};Action<ScriptableRenderContext,Camera> draw=(context,actual)=>{if(actual!=camera||drawBinding==null)return;Graphics.DrawMeshInstanced(drawBinding.mesh,drawBinding.submesh,drawBinding.material,matrix,1,null,ShadowCastingMode.Off,true,31,camera,LightProbeUsage.Off);report.actualBindingApiCalls++;};
            RenderPipelineManager.beginCameraRendering+=draw;
            try
            {
                var request=new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest{destination=texture};if(!RenderPipeline.SupportsRenderRequest(camera,request))throw new InvalidOperationException("Actual URP single-camera request unsupported");AddBindingPoint(report,bank,"after-SupportsRenderRequest");RenderPipeline.SubmitRenderRequest(camera,request);AddBindingPoint(report,bank,"after-empty-SubmitRenderRequest");
                camera.cullingMask=1<<31;int index=0;foreach(var proof in bank.proofs)foreach(var binding in proof.meshes){drawBinding=binding;int calls=report.actualBindingApiCalls;RenderPipeline.SubmitRenderRequest(camera,request);if(report.actualBindingApiCalls<=calls)throw new InvalidOperationException("Actual diagnostic binding draw API was not called");AddBindingPoint(report,bank,"after-binding-draw-"+(index++)+"-"+proof.sourceId+"-"+BindingLod(bank,proof.sourceId,binding));}
            }
            finally{RenderPipelineManager.beginCameraRendering-=draw;camera.targetTexture=null;texture.Release();UnityEngine.Object.DestroyImmediate(texture);UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);}
            AddBindingPoint(report,bank,"after-ClosePreviewScene");report.bankFileShaAfter=Hash(BankPath);report.approvedAfter=bank.approvedForRuntime;report.bankFileUnchanged=report.bankFileShaBefore==report.bankFileShaAfter&&!report.approvedAfter;if(!report.bankFileUnchanged)throw new InvalidOperationException("Diagnostic changed existing bank file/approval");report.completed=true;
            File.WriteAllText(output+"/Pipeline-Context-Diagnostic.json",JsonUtility.ToJson(report,true)+"\n");Debug.Log("MATURE_BINDING_DIAGNOSTIC_COMPLETE "+Path.GetFullPath(output+"/Pipeline-Context-Diagnostic.json"));if(Application.isBatchMode)EditorApplication.Exit(0);
        }
        catch(Exception error){report.error=error.ToString();File.WriteAllText(output+"/Pipeline-Context-Diagnostic.json",JsonUtility.ToJson(report,true)+"\n");Debug.LogException(error);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }

    static void RequireBindingProof(NeonMatureTreeBank bank,NeonMatureTreeBank.SourceProof proof,NeonMatureTreeBank.MeshProof binding)
    {
        string mesh=MeshHash(binding.mesh),pbr=NeonMapNaturalAssetValidation.MaterialAppearanceHash(binding.material);
        if(binding.meshSha256!=mesh||binding.pbrSha256!=pbr)throw new InvalidOperationException("Native work-trace proof mismatch source="+proof.sourceId+" lod="+BindingLod(bank,proof.sourceId,binding)+" mesh="+binding.mesh.name+" material="+binding.material.name+" expectedMesh="+binding.meshSha256+" actualMesh="+mesh+" expectedPbr="+binding.pbrSha256+" actualPbr="+pbr+" pipeline="+(RenderPipelineManager.currentPipeline?.GetType().FullName??"null"));
    }

    static RenderPipeline matureBakePipeline;
    static void RequireMaturePipelineContext()
    {
        if(!(RenderPipelineManager.currentPipeline is UnityEngine.Rendering.Universal.UniversalRenderPipeline)||Shader.globalRenderPipeline!="UniversalPipeline"||matureBakePipeline!=null&&!ReferenceEquals(matureBakePipeline,RenderPipelineManager.currentPipeline))throw new InvalidOperationException("Mature effective PBR hashes require the same initialized actual URP instance throughout bake/native validation/approval");
    }
    static void InitializeMaturePipelineContext()
    {
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null||!(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset))throw new InvalidOperationException("Actual GPU/URP required before mature PBR proof capture");
        var scene=UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();var go=new GameObject("TEMP mature pre-proof empty URP camera");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,scene);var camera=go.AddComponent<Camera>();camera.cullingMask=0;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>().renderPostProcessing=false;var texture=new RenderTexture(2,2,24,RenderTextureFormat.ARGB32);texture.Create();camera.targetTexture=texture;
        try
        {
            var request=new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest{destination=texture};if(!RenderPipeline.SupportsRenderRequest(camera,request))throw new InvalidOperationException("Actual pre-proof URP single-camera request unsupported");RenderPipeline.SubmitRenderRequest(camera,request);RequireMaturePipelineContext();matureBakePipeline=RenderPipelineManager.currentPipeline;
        }
        finally{camera.targetTexture=null;texture.Release();UnityEngine.Object.DestroyImmediate(texture);UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);}
        RequireMaturePipelineContext();Debug.Log("MATURE_PRE_PROOF_URP_INITIALIZED emptyActualRender=2x2 pipeline="+matureBakePipeline.GetType().FullName+" globalRenderPipeline="+Shader.globalRenderPipeline+"; original Nature cold-context validation already completed; no mesh/material/proof setter used");
    }

    public static string GeometryHash(NeonMatureTreeBank bank)
    {
        RequireMaturePipelineContext();
        using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
        {
            foreach(var s in bank.species){writer.Write(s.id);writer.Write(s.actualVertexRadius);foreach(var parts in new[]{s.near,s.middle,s.far})foreach(var part in parts){var m=part.mesh;writer.Write(m.vertexCount);foreach(float value in new[]{m.bounds.center.x,m.bounds.center.y,m.bounds.center.z,m.bounds.size.x,m.bounds.size.y,m.bounds.size.z})writer.Write(value);foreach(var v in m.vertices){writer.Write(v.x);writer.Write(v.y);writer.Write(v.z);}foreach(var i in m.triangles)writer.Write(i);foreach(var n in m.normals){writer.Write(n.x);writer.Write(n.y);writer.Write(n.z);}foreach(var t in m.tangents){writer.Write(t.x);writer.Write(t.y);writer.Write(t.z);writer.Write(t.w);}foreach(var c in m.colors){writer.Write(c.r);writer.Write(c.g);writer.Write(c.b);writer.Write(c.a);}foreach(int channel in new[]{0,1,2,7}){var uv=new List<Vector4>();m.GetUVs(channel,uv);writer.Write(uv.Count);foreach(var v in uv){writer.Write(v.x);writer.Write(v.y);writer.Write(v.z);writer.Write(v.w);}}foreach(var material in part.materials)writer.Write(NeonMapNaturalAssetValidation.MaterialAppearanceHash(material));}foreach(var v in s.trunk.vertices){writer.Write(v.x);writer.Write(v.y);writer.Write(v.z);}foreach(var i in s.trunk.triangles)writer.Write(i);}
            foreach(var p in bank.overrides){writer.Write(p.placementId);writer.Write(p.originalPoseSha256);writer.Write(p.species);writer.Write(p.clearanceRadius);}
            foreach(var p in bank.proofs){writer.Write(p.sourceId);writer.Write(p.originalSourceSha256);writer.Write(p.colliderSha256);writer.Write(p.farStartMetres);foreach(var binding in p.meshes){RequireBindingProof(bank,p,binding);writer.Write(binding.meshSha256);writer.Write(binding.pbrSha256);writer.Write(binding.submesh);writer.Write(binding.originalSourceSha256??"");}}
            writer.Flush();return NeonMatureTreeBank.Hash(stream.ToArray());
        }
    }
    public static string MeshHash(Mesh mesh)
    {
        using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream))
        {
            w.Write(mesh.vertexCount);foreach(float value in new[]{mesh.bounds.center.x,mesh.bounds.center.y,mesh.bounds.center.z,mesh.bounds.size.x,mesh.bounds.size.y,mesh.bounds.size.z})w.Write(value);foreach(var v in mesh.vertices){w.Write(v.x);w.Write(v.y);w.Write(v.z);}foreach(var i in mesh.triangles)w.Write(i);foreach(var v in mesh.normals){w.Write(v.x);w.Write(v.y);w.Write(v.z);}foreach(var v in mesh.tangents){w.Write(v.x);w.Write(v.y);w.Write(v.z);w.Write(v.w);}foreach(var v in mesh.colors){w.Write(v.r);w.Write(v.g);w.Write(v.b);w.Write(v.a);}foreach(int channel in new[]{0,1,2,7}){var uv=new List<Vector4>();mesh.GetUVs(channel,uv);w.Write(uv.Count);foreach(var v in uv){w.Write(v.x);w.Write(v.y);w.Write(v.z);w.Write(v.w);}}w.Flush();return NeonMatureTreeBank.Hash(stream.ToArray());
        }
    }
    public static void ApproveWithReview(string reviewPath)
    {
        RequireMaturePipelineContext();
        var bank=AssetDatabase.LoadAssetAtPath<NeonMatureTreeBank>(BankPath);var review=JsonUtility.FromJson<Review>(File.ReadAllText(reviewPath));
        // Native approval enables the candidate build in ordinary gameplay.
        // Root's Windows/promotion gate then reviews that SAME effective bank;
        // Windows acceptance never requires a source/code activation change.
        if(bank==null||review.fixtureProducer!="NeonMatureTreeNativeFixture.RunValidateCandidate"||!review.nativeFixturePassed||!review.sourceViewsReviewed||!review.sourceAlphaCoveragePassed||!review.farGpuProjectionPassed||review.geometrySha256!=GeometryHash(bank)||review.geometrySha256!=bank.geometrySha256||review.sourceInputsSha256!=bank.sourceInputsSha256||review.basePoseSha256!=bank.basePoseSha256||NeonMatureTreeBank.Hash(Encoding.UTF8.GetBytes(Inputs()))!=bank.sourceInputsSha256||review.screenshotPaths==null||review.screenshotPaths.Length<16||review.screenshotSha256==null||review.screenshotSha256.Length!=review.screenshotPaths.Length)throw new InvalidOperationException("Actual current source/native geometry/PBR review required before candidate-build activation; Windows promotion remains pending");
        for(int i=0;i<review.screenshotPaths.Length;i++)AssertHash(review.screenshotPaths[i],review.screenshotSha256[i]);bank.approvedForRuntime=true;EditorUtility.SetDirty(bank);AssetDatabase.SaveAssets();
    }
}
#endif

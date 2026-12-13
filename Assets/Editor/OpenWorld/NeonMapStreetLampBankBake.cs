#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Explicit editor bake to an unaccepted Editor-only candidate. No original
// glTF, texture, imported mesh or material asset is modified or reimported.
public static class NeonMapStreetLampBankBake
{
    public static NeonMapStreetLampBank BakeCandidate()
    {
        string path=NeonMapStreetLampBank.CandidatePath;
        if(AssetDatabase.LoadMainAssetAtPath(path)!=null)throw new InvalidOperationException("Existing candidate retained for review: "+path);
        var source=Resources.Load<GameObject>(NeonMapStreetLampBank.SourceResource)??throw new InvalidOperationException("Existing Poly Haven PBR street lamp unavailable");
        string sourcePath=AssetDatabase.GetAssetPath(source),directory=Path.GetDirectoryName(sourcePath);
        var bank=ScriptableObject.CreateInstance<NeonMapStreetLampBank>();bank.name="Native street lamp PBR/LOD candidate";bank.unityVersion=Application.unityVersion;
        bank.sourceGltfSha256=Hash(sourcePath);bank.sourceBinSha256=Hash(Path.Combine(directory,"street_lamp_01.bin"));bank.sourceManifestSha256=Hash(Path.Combine(directory,"polyhaven-api-manifest.json"));
        var parts=new List<NeonMapStreetLampBank.Part>();var owned=new List<UnityEngine.Object>();bool bounds=false,bulb=false;var boundsValue=new Bounds();Vector3 bulbPoint=Vector3.zero;int bulbs=0;
        try
        {
            foreach(var filter in source.GetComponentsInChildren<MeshFilter>(true))
            {
                var renderer=filter.GetComponent<MeshRenderer>();var mesh=filter.sharedMesh;if(renderer==null||mesh==null||!renderer.enabled)continue;
                var local=source.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                for(int corner=0;corner<8;corner++)
                {
                    var point=local.MultiplyPoint3x4(mesh.bounds.center+Vector3.Scale(mesh.bounds.extents,new Vector3((corner&1)==0?-1:1,(corner&2)==0?-1:1,(corner&4)==0?-1:1)));
                    if(!bounds){boundsValue=new Bounds(point,Vector3.zero);bounds=true;}else boundsValue.Encapsulate(point);
                }
                var original=Indices(mesh,0);Mesh work=Copy(mesh,original);string verticesBefore=VertexHash(work);
                Mesh middle=null,far=null;
                try
                {
                    MeshLodUtility.GenerateMeshLods(work,3);
                    if(work.lodCount<2)throw new InvalidOperationException("Native LOD producer supplied no reduced level: "+mesh.name);
                    if(verticesBefore!=VertexHash(work))throw new InvalidOperationException("LOD generation changed source vertex/UV/normal/tangent streams");
                    middle=Copy(mesh,Indices(work,1));middle.name="Native lamp middle / "+mesh.name;owned.Add(middle);
                    far=Copy(mesh,Indices(work,2));far.name="Native lamp far / "+mesh.name;owned.Add(far);
                }
                finally{UnityEngine.Object.DestroyImmediate(work);}
                var day=new Material[mesh.subMeshCount];var night=new Material[mesh.subMeshCount];var originals=renderer.sharedMaterials;
                for(int sub=0;sub<mesh.subMeshCount;sub++)
                {
                    if(sub>=originals.Length||originals[sub]==null)throw new InvalidOperationException("Original PBR material binding missing");
                    var originalMaterial=originals[sub];day[sub]=new Material(originalMaterial){name="Native lamp day / "+originalMaterial.name,enableInstancing=true};owned.Add(day[sub]);night[sub]=day[sub];
                    foreach(string texture in originalMaterial.GetTexturePropertyNames())if(day[sub].GetTexture(texture)!=originalMaterial.GetTexture(texture))throw new InvalidOperationException("PBR texture binding changed");
                    if(originalMaterial.name.IndexOf("bulb",StringComparison.OrdinalIgnoreCase)>=0)
                    {
                        night[sub]=new Material(day[sub]){name="Native lamp night / "+originalMaterial.name};night[sub].EnableKeyword("_EMISSION");night[sub].EnableKeyword("_EMISSIVE");
                        var colour=new Color(2.0f,1.42f,.80f,1);if(night[sub].HasProperty("_EmissionColor"))night[sub].SetColor("_EmissionColor",colour);if(night[sub].HasProperty("emissiveFactor"))night[sub].SetColor("emissiveFactor",colour);owned.Add(night[sub]);
                        using(var data=Read(mesh))
                        {
                            var vertices=new Unity.Collections.NativeArray<Vector3>(data[0].vertexCount,Unity.Collections.Allocator.Temp);try{data[0].GetVertices(vertices);var used=new HashSet<int>(original[sub]);foreach(int index in used){bulbPoint+=local.MultiplyPoint3x4(vertices[index]);bulbs++;}}finally{vertices.Dispose();}
                        }
                        bulb=true;
                    }
                }
                parts.Add(new NeonMapStreetLampBank.Part{sourceName=mesh.name,rootFromMesh=local,near=mesh,middle=middle,far=far,day=day,night=night,nearTriangles=Count(mesh),middleTriangles=Count(middle),farTriangles=Count(far)});
            }
            if(parts.Count==0||!bounds||!bulb||bulbs==0)throw new InvalidOperationException("Actual source meshes/bulb geometry missing");
            bank.rootBounds=boundsValue;bank.bulbInRoot=bulbPoint/bulbs;float x=Mathf.Max(Mathf.Abs(boundsValue.min.x),Mathf.Abs(boundsValue.max.x)),z=Mathf.Max(Mathf.Abs(boundsValue.min.z),Mathf.Abs(boundsValue.max.z));bank.rootHorizontalRadius=Mathf.Sqrt(x*x+z*z);
            if(bank.rootHorizontalRadius>NeonMapStreetFurniturePlan.MaximumSourceModelRadius)throw new InvalidOperationException("Actual asset exceeds the reviewed placement footprint; adjust placement policy explicitly");
            bank.parts=parts.ToArray();bank.approvedForRuntime=false;
            Directory.CreateDirectory(Path.GetDirectoryName(path));AssetDatabase.CreateAsset(bank,path);foreach(var asset in owned)AssetDatabase.AddObjectToAsset(asset,bank);EditorUtility.SetDirty(bank);AssetDatabase.SaveAssets();
            if(bank.sourceGltfSha256!=Hash(sourcePath)||bank.sourceBinSha256!=Hash(Path.Combine(directory,"street_lamp_01.bin")))throw new InvalidOperationException("Original source changed during candidate bake");
            Debug.Log("NATIVE STREET LAMP candidate baked with original near mesh/PBR/normal bindings; native index-only LODs; no runtime approval");return bank;
        }
        catch
        {
            if(!AssetDatabase.Contains(bank)){foreach(var asset in owned)if(asset!=null)UnityEngine.Object.DestroyImmediate(asset);UnityEngine.Object.DestroyImmediate(bank);}throw;
        }
    }
    static long Count(Mesh mesh){long count=0;for(int sub=0;sub<mesh.subMeshCount;sub++)count+=(long)mesh.GetIndexCount(sub)/3;return count;}
    static Mesh.MeshDataArray Read(Mesh source)
    {
        var method=typeof(MeshUtility).GetMethod("AcquireReadOnlyMeshData",BindingFlags.Public|BindingFlags.Static,null,new[]{typeof(Mesh)},null);
        return method!=null?(Mesh.MeshDataArray)method.Invoke(null,new object[]{source}):Mesh.AcquireReadOnlyMeshData(source);
    }
    static int[][] Indices(Mesh source,int level)
    {
        using(var data=Read(source))
        {
            var result=new int[source.subMeshCount][];
            for(int sub=0;sub<source.subMeshCount;sub++)
            {
                var descriptor=source.GetSubMesh(sub);int start=descriptor.indexStart,count=descriptor.indexCount;
                if(source.lodCount>1){var ranges=new List<MeshLodRange>();source.GetLods(ranges,sub);if(ranges.Count>0){var range=ranges[Mathf.Min(level,ranges.Count-1)];start+=checked((int)range.indexStart);count=checked((int)range.indexCount);}}
                result[sub]=new int[count];if(data[0].indexFormat==IndexFormat.UInt32){var indices=data[0].GetIndexData<uint>();for(int i=0;i<count;i++)result[sub][i]=checked((int)indices[start+i]+descriptor.baseVertex);}else{var indices=data[0].GetIndexData<ushort>();for(int i=0;i<count;i++)result[sub][i]=indices[start+i]+descriptor.baseVertex;}
            }
            return result;
        }
    }
    static Mesh Copy(Mesh source,int[][] triangles)
    {
        using(var snapshot=Read(source))
        {
            var writable=Mesh.AllocateWritableMeshData(1);bool applied=false;var result=new Mesh{name="Native lamp unchanged vertex stream",indexFormat=IndexFormat.UInt32};
            try
            {
                var target=writable[0];target.SetVertexBufferParams(source.vertexCount,source.GetVertexAttributes());for(int stream=0;stream<snapshot[0].vertexBufferCount;stream++)snapshot[0].GetVertexData<byte>(stream).CopyTo(target.GetVertexData<byte>(stream));
                int count=0;foreach(var sub in triangles)count+=sub.Length;target.SetIndexBufferParams(count,IndexFormat.UInt32);var indices=target.GetIndexData<uint>();target.subMeshCount=triangles.Length;int offset=0;
                for(int sub=0;sub<triangles.Length;sub++)
                {
                    foreach(int index in triangles[sub]){if(index<0||index>=source.vertexCount)throw new InvalidOperationException("LOD index outside original vertex stream");indices[offset++]=(uint)index;}
                    target.SetSubMesh(sub,new SubMeshDescriptor(offset-triangles[sub].Length,triangles[sub].Length,MeshTopology.Triangles){baseVertex=0,vertexCount=source.vertexCount,firstVertex=0,bounds=source.bounds},MeshUpdateFlags.DontRecalculateBounds);
                }
                Mesh.ApplyAndDisposeWritableMeshData(writable,result,MeshUpdateFlags.DontRecalculateBounds);applied=true;result.bounds=source.bounds;return result;
            }
            catch{UnityEngine.Object.DestroyImmediate(result);throw;}finally{if(!applied)writable.Dispose();}
        }
    }
    static string VertexHash(Mesh mesh)
    {
        using(var data=Read(mesh))using(var sha=SHA256.Create())
        {for(int stream=0;stream<data[0].vertexBufferCount;stream++){var bytes=data[0].GetVertexData<byte>(stream).ToArray();sha.TransformBlock(bytes,0,bytes.Length,bytes,0);}sha.TransformFinalBlock(Array.Empty<byte>(),0,0);return BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant();}
    }
    static string Hash(string path){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
}
#endif

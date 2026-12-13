#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Candidate geometries/atlases go only outside Assets. This entry never
// changes an importer, material, prefab, bank, runtime cache or approval.
public static class NeonMapExternalLodCandidateReview
{
    const string Folder="Tools/Strassenausbau20261111/Staging/ExternalLodRepair/Candidates";
    [Serializable] public sealed class MeshData {public Vector3[] vertices,normals;public Vector2[] uv;public int[] indices;}
    [Serializable] public sealed class Entry
    {public string id;public NeonMapExternalPlanarLod.Review middle;public NeonMapExternalEnvelopeLod.Review far;public float[] middleSilhouetteIoU,farSilhouetteIoU;public int[] middleCoverageDifferencesBeyondOnePixel;public bool passed;}
    [Serializable] public sealed class Report {public string utc;public bool passed,assetsChanged=false,bankPublished=false,windowsVisualReview=false;public List<Entry> entries=new List<Entry>();}
    public static void Run()
    {try{Export();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception error){Debug.LogException(error);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static Report Export()
    {
        Directory.CreateDirectory(Folder);var report=new Report{utc=DateTime.UtcNow.ToString("o"),passed=true};
        var bank=NeonMapExternalBuildingBank.Load()??throw new InvalidOperationException("Original external bank required");
        foreach(var model in bank.Entries)
        {
            var renderer=model.Prefab.GetComponent<LODGroup>().GetLODs()[0].renderers[0];var source=renderer.GetComponent<MeshFilter>().sharedMesh;
            var entry=new Entry{id=model.Id};report.entries.Add(entry);var middle=NeonMapExternalPlanarLod.Build(source,out var midReview);entry.middle=midReview;
            try
            {
                var far=NeonMapExternalEnvelopeLod.Build(source,renderer.sharedMaterials);entry.far=far.Evidence;
                try
                {
                    string name=model.Prefab.name;File.WriteAllText(Folder+"/"+name+"-Middle.json",JsonUtility.ToJson(Data(middle),false));File.WriteAllText(Folder+"/"+name+"-Far.json",JsonUtility.ToJson(Data(far.Mesh),false));File.WriteAllBytes(Folder+"/"+name+"-FacadeAlbedo.png",far.AlbedoPng);File.WriteAllBytes(Folder+"/"+name+"-FacadeMask.png",far.MaskPng);
                    entry.middleSilhouetteIoU=CompareSilhouette(source,middle);entry.farSilhouetteIoU=CompareSilhouette(source,far.Mesh);entry.passed=midReview.resultTriangles<midReview.sourceTriangles&&far.Evidence.closed;
                    entry.middleCoverageDifferencesBeyondOnePixel=CoverageDifferencesBeyondOnePixel(source,middle);foreach(int value in entry.middleCoverageDifferencesBeyondOnePixel)if(value!=0)entry.passed=false;
                    foreach(float value in entry.middleSilhouetteIoU)if(value<.999f)entry.passed=false;foreach(float value in entry.farSilhouetteIoU)if(value<.97f)entry.passed=false;
                    report.passed&=entry.passed;Debug.Log("SOURCE BUILDING LOD CANDIDATE "+name+" pass="+entry.passed+" triangles="+midReview.sourceTriangles+"/"+midReview.resultTriangles+"/"+far.Evidence.resultTriangles+" rings="+far.Evidence.sliceRings+" midIoU="+string.Join(",",entry.middleSilhouetteIoU)+" farIoU="+string.Join(",",entry.farSilhouetteIoU));
                }
                finally{UnityEngine.Object.DestroyImmediate(far.Mesh);}
            }
            finally{UnityEngine.Object.DestroyImmediate(middle);report.passed&=entry.passed;File.WriteAllText(Folder+"/Review.json",JsonUtility.ToJson(report,true));}
        }
        if(!report.passed)throw new InvalidOperationException("Candidate LOD quality proof failed; see "+Folder+"/Review.json");return report;
    }
    static MeshData Data(Mesh mesh){var all=new List<int>();for(int sub=0;sub<mesh.subMeshCount;sub++)all.AddRange(mesh.GetIndices(sub));return new MeshData{vertices=mesh.vertices,normals=mesh.normals,uv=mesh.uv,indices=all.ToArray()};}
    public static float[] CompareSilhouette(Mesh source,Mesh candidate)
    {
        const int views=12;var result=new float[views];for(int i=0;i<views;i++){float angle=i*Mathf.PI*2/views;var direction=new Vector3(Mathf.Sin(angle),i%3==0?.3f:.08f,Mathf.Cos(angle)).normalized;var a=Raster(source,direction,source.bounds);var b=Raster(candidate,direction,source.bounds);int intersection=0,union=0;for(int p=0;p<a.Length;p++){if(a[p]&&b[p])intersection++;if(a[p]||b[p])union++;}result[i]=union==0?0:(float)intersection/union;}return result;
    }
    public static int[] CoverageDifferencesBeyondOnePixel(Mesh source,Mesh candidate)
    {
        // Re-triangulation moves no corner. Float rasterisation may change a
        // few boundary pixels, so explicitly reject every interior hole and
        // every difference larger than one diagnostic pixel in either mesh.
        var result=new int[12];for(int i=0;i<result.Length;i++){float angle=i*Mathf.PI*2/result.Length;var direction=new Vector3(Mathf.Sin(angle),i%3==0?.3f:.08f,Mathf.Cos(angle)).normalized;var a=Raster(source,direction,source.bounds);var b=Raster(candidate,direction,source.bounds);for(int p=0;p<a.Length;p++){if(a[p]==b[p])continue;var other=a[p]?b:a;int x=p%256,y=p/256;bool found=false;for(int dy=-1;dy<=1&&!found;dy++)for(int dx=-1;dx<=1;dx++){int xx=x+dx,yy=y+dy;if(xx>=0&&xx<256&&yy>=0&&yy<256&&other[yy*256+xx]){found=true;break;}}if(!found)result[i]++;}}return result;
    }
    static bool[] Raster(Mesh mesh,Vector3 direction,Bounds bounds)
    {
        const int size=256;var mask=new bool[size*size];var right=Vector3.Cross(Vector3.up,direction).normalized;var up=Vector3.Cross(direction,right).normalized;float width=Vector3.Dot(new Vector3(Mathf.Abs(right.x),Mathf.Abs(right.y),Mathf.Abs(right.z)),bounds.size),height=Vector3.Dot(new Vector3(Mathf.Abs(up.x),Mathf.Abs(up.y),Mathf.Abs(up.z)),bounds.size);
        var p=mesh.vertices;var projected=new Vector2[p.Length];for(int i=0;i<p.Length;i++){var q=p[i]-bounds.center;projected[i]=new Vector2((Vector3.Dot(q,right)/width+.5f)*(size-3)+1,(Vector3.Dot(q,up)/height+.5f)*(size-3)+1);}
        for(int sub=0;sub<mesh.subMeshCount;sub++){var idx=mesh.GetIndices(sub);for(int i=0;i+2<idx.Length;i+=3){var a=projected[idx[i]];var b=projected[idx[i+1]];var c=projected[idx[i+2]];double den=(b.y-c.y)*(a.x-c.x)+(c.x-b.x)*(a.y-c.y);if(Math.Abs(den)<1e-8)continue;int minx=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,Mathf.Min(b.x,c.x)))),maxx=Mathf.Min(size-1,Mathf.CeilToInt(Mathf.Max(a.x,Mathf.Max(b.x,c.x)))),miny=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,Mathf.Min(b.y,c.y)))),maxy=Mathf.Min(size-1,Mathf.CeilToInt(Mathf.Max(a.y,Mathf.Max(b.y,c.y))));for(int y=miny;y<=maxy;y++)for(int x=minx;x<=maxx;x++){double wa=((b.y-c.y)*(x-c.x)+(c.x-b.x)*(y-c.y))/den,wb=((c.y-a.y)*(x-c.x)+(a.x-c.x)*(y-c.y))/den,wc=1-wa-wb;if(wa>=-.000001&&wb>=-.000001&&wc>=-.000001)mask[y*size+x]=true;}}}return mask;
    }
}
#endif

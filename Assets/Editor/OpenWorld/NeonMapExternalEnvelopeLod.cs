#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Offline source-derived closed envelope and six orthographic material views.
// All sampling is CPU-side and works in -nographics. This code is an explicit
// baker, never a player fallback, an importer callback or an asset-load hook.
public static class NeonMapExternalEnvelopeLod
{
    public const int PolicyVersion=2,Tile=512,Padding=12,AtlasWidth=Tile*3,AtlasHeight=Tile*2;
    [Serializable] public sealed class Review
    {public int sourceTriangles,resultTriangles,sliceRings,unpairedEdges,unbalancedDirectedEdges,degenerateTriangles;public float maximumBoundsExcess;public double enclosedSignedVolume;public bool closed;public int[] coveredAtlasPixels=new int[6];}
    public sealed class Result {public Mesh Mesh;public byte[] AlbedoPng,MaskPng;public Review Evidence;}
    sealed class Ring {public float Y;public Vector2 Center;public List<Vector2> P;}
    readonly struct Edge:IEquatable<Edge>
    {readonly string A,B;public Edge(Vector3 a,Vector3 b){string x=Key(a),y=Key(b);if(StringComparer.Ordinal.Compare(x,y)<0){A=x;B=y;}else{A=y;B=x;}}public bool Equals(Edge e)=>A==e.A&&B==e.B;public override bool Equals(object e)=>e is Edge q&&Equals(q);public override int GetHashCode()=>(A.GetHashCode()*397)^B.GetHashCode();}
    sealed class Pixels
    {
        public readonly int W,H;readonly Color32[] raw;
        public Pixels(Texture texture)
        {
            string path=AssetDatabase.GetAssetPath(texture);var temp=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            if(!File.Exists(path)||!temp.LoadImage(File.ReadAllBytes(path))){UnityEngine.Object.DestroyImmediate(temp);throw new InvalidOperationException("CPU atlas source PNG missing: "+path);}W=temp.width;H=temp.height;raw=temp.GetPixels32();UnityEngine.Object.DestroyImmediate(temp);
        }
        public Color Sample(Vector2 uv)
        {float x=(uv.x-Mathf.Floor(uv.x))*W-.5f,y=(uv.y-Mathf.Floor(uv.y))*H-.5f;int ix=Mathf.FloorToInt(x),iy=Mathf.FloorToInt(y);float fx=x-ix,fy=y-iy;Color A(int a,int b)=>raw[((b%H+H)%H)*W+(a%W+W)%W];return Color.LerpUnclamped(Color.LerpUnclamped(A(ix,iy),A(ix+1,iy),fx),Color.LerpUnclamped(A(ix,iy+1),A(ix+1,iy+1),fx),fy);}
    }
    sealed class Surface
    {
        public Pixels Base,Mask,Occlusion;public Color Factor;public Vector2 Scale,Offset;public float Metallic,Smoothness,OcclusionStrength;public bool Transparent;
        public Surface(Material m,Dictionary<Texture,Pixels> cache)
        {
            Pixels Read(string property){var t=m.HasProperty(property)?m.GetTexture(property):null;if(t==null)return null;if(!cache.TryGetValue(t,out var p))cache.Add(t,p=new Pixels(t));return p;}
            Base=Read("_BaseMap");Mask=Read("_MetallicGlossMap");Occlusion=Read("_OcclusionMap");Factor=m.GetColor("_BaseColor");Scale=m.GetTextureScale("_BaseMap");Offset=m.GetTextureOffset("_BaseMap");Metallic=m.GetFloat("_Metallic");Smoothness=m.GetFloat("_Smoothness");OcclusionStrength=m.HasProperty("_OcclusionStrength")?m.GetFloat("_OcclusionStrength"):1;Transparent=m.HasProperty("_Surface")&&m.GetFloat("_Surface")>.5f;
        }
        public void Sample(Vector2 uv,out Color32 albedo,out Color32 mask,out float opacity)
        {
            uv=Vector2.Scale(uv,Scale)+Offset;Color tex=Base?.Sample(uv)??Color.white;var linear=tex.linear*Factor.linear;opacity=Transparent?Mathf.Clamp01(tex.a*Factor.a):1;linear.a=1;Color srgb=linear.gamma;srgb.a=1;albedo=srgb;
            var ms=Mask?.Sample(uv)??new Color(Metallic,1,0,Smoothness);float occ=Occlusion==null?1:Mathf.Lerp(1,Occlusion.Sample(uv).g,OcclusionStrength);mask=new Color(Mathf.Clamp01(ms.r),occ,0,Mathf.Clamp01(ms.a));
        }
    }
    static readonly Vector3[] U={Vector3.right,Vector3.back,Vector3.left,Vector3.forward,Vector3.right,Vector3.right};
    static readonly Vector3[] V={Vector3.up,Vector3.up,Vector3.up,Vector3.up,Vector3.back,Vector3.forward};
    static readonly Vector3[] N={Vector3.forward,Vector3.right,Vector3.back,Vector3.left,Vector3.up,Vector3.down};
    static readonly int[] Neighbours={-1,1,-Tile,Tile};
    public static Result Build(Mesh source,Material[] materials)
    {
        var review=new Review();var vertices=source.vertices;var indices=new List<int>();for(int sub=0;sub<source.subMeshCount;sub++)indices.AddRange(source.GetIndices(sub));review.sourceTriangles=indices.Count/3;var bounds=source.bounds;
        var heights=new SortedSet<float>{bounds.min.y,bounds.max.y};for(float h=bounds.min.y+.4f;h<bounds.max.y;h+=.4f)heights.Add(h);
        // Exact large horizontal source ledges identify roof, storey bands and
        // cornice tiers. Samples immediately on both sides retain each step.
        for(int i=0;i<indices.Count;i+=3)
        {var a=vertices[indices[i]];var b=vertices[indices[i+1]];var c=vertices[indices[i+2]];var cross=Vector3.Cross(b-a,c-a);if(Mathf.Abs(cross.y)<.2f||Mathf.Abs(a.y-b.y)>.0001f||Mathf.Abs(a.y-c.y)>.0001f)continue;float y=Mathf.Clamp(Mathf.Round((a.y+b.y+c.y)/3*10000)/10000,bounds.min.y,bounds.max.y);heights.Add(y);if(y-.002f>bounds.min.y)heights.Add(y-.002f);if(y+.002f<bounds.max.y)heights.Add(y+.002f);}
        var rings=new List<Ring>();var center=new Vector2(bounds.center.x,bounds.center.z);
        var distinctHeights=new List<float>();foreach(float h in heights){if(distinctHeights.Count>0&&h-distinctHeights[distinctHeights.Count-1]<.00005f){if(h==bounds.max.y)distinctHeights[distinctHeights.Count-1]=h;continue;}distinctHeights.Add(h);}
        foreach(float h in distinctHeights)
        {
            var points=new List<Vector2>();for(int i=0;i<indices.Count;i+=3)
            {var a=vertices[indices[i]];var b=vertices[indices[i+1]];var c=vertices[indices[i+2]];if(h<Mathf.Min(a.y,Mathf.Min(b.y,c.y))-.00001f||h>Mathf.Max(a.y,Mathf.Max(b.y,c.y))+.00001f)continue;Slice(a,b,h,points);Slice(b,c,h,points);Slice(c,a,h,points);}
            if(h==bounds.min.y||h==bounds.max.y)foreach(var p in vertices)if(Mathf.Abs(p.y-h)<.03f)points.Add(new Vector2(p.x,p.z));
            var hull=Hull(points);if(hull.Count<3)continue;Vector2 ringCenter=Vector2.zero;foreach(var p in hull)ringCenter+=p;ringCenter/=hull.Count;rings.Add(new Ring{Y=h,Center=ringCenter,P=StartAtPositiveX(hull,ringCenter)});
        }
        if(rings.Count<2||Mathf.Abs(rings[0].Y-bounds.min.y)>.0001||Mathf.Abs(rings[rings.Count-1].Y-bounds.max.y)>.0001)throw new InvalidOperationException("Original model has no full source-derived envelope");
        review.sliceRings=rings.Count;var positions=new List<Vector3>();var uv=new List<Vector2>();var normals=new List<Vector3>();var triangles=new List<int>();
        void Triangle(Vector3 a,Vector3 b,Vector3 c)
        {
            var cross=Vector3.Cross(b-a,c-a);if(cross.sqrMagnitude<1e-24f)return;Vector3 normal=cross/cross.magnitude;int face=0;float score=float.NegativeInfinity;for(int k=0;k<6;k++){float s=Vector3.Dot(normal,N[k]);if(s>score){score=s;face=k;}}
            int start=positions.Count;foreach(var p in new[]{a,b,c}){positions.Add(p);normals.Add(normal);uv.Add(AtlasUv(p,face,bounds));}triangles.Add(start);triangles.Add(start+1);triangles.Add(start+2);
        }
        for(int at=0;at+1<rings.Count;at++)
        {
            var a=rings[at];var b=rings[at+1];int i=0,j=0;Vector3 A(int id)=>new Vector3(a.P[id%a.P.Count].x,a.Y,a.P[id%a.P.Count].y);Vector3 B(int id)=>new Vector3(b.P[id%b.P.Count].x,b.Y,b.P[id%b.P.Count].y);
            while(i<a.P.Count||j<b.P.Count)
            {
                float nextA=i+1<a.P.Count?Angle(a.P[i+1]-a.Center):Mathf.PI*2;float nextB=j+1<b.P.Count?Angle(b.P[j+1]-b.Center):Mathf.PI*2;
                if(i<a.P.Count&&(j>=b.P.Count||nextA<=nextB)){Triangle(A(i),B(j),A(i+1));i++;}else{Triangle(A(i),B(j),B(j+1));j++;}
            }
        }
        foreach(int cap in new[]{0,rings.Count-1}){var r=rings[cap];Vector2 c=Vector2.zero;foreach(var p in r.P)c+=p;c/=r.P.Count;for(int i=0;i<r.P.Count;i++){var a=new Vector3(c.x,r.Y,c.y);var b=new Vector3(r.P[i].x,r.Y,r.P[i].y);var d=new Vector3(r.P[(i+1)%r.P.Count].x,r.Y,r.P[(i+1)%r.P.Count].y);if(cap==0)Triangle(a,b,d);else Triangle(a,d,b);}}
        var mesh=new Mesh{name=source.name+" source-derived closed envelope",indexFormat=positions.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};mesh.SetVertices(positions);mesh.SetNormals(normals);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();mesh.RecalculateTangents();review.resultTriangles=triangles.Count/3;
        var edgeCounts=new Dictionary<Edge,int>();var edgeBalance=new Dictionary<Edge,int>();for(int i=0;i<triangles.Count;i+=3){var a=positions[triangles[i]];var b=positions[triangles[i+1]];var c=positions[triangles[i+2]];review.enclosedSignedVolume+=Vector3.Dot(a,Vector3.Cross(b,c))/6.0;for(int j=0;j<3;j++){var p=positions[triangles[i+j]];var q=positions[triangles[i+(j+1)%3]];var e=new Edge(p,q);edgeCounts.TryGetValue(e,out int count);edgeCounts[e]=count+1;edgeBalance.TryGetValue(e,out int balance);edgeBalance[e]=balance+(StringComparer.Ordinal.Compare(Key(p),Key(q))<0?1:-1);}}foreach(int count in edgeCounts.Values)if(count!=2)review.unpairedEdges++;foreach(int balance in edgeBalance.Values)if(balance!=0)review.unbalancedDirectedEdges++;
        review.closed=review.unpairedEdges==0&&review.unbalancedDirectedEdges==0&&review.enclosedSignedVolume>0;foreach(var p in positions){var q=bounds.ClosestPoint(p);review.maximumBoundsExcess=Mathf.Max(review.maximumBoundsExcess,Vector3.Distance(p,q));}if(!review.closed||review.maximumBoundsExcess>.0001f||review.resultTriangles>=review.sourceTriangles*.55f)throw new InvalidOperationException("Source envelope failed closure/bounds/reduction check: "+JsonUtility.ToJson(review));
        BakeAtlas(source,materials,review,out byte[] albedo,out byte[] mask);return new Result{Mesh=mesh,AlbedoPng=albedo,MaskPng=mask,Evidence=review};
    }
    static void Slice(Vector3 a,Vector3 b,float y,List<Vector2> points)
    {if(Mathf.Abs(a.y-y)<.00001f)points.Add(new Vector2(a.x,a.z));if((a.y<y&&b.y>y)||(a.y>y&&b.y<y)){float t=(y-a.y)/(b.y-a.y);points.Add(new Vector2(Mathf.LerpUnclamped(a.x,b.x,t),Mathf.LerpUnclamped(a.z,b.z,t)));}}
    static List<Vector2> Hull(List<Vector2> points)
    {
        points.Sort((a,b)=>a.x!=b.x?a.x.CompareTo(b.x):a.y.CompareTo(b.y));var p=new List<Vector2>();foreach(var q in points)if(p.Count==0||Vector2.SqrMagnitude(q-p[p.Count-1])>1e-12f)p.Add(q);if(p.Count<3)return p;
        float Cross(Vector2 a,Vector2 b,Vector2 c)=>(b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x);var h=new List<Vector2>();foreach(var q in p){while(h.Count>1&&Cross(h[h.Count-2],h[h.Count-1],q)<=1e-7f)h.RemoveAt(h.Count-1);h.Add(q);}int lower=h.Count;for(int i=p.Count-2;i>=0;i--){var q=p[i];while(h.Count>lower&&Cross(h[h.Count-2],h[h.Count-1],q)<=1e-7f)h.RemoveAt(h.Count-1);h.Add(q);}h.RemoveAt(h.Count-1);return h;
    }
    static List<Vector2> StartAtPositiveX(List<Vector2> hull,Vector2 center)
    {
        // Shared angular seam makes the loft of different source outlines
        // watertight without adding a guessed rectangle around the building.
        float x=float.NegativeInfinity;for(int i=0;i<hull.Count;i++){var a=hull[i];var b=hull[(i+1)%hull.Count];if(Mathf.Abs(a.y-center.y)<1e-6f)x=Mathf.Max(x,a.x);if((a.y<center.y&&b.y>center.y)||(a.y>center.y&&b.y<center.y))x=Mathf.Max(x,Mathf.LerpUnclamped(a.x,b.x,(center.y-a.y)/(b.y-a.y)));}
        if(float.IsNegativeInfinity(x)||x<=center.x)throw new InvalidOperationException("Source section is not star-shaped around the original building centre");var result=new List<Vector2>{new Vector2(x,center.y)};foreach(var p in hull)if((p-result[0]).sqrMagnitude>1e-10f)result.Add(p);result.Sort((a,b)=>Angle(a-center).CompareTo(Angle(b-center)));return result;
    }
    static float Angle(Vector2 p){float a=Mathf.Atan2(p.y,p.x);return a<0?a+Mathf.PI*2:a;}
    static Vector2 Projection(Vector3 p,int face,Bounds bounds)
    {var q=p-bounds.center;float w=Vector3.Dot(new Vector3(Mathf.Abs(U[face].x),Mathf.Abs(U[face].y),Mathf.Abs(U[face].z)),bounds.size),h=Vector3.Dot(new Vector3(Mathf.Abs(V[face].x),Mathf.Abs(V[face].y),Mathf.Abs(V[face].z)),bounds.size);return new Vector2(Vector3.Dot(q,U[face])/w+.5f,Vector3.Dot(q,V[face])/h+.5f);}
    static Vector2 AtlasUv(Vector3 p,int face,Bounds bounds){var q=Projection(p,face,bounds);return new Vector2(((face%3)*Tile+Padding+q.x*(Tile-2*Padding-1)+.5f)/AtlasWidth,((face/3)*Tile+Padding+q.y*(Tile-2*Padding-1)+.5f)/AtlasHeight);}
    static void BakeAtlas(Mesh source,Material[] materials,Review review,out byte[] albedoPng,out byte[] maskPng)
    {
        var cache=new Dictionary<Texture,Pixels>();var surfaces=new Surface[materials.Length];for(int i=0;i<surfaces.Length;i++)surfaces[i]=new Surface(materials[i],cache);var positions=source.vertices;var uv=source.uv;var albedo=new Color32[AtlasWidth*AtlasHeight];var masks=new Color32[albedo.Length];
        for(int face=0;face<6;face++)
        {
            var depth=new float[Tile*Tile];var covered=new bool[depth.Length];for(int i=0;i<depth.Length;i++)depth[i]=float.NegativeInfinity;
            for(int pass=0;pass<2;pass++)for(int sub=0;sub<source.subMeshCount;sub++)
            {
                var surface=surfaces[sub];if(surface.Transparent!=(pass==1))continue;var idx=source.GetIndices(sub);
                for(int t=0;t+2<idx.Length;t+=3)
                {
                    int ia=idx[t],ib=idx[t+1],ic=idx[t+2];var a=positions[ia];var b=positions[ib];var c=positions[ic];if(Mathf.Abs(Vector3.Dot(Vector3.Cross(b-a,c-a),N[face]))<1e-8f)continue;
                    Vector2 Project(Vector3 p)=>Vector2.one*Padding+Projection(p,face,source.bounds)*(Tile-2*Padding-1);
                    var pa=Project(a);var pb=Project(b);var pc=Project(c);double det=(pb.y-pc.y)*(pa.x-pc.x)+(pc.x-pb.x)*(pa.y-pc.y);if(Math.Abs(det)<1e-8)continue;
                    int minx=Mathf.Max(Padding,Mathf.FloorToInt(Mathf.Min(pa.x,Mathf.Min(pb.x,pc.x)))),maxx=Mathf.Min(Tile-Padding-1,Mathf.CeilToInt(Mathf.Max(pa.x,Mathf.Max(pb.x,pc.x)))),miny=Mathf.Max(Padding,Mathf.FloorToInt(Mathf.Min(pa.y,Mathf.Min(pb.y,pc.y)))),maxy=Mathf.Min(Tile-Padding-1,Mathf.CeilToInt(Mathf.Max(pa.y,Mathf.Max(pb.y,pc.y))));
                    for(int y=miny;y<=maxy;y++)for(int x=minx;x<=maxx;x++)
                    {
                        double wa=((pb.y-pc.y)*(x-pc.x)+(pc.x-pb.x)*(y-pc.y))/det,wb=((pc.y-pa.y)*(x-pc.x)+(pa.x-pc.x)*(y-pc.y))/det,wc=1-wa-wb;if(wa<-.000001||wb<-.000001||wc<-.000001)continue;float z=Vector3.Dot(a,N[face])*(float)wa+Vector3.Dot(b,N[face])*(float)wb+Vector3.Dot(c,N[face])*(float)wc;int pixel=y*Tile+x;if(z<depth[pixel])continue;int at=(face/3*Tile+y)*AtlasWidth+(face%3*Tile+x);surface.Sample(uv[ia]*(float)wa+uv[ib]*(float)wb+uv[ic]*(float)wc,out var color,out var materialMask,out float opacity);if(opacity<=.0001f)continue;if(surface.Transparent&&covered[pixel]){Color baseLinear=((Color)albedo[at]).linear,glassLinear=((Color)color).linear;Color composited=Color.LerpUnclamped(baseLinear,glassLinear,opacity).gamma;composited.a=1;albedo[at]=composited;masks[at]=Color.LerpUnclamped(masks[at],materialMask,opacity);}else{albedo[at]=color;masks[at]=materialMask;}depth[pixel]=z;covered[pixel]=true;
                    }
                }
            }
            var queue=new Queue<int>();for(int i=0;i<covered.Length;i++)if(covered[i]){queue.Enqueue(i);review.coveredAtlasPixels[face]++;}if(queue.Count==0)throw new InvalidOperationException("Original material view is empty for atlas face "+face);
            // Extend the actual closest source texel across tiny source gaps
            // and tile padding. Never introduce an arbitrary facade colour.
            while(queue.Count>0){int p=queue.Dequeue(),x=p%Tile,y=p/Tile;foreach(int offset in Neighbours){int q=p+offset;if(q<0||q>=covered.Length||covered[q]||(offset==-1&&x==0)||(offset==1&&x==Tile-1))continue;covered[q]=true;int from=(face/3*Tile+y)*AtlasWidth+face%3*Tile+x,to=(face/3*Tile+q/Tile)*AtlasWidth+face%3*Tile+q%Tile;albedo[to]=albedo[from];masks[to]=masks[from];queue.Enqueue(q);}}
        }
        byte[] Png(Color32[] pixels){var texture=new Texture2D(AtlasWidth,AtlasHeight,TextureFormat.RGBA32,false,true);texture.SetPixels32(pixels);texture.Apply(false);var bytes=texture.EncodeToPNG();UnityEngine.Object.DestroyImmediate(texture);return bytes;}albedoPng=Png(albedo);maskPng=Png(masks);
    }
    // All loft faces reuse the exact same ring coordinates. Compare their
    // actual float bits; quantising a short original cornice edge can falsely
    // merge two different corners and manufacture a non-manifold diagnosis.
    static string Key(Vector3 p)=>BitConverter.ToInt32(BitConverter.GetBytes(p.x),0)+","+BitConverter.ToInt32(BitConverter.GetBytes(p.y),0)+","+BitConverter.ToInt32(BitConverter.GetBytes(p.z),0);
}
#endif

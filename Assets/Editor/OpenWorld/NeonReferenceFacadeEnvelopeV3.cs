#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Offline source-derived closed envelope and six orthographic material views.
// Source geometry is CPU-side; imported texture reads require real graphics. This code is an explicit
// baker, never a player fallback, an importer callback or an asset-load hook.
public static class NeonReferenceFacadeEnvelopeV3
{
    public const int PolicyVersion=3,Tile=512,Padding=12,AtlasWidth=Tile*3,AtlasHeight=Tile*2;
    [Serializable] public sealed class Review
    {public int selectedLoftTriangles;public int originalProfileRings,selectedProfileRings,profileSampleTests;public float profileErrorLimit,maximumMeasuredSectionError;public string profileSampling="All original source ring heights and each adjacent midpoint; measured sections only, not a continuous analytic error bound";public int sourceTriangles,resultTriangles,sliceRings,unpairedEdges,unbalancedDirectedEdges,degenerateTriangles;public float maximumBoundsExcess;public double enclosedSignedVolume;public bool closed;public int[] coveredAtlasPixels=new int[6];}
    public sealed class Result {public Mesh Mesh;public byte[] AlbedoPng,MaskPng;public Review Evidence;}
    sealed class Ring {public float Y;public Vector2 Center;public List<Vector2> P;}
    readonly struct Edge:IEquatable<Edge>
    {readonly string A,B;public Edge(Vector3 a,Vector3 b){string x=Key(a),y=Key(b);if(StringComparer.Ordinal.Compare(x,y)<0){A=x;B=y;}else{A=y;B=x;}}public bool Equals(Edge e)=>A==e.A&&B==e.B;public override bool Equals(object e)=>e is Edge q&&Equals(q);public override int GetHashCode()=>(A.GetHashCode()*397)^B.GetHashCode();}
    // Actual imported glTFast ShaderGraph textures may be non-readable GLB
    // subassets. Copy their current GPU-sampled linear values without changing
    // the source importer, sampler, pixels or material. Requires real graphics.
    sealed class Pixels
    {
        public readonly int W,H;readonly Color[] raw;readonly TextureWrapMode wu,wv;
        public Pixels(Texture texture)
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null||QualitySettings.activeColorSpace!=ColorSpace.Linear)throw new InvalidOperationException("Graphics-enabled linear reference-facade bake required; no nographics fallback");
            W=Mathf.Min(texture.width,1024);H=Mathf.Min(texture.height,1024);wu=texture.wrapModeU;wv=texture.wrapModeV;
            var previous=RenderTexture.active;bool srgb=GL.sRGBWrite;RenderTexture rt=null;Texture2D cpu=null;
            try
            {
                rt=RenderTexture.GetTemporary(W,H,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);GL.sRGBWrite=false;Graphics.Blit(texture,rt);RenderTexture.active=rt;
                cpu=new Texture2D(W,H,TextureFormat.RGBAFloat,false,true);cpu.ReadPixels(new Rect(0,0,W,H),0,0,false);cpu.Apply(false,false);raw=cpu.GetPixels();
                foreach(var c in raw)if(!float.IsFinite(c.r)||!float.IsFinite(c.g)||!float.IsFinite(c.b)||!float.IsFinite(c.a))throw new InvalidOperationException("Nonfinite actual imported texture sample");
            }
            finally{RenderTexture.active=previous;GL.sRGBWrite=srgb;if(cpu!=null)UnityEngine.Object.DestroyImmediate(cpu);if(rt!=null)RenderTexture.ReleaseTemporary(rt);}
        }
        static int Index(int i,int size,TextureWrapMode mode)
        {
            if(mode==TextureWrapMode.Clamp)return Mathf.Clamp(i,0,size-1);
            if(mode==TextureWrapMode.MirrorOnce)return Mathf.Clamp(i<0?-i-1:i,0,size-1);
            if(mode==TextureWrapMode.Mirror){int q=(i%(2*size)+2*size)%(2*size);return q<size?q:2*size-1-q;}
            if(mode!=TextureWrapMode.Repeat)throw new InvalidOperationException("Unsupported actual texture wrap mode");return(i%size+size)%size;
        }
        public Color Sample(Vector2 uv)
        {float x=uv.x*W-.5f,y=uv.y*H-.5f;int ix=Mathf.FloorToInt(x),iy=Mathf.FloorToInt(y);float fx=x-ix,fy=y-iy;Color A(int u,int v)=>raw[Index(v,H,wv)*W+Index(u,W,wu)];return Color.LerpUnclamped(Color.LerpUnclamped(A(ix,iy),A(ix+1,iy),fx),Color.LerpUnclamped(A(ix,iy+1),A(ix+1,iy+1),fx),fy);}
    }
    sealed class Surface
    {
        readonly Pixels Base,Mask,Occlusion;readonly Color Factor;readonly Vector2 BaseScale,BaseOffset,MaskScale,MaskOffset,OccScale,OccOffset;
        readonly float Metallic,Roughness,OcclusionStrength,Cutoff;public readonly bool Transparent;public readonly int BaseUv,MaskUv,OccUv;
        public Surface(Material m,Dictionary<Texture,Pixels> cache)
        {
            if(m==null||m.shader==null||!m.shader.isSupported||m.GetTag("RenderPipeline",true,"")!="UniversalPipeline"||!m.HasProperty("baseColorFactor")||!m.HasProperty("metallicFactor")||!m.HasProperty("roughnessFactor"))throw new InvalidOperationException("Actual supported glTFast URP metallic-roughness material required; V2 URP-name assumptions are forbidden");
            Pixels Read(string property,out int channel)
            {
                float selected=m.HasProperty(property+"_texCoord")?m.GetFloat(property+"_texCoord"):0;channel=(int)selected;if(selected!=channel||channel<0||channel>7)throw new InvalidOperationException("Invalid actual source UV channel: "+property);
                if(m.HasProperty(property+"_Rotation")&&m.GetVector(property+"_Rotation")!=Vector4.zero)throw new InvalidOperationException("Rotated glTF texture transform requires a separately reviewed decoder");
                var t=m.HasProperty(property)?m.GetTexture(property):null;if(t==null)return null;if(!cache.TryGetValue(t,out var p))cache.Add(t,p=new Pixels(t));return p;
            }
            if(m.HasProperty("transmissionFactor")&&m.GetFloat("transmissionFactor")!=0)throw new InvalidOperationException("Nonzero transmission is outside the far-facade contract");
            if(m.HasProperty("emissiveFactor")){var e=m.GetColor("emissiveFactor");if(e.r!=0||e.g!=0||e.b!=0)throw new InvalidOperationException("Nonzero source emission requires an actual emission atlas, never silently discard it");}
            Base=Read("baseColorTexture",out BaseUv);Mask=Read("metallicRoughnessTexture",out MaskUv);Occlusion=Read("occlusionTexture",out OccUv);
            BaseScale=m.GetTextureScale("baseColorTexture");BaseOffset=m.GetTextureOffset("baseColorTexture");MaskScale=m.GetTextureScale("metallicRoughnessTexture");MaskOffset=m.GetTextureOffset("metallicRoughnessTexture");OccScale=m.GetTextureScale("occlusionTexture");OccOffset=m.GetTextureOffset("occlusionTexture");
            // Pinned glTFast ShaderGraphMaterialGenerator stores baseColorLinear.gamma.
            Factor=m.GetColor("baseColorFactor").linear;Metallic=m.GetFloat("metallicFactor");Roughness=m.GetFloat("roughnessFactor");OcclusionStrength=m.HasProperty("occlusionTexture_strength")?m.GetFloat("occlusionTexture_strength"):1;
            Transparent=m.HasProperty("_Surface")&&m.GetFloat("_Surface")>.5f;Cutoff=m.HasProperty("alphaCutoff")?m.GetFloat("alphaCutoff"):0;
        }
        public void Sample(Vector2 baseUv,Vector2 maskUv,Vector2 occUv,out Color32 albedo,out Color32 mask,out float opacity)
        {
            Color tex=Base?.Sample(Vector2.Scale(baseUv,BaseScale)+BaseOffset)??Color.white;Color linear=tex*Factor;opacity=Transparent?Mathf.Clamp01(linear.a):1;if(Cutoff>0&&linear.a<Cutoff)opacity=0;
            linear.a=1;var srgb=linear.gamma;srgb.a=1;albedo=srgb;
            var mr=Mask?.Sample(Vector2.Scale(maskUv,MaskScale)+MaskOffset)??Color.white;float occ=Occlusion==null?1:Mathf.Lerp(1,Occlusion.Sample(Vector2.Scale(occUv,OccScale)+OccOffset).r,OcclusionStrength);
            mask=new Color(Mathf.Clamp01(mr.b*Metallic),Mathf.Clamp01(occ),0,Mathf.Clamp01(1-mr.g*Roughness));
        }
    }
    static readonly Vector3[] U={Vector3.right,Vector3.back,Vector3.left,Vector3.forward,Vector3.right,Vector3.right};
    static readonly Vector3[] V={Vector3.up,Vector3.up,Vector3.up,Vector3.up,Vector3.back,Vector3.forward};
    static readonly Vector3[] N={Vector3.forward,Vector3.right,Vector3.back,Vector3.left,Vector3.up,Vector3.down};
    static readonly int[] Neighbours={-1,1,-Tile,Tile};
    public static Result Build(Mesh source,Material[] materials)
    {
        var review=new Review();var vertices=source.vertices;var indices=new List<int>();for(int sub=0;sub<source.subMeshCount;sub++)indices.AddRange(source.GetIndices(sub));review.sourceTriangles=indices.Count/3;var bounds=source.bounds;
        var heights=new SortedSet<float>{bounds.min.y,bounds.max.y};for(float h=bounds.min.y+1.2f;h<bounds.max.y;h+=1.2f)heights.Add(h);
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
        rings=SelectProfileRings(rings,review);review.sliceRings=rings.Count;var positions=new List<Vector3>();var uv=new List<Vector2>();var normals=new List<Vector3>();var triangles=new List<int>();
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
        var mesh=new Mesh{name=source.name+" source-derived closed envelope",indexFormat=positions.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};mesh.SetVertices(positions);mesh.SetNormals(normals);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();mesh.RecalculateTangents();review.selectedLoftTriangles=triangles.Count/3;
        // No per-face post-planar simplification: each selected complete ring is shared
        // by both adjacent loft strips, preserving exact boundary triangulation.
        review.resultTriangles=triangles.Count/3;
        var edgeCounts=new Dictionary<Edge,int>();var edgeBalance=new Dictionary<Edge,int>();for(int i=0;i<triangles.Count;i+=3){var a=positions[triangles[i]];var b=positions[triangles[i+1]];var c=positions[triangles[i+2]];review.enclosedSignedVolume+=Vector3.Dot(a,Vector3.Cross(b,c))/6.0;for(int j=0;j<3;j++){var p=positions[triangles[i+j]];var q=positions[triangles[i+(j+1)%3]];var e=new Edge(p,q);edgeCounts.TryGetValue(e,out int count);edgeCounts[e]=count+1;edgeBalance.TryGetValue(e,out int balance);edgeBalance[e]=balance+(StringComparer.Ordinal.Compare(Key(p),Key(q))<0?1:-1);}}foreach(int count in edgeCounts.Values)if(count!=2)review.unpairedEdges++;foreach(int balance in edgeBalance.Values)if(balance!=0)review.unbalancedDirectedEdges++;
        review.closed=review.unpairedEdges==0&&review.unbalancedDirectedEdges==0&&review.enclosedSignedVolume>0;foreach(var p in positions){var q=bounds.ClosestPoint(p);review.maximumBoundsExcess=Mathf.Max(review.maximumBoundsExcess,Vector3.Distance(p,q));}if(!review.closed||review.maximumBoundsExcess>.0001f||review.resultTriangles>=review.sourceTriangles*.55f)throw new InvalidOperationException("Source envelope failed closure/bounds/reduction check: "+JsonUtility.ToJson(review));
        BakeAtlas(source,materials,review,out byte[] albedo,out byte[] mask);return new Result{Mesh=mesh,AlbedoPng=albedo,MaskPng=mask,Evidence=review};
    }
    const float ProfileErrorLimit=.02f;
    sealed class SectionSample {public float Y;public int Split;public List<Vector2> P;}
    static List<Ring> SelectProfileRings(List<Ring> original,Review review)
    {
        review.originalProfileRings=original.Count;review.profileErrorLimit=ProfileErrorLimit;
        var samples=new List<SectionSample>();
        for(int i=0;i<original.Count;i++)
        {
            samples.Add(new SectionSample{Y=original[i].Y,Split=i,P=original[i].P});
            if(i+1<original.Count){float y=(original[i].Y+original[i+1].Y)*.5f;if(y>original[i].Y&&y<original[i+1].Y)samples.Add(new SectionSample{Y=y,Split=i+1,P=LoftSection(original[i],original[i+1],y)});}
        }
        var selected=new SortedSet<int>{0,original.Count-1};var stack=new Stack<(int A,int B)>();stack.Push((0,original.Count-1));
        while(stack.Count>0)
        {
            var range=stack.Pop();if(range.B-range.A<2)continue;float worst=0;int split=-1;
            foreach(var sample in samples)
            {
                if(sample.Y<=original[range.A].Y||sample.Y>=original[range.B].Y)continue;
                var candidate=LoftSection(original[range.A],original[range.B],sample.Y);float error=ContourError(sample.P,candidate);review.profileSampleTests++;
                int at=Mathf.Clamp(sample.Split,range.A+1,range.B-1);
                if(error>worst){worst=error;split=at;}
            }
            if(worst>ProfileErrorLimit)
            {
                if(split<=range.A||split>=range.B)throw new InvalidOperationException("Cannot split source profile interval safely");selected.Add(split);stack.Push((split,range.B));stack.Push((range.A,split));
            }
        }
        var indices=new List<int>(selected);var result=new List<Ring>();foreach(int i in indices)result.Add(original[i]);
        // Re-measure FINAL intervals against the frozen full source envelope.
        // These are all original heights+midpoints, not a claimed analytic
        // continuous Hausdorff bound. Native12view/closure/bounds stay mandatory.
        for(int i=0;i+1<indices.Count;i++)foreach(var sample in samples)
        {
            if(sample.Y<original[indices[i]].Y||sample.Y>original[indices[i+1]].Y)continue;
            float error=ContourError(sample.P,LoftSection(original[indices[i]],original[indices[i+1]],sample.Y));review.profileSampleTests++;review.maximumMeasuredSectionError=Mathf.Max(review.maximumMeasuredSectionError,error);if(!float.IsFinite(error)||error>ProfileErrorLimit+.000001f)throw new InvalidOperationException("Final selected source section exceeds measured2cm profile limit");
        }
        review.selectedProfileRings=result.Count;return result;
    }
    static List<Vector2> LoftSection(Ring a,Ring b,float y)
    {
        if(y==a.Y)return a.P;if(y==b.Y)return b.P;var points=new List<Vector2>();int i=0,j=0;
        Vector3 A(int id)=>new Vector3(a.P[id%a.P.Count].x,a.Y,a.P[id%a.P.Count].y);
        Vector3 B(int id)=>new Vector3(b.P[id%b.P.Count].x,b.Y,b.P[id%b.P.Count].y);
        void Face(Vector3 x,Vector3 z,Vector3 w){Slice(x,z,y,points);Slice(z,w,y,points);Slice(w,x,y,points);}
        // Identical angular correspondence to the actual mesh producer.
        while(i<a.P.Count||j<b.P.Count)
        {
            float nextA=i+1<a.P.Count?Angle(a.P[i+1]-a.Center):Mathf.PI*2,nextB=j+1<b.P.Count?Angle(b.P[j+1]-b.Center):Mathf.PI*2;
            if(i<a.P.Count&&(j>=b.P.Count||nextA<=nextB)){Face(A(i),B(j),A(i+1));i++;}else{Face(A(i),B(j),B(j+1));j++;}
        }
        var hull=Hull(points);if(hull.Count<3)throw new InvalidOperationException("Actual candidate source loft section is degenerate");return hull;
    }
    static float ContourError(List<Vector2> a,List<Vector2> b)
    {
        float maximum=0;
        float Distance(Vector2 p,List<Vector2> polygon)
        {
            float distance=float.PositiveInfinity;
            for(int i=0;i<polygon.Count;i++){var x=polygon[i];var edge=polygon[(i+1)%polygon.Count]-x;float t=edge.sqrMagnitude>0?Mathf.Clamp01(Vector2.Dot(p-x,edge)/edge.sqrMagnitude):0;distance=Mathf.Min(distance,Vector2.Distance(p,x+edge*t));}return distance;
        }
        foreach(var p in a)maximum=Mathf.Max(maximum,Distance(p,b));foreach(var p in b)maximum=Mathf.Max(maximum,Distance(p,a));return maximum;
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
        var cache=new Dictionary<Texture,Pixels>();var surfaces=new Surface[materials.Length];for(int i=0;i<surfaces.Length;i++)surfaces[i]=new Surface(materials[i],cache);var positions=source.vertices;var channels=new List<Vector4>[8];for(int channel=0;channel<8;channel++){channels[channel]=new List<Vector4>();source.GetUVs(channel,channels[channel]);}var albedo=new Color32[AtlasWidth*AtlasHeight];var masks=new Color32[albedo.Length];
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
                        double wa=((pb.y-pc.y)*(x-pc.x)+(pc.x-pb.x)*(y-pc.y))/det,wb=((pc.y-pa.y)*(x-pc.x)+(pa.x-pc.x)*(y-pc.y))/det,wc=1-wa-wb;if(wa<-.000001||wb<-.000001||wc<-.000001)continue;float z=Vector3.Dot(a,N[face])*(float)wa+Vector3.Dot(b,N[face])*(float)wb+Vector3.Dot(c,N[face])*(float)wc;int pixel=y*Tile+x;if(z<depth[pixel])continue;int at=(face/3*Tile+y)*AtlasWidth+(face%3*Tile+x);Vector2 SourceUv(int channel){var values=channels[channel];if(values.Count==0&&channel==0)return Vector2.zero;if(values.Count!=positions.Length)throw new InvalidOperationException("Actual selected source UV stream missing: "+channel);var q=values[ia]*(float)wa+values[ib]*(float)wb+values[ic]*(float)wc;return new Vector2(q.x,q.y);}surface.Sample(SourceUv(surface.BaseUv),SourceUv(surface.MaskUv),SourceUv(surface.OccUv),out var color,out var materialMask,out float opacity);if(opacity<=.0001f)continue;if(surface.Transparent&&covered[pixel]){Color baseLinear=((Color)albedo[at]).linear,glassLinear=((Color)color).linear;Color composited=Color.LerpUnclamped(baseLinear,glassLinear,opacity).gamma;composited.a=1;albedo[at]=composited;masks[at]=Color.LerpUnclamped(masks[at],materialMask,opacity);}else{albedo[at]=color;masks[at]=materialMask;}depth[pixel]=z;covered[pixel]=true;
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

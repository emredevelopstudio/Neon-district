using System;
using System.Collections.Generic;
using UnityEngine;

// Immutable actual source envelopes. No layout/variant.Prepare calls here: this
// lookup is also used while the original urban body's spatial index is built.
public static class NeonMapBuildingPhysicalEnvelope
{
    public const string Policy="actual-all-lod-collider-same-body-envelope-v1";
    public const int Schema=1;
    [Serializable] public sealed class Record
    {
        public NeonMapBuildingVariantsBank.Assignment Original;
        public string SourceKind,SelectedTemplateId,ActualGeometrySha256;
        public Vector3 Min,Max;
        public int RendererParts,RenderedTriangles,SolidColliders;
    }
    public readonly struct Shape
    {
        public readonly Vector3 Min,Max;
        public readonly Vector2 Center,Size,Right,Front;
        public readonly bool Shared;
        public float Height=>Max.y;
        public float LocalFront=>Max.z;
        public Shape(NeonMapUrbanLayout.Building b,Vector3 min,Vector3 max,bool shared):this(b.Center,b.Front,b.Yaw,min,max,shared){}
        public Shape(NeonMapBuildingVariantsBank.Assignment a,Vector3 min,Vector3 max):this(a.OriginalCenter,a.OriginalFront,a.OriginalYaw,min,max,true){}
        Shape(Vector2 originalCenter,Vector2 originalFront,float yaw,Vector3 min,Vector3 max,bool shared)
        {
            Min=min;Max=max;Shared=shared;Size=new Vector2(max.x-min.x,max.z-min.z);
            if(shared)
            {
                var q=Quaternion.Euler(0,yaw,0);var r=q*Vector3.right;var f=q*Vector3.forward;var c=q*((min+max)*.5f);
                Right=new Vector2(r.x,r.z);Front=new Vector2(f.x,f.z);Center=originalCenter+new Vector2(c.x,c.z);
            }
            else{Right=new Vector2(originalFront.y,-originalFront.x);Front=originalFront;Center=originalCenter;}
        }
        public Vector2[] Corners(float margin=0)
        {var a=Right*(Size.x*.5f+margin);var b=Front*(Size.y*.5f+margin);return new[]{Center-a-b,Center+a-b,Center+a+b,Center-a+b};}
        public bool Contains(Vector2 p,float margin)
        {var d=p-Center;return Mathf.Abs(Vector2.Dot(d,Right))<=Size.x*.5f+margin&&Mathf.Abs(Vector2.Dot(d,Front))<=Size.y*.5f+margin;}
    }
    static NeonMapBuildingVariantsBank bank;
    static bool prepared;
    static readonly Dictionary<string,Record> records=new Dictionary<string,Record>(StringComparer.Ordinal);
    static readonly Dictionary<string,Shape> shapes=new Dictionary<string,Shape>(StringComparer.Ordinal);
    static bool Finite(Vector3 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z);
    public static bool Enabled(NeonMapBuildingVariantsBank b)=>b!=null&&b.PhysicalEnvelopeSchema==Schema&&b.PhysicalEnvelopePolicy==Policy;
    public static Dictionary<string,Record> Validate(NeonMapBuildingVariantsBank b,bool editorAudit)
    {
        var result=new Dictionary<string,Record>(StringComparer.Ordinal);
        if(b==null||b.PhysicalEnvelopeSchema==0)
        {
            if(b!=null&&(!string.IsNullOrEmpty(b.PhysicalEnvelopePolicy)||(b.PhysicalEnvelopes!=null&&b.PhysicalEnvelopes.Length>0)))throw new InvalidOperationException("Legacy bank contains unversioned physical data.");
            return result;
        }
        if(!Enabled(b)||b.PhysicalEnvelopes==null||b.PhysicalEnvelopes.Length!=2595||(!editorAudit&&(!b.GeometryReviewed||!b.PhysicalEnvelopesReviewed||string.IsNullOrEmpty(b.PhysicalEnvelopeProofSha256)||string.IsNullOrEmpty(b.PhysicalEnvelopeProofPath))))throw new InvalidOperationException("Current explicit physical schema/full native review required.");
        foreach(var r in b.PhysicalEnvelopes)
        {
            if(r==null||r.Original==null||string.IsNullOrEmpty(r.Original.BuildingId)||!Finite(r.Min)||!Finite(r.Max)||r.Max.x<=r.Min.x||r.Max.z<=r.Min.z||r.Max.y<=r.Min.y||r.RendererParts<=0||r.RenderedTriangles<=0||r.SolidColliders!=1||string.IsNullOrEmpty(r.ActualGeometrySha256)||r.ActualGeometrySha256.Length!=64)throw new InvalidOperationException("Missing actual full-source physical envelope.");
            result.Add(r.Original.BuildingId,r);
        }
        return result;
    }
    static void Prepare()
    {if(prepared)return;if(NeonReferenceWorldRevision.Enabled){Select(null,false);return;}Select(Resources.Load<NeonMapBuildingVariantsBank>(NeonMapBuildingVariantsBank.ResourcePath),false);}
    public static void Select(NeonMapBuildingVariantsBank selected,bool editorAudit)
    {
#if !UNITY_EDITOR
        if(editorAudit)throw new InvalidOperationException("Unreviewed physical data is never a player fallback.");
#endif
        if(editorAudit&&Application.isPlaying)throw new InvalidOperationException("Physical candidate scope is Edit Mode only.");
        var next=Validate(selected,editorAudit);records.Clear();shapes.Clear();foreach(var p in next){records.Add(p.Key,p.Value);shapes.Add(p.Key,new Shape(p.Value.Original,p.Value.Min,p.Value.Max));}bank=selected;prepared=true;NeonMapGrassMask.Reset();
    }
    public static void Reset(){bank=null;prepared=false;records.Clear();shapes.Clear();NeonMapGrassMask.Reset();}
    public static Shape Legacy(NeonMapUrbanLayout.Building b)=>new Shape(b,new Vector3(-b.Size.x*.5f,0,-b.Size.y*.5f),new Vector3(b.Size.x*.5f,b.Height,b.Size.y*.5f),false);
    public static Shape For(NeonMapUrbanLayout.Building b)
    {
        if(b==null||!b.Placed)throw new ArgumentException("Placed body required.");Prepare();
        if(NeonReferenceWorldRevision.Enabled)
        {
            if(!b.ExternalModel)throw new InvalidOperationException("Reference world requires a direct measured modern source");
            if(shapes.TryGetValue(b.Id,out var existing))return existing;
            var source=Array.Find(NeonMapExternalBuildingBank.Load().Entries,e=>e.Id==b.SourceAssetId);if(source==null)throw new InvalidOperationException("Reference source identity missing");
            var half=source.Size*.5f;var shape=new Shape(b,source.BoundsCenter-half,source.BoundsCenter+half,true);shapes.Add(b.Id,shape);return shape;
        }
        if(!Enabled(bank))return Legacy(b);
        if(!records.TryGetValue(b.Id,out var r)||!NeonMapBuildingVariants.Matches(r.Original,b))throw new InvalidOperationException("Physical data no longer belongs to the original exact body: "+b.Id);
        return shapes[b.Id];
    }
    public static Shape ForRecord(NeonMapUrbanLayout.Building b,Record r)
    {if(r==null||!NeonMapBuildingVariants.Matches(r.Original,b))throw new InvalidOperationException("Foreign physical record.");return new Shape(b,r.Min,r.Max,true);}
    public static float Ground(NeonMapUrbanLayout.Building b,out float foundation)=>Ground(b,For(b),out foundation);
    public static float Ground(NeonMapUrbanLayout.Building b,Shape shape,out float foundation)
    {
        float ground=float.NegativeInfinity;foundation=float.PositiveInfinity;var q=Quaternion.Euler(0,b.Yaw,0);
        for(int sx=0;sx<2;sx++)for(int sz=0;sz<2;sz++)
        {
            var p=new Vector3(b.Center.x,0,b.Center.y)+q*new Vector3(sx==0?shape.Min.x:shape.Max.x,0,sz==0?shape.Min.z:shape.Max.z);
            float terrain=NeonExactMapTerrain.SurfaceHeight(p.x,p.z);ground=Mathf.Max(ground,terrain+.015f);foundation=Mathf.Min(foundation,terrain-.2f);
        }
        return ground;
    }
    public static bool Fits(NeonMapUrbanLayout layout,NeonMapBuildingVariantsBank selected,NeonMapBuildingVariantsBank.Template t,NeonMapBuildingVariantsBank.Assignment a,NeonMapUrbanLayout.Building b,Dictionary<string,Record> known)
    {
        if(!Enabled(selected))return Mathf.Max(Mathf.Abs(t.BoundsCenter.x-t.Size.x*.5f),Mathf.Abs(t.BoundsCenter.x+t.Size.x*.5f))*a.Scale<=b.Size.x*.5f&&Mathf.Max(Mathf.Abs(t.BoundsCenter.z-t.Size.z*.5f),Mathf.Abs(t.BoundsCenter.z+t.Size.z*.5f))*a.Scale<=b.Size.y*.5f;
        if(!known.TryGetValue(b.Id,out var r)||!NeonMapBuildingVariants.Matches(r.Original,b)||r.SelectedTemplateId!=t.Id||r.SourceKind!="variant"||BitConverter.SingleToInt32Bits(r.Original.Scale)!=BitConverter.SingleToInt32Bits(a.Scale))return false;
        var lo=(t.BoundsCenter-t.Size*.5f)*a.Scale;var hi=(t.BoundsCenter+t.Size*.5f)*a.Scale;
        if(lo.x<r.Min.x-.001f||lo.z<r.Min.z-.001f||hi.x>r.Max.x+.001f||hi.z>r.Max.z+.001f)return false;
        var s=ForRecord(b,r);return layout.ContainsFootprint(b.ParcelId,s.Center,s.Size,b.Yaw);
    }
}

using System.Collections.Generic;
using UnityEngine;

// Only individually fitted prefabs. The original steering/suspension hierarchy
// stays intact. Restoring a part restores its original renderer exactly.
[DefaultExecutionOrder(32100)]
public sealed class NeonVisualTuning : MonoBehaviour
{
    internal Bounds BodyBounds { get; private set; }
    internal string VehicleId { get; private set; }
    internal bool Ready => model != null && catalog != null;
    internal int LiveMeshCount => instances.Count;
    private NeonFittedVisualCatalog catalog;
    private NeonTuningProfile profile;
    private Transform model;
    private int[] displayLevels;
    private readonly Dictionary<string,MeshRenderer> renderers = new Dictionary<string,MeshRenderer>();
    private readonly HashSet<string> ambiguous = new HashSet<string>();
    private readonly Dictionary<MeshRenderer,bool> originals = new Dictionary<MeshRenderer,bool>();
    private readonly List<GameObject> instances = new List<GameObject>();
    private readonly Dictionary<int,List<GameObject>> bySlot = new Dictionary<int,List<GameObject>>();
    private readonly Dictionary<int,List<MeshRenderer>> hiddenBySlot = new Dictionary<int,List<MeshRenderer>>();
    private readonly int[] applied = new int[NeonVisualParts.Count];
    private NeonVisualParts.Point[] points;
    private int rimColor = -1;
    private bool catalogAttempted;
    internal NeonVisualParts.Point[] Points
    {
        get
        {
            if (!Ready) return null;
            if (points == null || points.Length != catalog.markers.Length) points = new NeonVisualParts.Point[catalog.markers.Length];
            for (int i=0;i<points.Length;i++)
            {
                var marker=catalog.markers[i]; var anchor=Find(marker.anchor);
                Vector3 p=anchor!=null?transform.InverseTransformPoint(anchor.transform.TransformPoint(marker.localPosition)):marker.localPosition;
                points[i]=new NeonVisualParts.Point(marker.slot,p,marker.normal,marker.label,anchor!=null?anchor.transform:null,marker.localPosition);
            }
            return points;
        }
    }
    internal NeonVisualParts.Point PointForView(int index,Camera camera)
    {
        var point=Points[index];var marker=catalog.markers[index];
        if(camera==null||string.IsNullOrEmpty(marker.oppositeAnchor))return point;
        var opposite=Find(marker.oppositeAnchor);if(opposite==null)return point;
        Vector3 position=transform.InverseTransformPoint(opposite.transform.TransformPoint(marker.oppositeLocalPosition));
        Vector3 eye=transform.InverseTransformPoint(camera.transform.position);
        float originalScore=Vector3.Dot(point.Normal,(eye-point.Position).normalized);
        float oppositeScore=Vector3.Dot(marker.oppositeNormal,(eye-position).normalized);
        return oppositeScore>originalScore?new NeonVisualParts.Point(point.Slot,position,marker.oppositeNormal,point.Label,opposite.transform,marker.oppositeLocalPosition):point;
    }
    private MeshRenderer Find(string name) => !string.IsNullOrEmpty(name) && !ambiguous.Contains(name) && renderers.TryGetValue(name,out var renderer)?renderer:null;
    private void Awake() => profile=GetComponent<NeonTuningProfile>();
    internal void ConfigureDisplay(GameObject vehicle,string id,int[] levels)
    { Clear(); VehicleId=id; model=vehicle.transform; displayLevels=levels; EnsureReady(); Refresh(); }
    internal static void ApplySavedDisplay(GameObject vehicle,string id)
    {
        if (!NeonVisualParts.EnabledFor(id)) return;
        var levels=NeonTuningProfile.ReadSavedLevels(id); bool used=false;
        for(int i=0;i<NeonVisualParts.Count;i++) used|=levels[61+i]>=3;
        if(used) vehicle.AddComponent<NeonVisualTuning>().ConfigureDisplay(vehicle,id,levels);
    }
    private void Update()
    {
        if(profile==null)return;
        if(VehicleId!=profile.VehicleId || catalog!=null && model==null){Clear();VehicleId=profile.VehicleId;}
        if(!Ready&&!catalogAttempted)EnsureReady(); if(Ready)Refresh();
    }
    internal void EnsureReady()
    {
        if(Ready)return;
        if(profile!=null)VehicleId=profile.VehicleId;
        catalogAttempted=true;
        catalog=NeonVisualParts.Catalog(VehicleId);
        if(!NeonVisualParts.Approved(catalog)){catalog=null;return;}
        if(model==null)model=transform.Find("Selected car - "+VehicleId);
        if(model==null&&VehicleId=="bmw")model=transform.Find("Imported BMW (visual)");
        if(model==null){catalogAttempted=false;return;}
        foreach(var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
        {if(renderers.ContainsKey(renderer.name))ambiguous.Add(renderer.name);else renderers.Add(renderer.name,renderer);}
        BodyBounds=catalog.bodyBounds;
        for(int i=0;i<applied.Length;i++)applied[i]=-1;
    }
    internal bool Available(int slot)
    {
        if(!Ready||slot<0||slot>=NeonVisualParts.Count)return false;
        foreach(var variant in catalog.variants)if(variant.slot==slot&&Valid(variant))return true;
        return false;
    }
    private bool Valid(NeonFittedVisualCatalog.Variant variant)
    {
        if(variant.saveId<3||variant.attachments==null||variant.attachments.Length==0)return false;
        foreach(var attachment in variant.attachments)
        {
            if(attachment.prefab==null||Find(attachment.anchor)==null)return false;
            foreach(string name in attachment.hiddenRenderers)if(Find(name)==null)return false;
        }
        return true;
    }
    private NeonFittedVisualCatalog.Variant Variant(int slot,int level)
    {
        if(Ready)foreach(var variant in catalog.variants)if(variant.slot==slot&&variant.saveId==level&&Valid(variant))return variant;
        return null;
    }
    internal string VariantName(int slot,int level)=>level==0?"Original":Variant(slot,level)?.label??"Alte Auswahl · Original angezeigt";
    internal string Description(int slot,int level)=>Variant(slot,level)?.description??"Originalteil des Fahrzeugs. Abbrechen stellt den eingebauten Zustand vollständig wieder her.";
    internal int[] VariantLevels(int slot)
    {
        var levels=new List<int>{0};
        if(Ready)foreach(var variant in catalog.variants)if(variant.slot==slot&&Valid(variant))levels.Add(variant.saveId);
        return levels.ToArray();
    }
    internal int SourceTriangles(int slot)
    {
        int count=0;
        if(Ready)foreach(var variant in catalog.variants)if(variant.slot==slot&&Valid(variant))
            foreach(var attachment in variant.attachments)foreach(var f in attachment.prefab.GetComponentsInChildren<MeshFilter>(true))
                if(f.sharedMesh!=null)for(int i=0;i<f.sharedMesh.subMeshCount;i++)count+=(int)f.sharedMesh.GetIndexCount(i)/3;
        return count;
    }
    internal int ChangedVertexCount(int slot)=>bySlot.TryGetValue(slot,out var parts)?parts.Count:0;
    internal void Refresh()
    {
        if(!Ready)return;
        for(int slot=0;slot<NeonVisualParts.Count;slot++)
        {
            int level=displayLevels!=null?displayLevels[61+slot]:profile?.GetLevel(61+slot)??0;
            if(applied[slot]==level)continue;
            RestoreSlot(slot);applied[slot]=level;
            var variant=Variant(slot,level);if(variant==null)continue;
            var parts=new List<GameObject>();var hidden=new List<MeshRenderer>();
            foreach(var attachment in variant.attachments)
            {
                var anchor=Find(attachment.anchor);var instance=Instantiate(attachment.prefab,anchor.transform,false);
                instance.name="ND fitted part / "+variant.label;
                instance.transform.localPosition=Vector3.zero;instance.transform.localRotation=Quaternion.identity;instance.transform.localScale=Vector3.one;
                foreach(var child in instance.GetComponentsInChildren<Transform>(true))child.gameObject.layer=anchor.gameObject.layer;
                parts.Add(instance);instances.Add(instance);
                foreach(string name in attachment.hiddenRenderers)
                {var renderer=Find(name);if(!originals.ContainsKey(renderer))originals.Add(renderer,renderer.enabled);renderer.enabled=false;hidden.Add(renderer);}
            }
            bySlot[slot]=parts;hiddenBySlot[slot]=hidden;rimColor=-1;
        }
        UpdateRimColor();
    }
    private void UpdateRimColor()
    {
        int color=displayLevels!=null?displayLevels[7]:profile?.GetLevel(7)??0;
        if(rimColor==color)return;rimColor=color;
        var colors=new[]{Color.white,new Color(.14f,.15f,.17f),new Color(.74f,.58f,.27f),new Color(.7f,.71f,.73f)};
        var block=new MaterialPropertyBlock();
        for(int slot=3;slot<=4;slot++)if(bySlot.TryGetValue(slot,out var parts))
            foreach(var part in parts)if(part!=null)foreach(var renderer in part.GetComponentsInChildren<MeshRenderer>())
            {
                if(color<=0||color>=colors.Length){renderer.SetPropertyBlock(null);continue;}
                block.Clear();block.SetColor("_BaseColor",colors[color]);block.SetColor("baseColorFactor",colors[color]);renderer.SetPropertyBlock(block);
            }
    }
    private void RestoreSlot(int slot)
    {
        if(bySlot.TryGetValue(slot,out var parts))foreach(var part in parts)
        {if(part!=null){part.SetActive(false);Destroy(part);}instances.Remove(part);}
        if(hiddenBySlot.TryGetValue(slot,out var hidden))foreach(var renderer in hidden)
            if(renderer!=null&&originals.TryGetValue(renderer,out bool enabled))renderer.enabled=enabled;
        bySlot.Remove(slot);hiddenBySlot.Remove(slot);
    }
    private void Clear()
    {
        for(int i=0;i<NeonVisualParts.Count;i++)RestoreSlot(i);
        originals.Clear();renderers.Clear();ambiguous.Clear();instances.Clear();catalog=null;model=null;points=null;rimColor=-1;catalogAttempted=false;
    }
    private void OnDestroy()=>Clear();
}

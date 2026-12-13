#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Proposed AUTHORING hook, before near-geometry baking. No runtime installer,
// new collider/light/interaction or vehicle/ownership/profile modification.
public static class NeonFontanellesLicensedFurnishing
{
    public static void Apply(GameObject house)
    {
        if(Application.isPlaying||house==null||house.GetComponent<NeonFontanellesHouse>()==null)
            throw new InvalidOperationException("Explicit Fontanelles authoring root required");
        if(house.transform.Find("Licensed Fontanelles visual furniture")!=null)
            throw new InvalidOperationException("Fresh unbatched architecture required");
        // The first replacement uses the already downloaded modern Poly Haven
        // CC0 cabinet. The original TV/screen and supporting collider remain.
        var cabinet=Resources.Load<GameObject>("VillaPremiumAssets/modern_wooden_cabinet/modern_wooden_cabinet_1k");
        if(cabinet==null)throw new InvalidOperationException("Actual licensed CC0 cabinet resource absent");
        var legacy=UniqueDirectRenderer(house.transform,"TV console");
        var legacyMesh=legacy.GetComponent<MeshFilter>()?.sharedMesh;
        if(legacyMesh==null||legacy.GetComponent<BoxCollider>()==null)
            throw new InvalidOperationException("Exact original TV console mesh/collider owner required before combine");
        var originalCollider=legacy.GetComponent<BoxCollider>();
        Vector3 originalCenter=originalCollider.center,originalSize=originalCollider.size;
        bool originalEnabled=originalCollider.enabled,originalTrigger=originalCollider.isTrigger;
        var originalPose=legacy.transform.localToWorldMatrix;
        var visualRoot=new GameObject("Licensed Fontanelles visual furniture");
        visualRoot.transform.SetParent(house.transform,false);
        GameObject model=null;
        try
        {
            model=PrefabUtility.InstantiatePrefab(cabinet,visualRoot.transform) as GameObject;
            if(model==null)throw new InvalidOperationException("Actual imported cabinet prefab instantiation failed");
            model.name="Fontanelles licensed modern TV console";
            model.transform.localPosition=Vector3.zero;
            model.transform.rotation=legacy.transform.rotation*Quaternion.Euler(0,90,0);
            // The original cabinet includes three decorative drawer/door clips.
            // This new static furnishing keeps the imported default pose. Strip
            // animation only from this owned clone; source clips and existing
            // villa interactions are never changed.
            if(model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length!=0)
                throw new InvalidOperationException("Static cabinet cannot contain a skinned source mesh");
            var sourcePoses=new Dictionary<Transform,Matrix4x4>();
            foreach(var node in model.GetComponentsInChildren<Transform>(true))sourcePoses.Add(node,node.localToWorldMatrix);
            foreach(var animator in model.GetComponentsInChildren<Animator>(true))UnityEngine.Object.DestroyImmediate(animator);
            foreach(var pose in sourcePoses)if(pose.Key==null||pose.Key.localToWorldMatrix!=pose.Value)
                throw new InvalidOperationException("Removing the imported cabinet animator changed its default node pose");
            foreach(var component in model.GetComponentsInChildren<Component>(true))
            {
                if(component==null)throw new InvalidOperationException("Missing source component");
                // No new gameplay behaviour can enter a furnished house through
                // this presentation-only replacement. Fail instead of stripping
                // unknown scripts or running a source animation.
                if(component is MonoBehaviour||component is Rigidbody||component is Light||component is Camera||component is Animation||component is Animator)
                    throw new InvalidOperationException("Cabinet source contains a nonvisual component: "+component.GetType().Name);
            }
            foreach(var collision in model.GetComponentsInChildren<Collider>(true))UnityEngine.Object.DestroyImmediate(collision);
            var renderers=model.GetComponentsInChildren<MeshRenderer>(true);
            if(renderers.Length==0)throw new InvalidOperationException("Cabinet source has no original mesh renderers");
            foreach(var renderer in renderers)
            {
                if(!renderer.enabled||!renderer.gameObject.activeInHierarchy||renderer.GetComponent<MeshFilter>()?.sharedMesh==null)
                    throw new InvalidOperationException("Every original cabinet renderer must be active and geometrically defined");
                foreach(var material in renderer.sharedMaterials)
                    if(material==null||material.shader==null)throw new InvalidOperationException("Cabinet original material/shader absent");
            }
            var target=legacyMesh.bounds;
            Bounds before=BoundsIn(renderers,legacy.transform);
            if(before.size.x<=0||before.size.y<=0||before.size.z<=0)throw new InvalidOperationException("Finite nonempty source bounds required");
            float scale=Mathf.Min(target.size.x/before.size.x,Mathf.Min(target.size.y/before.size.y,target.size.z/before.size.z));
            if(float.IsNaN(scale)||float.IsInfinity(scale)||scale<=0)throw new InvalidOperationException("Invalid uniform fit");
            model.transform.localScale*=scale;
            var fitted=BoundsIn(renderers,legacy.transform);
            var desired=new Vector3(target.center.x,target.min.y+fitted.extents.y,target.center.z);
            model.transform.position+=legacy.transform.TransformVector(desired-fitted.center);
            fitted=BoundsIn(renderers,legacy.transform);
            const float epsilon=.0001f;
            if(fitted.min.x<target.min.x-epsilon||fitted.min.y<target.min.y-epsilon||fitted.min.z<target.min.z-epsilon||fitted.max.x>target.max.x+epsilon||fitted.max.y>target.max.y+epsilon||fitted.max.z>target.max.z+epsilon)
                throw new InvalidOperationException("Replacement escapes original oriented visual footprint");
            // Do not shrink the support surface into a tiny object or leave the
            // original TV floating. Unsuitable resource proportions fail closed.
            if(fitted.size.y<target.size.y*.90f||fitted.size.z<target.size.z*.80f)
                throw new InvalidOperationException("Cabinet aspect cannot support this original TV console footprint without distortion");
            if(originalCollider.center!=originalCenter||originalCollider.size!=originalSize||originalCollider.enabled!=originalEnabled||originalCollider.isTrigger!=originalTrigger||legacy.transform.localToWorldMatrix!=originalPose)
                throw new InvalidOperationException("Original console collision/pose changed");
            // Editor Prepare previously combined disabled renderers too. Remove
            // ONLY this original visual component so its faces cannot be baked
            // underneath the replacement. Keep MeshFilter/transform/collider.
            UnityEngine.Object.DestroyImmediate(legacy);
            Debug.Log("FONTANELLES LICENSED VISUAL: one actual Poly Haven CC0 cabinet; uniform scale="+scale.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"; original oriented footprint/support/TV/collider/pose retained. Native/visual acceptance still required.");
        }
        catch{UnityEngine.Object.DestroyImmediate(visualRoot);throw;}
        NeonFontanellesRoomFurnishings.Apply(house);
    }
    static MeshRenderer UniqueDirectRenderer(Transform root,string name)
    {
        MeshRenderer result=null;
        foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            if(renderer.name!=name||renderer.transform.parent!=root)continue;
            if(result!=null)throw new InvalidOperationException("Ambiguous original authoring object: "+name);
            result=renderer;
        }
        if(result==null||!result.enabled)throw new InvalidOperationException("Original unbatched renderer unavailable: "+name);
        return result;
    }
    static Bounds BoundsIn(IReadOnlyList<MeshRenderer> renderers,Transform frame)
    {
        Bounds result=default;bool found=false;
        foreach(var renderer in renderers)
        {
            var bounds=renderer.GetComponent<MeshFilter>().sharedMesh.bounds;
            var matrix=frame.worldToLocalMatrix*renderer.transform.localToWorldMatrix;
            for(int corner=0;corner<8;corner++)
            {
                var point=matrix.MultiplyPoint3x4(bounds.center+Vector3.Scale(bounds.extents,new Vector3((corner&1)==0?-1:1,(corner&2)==0?-1:1,(corner&4)==0?-1:1)));
                if(float.IsNaN(point.x)||float.IsNaN(point.y)||float.IsNaN(point.z)||float.IsInfinity(point.x)||float.IsInfinity(point.y)||float.IsInfinity(point.z))throw new InvalidOperationException("Nonfinite source bounds");
                if(!found){result=new Bounds(point,Vector3.zero);found=true;}else result.Encapsulate(point);
            }
        }
        return result;
    }
}
#endif

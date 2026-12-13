using System.Collections.Generic;
using UnityEngine;

// Exhibition identity is separate from owned garage vehicles and never changes the driving chassis.
internal sealed class NeonDealerExhibit : MonoBehaviour
{
    private static readonly List<NeonDealerExhibit> Active = new List<NeonDealerExhibit>();
    internal NeonDestinations.Site Site { get; private set; }
    internal string Model { get; private set; }
    internal int Slot { get; private set; }
    internal BoxCollider Body { get; private set; }
    internal NeonUsedCarMarket.Offer UsedOffer { get; private set; }
    internal void Initialize(NeonDestinations.Site site, string model, int slot, BoxCollider body,
        NeonUsedCarMarket.Offer usedOffer = null)
    { Site=site;Model=model;Slot=slot;Body=body;UsedOffer=usedOffer; }
    private void OnEnable() => Active.Add(this);
    private void OnDisable() => Active.Remove(this);
    internal static NeonDealerExhibit Nearby(Camera camera,Transform walker)
    {
        if(camera==null || walker==null)return null;
        float nearest=4.2f*4.2f;
        NeonDealerExhibit result=null;
        foreach(var exhibit in Active)
        {
            if(exhibit.Body==null || exhibit.Site==null)continue;
            Vector3 eye=camera.transform.position;
            Vector3 target=exhibit.Body.bounds.center;
            target.y=Mathf.Clamp(eye.y,exhibit.Body.bounds.min.y+.35f,exhibit.Body.bounds.max.y-.1f);
            Vector3 delta=target-eye;
            float distance=(exhibit.Body.ClosestPoint(eye)-eye).sqrMagnitude;
            if(distance>=nearest || Mathf.Abs(eye.y-exhibit.Body.bounds.center.y)>2.1f || Vector3.Dot(camera.transform.forward,delta.normalized)<.65f)continue;
            if(Physics.Linecast(eye,target,out var hit,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                !hit.transform.IsChildOf(exhibit.transform) && !hit.transform.IsChildOf(walker))continue;
            nearest=distance;result=exhibit;
        }
        return result;
    }
}

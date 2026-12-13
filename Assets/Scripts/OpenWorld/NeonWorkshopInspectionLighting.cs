using UnityEngine;

// A bounded camera-side fill for inspecting the actual cabin/engine/cargo
// geometry. It never changes the world's sun, exposure or saved graphics.
[DefaultExecutionOrder(32200)]
public sealed class NeonWorkshopInspectionLighting : MonoBehaviour
{
    VehicleTuning shop;
    Light fill;
    public bool Active=>fill!=null&&fill.enabled;
    void Awake()=>shop=GetComponent<VehicleTuning>();
    void LateUpdate()
    {
        var openings=GetComponent<NeonVehicleOpenings>();
        bool active=openings!=null&&openings.Ready&&shop!=null&&shop.VisualWorkshopOpen&&!shop.WorkshopTransitioning&&shop.InspectionCamera!=null;
        if(!active){if(fill!=null)fill.enabled=false;return;}
        if(fill==null)
        {
            var go=new GameObject("Workshop inspection fill");go.transform.SetParent(transform,false);
            fill=go.AddComponent<Light>();fill.type=LightType.Spot;fill.color=new Color(.91f,.95f,1f);
            fill.range=6f;fill.spotAngle=85;fill.innerSpotAngle=55;fill.intensity=2f;fill.shadows=LightShadows.None;
        }
        var camera=shop.InspectionCamera.transform;
        fill.transform.position=camera.position-camera.right*.65f+camera.up*.6f;
        fill.transform.rotation=Quaternion.LookRotation(shop.InspectionTarget-fill.transform.position,Vector3.up);
        fill.enabled=true;
    }
    void OnDisable(){if(fill!=null)fill.enabled=false;}
    void OnDestroy(){if(fill!=null)Destroy(fill.gameObject);}
}

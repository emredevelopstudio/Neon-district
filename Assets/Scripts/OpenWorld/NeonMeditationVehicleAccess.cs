using UnityEngine;
using UnityEngine.SceneManagement;

// The second residence uses the same driver and garage controller. Its
// trigger is defined in property-local coordinates and sampled in physics time.
[RequireComponent(typeof(VillaGarageTransition),typeof(Rigidbody),typeof(GarageFirstPerson))]
public sealed class NeonMeditationVehicleAccess : MonoBehaviour
{
    private VillaGarageTransition transition;
    private Rigidbody body;
    private GarageFirstPerson walker;
    private PrototypeCarController car;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Subscribe(){SceneManager.sceneLoaded-=Install;SceneManager.sceneLoaded+=Install;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallCurrent(){Install(SceneManager.GetActiveScene(),LoadSceneMode.Single);}
    private static void Install(Scene scene,LoadSceneMode mode)
    {
        if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity")return;
        var current=FindFirstObjectByType<PrototypeCarController>();
        if(current!=null && current.GetComponent<NeonMeditationVehicleAccess>()==null)
            current.gameObject.AddComponent<NeonMeditationVehicleAccess>();
    }
    private void Awake(){transition=GetComponent<VillaGarageTransition>();body=GetComponent<Rigidbody>();walker=GetComponent<GarageFirstPerson>();car=GetComponent<PrototypeCarController>();}
    private void FixedUpdate()
    {
        if(transition==null || transition.InVilla || transition.IsEntrySequencePlaying || transition.IsDirectDrivePending ||
           walker==null || walker.IsOnFoot || walker.VehicleMenuOpen || car==null || !car.isActiveAndEnabled ||
           Time.timeScale<=0f || NeonPauseMenu.IsPaused)return;
        Vector3 p=NeonMeditationVilla.Local(body.position);
        Vector3 v=Quaternion.Inverse(NeonMeditationVilla.Rotation)*body.linearVelocity;
        Vector3 heading=Quaternion.Inverse(NeonMeditationVilla.Rotation)*transform.forward;
        if(heading.z<.7f || v.z<-.25f || p.y < -1f || p.y > 4f)return;
        // Clip the next physics segment against the short approach interval.
        float end=p.z+v.z*Time.fixedDeltaTime;
        if(Mathf.Max(p.z,end)<-24f || Mathf.Min(p.z,end)>-18f)return;
        float z=Mathf.Clamp(p.z,-24f,-18f);
        float t=Mathf.Abs(end-p.z)<.001f?0f:Mathf.Clamp01((z-p.z)/(end-p.z));
        if(Mathf.Abs(p.x+v.x*Time.fixedDeltaTime*t)>2.5f)return;
        var tuning=GetComponent<VehicleTuning>();if(tuning!=null && tuning.ShopOpen)return;
        var map=FindFirstObjectByType<NeonWorldMap>();if(map!=null && map.IsOpen)return;
        transition.EnterMeditation();
    }
}

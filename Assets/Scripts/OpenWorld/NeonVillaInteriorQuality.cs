using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Spend available rendering headroom on a sharper interior. This temporary
// pipeline never rewrites the user's graphics preset or authored URP asset.
public sealed class NeonVillaInteriorQuality : MonoBehaviour
{
    private UniversalRenderPipelineAsset baseline,interior;
    private GarageFirstPerson walker;
    private VillaGarageTransition transition;
    private float average,settleUntil,nextAdjustment;
    public float ActiveRenderScale=>interior!=null?interior.renderScale:0f;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initial(){Install(SceneManager.GetActiveScene(),LoadSceneMode.Single);}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Subscribe(){SceneManager.sceneLoaded-=Install;SceneManager.sceneLoaded+=Install;}
    private static void Install(Scene scene,LoadSceneMode mode)
    {
        if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity")return;
        foreach(var root in scene.GetRootGameObjects())if(root.GetComponentInChildren<NeonVillaInteriorQuality>(true)!=null)return;
        var go=new GameObject("Adaptive villa clarity");SceneManager.MoveGameObjectToScene(go,scene);go.AddComponent<NeonVillaInteriorQuality>();
    }
    private void Update()
    {
        // Native Ultra already renders at 100%. Cloning its pipeline would
        // disconnect the live frame budget as soon as the driver steps outside.
        if(NeonGraphicsPresentation.NativeBudgetLevel>=0){Release();return;}
        if(transition==null){var car=FindFirstObjectByType<PrototypeCarController>();if(car!=null){transition=car.GetComponent<VillaGarageTransition>();walker=car.GetComponent<GarageFirstPerson>();}}
        bool inside=transition!=null && transition.InVilla && walker!=null && walker.IsOnFoot && QualitySettings.GetQualityLevel()>=2;
        if(!inside){Release();return;}
        if(interior!=null && QualitySettings.renderPipeline!=interior)Release(); // settings changed
        if(interior==null)
        {
            baseline=(QualitySettings.renderPipeline!=null?QualitySettings.renderPipeline:GraphicsSettings.defaultRenderPipeline) as UniversalRenderPipelineAsset;
            if(baseline==null)return;
            interior=Instantiate(baseline);interior.name="Neon temporary villa clarity";interior.hideFlags=HideFlags.HideAndDontSave;
            QualitySettings.renderPipeline=interior;settleUntil=Time.unscaledTime+8f;nextAdjustment=settleUntil;average=0f;
        }
        if(NeonPauseMenu.IsPaused || Time.unscaledTime<settleUntil)return;
        float dt=Mathf.Min(.25f,Time.unscaledDeltaTime);average=average==0?dt:Mathf.Lerp(average,dt,.025f);
        if(Time.unscaledTime<nextAdjustment)return;nextAdjustment=Time.unscaledTime+4f;
        float scale=interior.renderScale;
        if(average<.025f)scale+=.05f;else if(average>.035f)scale-=.05f;
        interior.renderScale=Mathf.Clamp(scale,Mathf.Min(1f,baseline.renderScale),Mathf.Max(1f,baseline.renderScale));
    }
    private void Release()
    {
        if(interior==null)return;if(QualitySettings.renderPipeline==interior)QualitySettings.renderPipeline=baseline;
        Destroy(interior);interior=null;baseline=null;
    }
    private void OnDisable(){Release();}
}

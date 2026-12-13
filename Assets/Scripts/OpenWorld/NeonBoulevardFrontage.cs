using UnityEngine;

internal sealed class NeonBoulevardFrontage : MonoBehaviour
{
    // The transit stop follows the boulevard's authored alignment and pavement height.
    static readonly Vector2 Block = new Vector2(-922,610);
    NeonStreetSet frontage;
    Camera view;
    float nextCheck;
    void Awake() => gameObject.AddComponent<NeonCityFacadeDetails>();

    void LateUpdate()
    {
        if(view && frontage && frontage.gameObject.activeInHierarchy)frontage.UpdateTrees(view);
    }

    void Update()
    {
        if (Time.unscaledTime < nextCheck || !NeonExactRoadWorld.Enabled) return;
        nextCheck=Time.unscaledTime+.4f;
        if (!view || !view.isActiveAndEnabled) view=Camera.main;
        if (!view) return;
        var eye=view.transform.position;
        float distance=(new Vector2(eye.x,eye.z)-Block).sqrMagnitude;
        bool visible=distance<210*210 && NeonGraphicsQuality.DetailedNight(QualitySettings.GetQualityLevel());
        if (!visible)
        {
            if (frontage) frontage.gameObject.SetActive(false);
            return;
        }
        if (!frontage)
        {
            var foot=NeonExactRoadLayout.Shared.Nearest(Block);
            if (foot.Line==null) return;
            Vector3 position=foot.Position3D;
            if(NeonExactRoadProfiles.TrySampleOwner(foot.Line.Id,foot.StationMetres,0,out var profile)) position.y=profile.Height;
            position.y+=.12f;
            var direction=new Vector3(foot.TangentXZ.x,0,foot.TangentXZ.y);
            frontage=NeonStreetSet.Build(transform,position,Quaternion.LookRotation(direction),null,foot.Line.Width*.5f);
        }
        frontage.gameObject.SetActive(true);
        frontage.SetNight(NeonCityLighting.NightActive);
    }
}

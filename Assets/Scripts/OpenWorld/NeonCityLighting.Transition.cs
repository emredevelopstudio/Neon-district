using System.Collections;
using UnityEngine;

public sealed partial class NeonCityLighting
{
    private Coroutine nightTransition;
    private Material transitionSky;
    public bool IsTransitioning => nightTransition != null;
    public bool TargetIsNight { get; private set; }

    // Explicit diagnostic entry until the native dusk sequence is reviewed.
    // SetNight remains synchronous for loads, QA and the existing pause UI.
    public void TransitionToNight(bool night)
    {
        CancelNightTransition();
        ApplyTime(currentNight, currentEvening);
        if (night == currentNight && !currentEvening) return;
        // Never animate a sky while an unfinished native capture is still
        // writing faces into the currently visible reflection cubemap.
        if (!SkyReflectionReady) { SetNight(night); return; }
        TargetIsNight = night;
        nightTransition = StartCoroutine(BlendTimeOfDay(night));
    }

    private void CancelNightTransition()
    {
        if (nightTransition != null) StopCoroutine(nightTransition);
        nightTransition = null;
        if (transitionSky != null)
        {
            if (RenderSettings.skybox == transitionSky)
                RenderSettings.skybox = SkyFor(currentNight, currentEvening);
            Destroy(transitionSky); transitionSky = null;
        }
    }

    private struct TimeLight
    {
        public Color sky, equator, ground, fog, sunColor;
        public float ambient, fogStart, fogEnd, sunIntensity, shadowStrength;
        public Quaternion sunRotation;
    }
    private TimeLight CaptureTimeLight() => new TimeLight {
        sky = RenderSettings.ambientSkyColor, equator = RenderSettings.ambientEquatorColor,
        ground = RenderSettings.ambientGroundColor, ambient = RenderSettings.ambientIntensity,
        fog = RenderSettings.fogColor, fogStart = RenderSettings.fogStartDistance, fogEnd = RenderSettings.fogEndDistance,
        sunColor = sun != null ? sun.color : Color.white, sunIntensity = sun != null ? sun.intensity : 0,
        shadowStrength = sun != null ? sun.shadowStrength : 0, sunRotation = sun != null ? sun.transform.rotation : Quaternion.identity
    };
    private void BlendLight(TimeLight from, TimeLight to, float t)
    {
        t = Mathf.SmoothStep(0, 1, t);
        RenderSettings.ambientSkyColor = Color.Lerp(from.sky, to.sky, t);
        RenderSettings.ambientEquatorColor = Color.Lerp(from.equator, to.equator, t);
        RenderSettings.ambientGroundColor = Color.Lerp(from.ground, to.ground, t);
        RenderSettings.ambientIntensity = Mathf.Lerp(from.ambient, to.ambient, t);
        RenderSettings.fogColor = Color.Lerp(from.fog, to.fog, t);
        RenderSettings.fogStartDistance = Mathf.Lerp(from.fogStart, to.fogStart, t);
        RenderSettings.fogEndDistance = Mathf.Lerp(from.fogEnd, to.fogEnd, t);
        if (sun != null)
        {
            sun.color = Color.Lerp(from.sunColor, to.sunColor, t);
            sun.intensity = Mathf.Lerp(from.sunIntensity, to.sunIntensity, t);
            sun.shadowStrength = Mathf.Lerp(from.shadowStrength, to.shadowStrength, t);
            sun.transform.rotation = Quaternion.Slerp(from.sunRotation, to.sunRotation, t);
        }
    }

    private IEnumerator BlendTimeOfDay(bool night)
    {
        const float half = 2f;
        TimeLight start = CaptureTimeLight();
        TimeLight dusk = new TimeLight {
            sky = new Color(.26f,.21f,.25f), equator = new Color(.23f,.17f,.15f), ground = new Color(.10f,.085f,.09f),
            fog = new Color(.30f,.25f,.29f), ambient = .72f, fogStart = 320, fogEnd = 1100,
            sunColor = new Color(1f,.64f,.38f), sunIntensity = .28f, shadowStrength = .58f,
            sunRotation = Quaternion.Euler(5f,-35f,0f)
        };
        Material initialSky = RenderSettings.skybox;
        if (initialSky != null)
        {
            transitionSky = new Material(initialSky) { name = "Runtime dusk transition" };
            RenderSettings.skybox = transitionSky;
        }
        float exposure = transitionSky != null && transitionSky.HasProperty("_Exposure") ? transitionSky.GetFloat("_Exposure") : 1;
        double began = Time.realtimeSinceStartupAsDouble;
        while (Time.realtimeSinceStartupAsDouble - began < half)
        {
            float t = (float)(Time.realtimeSinceStartupAsDouble - began) / half;
            BlendLight(start, dusk, t);
            if (transitionSky != null && transitionSky.HasProperty("_Exposure"))
                transitionSky.SetFloat("_Exposure", Mathf.Lerp(exposure, .14f, Mathf.SmoothStep(0,1,t)));
            FadeDistrictEmission(Mathf.Lerp(currentNight ? 1 : 0, .55f, t));
            yield return null;
        }
        // Exchange skies only at the dim dusk midpoint. Reflection controllers
        // retain their stable capture until the final state is published below.
        if (transitionSky != null) Destroy(transitionSky);
        Material targetSky = SkyFor(night);
        if (targetSky != null)
        {
            transitionSky = new Material(targetSky) { name = "Runtime dawn-night transition" };
            RenderSettings.skybox = transitionSky;
        }
        var target = night ? new TimeLight {
            sky = new Color(.185f,.22f,.32f), equator = new Color(.145f,.16f,.205f), ground = new Color(.105f,.093f,.087f),
            fog = NightHorizon, ambient = .6f * Look.ambientScale, fogStart = 230, fogEnd = 930,
            sunColor = new Color(.60f,.70f,.94f), sunIntensity = .28f * Look.sunScale, shadowStrength = .42f,
            sunRotation = Quaternion.Euler(27,-55,0)
        } : new TimeLight {
            sky = DaySkyFill, equator = DayEquator, ground = DayGround,
            fog = DayHorizon, ambient = Look.ambientScale, fogStart = DayFogStart, fogEnd = DayFogEnd,
            sunColor = DaySunColor, sunIntensity = DaySunIntensity * DaySunScale * Look.sunScale, shadowStrength = DayShadow,
            sunRotation = DayDirection
        };
        float endExposure = night ? 1f : clearSkyExposure * DaySkyExposureScale;
        began = Time.realtimeSinceStartupAsDouble;
        while (Time.realtimeSinceStartupAsDouble - began < half)
        {
            float t = (float)(Time.realtimeSinceStartupAsDouble - began) / half;
            BlendLight(dusk, target, t);
            if (transitionSky != null && transitionSky.HasProperty("_Exposure"))
                transitionSky.SetFloat("_Exposure", Mathf.Lerp(.14f, endExposure, Mathf.SmoothStep(0,1,t)));
            FadeDistrictEmission(Mathf.Lerp(.55f, night ? 1 : 0, t));
            yield return null;
        }
        nightTransition = null;
        SetNight(night);
    }
    private static void FadeDistrictEmission(float nightWeight)
    {
        Shader.SetGlobalFloat("_NeonOutdoorNight", nightWeight);
        foreach (var pair in EmissiveMaterials)
            if (pair.Value != null && pair.Value.HasProperty("_EmissionColor"))
                pair.Value.SetColor("_EmissionColor", pair.Key.night * nightWeight);
    }
}

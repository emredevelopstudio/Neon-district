using UnityEngine;
using UnityEngine.Rendering;

// Homes at night (13.12.2026). The city's night and evening ambient is a bright blue trilight
// (NeonCityLighting.NightSkyFill etc.); inside Sa Cala, Villa Stadtblick and the Fontanelles caravan it drowned
// the lamps and every room read blue-grey, and the blue moonlight leaked through the roofs. While the camera is
// inside a home the ambient becomes warm lamp bounce with a little window blue; garages get neutral work light
// as bright as by day (user: a garage must never be dark). Moonlight is dimmed, everything blends over half a
// second. Terraces, the pool deck, the roof bridge, the city and daytime keep the city values.
// Nothing per renderer: RenderSettings only, so the SRP batcher and the laptop's frame time are untouched.
[DefaultExecutionOrder(32040)] // after NeonCityLighting writes, before NeonCabinLighting (32050) reads the ambient
public sealed class NeonVillaNachtlicht : MonoBehaviour
{
    // Trilight ignores RenderSettings.ambientIntensity: the brightness is in the colours (WarmGain scales them).
    // Warm white like 3000 K lamps; tuned on probe photos (Tools/Villen20261213/nachtlicht_probe.sh), deeper orange read sepia.
    internal static Color WarmSky = new Color(.54f, .47f, .38f);     // ceilings lit by lamps and uplights
    internal static Color WarmEquator = new Color(.62f, .52f, .40f); // walls and furniture fronts
    internal static Color WarmGround = new Color(.37f, .30f, .22f);  // underside light from floors and rugs
    internal static float WarmGain = 1.1f;
    internal static Color WorkSky = new Color(.59f, .59f, .57f);     // garages: neutral 4000 K ceiling strips
    internal static Color WorkEquator = new Color(.65f, .65f, .62f);
    internal static Color WorkGround = new Color(.39f, .39f, .37f);
    internal static float WorkGain = 1.6f;                           // probe: night garage = day garage brightness
    internal static float WindowBlue = .22f;                         // share of the city ambient that stays
    internal static float MoonInside = .5f;                          // moonlight factor indoors
    internal static bool Disabled;                                   // QA: photograph the old look

    VillaGarageTransition transition; float nextFind, weight, garage;
    bool applied; Light sun;
    Color citySky, cityEquator, cityGround; float cityMoon;
    Color wroteSky, wroteEquator, wroteGround; float wroteMoon;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (FindAnyObjectByType<NeonVillaNachtlicht>() != null) return;
        var go = new GameObject("Villa night light"); DontDestroyOnLoad(go); go.AddComponent<NeonVillaNachtlicht>();
    }

    void LateUpdate()
    {
        // Someone else (city lighting switch or transition, another scene) wrote since: that is the new baseline.
        if (applied && (RenderSettings.ambientMode != AmbientMode.Trilight || RenderSettings.ambientSkyColor != wroteSky ||
                        RenderSettings.ambientEquatorColor != wroteEquator || RenderSettings.ambientGroundColor != wroteGround ||
                        sun != RenderSettings.sun || (sun != null && sun.intensity != wroteMoon)))
            applied = false;
        bool inVilla = InVilla(out int zone);
        bool want = !Disabled && inVilla && NeonCityLighting.NightActive && zone > 0;
        weight = inVilla ? Mathf.MoveTowards(weight, want ? 1f : 0f, Time.unscaledDeltaTime * 2f) : 0f;
        // Entering straight into a garage starts in work light; walking between garage and house blends.
        garage = weight <= 0f ? (zone == 2 ? 1f : 0f) : zone == 0 ? garage : Mathf.MoveTowards(garage, zone == 2 ? 1f : 0f, Time.unscaledDeltaTime * 2f);
        if (weight <= 0f) { if (applied) Write(0f); applied = false; return; }
        if (!applied)
        {
            if (RenderSettings.ambientMode != AmbientMode.Trilight) return;
            citySky = RenderSettings.ambientSkyColor; cityEquator = RenderSettings.ambientEquatorColor;
            cityGround = RenderSettings.ambientGroundColor;
            sun = RenderSettings.sun; cityMoon = sun != null ? sun.intensity : 0f;
        }
        Write(weight);
        applied = true;
    }

    void Write(float w)
    {
        float warm = w * (1f - WindowBlue);
        RenderSettings.ambientSkyColor = wroteSky = Color.Lerp(citySky, Color.Lerp(WarmSky * WarmGain, WorkSky * WorkGain, garage), warm);
        RenderSettings.ambientEquatorColor = wroteEquator = Color.Lerp(cityEquator, Color.Lerp(WarmEquator * WarmGain, WorkEquator * WorkGain, garage), warm);
        RenderSettings.ambientGroundColor = wroteGround = Color.Lerp(cityGround, Color.Lerp(WarmGround * WarmGain, WorkGround * WorkGain, garage), warm);
        if (sun != null) sun.intensity = wroteMoon = cityMoon * Mathf.Lerp(1f, MoonInside, w);
    }

    // zone: 0 outside (terrace, deck, yard), 1 house or caravan, 2 garage.
    bool InVilla(out int zone)
    {
        zone = 0;
        if (transition == null && Time.unscaledTime >= nextFind)
        {
            transition = FindAnyObjectByType<VillaGarageTransition>(); nextFind = Time.unscaledTime + 1f;
        }
        // shortcut: the old four-storey Fontanelles apartment (saves without the starter caravan) keeps the city ambient; add its volumes if it is played again.
        if (transition == null || !transition.InVilla || transition.InFontanelles && !NeonVillaGarageStorage.UsesStarterCaravan) return false;
        zone = Zone(transition.InFontanelles, transition.InMeditation);
        return true;
    }

    // Garage and house volumes in each home's own coordinates; terraces, balconies, the pool deck and the roof bridge lie outside.
    static int Zone(bool caravan, bool meditation)
    {
        var cam = Camera.main;
        if (cam == null) return 0;
        Vector3 c = cam.transform.position;
        if (caravan)
        {
            Vector3 f = NeonFontanellesHouse.Local(c);
            if (f.y < -1f || f.y > 3.4f) return 0;
            if (f.x > 2.55f && f.x < 12.81f && f.z > .64f && f.z < 7.73f) return 2;  // corrugated shed (Tools/Ortsgestaltung/Wohnhof.py)
            return f.x > -9.6f && f.x < -1.6f && f.z > 7.75f && f.z < 11.7f ? 1 : 0; // caravan body (Tools/Wohnwagen20261203/Einrichtung.py)
        }
        Vector3 p = meditation ? NeonMeditationVilla.Local(c) : VillaInteriorEnvironment.WorldToLocal(c);
        if (p.x > -16.2f && p.x < 16.2f && p.z > -14.3f && p.z < 14.1f && p.y > -1f && p.y < 5.7f) return 2;
        return p.x > -12.2f && p.x < 12.2f && p.z >= 14.1f && p.z < (meditation ? 41.3f : 42.2f) && p.y > -1f && p.y < 13.5f ? 1 : 0;
    }
}

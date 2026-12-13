using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// One local, unshadowed light makes the existing workshop entrance legible at
/// night. It is independent of the shared URP asset and only exists in the
/// open-world scene. The light is disabled when the car is away or it is day.
/// </summary>
public sealed class NeonWorkshopNightLighting : MonoBehaviour
{
    private NeonCityLighting cityLighting;
    private Transform player;
    private Light entranceLight;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (SceneManager.GetActiveScene().path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        if (GameObject.Find("Garage roof") == null || GameObject.Find("Front sign accent") == null) return;
        if (FindFirstObjectByType<NeonWorkshopNightLighting>() != null) return;
        new GameObject("Workshop night entrance lighting").AddComponent<NeonWorkshopNightLighting>();
    }

    private void Start()
    {
        cityLighting = FindFirstObjectByType<NeonCityLighting>();
        var car = FindFirstObjectByType<PrototypeCarController>();
        if (car != null) player = car.transform;
        var fixture = new GameObject("Workshop entrance light");
        fixture.transform.SetParent(transform, false);
        // In front of the original workshop at x=-17.75, facing the access road.
        fixture.transform.position = NeonExactPoiLayout.Home(new Vector3(-8f, 4.6f, 2f));
        entranceLight = fixture.AddComponent<Light>();
        entranceLight.type = LightType.Point;
        entranceLight.color = new Color(1f, .78f, .55f);
        entranceLight.intensity = 8f;
        entranceLight.range = 13f;
        entranceLight.shadows = LightShadows.None;
        entranceLight.enabled = false;
    }

    private void LateUpdate()
    {
        if (entranceLight == null) return;
        bool near = player != null && (player.position - entranceLight.transform.position).sqrMagnitude < 50f * 50f;
        entranceLight.enabled = cityLighting != null && cityLighting.IsNight && near;
    }
}

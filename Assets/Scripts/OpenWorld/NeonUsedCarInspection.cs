using UnityEngine;

[DisallowMultipleComponent]
internal sealed class NeonUsedCarInspection : MonoBehaviour
{
    private NeonDealerExhibit exhibit;
    private Camera view;
    private Transform parent;
    private Vector3 originalPosition;
    private Quaternion originalRotation;
    private float originalFov;
    private float yaw, pitch = 15f, distance = 5.8f;
    private bool active;
    private GameObject lamps;
    private AudioSource blip;
    private Renderer[] hiddenAvatar;
    private readonly RaycastHit[] orbitHits = new RaycastHit[20];
    internal bool Open => exhibit != null && view != null;

    internal bool Begin(NeonDealerExhibit display)
    {
        End();
        view = Camera.main;
        if (display == null || display.Body == null || view == null) return false;
        exhibit = display;
        parent = view.transform.parent;
        originalPosition = view.transform.localPosition;
        originalRotation = view.transform.localRotation;
        originalFov = view.fieldOfView;
        if (GetComponent<GarageFirstPerson>()?.WalkingAvatar is NeonCharacterPresence avatar)
        {
            hiddenAvatar = System.Array.FindAll(avatar.GetComponentsInChildren<Renderer>(true),
                renderer => !renderer.forceRenderingOff);
            foreach (var renderer in hiddenAvatar) renderer.forceRenderingOff = true;
        }
        active = true;
        yaw = display.transform.eulerAngles.y + 38f;
        pitch = 15f; distance = 5.8f;
        view.fieldOfView = 52f;
        return true;
    }

    private void LateUpdate()
    {
        if (active && !Open) End();
        if (!Open || NeonPauseMenu.IsPaused) return;
        if (Input.GetMouseButton(1))
        {
            yaw += Input.GetAxisRaw("Mouse X") * 4f;
            pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * 3f, 4f, 58f);
        }
        distance = Mathf.Clamp(distance - Input.mouseScrollDelta.y * .33f, 3.4f, 7.3f);
        Vector3 target = exhibit.Body.bounds.center + Vector3.up * .14f;
        Vector3 direction = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
        Vector3 desired = OrbitEye(target, direction, distance, exhibit.transform, parent, orbitHits);
        Vector3 cameraRight = Vector3.Cross(Vector3.up, target - desired).normalized;
        view.transform.SetPositionAndRotation(desired, Quaternion.LookRotation(target + cameraRight * .75f - desired));
        if (Input.GetKeyDown(KeyCode.L)) ToggleLights();
        if (Input.GetKeyDown(KeyCode.R)) PlayBlip();
    }

    internal static Vector3 OrbitEye(Vector3 target, Vector3 direction, float distance,
        Transform car, Transform walker, RaycastHit[] hits)
    {
        const float cameraRadius = .23f;
        // Doorways do not have colliders across them. Keep the interior shot
        // on the show floor even when an orbit ray passes through the entrance.
        distance = NeonUsedCarLot.IndoorOrbitLimit(target, direction, distance);
        int count = Physics.SphereCastNonAlloc(target, cameraRadius, direction, hits, distance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float available = distance;
        for (int i = 0; i < count; i++)
        {
            var hit = hits[i];
            if (car != null && hit.transform.IsChildOf(car) || walker != null && hit.transform.IsChildOf(walker)) continue;
            available = Mathf.Min(available, hit.distance - .045f);
        }
        return target + direction * Mathf.Max(.30f, available);
    }

    private void ToggleLights()
    {
        if (lamps != null) { lamps.SetActive(!lamps.activeSelf); return; }
        lamps = new GameObject("Inspection headlights");
        lamps.transform.SetParent(exhibit.transform, false);
        for (int i = -1; i <= 1; i += 2)
        {
            var socket = new GameObject("Headlight");
            socket.transform.SetParent(lamps.transform, false);
            socket.transform.localPosition = new Vector3(i * .62f, .64f, 2.16f);
            socket.transform.localRotation = Quaternion.Euler(5f, 0f, 0f);
            var light = socket.AddComponent<Light>();
            light.type = LightType.Spot; light.spotAngle = 44f; light.range = 13f; light.intensity = 4.2f;
            light.color = new Color(1f, .93f, .78f);
        }
    }

    private void PlayBlip()
    {
        if (blip == null)
        {
            var clip = Resources.Load<AudioClip>("FirstDriveAudio/ThrottleBlip");
            if (clip == null) return;
            blip = exhibit.gameObject.AddComponent<AudioSource>();
            blip.playOnAwake = false;
            blip.spatialBlend = 1f;
            blip.clip = clip;
        }
        blip.volume = .55f * NeonGameSettings.WorldAudioVolume;
        blip.Play();
    }

    internal void End()
    {
        if (hiddenAvatar != null)
        {
            foreach (var renderer in hiddenAvatar) if (renderer != null) renderer.forceRenderingOff = false;
            hiddenAvatar = null;
        }
        if (active && view != null && view.transform.parent == parent)
        {
            view.transform.localPosition = originalPosition;
            view.transform.localRotation = originalRotation;
            view.fieldOfView = originalFov;
        }
        if (lamps != null) Destroy(lamps);
        if (blip != null) { blip.Stop(); Destroy(blip); }
        view = null; exhibit = null; lamps = null; blip = null;
        active = false;
    }

    private void OnDisable() => End();
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Restores an outside checkpoint only after its streamed ground and clearance
// are available. The car remains frozen until either destination or origin is safe.
internal sealed class NeonSavedPositionRestore : MonoBehaviour
{
    internal bool Succeeded { get; private set; }
    private bool active;
    private string notice;
    private readonly List<Behaviour> suspended = new List<Behaviour>();
    private Rigidbody interpolationBody;
    private RigidbodyInterpolation previousInterpolation;
    private void Suspend(Behaviour item)
    { if (item != null && item.enabled) { suspended.Add(item); item.enabled = false; } }

    internal IEnumerator Restore(Vector3 destination, Quaternion rotation, float neighborhoodTimeout = 60f)
    {
        var car = FindFirstObjectByType<PrototypeCarController>();
        var streamer = FindFirstObjectByType<NeonWorldStreamer>();
        var body = car != null ? car.GetComponent<Rigidbody>() : null;
        if (body == null || body.isKinematic || streamer == null || !streamer.isActiveAndEnabled || streamer.player != car.transform)
        {
            Debug.LogWarning("SAVED POSITION RESTORE: runtime is not ready; keeping the safe house fallback");
            yield break;
        }
        bool previousBackground = Application.runInBackground;
        bool previousBurst = streamer.CoveredBurst;
        Camera coveredCamera = Camera.main;
        int previousCullingMask = coveredCamera != null ? coveredCamera.cullingMask : 0;
        bool hideWorld = NeonWorldLoading.IsLoading && coveredCamera != null;
        Application.runInBackground = true;
        streamer.CoveredBurst = true;
        // The opaque startup cover already owns presentation. As with fast
        // travel, spend this GPU/CPU time building the destination instead of
        // rendering the old city behind it. Restore before the final GPU gate.
        if (hideWorld) coveredCamera.cullingMask = 0;
        double started = Time.realtimeSinceStartupAsDouble;
        try
        {
        active = true; NeonSaveSystem.PositionRestoreActive = true;
        notice = "Gespeicherter Standort wird geladen …";
        float oldTimeScale = Time.timeScale;
        Vector3 origin = body.position; Quaternion originRotation = body.rotation;
        RigidbodyConstraints oldConstraints = body.constraints;
        car.ClearDriverInput(); body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        Suspend(car); Suspend(car.GetComponent<VehicleTuning>()); Suspend(car.GetComponent<VehicleNitro>());
        Suspend(car.GetComponent<PrototypeDrivingHUD>()); Suspend(car.GetComponent<PrototypeTimeTrial>());
        Suspend(car.GetComponent<GarageWorkshopInteractions>()); Suspend(car.GetComponent<GarageVehicleUI>());
        Suspend(car.GetComponent<VillaGarageTransition>()); Suspend(car.GetComponent<VillaVehicleSelection>());
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && !walker.IsOnFoot) Suspend(walker);
        Suspend(FindFirstObjectByType<PrototypeFollowCamera>());
        interpolationBody = body; previousInterpolation = body.interpolation;
        // A distant teleport must not interpolate through unloaded chunks while
        // the start cover is preparing the destination and its camera.
        body.interpolation = RigidbodyInterpolation.None;
        body.isKinematic = true; Time.timeScale = 0f;
        var anchor = new GameObject("Saved position streaming anchor");
        anchor.transform.position = destination; streamer.player = anchor.transform;
        yield return null;
        float deadline = Time.realtimeSinceStartup + neighborhoodTimeout;
        // Use the same protected departure area as normal fast travel. Farther
        // cells continue streaming; support and clearance remain mandatory.
        while (!NeonWorldMap.NeighborhoodReady(streamer, destination, NeonWorldMap.TravelReach) && Time.realtimeSinceStartup < deadline) yield return null;
        Physics.SyncTransforms();
        Succeeded = NeonWorldMap.NeighborhoodReady(streamer, destination, NeonWorldMap.TravelReach) && SafeSurface(car, body, destination, rotation);
        Debug.Log("SAVED POSITION RESTORE: safe=" + Succeeded + "; streamed=" + NeonWorldMap.NeighborhoodReady(streamer, destination, NeonWorldMap.TravelReach) + "; seconds=" + (Time.realtimeSinceStartupAsDouble - started).ToString("F2"));
        if (!Succeeded)
        {
            notice = "Standort nicht sicher – Rückkehr wird geladen …";
            anchor.transform.position = origin;
            deadline = Time.realtimeSinceStartup + 60f;
            while (!NeonWorldMap.NeighborhoodReady(streamer, origin) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!NeonWorldMap.NeighborhoodReady(streamer, origin))
            {
                // Never release the body over unloaded ground or save this state.
                active = false; NeonSaveSystem.PositionRestoreActive = false;
                NeonWorldMap.AbortToMainMenu(null, anchor, oldTimeScale);
                yield break;
            }
        }
        Vector3 finalPosition = Succeeded ? destination : origin;
        Quaternion finalRotation = Succeeded ? rotation : originRotation;
        body.position = finalPosition; body.rotation = finalRotation;
        body.transform.SetPositionAndRotation(finalPosition, finalRotation); Physics.SyncTransforms();
        streamer.player = car.transform; Destroy(anchor);
        body.isKinematic = false; body.constraints = oldConstraints;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; body.WakeUp();
        foreach (Behaviour item in suspended) if (item != null) item.enabled = true;
        suspended.Clear(); Time.timeScale = oldTimeScale; Input.ResetInputAxes();
        active = false; NeonSaveSystem.PositionRestoreActive = false;
        }
        finally
        {
            if (hideWorld && coveredCamera != null) coveredCamera.cullingMask = previousCullingMask;
            if (streamer != null) streamer.CoveredBurst = previousBurst;
            Application.runInBackground = previousBackground;
        }
    }
    internal void RestoreInterpolation()
    {
        if (interpolationBody == null) return;
        interpolationBody.interpolation = previousInterpolation;
        interpolationBody = null;
    }
    private void OnDestroy() { RestoreInterpolation(); }
    internal static bool SafeSurface(PrototypeCarController car, Rigidbody body, Vector3 position, Quaternion rotation)
    {
        NeonExactWorldFringe.EnsurePhysicalAt(position);
        foreach (float x in new[] { -.8f, .8f }) foreach (float z in new[] { -1.4f, 1.4f })
        {
            Vector3 sample = position + rotation * new Vector3(x, 0f, z);
            RaycastHit[] hits = Physics.RaycastAll(sample + Vector3.up * 6f, Vector3.down, 12f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue; RaycastHit ground = default; bool found = false;
            foreach (var hit in hits)
            {
                if (hit.collider == null || hit.collider.attachedRigidbody == body || hit.collider.transform.IsChildOf(car.transform)) continue;
                if (hit.distance < nearest) { nearest = hit.distance; ground = hit; found = true; }
            }
            if (!found || ground.normal.y < .9f || position.y - ground.point.y < .15f || position.y - ground.point.y > 3f) return false;
        }
        foreach (Collider hit in Physics.OverlapBox(position + Vector3.up * .55f, new Vector3(1.1f, .7f, 2.2f), rotation,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (hit != null && hit.attachedRigidbody != body && !hit.transform.IsChildOf(car.transform)) return false;
        return true;
    }
    private void OnGUI()
    {
        if (!active) return;
        GUI.color = Color.black; GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white; GUI.Label(new Rect(24f, Screen.height - 55f, Screen.width - 48f, 30f), notice);
    }
}

using UnityEngine;

// Walking up to a car in the garage shows its menu and data panel directly
// in the normal walking view, without locking movement or moving the camera.
// Walking away hides it again. Only the data/compare/interior screens switch
// into the separate presentation camera.
public sealed partial class NeonGarageShowroom
{
    private bool near;
    private string nearCandidate, dismissedId;
    private float candidateSince, lastSeen = -10f, nearChangedAt = -10f, nextScan;

    public bool Proximity => near && !open;
    internal bool Interactive => open || near;

    private void UpdateProximity()
    {
        float now = Time.unscaledTime;
        bool can = legacy != null && legacy.isActiveAndEnabled && walker != null && walker.IsOnFoot && !walker.VehicleMenuOpen &&
                   selection != null && selection.isActiveAndEnabled && selection.IsInside &&
                   !NeonPauseMenu.IsPaused && !NeonDroneMode.IsActive && (map == null || !map.IsOpen) &&
                   (tuning == null || !tuning.ShopOpen) && (transition == null || !transition.IsDirectDrivePending);
        if (!can) { nearCandidate = null; if (near) EndProximity(); return; }
        if (now >= nextScan)
        {
            nextScan = now + .1f;
            string candidate = FacingVehicle();
            if (candidate != null)
            {
                lastSeen = now;
                if (candidate != nearCandidate) { nearCandidate = candidate; candidateSince = now; }
            }
            else if (now - lastSeen > .6f) nearCandidate = null;
            // A dismissed car stays quiet until the player turns or walks away.
            if (dismissedId != null && nearCandidate != dismissedId) dismissedId = null;
        }
        bool show = nearCandidate != null && nearCandidate != dismissedId && now - candidateSince > .15f &&
                    selection.IsVehicleReachable(nearCandidate);
        if (show && (!near || vehicleId != nearCandidate)) BeginProximity(nearCandidate);
        else if (!show && near) EndProximity();
        if (!near) return;
        pad.Poll();
        HandleProximityInput();
        if (near && now - availabilityAge > .25f) RefreshAvailability();
    }

    // The car under the crosshair wins; otherwise a reachable car roughly in
    // front of the player (within 40 degrees of the view direction).
    private string FacingVehicle()
    {
        if (walker.TryGetAimedVehicle(out string aimed)) return aimed;
        if (!selection.TryGetNearbyVehicle(out string nearby) || !selection.TryGetReachableVehiclePoint(nearby, out Vector3 point)) return null;
        Camera view = follow != null ? follow.GetComponent<Camera>() : Camera.main;
        if (view == null) return null;
        Vector3 to = point - view.transform.position;
        return to.sqrMagnitude > .01f && Vector3.Angle(view.transform.forward, to) < 40f ? nearby : null;
    }

    private void BeginProximity(string id)
    {
        bool other = vehicleId != id || !near;
        near = true;
        vehicleId = id;
        if (other)
        {
            selected = 0; menu = 0; detail = false; comparing = false; compareId = null;
            if (nearChangedAt < Time.unscaledTime - .5f) openedAt = Time.unscaledTime;
            switchedAt = Time.unscaledTime;
        }
        nearChangedAt = Time.unscaledTime;
        CollectPresent();
        Data(id, true);
        RefreshAvailability();
        HideDeveloperNotices();
    }

    private void EndProximity()
    {
        if (!near) return;
        near = false;
        menu = 0;
        nearChangedAt = closedAt = Time.unscaledTime;
    }

    // Arrow keys / D-pad and Enter / A; WASD and the mouse keep walking.
    private void HandleProximityInput()
    {
        bool up = Input.GetKeyDown(KeyCode.UpArrow) || (pad.Pressed(NeonShowroomPad.DpadUp));
        bool down = Input.GetKeyDown(KeyCode.DownArrow) || (pad.Pressed(NeonShowroomPad.DpadDown));
        int horizontal = (Input.GetKeyDown(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKeyDown(KeyCode.LeftArrow) ? 1 : 0) +
                         (pad.Pressed(NeonShowroomPad.DpadRight) ? 1 : 0) - (pad.Pressed(NeonShowroomPad.DpadLeft) ? 1 : 0);
        if (up) Move(-1);
        if (down) Move(1);
        if (horizontal != 0 && SelectedItem == Item.Compare && comparing) Horizontal(horizontal);
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || pad.Pressed(NeonShowroomPad.A)) Activate(SelectedItem);
        if (pad.Pressed(NeonShowroomPad.B)) Back();
        if (Input.GetKeyDown(KeyCode.F1)) Activate(Item.Doors);
        if (Input.GetKeyDown(KeyCode.F2)) Activate(Item.Hood);
        if (Input.GetKeyDown(KeyCode.F3)) Activate(Item.Boot);
    }

    // Data, comparison and interior use the separate presentation view.
    private bool EnsurePresentation()
    {
        if (open) return true;
        if (!near || string.IsNullOrEmpty(vehicleId) || walker == null || !walker.IsOnFoot) return false;
        int keepMenu = menu, keepSelected = selected;
        string id = vehicleId;
        near = false;
        Open(id);
        menu = keepMenu; selected = keepSelected;
        return open;
    }
}

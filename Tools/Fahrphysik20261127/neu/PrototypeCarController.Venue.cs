using System;
using UnityEngine;

// Driving venue. On public roads the car uses the handling mode chosen in the
// settings; Arcade is the Horizon-style road setup. On a race circuit (Suzuka,
// Neon Ring, Neon Ridge) Arcade and Standard give way to Simulation, the
// Motorsport-style track setup, and return once the car has left the circuit.
// A selected Simulation or Drag mode is never changed.
// Automated QA runs keep the mode they set; pass -neon-venue-physics to test
// the switch there. -neon-venue-physics-off disables it for normal play.
public sealed partial class PrototypeCarController
{
    // The player's own choice (settings menu, race sessions restore this one).
    public HandlingMode SelectedHandlingMode { get; private set; } = HandlingMode.Sport;
    public bool OnRaceTrack { get; private set; }
    public string RaceTrackName { get; private set; }

    private const float VenueTrackHalfWidthM = 35f; // road, kerbs, run-off and pit lane
    private static int venueFlags = -1;
    private float venueCheckIn;
    private int venueVotes;
    private NeonRidgeSession venueRidge;

    private static bool VenuePhysicsEnabled
    {
        get
        {
            if (venueFlags < 0)
            {
                string[] args = Environment.GetCommandLineArgs();
                venueFlags = (Array.IndexOf(args, "-neon-venue-physics-off") >= 0 ? 1 : 0) |
                    (Array.IndexOf(args, "-neon-venue-physics") >= 0 ? 2 : 0);
            }
            if ((venueFlags & 1) != 0) return false;
            return (venueFlags & 2) != 0 || !NeonSaveSystem.IsDiagnosticRun;
        }
    }

    private HandlingMode VenueHandlingMode(HandlingMode selected) =>
        OnRaceTrack && (selected == HandlingMode.Arcade || selected == HandlingMode.Sport)
            ? HandlingMode.Simulation : selected;

    private void UpdateDrivingVenue()
    {
        venueCheckIn -= Time.fixedDeltaTime;
        if (venueCheckIn > 0f) return;
        venueCheckIn = .25f;
        string track = VenuePhysicsEnabled && body != null ? RaceTrackAt(body.position) : null;
        bool wanted = track != null;
        if (wanted == OnRaceTrack)
        {
            venueVotes = 0;
            if (wanted) RaceTrackName = track;
            return;
        }
        // Enter after half a second on the circuit, leave after two seconds
        // away from it, so a kerb or the pit exit does not toggle the setup.
        venueVotes++;
        int needed = wanted ? 2 : 8;
        if (venueVotes < needed) return;
        // Swap only while the tyres have reserve: the two setups differ in
        // grip and brake control, which must not change in the middle of a
        // corner. After six more seconds the venue wins regardless.
        float planarSpeed = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude * 3.6f;
        bool calm = planarSpeed < 60f || (LateralGripUse(planarSpeed) < .45f && !braking);
        if (!calm && venueVotes < needed + 24) return;
        HandlingMode before = CurrentHandlingMode;
        OnRaceTrack = wanted;
        RaceTrackName = track;
        venueVotes = 0;
        Debug.Log("Driving venue: " + (wanted ? track : "road") + ", handling " + before + " -> " + CurrentHandlingMode);
        if (CurrentHandlingMode != before)
            NeonVenueNotice.Show(wanted
                ? track + " – Rennstrecken-Fahrphysik (Motorsport)"
                : "Straße – " + (SelectedHandlingMode == HandlingMode.Arcade ? "Arcade-Fahrphysik (Horizon)" : "Standard-Fahrphysik"));
    }

    private string RaceTrackAt(Vector3 position)
    {
        if (venueRidge == null) venueRidge = GetComponent<NeonRidgeSession>();
        if (venueRidge != null && venueRidge.SessionActive) return "Neon Ridge";
        var suzuka = NeonSuzukaRuntime.Instance;
        if (suzuka != null && suzuka.Ready && NeonSuzukaSite.Contains(position))
        {
            NeonSuzukaCircuit.Nearest(position, out float station, out float lateral);
            // Height separates the bridge from the underpass below it.
            if (Mathf.Abs(lateral) <= VenueTrackHalfWidthM &&
                Mathf.Abs(position.y - NeonSuzukaCircuit.Point(station).y) <= 12f) return "Suzuka";
        }
        var ring = NeonRingRuntime.Instance;
        if (ring != null && ring.Circuit != null && NeonRingSite.Contains(position))
        {
            NeonRingCircuit.Nearest(position, out float station, out float lateral);
            if (Mathf.Abs(lateral) <= VenueTrackHalfWidthM &&
                Mathf.Abs(position.y - NeonRingCircuit.Point(station).y) <= 20f) return "Neon Ring";
        }
        return null;
    }
}

// Short on-screen line when the driving setup changes with the venue.
public sealed class NeonVenueNotice : MonoBehaviour
{
    private static NeonVenueNotice current;
    private string text;
    private float until;
    private GUIStyle style;

    internal static void Show(string message)
    {
        if (current == null) current = new GameObject("Venue driving setup notice").AddComponent<NeonVenueNotice>();
        current.text = message;
        current.until = Time.unscaledTime + 4.5f;
        current.enabled = true;
    }

    private void Update()
    {
        if (Time.unscaledTime > until) enabled = false;
    }

    private void OnGUI()
    {
        if (string.IsNullOrEmpty(text) || Event.current.type != EventType.Repaint) return;
        float scale = Screen.height / 1080f;
        if (style == null)
            style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        style.fontSize = Mathf.RoundToInt(24f * scale);
        float fade = Mathf.Clamp01((until - Time.unscaledTime) / .6f);
        var size = style.CalcSize(new GUIContent(text));
        var box = new Rect((Screen.width - size.x) * .5f - 22f * scale, 118f * scale, size.x + 44f * scale, size.y + 18f * scale);
        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, .62f * fade);
        GUI.DrawTexture(box, Texture2D.whiteTexture);
        GUI.color = new Color(1f, 1f, 1f, fade);
        GUI.Label(box, text, style);
        GUI.color = previous;
    }
}

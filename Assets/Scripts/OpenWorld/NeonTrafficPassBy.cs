using System.Collections.Generic;
using NeonDistrict.LivingCity;
using UnityEngine;
using UnityEngine.SceneManagement;

// Traffic you can hear go by, in the manner of open-world racing games:
//  - roar: the closest moving traffic cars carry a recorded tyre/air roar loop
//    (small voice pool, Unity doppler), so a car driving past swells and fades;
//  - whoosh: when a car will pass close to the listener at a high closing speed,
//    a recorded pass-by is started so that its loudest moment meets the closest
//    approach. Louder with closing speed and a near miss, never a blast.
// Presentation only: it reads traffic positions and the listener, nothing else.
public sealed class NeonTrafficPassBy : MonoBehaviour
{
    private const int RoarVoices = 4, WhooshVoices = 3;
    private const float ScanRadius = 90f, RoarRadius = 42f, WhooshPeakAt = 1.6f;
    private const float WhooshMinClosing = 11f, WhooshMaxMiss = 7.5f;
    private static NeonTrafficPassBy instance;
    public static int WhooshCount { get; private set; }
    public static float LastWhooshVolume { get; private set; }

    private sealed class Track { public Transform t; public Vector3 last, velocity; public bool valid; public float quietUntil; }
    private readonly Dictionary<CityVehiclePresentation, Track> tracks = new Dictionary<CityVehiclePresentation, Track>();
    private readonly List<Track> near = new List<Track>();
    private CityVehiclePresentation[] cars = new CityVehiclePresentation[0];
    private readonly AudioSource[] roar = new AudioSource[RoarVoices];
    private readonly Track[] roarTrack = new Track[RoarVoices];
    private readonly AudioSource[] whoosh = new AudioSource[WhooshVoices];
    private readonly Track[] whooshTrack = new Track[WhooshVoices];
    private AudioClip roarClip, passA, passB;
    private AudioListener listener;
    private PrototypeFollowCamera follow;
    private Vector3 lastListener, listenerVelocity;
    private bool listenerKnown;
    private float nextScan, nextListener;
    private int nextWhoosh;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { instance = null; WhooshCount = 0; LastWhooshVolume = 0f; }

    public static void Ensure(Scene scene)
    {
        if (instance != null || !scene.IsValid()) return;
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-no-passby") >= 0) return;
        var go = new GameObject("Neon traffic pass-by audio");
        SceneManager.MoveGameObjectToScene(go, scene);
        instance = go.AddComponent<NeonTrafficPassBy>();
    }

    private void Awake()
    {
        roarClip = NeonSoundBank.Get("TrafficRoar");
        passA = NeonSoundBank.Get("PassByA");
        passB = NeonSoundBank.Get("PassByB");
        for (int i = 0; i < RoarVoices; i++)
        {
            roar[i] = Voice("Traffic roar " + i, 4f, 42f, AudioRolloffMode.Linear);
            roar[i].clip = roarClip; roar[i].loop = true; roar[i].dopplerLevel = .9f;
        }
        for (int i = 0; i < WhooshVoices; i++)
        {
            whoosh[i] = Voice("Traffic whoosh " + i, 5f, 70f, AudioRolloffMode.Logarithmic);
            // The recordings already carry their own pitch sweep.
            whoosh[i].dopplerLevel = 0f;
        }
    }

    private AudioSource Voice(string label, float min, float max, AudioRolloffMode mode)
    {
        var child = new GameObject(label);
        child.transform.SetParent(transform, false);
        var s = child.AddComponent<AudioSource>();
        s.playOnAwake = false; s.spatialBlend = 1f; s.volume = 0f;
        s.minDistance = min; s.maxDistance = max; s.rolloffMode = mode;
        s.spread = 40f;
        return s;
    }

    private void OnDestroy() { if (instance == this) instance = null; }

    private void Update()
    {
        float dt = Time.deltaTime;
        bool paused = dt <= 0f || Time.timeScale <= 0f || NeonPauseMenu.IsPaused;
        float gain = NeonGameSettings.TrafficAudioVolume;
        if (Time.unscaledTime >= nextListener && (listener == null || !listener.isActiveAndEnabled))
        {
            nextListener = Time.unscaledTime + 1f;
            listener = FindAnyObjectByType<AudioListener>();
            follow = FindAnyObjectByType<PrototypeFollowCamera>();
            listenerKnown = false;
        }
        if (paused || listener == null || gain <= 0f) { Silence(paused); return; }

        Vector3 here = listener.transform.position;
        if (listenerKnown)
        {
            Vector3 v = (here - lastListener) / dt;
            // Teleports (garage, respawn, fast travel) must not read as speed.
            if (v.sqrMagnitude > 140f * 140f) v = listenerVelocity;
            listenerVelocity = Vector3.Lerp(listenerVelocity, v, 1f - Mathf.Exp(-dt / .12f));
        }
        else listenerVelocity = Vector3.zero;
        lastListener = here; listenerKnown = true;
        float cabin = follow != null && follow.isActiveAndEnabled && follow.IsFirstPerson ? .6f : 1f;

        if (Time.time >= nextScan)
        {
            nextScan = Time.time + 1f;
            cars = FindObjectsByType<CityVehiclePresentation>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        }

        near.Clear();
        foreach (var car in cars)
        {
            if (car == null || !car.isActiveAndEnabled) continue;
            Transform t = car.transform;
            Vector3 p = t.position;
            if (!tracks.TryGetValue(car, out var track)) { track = new Track { t = t }; tracks[car] = track; }
            if ((p - here).sqrMagnitude > ScanRadius * ScanRadius) { track.valid = false; continue; }
            if (track.valid)
            {
                Vector3 v = (p - track.last) / dt;
                if (v.sqrMagnitude > 90f * 90f) v = track.velocity; // pooled car moved elsewhere
                track.velocity = Vector3.Lerp(track.velocity, v, 1f - Mathf.Exp(-dt / .15f));
            }
            else track.velocity = Vector3.zero;
            track.last = p; track.valid = true;
            near.Add(track);
        }

        UpdateRoar(here, gain * cabin, dt);
        UpdateWhoosh(here, gain * cabin);
        FollowVoices();
    }

    private void UpdateRoar(Vector3 here, float gain, float dt)
    {
        if (roarClip == null) return;
        // Pick the loudest candidates: fast and close.
        for (int v = 0; v < RoarVoices; v++)
        {
            var current = roarTrack[v];
            if (current != null && (!current.valid || current.t == null)) roarTrack[v] = current = null;
        }
        foreach (var track in near)
        {
            float speed = track.velocity.magnitude;
            float d = Vector3.Distance(track.t.position, here);
            if (speed < 3f || d > RoarRadius) continue;
            if (System.Array.IndexOf(roarTrack, track) >= 0) continue;
            float score = speed * speed / (d * d + 9f);
            int slot = -1; float worst = score;
            for (int v = 0; v < RoarVoices; v++)
            {
                if (roarTrack[v] == null) { if (roar[v].volume < .01f) { slot = v; break; } continue; }
                float s = Score(roarTrack[v], here);
                if (s < worst && roar[v].volume < .01f) { worst = s; slot = v; }
            }
            if (slot < 0) continue;
            roarTrack[slot] = track;
            roar[slot].volume = 0f;
            roar[slot].transform.position = track.t.position;
            roar[slot].time = Random.Range(0f, roarClip.length * .9f);
        }
        for (int v = 0; v < RoarVoices; v++)
        {
            var track = roarTrack[v];
            float target = 0f;
            if (track != null)
            {
                float speed = track.velocity.magnitude;
                float d = Vector3.Distance(track.t.position, here);
                if (d > RoarRadius) roarTrack[v] = null;
                // Loopback test 03.12.: roar and whoosh were ~14 dB under the engine; raised so a pass is heard.
                target = .34f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3f, 24f, speed)) * gain;
                roar[v].pitch = Mathf.Lerp(.82f, 1.18f, Mathf.InverseLerp(5f, 30f, speed));
            }
            roar[v].volume = Mathf.MoveTowards(roar[v].volume, target, dt * .6f);
            if (roar[v].volume > .001f && !roar[v].isPlaying) roar[v].Play();
            else if (roar[v].volume <= .001f && target <= 0f && roar[v].isPlaying) { roar[v].Stop(); roarTrack[v] = null; }
        }
    }

    private static float Score(Track t, Vector3 here)
    {
        if (t == null || !t.valid || t.t == null) return -1f;
        float d = Vector3.Distance(t.t.position, here), s = t.velocity.magnitude;
        return s * s / (d * d + 9f);
    }

    private void UpdateWhoosh(Vector3 here, float gain)
    {
        if (passA == null && passB == null) return;
        float now = Time.time;
        foreach (var track in near)
        {
            if (now < track.quietUntil) continue;
            Vector3 rel = track.velocity - listenerVelocity;
            float closing = rel.magnitude;
            if (closing < WhooshMinClosing) continue;
            Vector3 d = track.t.position - here;
            float tca = -Vector3.Dot(d, rel) / (closing * closing);
            if (tca < 0f) continue;
            float pitch = Mathf.Lerp(.92f, 1.22f, Mathf.InverseLerp(WhooshMinClosing, 50f, closing));
            if (tca > WhooshPeakAt / pitch) continue;
            float miss = (d + rel * tca).magnitude;
            if (miss > WhooshMaxMiss) { track.quietUntil = now + .3f; continue; }
            float level = Mathf.Pow(Mathf.InverseLerp(WhooshMinClosing, 45f, closing), .75f);
            float volume = Mathf.Min(1f, 1.2f * Mathf.Lerp(.35f, 1f, level) * Mathf.Lerp(1f, .4f, miss / WhooshMaxMiss) * gain);
            int slot = -1;
            for (int i = 0; i < WhooshVoices && slot < 0; i++)
            { int k = (nextWhoosh + i) % WhooshVoices; if (!whoosh[k].isPlaying) slot = k; }
            if (slot < 0) return; // never stack more than the pool
            nextWhoosh = slot + 1;
            var s = whoosh[slot];
            s.clip = passB == null || (passA != null && Random.value < .5f) ? passA : passB;
            s.pitch = pitch * Random.Range(.97f, 1.03f);
            s.volume = volume;
            // Start late enough that the loudest moment lands on the closest approach.
            s.time = Mathf.Clamp(WhooshPeakAt - tca * s.pitch, 0f, s.clip.length - .05f);
            s.transform.position = track.t.position;
            whooshTrack[slot] = track;
            s.Play();
            track.quietUntil = now + 4f;
            WhooshCount++; LastWhooshVolume = volume;
        }
    }

    private void FollowVoices()
    {
        for (int v = 0; v < RoarVoices; v++)
            if (roarTrack[v] != null && roarTrack[v].t != null) roar[v].transform.position = roarTrack[v].t.position;
        for (int v = 0; v < WhooshVoices; v++)
        {
            var track = whooshTrack[v];
            if (!whoosh[v].isPlaying) { whooshTrack[v] = null; continue; }
            if (track != null && track.t != null && track.valid) whoosh[v].transform.position = track.t.position;
        }
    }

    private void Silence(bool hard)
    {
        for (int v = 0; v < RoarVoices; v++)
        {
            if (roar[v] == null) continue;
            roar[v].volume = hard ? 0f : Mathf.MoveTowards(roar[v].volume, 0f, Time.unscaledDeltaTime * .8f);
            if (roar[v].volume <= .001f && roar[v].isPlaying) roar[v].Stop();
        }
        if (hard) foreach (var s in whoosh) if (s != null && s.isPlaying) s.Stop();
        listenerKnown = false;
    }
}

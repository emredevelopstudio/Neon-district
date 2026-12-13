using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Video;

// Opening film before the first main menu (StreamingAssets/Intro/NeonDistrict-Intro.mp4,
// recorded in the game's own night city by NeonIntroFilmDirector).
// First start: the film runs to the end. Once seen, ENTER, SPACE or a click skips it.
// After the film a title screen waits for ENTER, then the main menu opens.
// Drawn by NeonWorldLoading (opaque startup cover), in 1600x900 design units.
internal static class NeonStartIntro
{
    const string SeenKey = "NeonDistrict.IntroSeen.v2";
    const float PrepareTimeout = 15f;
    // The city still builds behind the cover after the scene loads (cars, villas, cabins):
    // the film starts once frames have run smoothly for a moment, so it does not stutter.
    const float CalmNeeded = 2.5f, CalmFrame = .07f, MaxHold = 30f;
    static bool prepared;
    static float calmSince, lastRepaint;
    static int hitchesLogged;
    enum Phase { Off, Preparing, Film, Title, Done }
    static Phase phase = Phase.Off;
    static float phaseStarted, finishedAt = -1, blockedAt = -100;
    static bool canSkipThisRun, filmWatched;
    static VideoPlayer player;
    static AudioSource sound;
    static GUIStyle hero, kicker, hint, press, caption;

    internal static string FilmPath => Path.Combine(Application.streamingAssetsPath, "Intro", "NeonDistrict-Intro.mp4");
    internal static bool PhotoMode => HasArg("-loading-intro-photos");
    // Tests can set this before the first scene finishes loading.
    internal static bool Disabled;
    internal static bool Seen
    {
        get { try { return PlayerPrefs.GetInt(SeenKey, 0) == 1; } catch { return false; } }
    }
    internal static bool Running => phase != Phase.Off && phase != Phase.Done;
    internal static bool Finished => phase == Phase.Done;
    internal static bool OnTitle => phase == Phase.Title;
    internal static float FilmTime => player != null && phase == Phase.Film ? (float)player.time : 0f;

    // Diagnostic and measurement runs keep their old timing.
    internal static bool ShouldPlay
    {
        get
        {
            if (!File.Exists(FilmPath)) return false;
            if (PhotoMode) return true;
            // Automated tests and fresh QA profiles go straight to the menu.
            if (Disabled || NeonSaveSystem.IsDiagnosticRun || NeonSaveSystem.IsIsolatedUiTest ||
                !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NEON_SKIP_INTRO")) ||
                !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NEON_STORYQA"))) return false;
            foreach (string arg in Environment.GetCommandLineArgs())
                if (arg.StartsWith("-neon-", StringComparison.OrdinalIgnoreCase) ||
                    arg.StartsWith("-loading-", StringComparison.OrdinalIgnoreCase) ||
                    arg.Equals("-executeMethod", StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }
    }

    static bool HasArg(string name) => Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0;

    internal static void Begin()
    {
        canSkipThisRun = Seen && !PhotoMode || HasArg("-loading-intro-seen");
        filmWatched = false; finishedAt = -1; blockedAt = -100;
        prepared = false; calmSince = Time.realtimeSinceStartup; lastRepaint = -1; hitchesLogged = 0;
        if (!File.Exists(FilmPath)) { Debug.LogWarning("START INTRO: film missing " + FilmPath); phase = Phase.Done; return; }
        try
        {
            var owner = new GameObject("Neon intro film");
            UnityEngine.Object.DontDestroyOnLoad(owner);
            sound = owner.AddComponent<AudioSource>();
            sound.ignoreListenerPause = true; sound.playOnAwake = false; sound.spatialBlend = 0; sound.volume = 1;
            player = owner.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.source = VideoSource.Url;
            player.url = FilmPath;
            player.renderMode = VideoRenderMode.APIOnly;
            player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
            player.isLooping = false;
            player.skipOnDrop = true;
            player.audioOutputMode = VideoAudioOutputMode.AudioSource;
            player.controlledAudioTrackCount = 1;
            player.EnableAudioTrack(0, true);
            player.SetTargetAudioSource(0, sound);
            player.errorReceived += (source, message) => { Debug.LogWarning("START INTRO: film error " + message); EndFilm(false); };
            player.loopPointReached += source => EndFilm(true);
            player.prepareCompleted += source => prepared = true;
            Enter(Phase.Preparing);
            player.Prepare();
        }
        catch (Exception error) { Debug.LogWarning("START INTRO: " + error.Message); phase = Phase.Done; }
        Debug.Log("START INTRO: begin; seen=" + Seen + "; skippable=" + canSkipThisRun);
    }

    static void Enter(Phase next) { phase = next; phaseStarted = Time.realtimeSinceStartup; }

    static void EndFilm(bool watched)
    {
        if (phase != Phase.Film && phase != Phase.Preparing) return;
        if (watched) filmWatched = true;
        if (watched && !PhotoMode)
        {
            try { PlayerPrefs.SetInt(SeenKey, 1); PlayerPrefs.Save(); }
            catch (Exception error) { Debug.LogWarning("Intro seen flag: " + error.Message); }
        }
        if (player != null) player.Pause();
        Debug.Log("START INTRO: film " + (watched ? "watched" : "skipped") + " at " + (player != null ? player.time.ToString("F1") : "-") + " s");
        Enter(Phase.Title);
    }

    // Title screen → main menu (also used by the photo probe).
    internal static void Complete()
    {
        if (phase == Phase.Done) return;
        phase = Phase.Done; finishedAt = Time.realtimeSinceStartup;
        if (player != null)
        {
            player.Stop();
            UnityEngine.Object.Destroy(player.gameObject);
            player = null; sound = null;
        }
        Debug.Log("START INTRO: done; film watched=" + filmWatched);
    }

    // Black lift from the title screen into the menu.
    internal static void DrawFadeOut(float width, float height)
    {
        if (finishedAt < 0) return;
        float a = 1f - (Time.realtimeSinceStartup - finishedAt) / .7f;
        if (a <= 0) { finishedAt = -1; return; }
        NeonGarageMenuTheme.Fill(new Rect(0, 0, width, height), new Color(0, 0, 0, Mathf.SmoothStep(0, 1, a)));
    }

    static void Styles()
    {
        if (hero != null) return;
        NeonGarageMenuTheme.Initialize();
        hero = new GUIStyle(NeonGarageMenuTheme.Logo) { fontSize = 132, alignment = TextAnchor.MiddleCenter };
        kicker = new GUIStyle(NeonGarageMenuTheme.Small) { fontSize = 17, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        caption = new GUIStyle(NeonGarageMenuTheme.Small) { fontSize = 19, fontStyle = FontStyle.Bold };
        hint = new GUIStyle(NeonGarageMenuTheme.Small) { fontSize = 16, alignment = TextAnchor.MiddleRight };
        press = new GUIStyle(NeonGarageMenuTheme.Body) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
    }

    static Color A(Color c, float a) { c.a *= a; return c; }

    internal static void Draw(float width, float height)
    {
        Styles();
        NeonGarageMenuTheme.Fill(new Rect(0, 0, width, height), Color.black);
        if (phase == Phase.Done || phase == Phase.Off) return;
        if (Event.current.type == EventType.Repaint) Pace();
        if (phase == Phase.Preparing && !prepared && Time.realtimeSinceStartup - phaseStarted > PrepareTimeout)
        { Debug.LogWarning("START INTRO: film not ready in time"); EndFilm(false); }
        HandleInput();
        if (phase == Phase.Film || phase == Phase.Preparing) DrawFilm(width, height);
        if (phase == Phase.Preparing) DrawHold(width, height);
        else if (phase == Phase.Title) DrawTitle(width, height);
    }

    // Once per frame: wait for smooth frames, then roll the film; log hitches while it runs.
    static void Pace()
    {
        float now = Time.realtimeSinceStartup;
        float frame = lastRepaint < 0 ? 0 : now - lastRepaint;
        lastRepaint = now;
        if (frame > CalmFrame) calmSince = now;
        if (phase == Phase.Preparing && prepared && player != null &&
            (now - calmSince >= CalmNeeded || now - phaseStarted > MaxHold))
        {
            Debug.Log("START INTRO: film rolls after " + (now - phaseStarted).ToString("F1") + " s hold" + (now - calmSince >= CalmNeeded ? "" : " (still busy)"));
            player.Play();
            Enter(Phase.Film);
        }
        else if (phase == Phase.Film && frame > .1f && hitchesLogged < 20)
        {
            hitchesLogged++;
            Debug.Log("START INTRO: hitch " + (frame * 1000).ToString("F0") + " ms at film " + FilmTime.ToString("F1") + " s");
        }
    }

    // While the city finishes building: black with a small turning wheel.
    static void DrawHold(float width, float height)
    {
        float age = Time.realtimeSinceStartup - phaseStarted;
        float a = Mathf.Clamp01((age - .6f) / .8f);
        if (a <= 0) return;
        NeonGarageMenuTheme.Wheel(new Vector2(width - 84, height - 124), 15, age * 140f, A(NeonGarageMenuTheme.Accent, .8f * a));
        NeonGarageMenuTheme.Label(new Rect(width - 560, height - 139, 450, 30), "N E O N   D I S T R I C T", hint, A(NeonGarageMenuTheme.Ink, .55f * a));
    }

    static void HandleInput()
    {
        Event e = Event.current;
        bool pressed = e.type == EventType.MouseDown ||
            e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Space);
        if (pressed)
        {
            float age = Time.realtimeSinceStartup - phaseStarted;
            if (phase == Phase.Title) { if (age > .6f) Complete(); }
            else if (canSkipThisRun && age > .3f) EndFilm(false);
            else blockedAt = Time.realtimeSinceStartup;
        }
        if (e.isMouse || e.isKey) e.Use();
    }

    static void DrawFilm(float width, float height)
    {
        var texture = player != null ? player.texture : null;
        if (texture != null) GUI.DrawTexture(new Rect(0, 0, width, height), texture, ScaleMode.ScaleAndCrop, false);
        float t = FilmTime;
        // Quiet location caption, faded in like a film's opening.
        if (t > 1f && t < 5.5f)
        {
            float a = Mathf.SmoothStep(0, 1, Mathf.Clamp01(Mathf.Min((t - 1f) / .9f, (5.5f - t) / .9f)));
            NeonGarageMenuTheme.Label(new Rect(80, height - 180, 700, 30), "INNENSTADT  ·  23:41", caption, A(NeonGarageMenuTheme.Ink, .8f * a));
        }
        var rect = new Rect(width - 760, height - 62, 700, 30);
        if (canSkipThisRun) NeonGarageMenuTheme.Label(rect, "ENTER   Überspringen", hint, A(NeonGarageMenuTheme.Ink, .75f));
        else if (Time.realtimeSinceStartup - blockedAt < 2.8f)
            NeonGarageMenuTheme.Label(rect, "Beim ersten Start läuft das Intro einmal ganz. Danach kannst du es überspringen.", hint, NeonGarageMenuTheme.Accent);
    }

    static void DrawTitle(float width, float height)
    {
        float age = Time.realtimeSinceStartup - phaseStarted;
        float bg = Mathf.Clamp01(age / 1.2f);
        NeonGarageMenuTheme.Picture(new Rect(0, 0, width, height), 1.02f + age * .004f, new Vector2(.6f, .5f), A(Color.white, bg));
        NeonGarageMenuTheme.Fill(new Rect(0, 0, width, height), A(new Color(.005f, .015f, .02f), .55f * bg));
        float cx = width * .5f, logo = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.2f, 1.0f, age));
        float rise = (1 - logo) * 30;
        Glow(new Rect(cx - 700, 230 + rise, 1400, 150), "NEON", hero, A(NeonGarageMenuTheme.Ink, logo), A(NeonGarageMenuTheme.Accent, logo));
        Glow(new Rect(cx - 700, 360 + rise, 1400, 150), "DISTRICT", hero, A(NeonGarageMenuTheme.Accent, logo), A(NeonGarageMenuTheme.Accent, logo));
        float line = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.8f, 1.5f, age));
        NeonGarageMenuTheme.Fill(new Rect(cx - 160 * line, 528, 320 * line, 3), NeonGarageMenuTheme.Accent);
        NeonGarageMenuTheme.Label(new Rect(cx - 400, 540, 800, 30), "D I E   S T A D T   G E H Ö R T   D E N   S C H N E L L S T E N", kicker, A(NeonGarageMenuTheme.Ink, line));
        if (age > 1.4f)
        {
            float pulse = .45f + .55f * (.5f + .5f * Mathf.Sin((age - 1.4f) * 3.6f));
            NeonGarageMenuTheme.Label(new Rect(cx - 300, height - 190, 600, 40), "ENTER DRÜCKEN", press, A(NeonGarageMenuTheme.Ink, pulse * Mathf.Clamp01((age - 1.4f) / .5f)));
        }
        // The black frame from the film's end lifts into the title.
        if (age < .5f) NeonGarageMenuTheme.Fill(new Rect(0, 0, width, height), new Color(0, 0, 0, 1 - age / .5f));
    }

    // Text with a soft coloured halo and a drop shadow.
    internal static void Glow(Rect rect, string text, GUIStyle style, Color ink, Color glow)
    {
        if (Event.current.type == EventType.Repaint && ink.a > .01f)
        {
            NeonGarageMenuTheme.Label(new Rect(rect.x + 4, rect.y + 5, rect.width, rect.height), text, style, new Color(0, 0, 0, .6f * ink.a));
            Color halo = glow; halo.a = .07f * glow.a;
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI * .25f;
                NeonGarageMenuTheme.Label(new Rect(rect.x + Mathf.Cos(angle) * 4, rect.y + Mathf.Sin(angle) * 4, rect.width, rect.height), text, style, halo);
            }
        }
        NeonGarageMenuTheme.Label(rect, text, style, ink);
    }
}

// Test photos of the start screens for review (-loading-intro-photos <dir>).
// Plays the film in first-start form without storing the seen flag, confirms
// the title screen, photographs the menu and loading screen, and quits.
internal sealed class NeonStartScreenPhotos : MonoBehaviour
{
    static readonly float[] Times = { 2.5f, 6.8f, 10.5f, 14.5f, 19.0f, 23.0f, 28.0f, 32.0f, 38.0f };
    string folder;
    string previewStage; float previewProgress;

    internal static void Install()
    {
        if (!NeonStartIntro.PhotoMode) return;
        var owner = new GameObject("Start screen photos");
        DontDestroyOnLoad(owner);
        owner.AddComponent<NeonStartScreenPhotos>();
    }

    IEnumerator Start()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-loading-intro-photos");
        folder = index >= 0 && index + 1 < args.Length && !args[index + 1].StartsWith("-") ? args[index + 1] : Path.Combine(Application.persistentDataPath, "StartPhotos");
        Directory.CreateDirectory(folder);
        float deadline = Time.realtimeSinceStartup + 30;
        while (NeonStartIntro.FilmTime <= 0 && !NeonStartIntro.OnTitle && !NeonStartIntro.Finished && Time.realtimeSinceStartup < deadline) yield return null;
        for (int i = 0; i < Times.Length; i++)
        {
            while (!NeonStartIntro.OnTitle && !NeonStartIntro.Finished && NeonStartIntro.FilmTime < Times[i]) yield return null;
            if (NeonStartIntro.OnTitle || NeonStartIntro.Finished) break;
            yield return Shot("Film-" + (i + 1));
        }
        while (!NeonStartIntro.OnTitle && !NeonStartIntro.Finished) yield return null;
        yield return new WaitForSecondsRealtime(2.5f);
        yield return Shot("Titelbild");
        NeonStartIntro.Complete();
        yield return new WaitForSecondsRealtime(3.0f);
        yield return Shot("Startbildschirm");
        previewStage = "Umgebung wird geladen …"; previewProgress = 0;
        yield return new WaitForSecondsRealtime(1.2f);
        yield return Shot("Laden-1-Beginn");
        previewStage = "Vegetation wird vorbereitet …"; previewProgress = .46f;
        yield return new WaitForSecondsRealtime(7.5f);
        yield return Shot("Laden-2-Mitte");
        Debug.Log("START PHOTOS DONE: " + folder);
        Application.Quit();
    }

    IEnumerator Shot(string name)
    {
        yield return new WaitForEndOfFrame();
        string path = Path.Combine(folder, name + ".png");
        ScreenCapture.CaptureScreenshot(path);
        Debug.Log("START PHOTO: " + path);
        yield return null; yield return null;
    }

    void OnGUI()
    {
        if (previewStage == null) return;
        GUI.depth = -45000;
        NeonWorldLoading.DrawCover(previewStage, previewProgress, -45000);
        GUI.depth = -45000;
    }
}

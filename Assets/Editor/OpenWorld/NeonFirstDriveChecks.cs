using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class NeonFirstDriveChecks
{
    const string ScenePath = "Assets/OpenWorld/NeonDistrictOpenWorld.unity";
    const string PreviewKey = "NeonDistrict.FirstDrive.Preview";
    const string PreviewMenu = "Neon District/Erste Ausfahrt/Probefahrt mit Testspielstand";
    const string Isolation = "NeonDistrict.MapUi.Isolated";
    const string PathKey = "NeonDistrict.MapUi.SavePath";
    const string PlayCheck = "NeonDistrict.FirstDrive.PlayCheck";
    static bool CheckStoryModels => Environment.GetCommandLineArgs().Contains("-neon-story-models");

    static NeonFirstDriveChecks() => EditorApplication.playModeStateChanged += state =>
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(PlayCheck, false))
        {
            var owner = new GameObject("Isolated first drive integration check");
            UnityEngine.Object.DontDestroyOnLoad(owner);
            owner.AddComponent<Runner>();
        }
        if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(PreviewKey, false)) Disarm();
    };

    [MenuItem(PreviewMenu, true)]
    static bool CanPreview() => !EditorApplication.isPlayingOrWillChangePlaymode &&
        SceneManager.GetActiveScene().path == ScenePath && !SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);

    [MenuItem(PreviewMenu)]
    static void Preview()
    {
        if (!CanPreview()) return;
        Arm();
        EditorApplication.isPlaying = true;
    }

    static void Arm()
    {
        var path = Path.GetFullPath(Path.Combine("Temp", "FirstDrive", Guid.NewGuid().ToString("N"), "save.json"));
        SessionState.SetString(PathKey, path);
        SessionState.SetBool(Isolation, true);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(PreviewKey, true);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
    static void Disarm()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.EraseBool(PreviewKey);
        SessionState.EraseBool(PlayCheck);
        SessionState.EraseBool(Isolation);
        SessionState.EraseBool(NeonEditorTestPlayerPrefs.IsolationKey);
        SessionState.EraseString(PathKey);
    }
    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException(detail);
        Debug.Log("FIRST DRIVE PASS · " + detail);
    }

    [Serializable] sealed class Evidence { public Report[] reports; }
    [Serializable] sealed class Report { public string path; }

    public static void RunPlayCheck()
    {
        if (!Environment.GetCommandLineArgs().Contains("-neon-ui-isolated") || EditorApplication.isPlaying)
            throw new InvalidOperationException("Start a separate editor with -neon-ui-isolated.");
        Arm();
        SessionState.SetBool(PlayCheck, true);
        if (Environment.GetCommandLineArgs().Contains("-career-editor-frames"))
        {
            PlayModeWindow.SetViewType(PlayModeWindow.PlayModeViewTypes.GameView);
            PlayModeWindow.SetCustomRenderingResolution(1920, 1080, "Neon District Karriere 1080p");
        }
        if (CheckStoryModels) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        else EditorSceneManager.OpenScene(ScenePath);
        if(Environment.GetCommandLineArgs().Contains("-neon-terrace-manual"))
        {
            var view=EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView"));
            view.maximized=true; view.Focus();
        }
        EditorApplication.isPlaying = true;
    }

    sealed class Runner : MonoBehaviour
    {
        bool previousBackground;
        NeonPerformanceHitchTrace trace;
        NeonWorldStreamer measuredStreamer;
        NeonInstancedGrass measuredGrass;
        Transform measuredCar;
        string frameDirectory;
        void LateUpdate()
        {
            if (measuredCar != null)
                trace.Capture(measuredStreamer, measuredGrass, measuredCar.position, -1, -1);
        }
        IEnumerator Start()
        {
            previousBackground = Application.runInBackground;
            Application.runInBackground = true;
            var arguments = Environment.GetCommandLineArgs();
            int frames = Array.IndexOf(arguments, "-career-editor-frames");
            if (frames >= 0)
            {
                frameDirectory = Path.GetFullPath(arguments[frames + 1]);
                Directory.CreateDirectory(frameDirectory);
                trace = new NeonPerformanceHitchTrace();
            }
            // A background asset refresh can consume an entire streamed-travel
            // timeout in this separate editor. Let imports resume on test exit.
            AssetDatabase.DisallowAutoRefresh();
            var stack = new System.Collections.Generic.Stack<IEnumerator>();
            stack.Push(CheckStoryModels ? NeonStoryModelChecks.Exercise() :
                arguments.Contains("-night-story-fixture") ? NeonSceneAwakens.CheckNightCareer(null) :
                arguments.Contains("-side-c-fixture") ? NeonEastGateProbe.RunSideC() :
                arguments.Contains("-east-gate-fixture") ? NeonEastGateProbe.Run() :
                arguments.Contains("-neon-caravan-playmode") ? ExerciseCaravan() : Exercise());
            while (stack.Count > 0)
            {
                var test = stack.Peek();
                bool more;
                try { more = test.MoveNext(); }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    while (stack.Count != 0) (stack.Pop() as IDisposable)?.Dispose();
                    Exit(1);
                    yield break;
                }
                if (!more) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
                if (test.Current is IEnumerator nested) stack.Push(nested);
                else yield return test.Current;
            }
            Exit(0);
        }
        void Exit(int code)
        {
            if (trace != null)
            {
                if (measuredCar != null)
                {
                    measuredCar = null;
                    var summary = trace.End("Editor-Ausfahrt");
                    trace.WriteAll(frameDirectory);
                    File.WriteAllText(Path.Combine(frameDirectory, "Frames.json"), JsonUtility.ToJson(summary, true));
                    Debug.Log($"CAREER EDITOR FRAMES {Screen.width}x{Screen.height} · {SystemInfo.graphicsDeviceName} · {QualitySettings.names[QualitySettings.GetQualityLevel()]}");
                }
                trace.Dispose();
            }
            NeonSaveSystem.Instance?.EndSession();
            Application.runInBackground = previousBackground;
            AssetDatabase.AllowAutoRefresh();
            // Preference isolation remains armed until all PlayMode objects have been destroyed.
            EditorApplication.Exit(code);
        }
        static IEnumerator AwaitCaravan(Func<bool> ready, float limit, string phase)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + limit;
            while (!ready())
            {
                if (NeonWorldLoading.Error != null || Time.realtimeSinceStartupAsDouble >= deadline)
                    throw new TimeoutException(phase + " · " + NeonWorldLoading.Stage + " · " + NeonWorldLoading.Error);
                yield return null;
            }
        }

        static bool CaravanReady()
        {
            var walker = FindFirstObjectByType<GarageFirstPerson>();
            return NeonSaveSystem.SessionRunning && !NeonPauseMenu.IsPaused && !NeonWorldLoading.IsLoading &&
                NeonWorldLoading.Succeeded && !NeonSaveSystem.PositionRestoreActive && walker != null && walker.IsOnFoot &&
                walker.PlayerTransform != null && walker.GetComponent<VillaGarageTransition>().InFontanelles;
        }

        static IEnumerator WalkCaravan(GarageFirstPerson walker, Vector3 target)
        {
            var foot = walker.PlayerTransform;
            var capsule = foot.GetComponent<CharacterController>();
            Check(capsule != null && capsule.enabled, "Aktiver CharacterController im Wohnhof");
            double deadline = Time.realtimeSinceStartupAsDouble + 25;
            while (true)
            {
                Vector3 delta = Vector3.ProjectOnPlane(target - foot.position, Vector3.up);
                if (delta.sqrMagnitude <= .17f * .17f) yield break;
                if (Time.realtimeSinceStartupAsDouble >= deadline || !walker.IsOnFoot || !capsule.enabled ||
                    !Mathf.Approximately(Time.timeScale, 1))
                    throw new InvalidOperationException("Fußweg unterbrochen bei " + NeonFontanellesHouse.Local(foot.position));
                // Apply one capped, collision-resolved walking step per actual rendered frame.
                capsule.Move(delta.normalized * Mathf.Min(delta.magnitude, 2.4f * Mathf.Min(Time.deltaTime, .07f)));
                yield return null;
            }
        }

        IEnumerator ExerciseCaravan()
        {
            yield return AwaitCaravan(() => FindFirstObjectByType<NeonPauseMenu>()?.MainMenuOpen == true, 360, "Hauptmenü");
            var save = NeonSaveSystem.Instance;
            Check(NeonSaveSystem.IsIsolatedUiTest && !save.HasValidSave, "Leerer isolierter Wohnwagen-Spielstand");
            FindFirstObjectByType<NeonPauseMenu>().SendMessage("LoadGarageSave");
            yield return AwaitCaravan(CaravanReady, 480, "Neuer Wohnhof");
            save = NeonSaveSystem.Instance;
            var walker = FindFirstObjectByType<GarageFirstPerson>();
            var house = FindFirstObjectByType<NeonFontanellesHouse>();
            var garage = NeonSaveSystem.LocalGarage;
            Check(house != null && house.IsCaravan && NeonVillaGarageStorage.UsesStarterCaravan &&
                house.GarageFloor != null && house.ParkingPlaces.Length == 2, "Wohnwagen mit zwei gebauten Stellplätzen");
            Check(garage.Credits == 6000 && garage.OwnedVehicleIds.SequenceEqual(new[] { "bmw" }) &&
                !NeonVillaGarageStorage.IsOwned(NeonMeditationVilla.PropertyId) &&
                !NeonVillaGarageStorage.IsOwned(NeonVillaGarageStorage.PrimaryHomeId), "Eigener BMW und 6.000 Credits im neuen Haushalt");
            Check(Vector3.Distance(walker.PlayerTransform.position, house.HouseSpawn) < .5f &&
                Physics.RaycastAll(walker.PlayerTransform.position + Vector3.up * .8f, Vector3.down, 1.6f)
                    .Any(hit => hit.collider.transform.IsChildOf(house.transform) && hit.normal.y > .8f),
                "Fußspawn auf dem gebauten Innenboden");
            Vector3 door = NeonFontanellesHouse.Point(new Vector3(-4, .1f, 7.85f));
            yield return WalkCaravan(walker, door);
            yield return WalkCaravan(walker, NeonFontanellesHouse.Point(new Vector3(-4, .1f, 3)));
            yield return WalkCaravan(walker, house.GarageFootSpawn);
            Check(Vector3.Distance(walker.PlayerTransform.position, house.GarageFootSpawn) < .48f,
                "Vom Wohnraum durch die offene Tür zu Fuß bis an den Carport");
            yield return WalkCaravan(walker, NeonFontanellesHouse.Point(new Vector3(-4, .1f, 3)));
            yield return WalkCaravan(walker, door);
            yield return WalkCaravan(walker, house.HouseSpawn);
            var saved = walker.PlayerTransform.position;
            Check(save.TrySave(out string saveMessage), "Wohnwagen-Innenpose sichern · " + saveMessage);
            Check(save.TryLoad(out string loadMessage), "Prüfsumme regulär laden · " + loadMessage);
            NeonStartMenu.ContinueAfterReload = true;
            yield return SceneManager.LoadSceneAsync(ScenePath);
            yield return AwaitCaravan(CaravanReady, 480, "Wohnwagen nach Szenenwechsel");
            walker = FindFirstObjectByType<GarageFirstPerson>();
            float difference = Vector3.Distance(saved, walker.PlayerTransform.position);
            Check(FindFirstObjectByType<NeonFontanellesHouse>().IsCaravan && difference < .4f &&
                NeonSaveSystem.LocalGarage.Credits == 6000, $"Gespeicherter Haushalt wiederhergestellt · Abweichung {difference:F3} m");
            Debug.Log("CARAVAN EDITOR PLAYMODE PASS");
        }

        IEnumerator Exercise()
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 360;
            NeonPauseMenu menu;
            while ((menu = FindFirstObjectByType<NeonPauseMenu>()) == null || !menu.MainMenuOpen)
            {
                if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException("Startmenü");
                yield return null;
            }
            Check(NeonSaveSystem.IsIsolatedUiTest && !NeonSaveSystem.Instance.HasValidSave, "Leerer isolierter Speicherplatz");
            deadline = Time.realtimeSinceStartupAsDouble + 600;
            menu.SendMessage("LoadGarageSave");
            while (NeonFirstDrive.Active == null)
            {
                if (NeonWorldLoading.Error != null || NeonMenuPreloader.Error != null || Time.realtimeSinceStartupAsDouble > deadline)
                    throw new TimeoutException("Erste Ausfahrt · " + NeonWorldLoading.Stage + " · " + NeonWorldLoading.Error + " · " + NeonMenuPreloader.Error);
                yield return null;
            }
            var car = FindFirstObjectByType<PrototypeCarController>();
            var map = FindFirstObjectByType<NeonWorldMap>();
            var garage = NeonSaveSystem.LocalGarage;
            var walker = car.GetComponent<GarageFirstPerson>();
            Check(walker.IsOnFoot && (car.transform.position - NeonFirstDrive.Departure).sqrMagnitude < 4 &&
                garage != null && garage.ClubCareer && garage.OwnedVehicleIds.SequenceEqual(new[]{"bmw"}) && garage.Credits==6000 &&
                map.FirstDriveWaypoint, "Auf der Stadtterrasse neben dem BMW mit 6.000 Credits");
            var home = NeonFirstDrive.GarageDoor;
            Check(map.Waypoint == new Vector2(home.x, home.z), "Direkte erste Fahrt nach Fontanelles");
            if(Environment.GetCommandLineArgs().Contains("-neon-terrace-manual"))
            {
                yield return NeonTerraceDriveChecks.ObservePlayer(car);
                yield break;
            }
            if (Environment.GetCommandLineArgs().Contains("-career-terrace-drive"))
            {
                if (trace != null)
                {
                    measuredStreamer = FindAnyObjectByType<NeonWorldStreamer>();
                    measuredGrass = FindObjectsByType<NeonInstancedGrass>(FindObjectsSortMode.None).First(grass => !grass.IsLocalSurface);
                    trace.Begin();
                    measuredCar = car.transform;
                }
                yield return NeonTerraceDriveChecks.Drive(car,map);
                yield break;
            }
            Check(walker.TryEnterNearbyVehicle(false) && car.enabled, "Einstieg in den eigenen BMW");
            if (Environment.GetCommandLineArgs().Contains("-neon-night-run"))
            {
                Application.runInBackground = true;
                yield return NeonNightRunChecks.Exercise(car);
                yield break;
            }
            bool arrival = Environment.GetCommandLineArgs().Contains("-neon-first-drive-arrival");
            if (arrival)
            {
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.GetFullPath("Logs/FirstDrive-Stadtterrasse.png"));
            }
            map.RouteToDestination(NeonDestinations.Meeting);
            Check(!map.FirstDriveWaypoint && map.Waypoint == NeonDestinations.Meeting.GpsTarget, "Midnight Yard als selbst gewähltes Ziel");
            Check(!NeonVillaGarageStorage.IsOwned(NeonMeditationVilla.PropertyId), "Villa als Langzeitziel");
            var save = NeonSaveSystem.Instance;
            var quote = NeonVehicleTrade.Offer(NeonFirstDrive.Dealer, "nissan_skyline_rb26");
            Check(!garage.OwnedVehicleIds.Contains(quote.Model) && save.Purchase(quote).Contains("fehlen"), "Unterdeckung");
            garage.RecordDrivenMetres(5000);
            Check(garage.Credits == NeonGarageInventory.LegacyStartCredits + 5 * NeonGarageInventory.KilometreBonus, "Kilometerprämie");
            garage.Reward(NeonVehicleTrade.Price(quote.Model) - garage.Credits);
            Check(save.Purchase(quote).Contains("Schlüssel") && garage.Credits == 0 &&
                garage.OwnedVehicleIds.Contains(quote.Model), "Kauf und Guthaben im verifizierten Spielstand");
            Check(save.Purchase(quote).Contains("bereits") && save.TryGetMenuSummary(out _), "Doppelkauf und gültiger Snapshot");
            if (arrival)
            {
                var visit = VisitClubAndGarage(car, map);
                while (visit.MoveNext()) yield return visit.Current;
                Check(save.TrySave(out string message), "Garagenbesuch gespeichert · " + message);
            }
            else
            {
                map.SetWaypoint(new Vector2(12, 30));
                yield return null;
                yield return null;
                Check(NeonFirstDrive.Active == null && map.HasWaypoint && map.Waypoint == new Vector2(12, 30), "Freie Zielwahl beendet Begleitung");
            }
            Check(save.TryLoad(out _), "Gekauften Wagen laden");
            NeonStartMenu.ContinueAfterReload = true;
            var reload = SceneManager.LoadSceneAsync(ScenePath);
            yield return reload;
            deadline = Time.realtimeSinceStartupAsDouble + 360;
            do
            {
                yield return null;
                if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException("Fortsetzen");
            } while (NeonWorldLoading.IsLoading || !NeonWorldLoading.Succeeded);
            garage = NeonSaveSystem.LocalGarage;
            Check(NeonFirstDrive.Active == null && garage != null && garage.Credits == 0 && garage.OwnedVehicleIds.Contains(quote.Model),
                "Fortsetzen stellt das Fahrzeug ohne neue Intro-Fahrt wieder her");
            Check(NeonVillaGarageStorage.Plan(NeonPlayerPropertyCatalog.StarterHomeId, garage.OwnedVehicleIds, "bmw", 2, null)
                .Take(2).Contains(quote.Model), "Gekaufter Wagen hat einen sichtbaren Stellplatz");
        }

        static IEnumerator VisitClubAndGarage(PrototypeCarController car, NeonWorldMap map)
        {
            // Move between streamed locations in the isolated fixture. The encounter,
            // automatic shutter, parking sequence and switch to walking run normally.
            var restore = car.gameObject.AddComponent<NeonSavedPositionRestore>();
            yield return restore.Restore(NeonFirstDrive.Meeting + Vector3.up * .8f, Quaternion.Euler(0, 180, 0));
            restore.RestoreInterpolation();
            Check(restore.Succeeded, "Befahrbarer Treffpunkt am Midnight Yard");
            yield return new WaitForSeconds(.6f);
            Check(!map.FirstDriveWaypoint && map.Waypoint == NeonDestinations.Meeting.GpsTarget,"Persönliches Ziel am Treff bleibt gewählt");
            map.ClearWaypoint();
            var approach = NeonFontanellesHouse.Point(new Vector3(-22.6f, .8f, -2.3f));
            yield return restore.Restore(approach, NeonFontanellesHouse.Rotation * Quaternion.Euler(0, 82, 0));
            restore.RestoreInterpolation();
            Check(restore.Succeeded, "Befahrbare Anfahrt vor dem Westtor");
            UnityEngine.Object.Destroy(restore);
            var villa = car.GetComponent<VillaGarageTransition>();
            var walker = car.GetComponent<GarageFirstPerson>();
            double deadline = Time.realtimeSinceStartupAsDouble + 90;
            while (!villa.InFontanelles || !walker.IsOnFoot || map.HasWaypoint || villa.IsEntrySequencePlaying)
            {
                if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException("Ankunft in Fontanelles");
                yield return null;
            }
            Check(NeonFirstDrive.Active == null && car.GetComponent<VillaVehicleSelection>().ParkedCount == 1,
                "Freier Garagenbesuch nach eigenem Ziel mit zweitem Wagen");
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.GetFullPath("Logs/FirstDrive-Fontanelles.png"));
            while (NeonFirstDrive.Active != null)
            {
                if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException("Abschluss der ersten Ausfahrt");
                yield return null;
            }
        }
    }

    // The editor binds its navigation cache to every gameplay/test script too.
    // Re-export the existing QA candidate only if every spatial input and the complete
    // directed road graph still match the published cache. Never promote its audit status.
    public static void RefreshCandidate()
    {
        if (!Application.isBatchMode || Application.isPlaying) throw new InvalidOperationException("Offline only");
        var bake = Resources.Load<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactBakeResource);
        var old = JsonUtility.FromJson<NeonEuropeanRoadNetwork.ExactInputManifest>(
            Resources.Load<TextAsset>(NeonEuropeanRoadNetwork.ExactBakeInputsResource).text);
        var current = NeonExactNavigationBakeTool.CreateInputManifest();
        var changedPaths = current.sourcePins.Where(p => !old.sourcePins.Any(o => o.path == p.path && o.sha256 == p.sha256)).Select(p => p.path).ToArray();
        string[] needsRoadReview = {
            "Assets/OpenWorld/NeonWorldStreamer.cs", "Assets/Scripts/OpenWorld/NeonStartupChunks.cs",
            // The physical approach can change when the race barrier opens for a convoy.
            "Assets/Scripts/NeonRidge/NeonRidgeEntrance.cs",
            "Assets/Scripts/LivingCity/CityWorldTraffic.cs"
        };
        string[] nightCareer = {
            "NeonSceneAwakens.JourneyBook", "NeonSceneAwakens.JourneyRoads", "NeonSceneAwakens.Journey",
            "NeonSceneAwakens.Procession", "NeonDestinations.NightRun", "NeonSceneAwakens.JourneyQA"
        };
        var changed = changedPaths.Except(needsRoadReview).Except(nightCareer.Select(name => "Assets/Scripts/Nachtfahrt/"+name+".cs")).Select(Path.GetFileName);
        string[] gameplayFiles = {
            "NeonWorldShaderWarmup.cs", "NeonWorldShaderWarmup.NativeMap.cs", "NeonTerraceDriveProbe.cs",
            "NeonNightRunProbe.cs", "NeonCareerWindowsQa.cs", "NeonCareerTestFiles.cs", "NeonMapWorldWindowsBuild.cs", "NeonCityQaPlayerPrefs.cs",
            "NeonParkedVehicleLodBake.cs", "NeonCircuitInspectionQa.cs", "NeonNaturePresentation.cs", "NeonParkedVehicleDetail.cs",
            "NeonPerformanceQa.Villa.cs", "NeonShadowMeshPackingQa.cs", "NeonVillaInteriorQuality.cs", "VillaVehicleSelection.cs",
            "NeonSuzukaScenery.cs", "NeonWorldLifeRuntime.cs",
            "CityTrafficVehicleCatalog.cs", "NeonNikoR34Builder.cs", "NeonStoryModelChecks.cs",
            "NeonFontanellesLookout.cs", "NeonTerraceDriveChecks.cs", "NeonVillaGarageEntrySequence.cs", "VillaGarageTransition.Fontanelles.cs",
            "NeonWorldMap.Presentation.cs", "NeonMapIcons.cs", "CityWorldTraffic.cs",
            // Visual settings and renderers share this source inventory. Their
            // refresh still requires all original spatial and lane digests below.
            "NeonLampGlare.cs", "NeonLampGlareQa.cs", "NeonLampLensDetail.cs", "NeonLampSignalGlow.cs",
            "CityVehiclePresentation.Lighting.cs",
            "NeonF82GraphicsLod.cs", "NeonF82Phase2Batch.cs", "NeonGameSettings.Garage.cs",
            "NeonGameSettings.Graphics.cs", "NeonGameSettings.cs", "NeonGraphicsPresentation.cs",
            "NeonGraphicsQuality.cs", "NeonInstancedGrass.cs", "NeonMapWorldWindowsQa.cs", "NeonPerformanceQa.cs",
            "M4ExhaustBubbles.cs", "VehicleNitro.cs", "NeonExhaustFx.cs", "NeonExhaustFxAmgLayers.cs", "NeonExhaustFxAllPreview.cs",
            "NeonGaragePreloadCheck.cs", "NeonStartMenu.cs", "NeonStartupFlow.cs",
            "NeonMissionJournal.cs", "NeonStoryConvoy.cs", "NeonNightRun.cs", "NeonNightRunChecks.cs", "NeonInputBindings.cs", "NeonRidgeSession.cs",
            "NeonSceneAwakens.cs", "NeonSceneAwakens.EastGate.cs", "NeonSceneMeeting.cs", "NeonEastGateProbe.cs",
            "NeonSceneAwakens.EastGateDrive.cs", "NeonEastGateProbe.SideC.cs", "NeonDestinations.OsttorVisuals.cs",
            "NeonDestinations.cs", "NeonDestinations.Build.cs", "NeonChapterThreeDriveProbe.cs", "NeonChapterThreeRoadDriver.cs",
            "NeonStarterHomeWalkProbe.cs", "NeonStarterPropertyProbe.cs",
            "NeonFirstDrive.cs", "NeonFirstDriveChecks.cs", "NeonPauseValidation.cs", "CityPedestrian.cs",
            "GarageFirstPerson.cs", "GarageVehicleCollection.cs", "NeonDestinationDialog.cs", "NeonDestinationPresentation.cs",
            "NeonFastTravelPoints.cs", "NeonGarageInventory.cs", "NeonGpsRoute.cs", "NeonPauseMenu.Garage.cs", "NeonPauseMenu.cs",
            "NeonRaceLeaderboard.cs", "NeonSaveSystem.Menu.cs", "NeonSaveSystem.cs", "NeonSoundscapeWindowsQa.cs",
            "NeonVehicleOdometer.cs", "NeonVehicleTrade.cs", "NeonWorldAmbience.cs", "NeonWorldLoading.cs", "NeonWorldMap.cs",
            "VillaGarageTransition.Meditation.cs", "PrototypeDrivingHUD.cs", "PrototypeFollowCamera.cs", "PrototypeTimeTrial.cs"
        };
        Check(!changed.Except(gameplayFiles).Any() && !old.sourcePins.Select(p => p.path).Except(current.sourcePins.Select(p => p.path)).Any(),
            "Quelländerungen auf Spielablauf, Darstellung und zugehörige Prüfungen begrenzt · " + string.Join(", ", changed.Except(gameplayFiles)));
        const string urbanLayout = "Assets/Resources/NeonMap/UrbanLayout.json";
        bool reviewedCity = current.profileInputsSha256 != old.profileInputsSha256 &&
            old.runtimePins.Count == current.runtimePins.Count &&
            current.runtimePins.All(p => old.runtimePins.Any(o => o.path == p.path && (o.sha256 == p.sha256 || p.path == urbanLayout))) &&
            current.runtimePins.Any(p => p.path == urbanLayout && old.runtimePins.Any(o => o.path == p.path && o.sha256 != p.sha256));
        var network = NeonEuropeanRoadNetwork.RestoreExactBake(bake);
        Check(bake.candidateTest && bake.qaPending && !bake.acceptedNavigationAudit &&
            current.mapSha256 == old.mapSha256 && current.bindingSha256 == old.bindingSha256 &&
            (current.profileInputsSha256 == old.profileInputsSha256 || reviewedCity) && current.urbanGeometrySha256 == old.urbanGeometrySha256 &&
            current.urbanPlacementSha256 == old.urbanPlacementSha256 && current.poiLayoutRevision == old.poiLayoutRevision &&
            NeonEuropeanRoadNetwork.ExactNetworkDigest(network) == bake.networkGeometrySha256, "Weltgeometrie und gerichtetes Straßennetz");
        string[] paths = JsonUtility.FromJson<Evidence>(Resources.Load<TextAsset>(NeonEuropeanRoadNetwork.ExactCandidateEvidenceResource).text)
            .reports.Select(r => r.path).ToArray();
        const string manifestPath = "Assets/Resources/NeonMap/ExactRoadAcceptance.json";
        var activation = JsonUtility.FromJson<NeonExactRoadActivation.Manifest>(File.ReadAllText(manifestPath));
        Check(activation.qaPending && activation.sourceRevision == bake.sourceRevision, "Aktueller Testkandidat");
        if (reviewedCity || changedPaths.Intersect(needsRoadReview).Any())
        {
            string publishedDigest = bake.networkGeometrySha256;
            try
            {
                NeonExactRoadWorld.AuditForce = NeonExactPoiLayout.AuditForce = true;
                NeonExactNavigationValidation.Validate();
            }
            finally { NeonExactRoadWorld.AuditForce = NeonExactPoiLayout.AuditForce = false; }
            var reviewed = AssetDatabase.LoadAssetAtPath<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactPreviewPath);
            Check(reviewed != null && reviewed.sourceRevision == NeonExactNavigationBakeTool.SourceRevision(),
                "Frische GPS- und Asphaltprüfung für die geänderte Chunk-Vorbereitung");
            network = NeonEuropeanRoadNetwork.RestoreExactBake(reviewed);
            Check(NeonEuropeanRoadNetwork.ExactNetworkDigest(network) == publishedDigest,
                "Vollständig neu geprüfte Fahrspuren, Verbindungen und Zufahrten entsprechen dem Testkandidaten");
        }
        NeonExactRoadWorld.AuditForce = true;
        try
        {
            var export = NeonExactNavigationBakeTool.ExportCandidateForWindows(network, paths);
            activation.sourceRevision = export.sourceRevision;
            activation.navigationInputsSha256 = export.navigationInputsSha256;
            File.WriteAllText(manifestPath, JsonUtility.ToJson(activation, true), new System.Text.UTF8Encoding(false));
            AssetDatabase.ImportAsset(manifestPath, ImportAssetOptions.ForceSynchronousImport);
        }
        finally { NeonExactRoadWorld.AuditForce = false; }
        NeonExactNavigationBakeTool.ValidateCandidateForBuild();
        Run();
    }

    // Offline batch check uses the production graph, audio imports, inventory and verified save file.
    public static void Run() => RunChecks(false);
    public static void RunIsolated() => RunChecks(true);

    public static void RunIntroObjectiveCheck()
    {
        if (!Application.isBatchMode || Application.isPlaying || SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("Run in a separate batch editor session.");
        Arm();
        var previous = NeonMissionJournal.Current;
        GameObject owner = null;
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            owner = new GameObject("Isolated intro objective check");
            var save = owner.AddComponent<NeonSaveSystem>();
            NeonEditorTestPlayerPrefs.SetInt(NeonVehicleOdometer.KeyPrefix + NeonMissionJournal.StarterVehicle, 12345);
            Check(save.TryStartLegacyQaGame(out string error), "Frisches Intro gespeichert · " + error);
            NeonMissionJournal.Restore(null);
            Check(save.TryLoad(out error) && NeonMissionJournal.Current.introPending &&
                NeonMissionJournal.ActiveObjective(null, null).Title.StartsWith("Kapitel 1"), "Intro-Ziel bleibt nach Laden aktiv · " + error);
            Check(!NeonMissionJournal.IntroDistanceReached(12.944) && NeonMissionJournal.IntroDistanceReached(12.945),
                "Historische BMW-Kilometer zählen nicht · Wechsel bei 600 m");
            NeonMissionJournal.CompleteIntro();
            Check(NeonMissionJournal.ActiveObjective(null, null).Title.StartsWith("Kapitel 2"), "Einladung nach abgeschlossenem Intro verfügbar");

            string isolatedPath = SessionState.GetString(PathKey, "");
            File.Copy("Tools/Kapitel3-Fahrtest/Kapitel2-Martin.json", isolatedPath, true);
            Check(save.TryLoad(out error) && !NeonMissionJournal.Current.introPending &&
                NeonMissionJournal.Find(NeonNightRun.MissionId)?.choice == 2 &&
                NeonMissionJournal.ActiveObjective(null, null).Title.StartsWith("Kapitel 3"), "Martin-Anschlussstand lädt mit Kapitel-3-Ziel · " + error);
        }
        finally
        {
            if (owner != null) UnityEngine.Object.DestroyImmediate(owner);
            NeonMissionJournal.Restore(previous);
            Disarm();
        }
    }

    static void RunChecks(bool offline)
    {
        if (!Application.isBatchMode || SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("Run in a separate batch editor session.");
        Arm();
        try
        {
            var garage = NeonGarageInventory.Starter();
            Check(garage.IsValid() && garage.vehicles.Count == 1 && garage.credits == 6000, "Ein BMW und Startguthaben");
            var older = JsonUtility.FromJson<NeonGarageInventory>("{\"vehicleIds\":[\"bmw\"]}");
            Check(older.IsValid() && !older.clubCareer, "Frühere Garage bleibt kompatibel");
            garage.Earn(NeonGarageInventory.DiscoveryBonus);
            garage.Earn(NeonGarageInventory.KilometreBonus);
            var quote = NeonVehicleTrade.Offer(NeonFirstDrive.Dealer, "nissan_skyline_rb26");
            garage.Earn(NeonVehicleTrade.Price(quote.Model) + 200 - garage.credits);
            string json = JsonUtility.ToJson(garage);
            Check(NeonVehicleTrade.TryPrepare(quote, json, "bmw", out var offer, out _) && json == JsonUtility.ToJson(garage), "Kaufangebot ohne Vorabbuchung");
            var delivered = JsonUtility.FromJson<NeonGarageInventory>(offer.ReplacementInventory);
            delivered.credits -= NeonVehicleTrade.Price(quote.Model);
            Check(delivered.IsValid() && delivered.credits == 200 && delivered.vehicles.Count == 2 &&
                !NeonVehicleTrade.TryPrepare(quote, JsonUtility.ToJson(delivered), "bmw", out _, out _), "Guthaben, Serienfahrzeug und Doppelkaufschutz");
            foreach (var site in NeonDestinations.All) if (site.Use == NeonDestinations.Purpose.Dealer)
                foreach (string id in site.Models) Check(NeonVehicleTrade.Price(id) > 0, "Katalogpreis " + site.Id + "/" + id);
            foreach (var name in new[] { "Rain", "Paddock", "CourtyardNight", "ClubCourtyard", "Phone", "Keys", "ThrottleBlip" })
            {
                var clip = Resources.Load<AudioClip>("FirstDriveAudio/" + name);
                Check(clip != null && clip.samples > 4000 && clip.channels == 1, "Audioimport " + name);
            }
            CheckSaveTransaction();
            var gps = offline ? new NeonGpsRoute(NeonEuropeanRoadNetwork.RestoreExactBake(
                Resources.Load<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactBakeResource))) : new NeonGpsRoute();
            NeonSceneAwakens.AuditJourneyBook();
            NeonSceneAwakens.CheckOfflineRoutes(gps);
            var home = NeonFirstDrive.GarageDoor;
            var garageGoal = new Vector2(home.x, home.z);
            Check(gps.CalculateFirstDrive(NeonFirstDrive.Departure, garageGoal, true) &&
                gps.WorldPoints.Count >= 6 && gps.Distance >= 130 && gps.Distance <= 320,
                $"Direkter Heimweg {gps.Distance:F0} m");
            Check(gps.EstimatedSeconds > 0 && gps.EstimatedSeconds < 100,
                $"GPS-Schätzung ab Haltebucht inklusive Hauseinfahrt {gps.EstimatedSeconds:F0} s");
            Check(gps.CalculateLookoutReturn(NeonFirstDrive.Home) && gps.WorldPoints.Last()==NeonFontanellesLookout.ReturnBay,
                "Rückfahrt bis zur öffentlichen Parkbucht am Boulevard");
            float total = 0;
            var from = NeonFirstDrive.Departure;
            foreach (Vector3 to in new[] { NeonFirstDrive.Meeting, NeonFirstDrive.Home })
            {
                Check(gps.CalculateFirstDrive(from, new Vector2(to.x, to.z), to == NeonFirstDrive.Home) && gps.WorldPoints.Count >= 2,
                    "GPS von " + from + " nach " + to);
                total += gps.Distance;
                Debug.Log($"FIRST DRIVE ROUTE · {gps.Distance:F0} m");
                from = to;
            }
            Check(total > 3000, $"Gesamtroute mit freiwilligem Clubbesuch {total:F0} m");
        }
        finally { Disarm(); }
    }

    static void CheckSaveTransaction()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        var owner = new GameObject("Isolated local purchase");
        var car = owner.AddComponent<PrototypeCarController>();
        owner.AddComponent<VillaVehicleSelection>();
        owner.AddComponent<VillaGarageTransition>();
        owner.GetComponent<Rigidbody>().isKinematic = true;
        var garage = owner.AddComponent<GarageVehicleCollection>();
        garage.AcceptPurchase(NeonGarageInventory.Starter());
        var save = owner.AddComponent<NeonSaveSystem>();
        save.SendMessage("Awake");
        string path = SessionState.GetString(PathKey, "");
        try
        {
            Check(save.TryStartLegacyQaGame(out string reason), "Neuer verifizierter Snapshot · " + reason);
            garage.SendMessage("LoadOwnership");
            save.BeginSession();
            var quote = NeonVehicleTrade.Offer(NeonFirstDrive.Dealer, "nissan_skyline_rb26");
            Check(garage.OwnedVehicleIds.Count == 1 && !NeonVillaGarageStorage.IsOwned(NeonMeditationVilla.PropertyId), "Starterbesitz nach Laden");
            Check(save.Purchase(quote).Contains("fehlen"), "Unterdeckung ohne Buchung");
            garage.RecordDrivenMetres(5000f);
            Check(garage.Credits == NeonGarageInventory.LegacyStartCredits + 5 * NeonGarageInventory.KilometreBonus, "Kilometerprämie");
            int purchasePrice = NeonVehicleTrade.Price(quote.Model);
            garage.Reward(purchasePrice - garage.Credits);
            // A file cannot be a directory. This fails the real transaction before commit.
            SessionState.SetString(PathKey, Path.Combine(path, "blocked.json"));
            Check(save.Purchase(quote).Contains("nicht gespeichert") && garage.Credits == purchasePrice && garage.OwnedVehicleIds.Count == 1,
                "Fehlgeschlagener Schreibvorgang behält Geld und Bestand");
            SessionState.SetString(PathKey, path);
            Check(save.Purchase(quote).Contains("Schlüssel") && garage.Credits == 0 && garage.OwnedVehicleIds.Count == 2, "Gebuchte Lieferung");
            Check(save.Purchase(quote).Contains("bereits") && File.Exists(path + ".bak"), "Doppelkaufschutz und Sicherung");
            Check(save.TryLoad(out reason), "Prüfsummen-Spielstand geladen · " + reason);
            garage.SendMessage("LoadOwnership");
            Check(garage.OwnedVehicleIds.Count == 2 && garage.Credits == 0 &&
                NeonVillaGarageStorage.Plan(NeonPlayerPropertyCatalog.StarterHomeId, garage.OwnedVehicleIds, "bmw", 2, null).Contains(quote.Model),
                "Kauf, Guthaben und Garagenplatz überstehen das Laden");
            var point = NeonFastTravelPoints.All.First(p => !p.AlwaysUnlocked);
            NeonFastTravelPoints.Discover(point.Position);
            NeonFastTravelPoints.Discover(point.Position);
            Check(garage.Credits == NeonGarageInventory.DiscoveryBonus, "Entdeckung genau einmal vergütet");
            NeonRaceLeaderboard.Record("trial", "bmw", 63);
            NeonRaceLeaderboard.Record("trial", "bmw", 61);
            Check(garage.Credits == NeonGarageInventory.DiscoveryBonus + NeonGarageInventory.CourseBonus, "Rennart genau einmal vergütet");
            garage.RecordDrivenMetres(30000);
            Check(NeonVillaGarageStorage.UsesStarterCaravan &&
                NeonVillaGarageStorage.IsOwned(NeonPlayerPropertyCatalog.StarterHomeId) &&
                !NeonVillaGarageStorage.IsOwned(NeonMeditationVilla.PropertyId) &&
                !NeonVillaGarageStorage.IsOwned(NeonVillaGarageStorage.PrimaryHomeId),
                "Der erste Wohnwagen gehört dem Spieler. Fahrprämien sparen auf den späteren Hauskauf.");
        }
        finally
        {
            SessionState.SetString(PathKey, path);
            save.EndSession();
            UnityEngine.Object.DestroyImmediate(owner);
        }
    }
}

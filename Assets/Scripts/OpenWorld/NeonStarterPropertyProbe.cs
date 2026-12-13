#if UNITY_EDITOR || NEON_CAREER_QA
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using A = NeonInputBindings.Action;
using static NeonStarterHomeWalkProbe;

// A separate property transaction following the verified walk and home reload.
// The public map's standard road fast-travel performs the trip to Stadtblick.
internal static class NeonStarterPropertyProbe
{
    internal static IEnumerator Buy(GarageFirstPerson walker)
    {
        var car = walker.Car;
        var villa = walker.GetComponent<VillaGarageTransition>();
        var map = Object.FindFirstObjectByType<NeonWorldMap>();
        var garage = NeonSaveSystem.LocalGarage;
        const string id = NeonMeditationVilla.PropertyId;
        var listing = NeonPlayerPropertyCatalog.Find(id);
        Check(!NeonVillaGarageStorage.IsOwned(id) && listing != null && listing.Capacity == NeonMeditationVilla.GarageBayCount &&
            listing.ReferencePrice == NeonPlayerPropertyCatalog.StadtblickPrice, "Wohnwagenbesitzer erhält ein separates Angebot für Villa Stadtblick mit zehn Plätzen");
        NeonInputBindings.BeginValidationInput();
        try
        {
            yield return Walk(walker, NeonFontanellesHouse.Point(new Vector3(-4, .07f, 7.85f)), "Rückweg durch die Wohnwagentür");
            yield return Walk(walker, NeonFontanellesHouse.Point(new Vector3(-4, .07f, 3)), "Rückweg über den Hof");
            yield return Walk(walker, NeonFontanellesHouse.Point(new Vector3(-2, .1f, -3)), "Garagengang");
            yield return Walk(walker, NeonFontanellesHouse.Point(new Vector3(7.45f, .1f, -1)), "Gang zwischen den Stellplätzen");
            yield return Walk(walker, NeonFontanellesHouse.Point(new Vector3(7.45f, .1f, 3.5f)), "Fahrertür des ersten BMW");
            Check(walker.TryEnterNearbyVehicle(false), "An der Fahrertür in den BMW eingestiegen");
            Check(villa.TryStartSeatedDeparture(out var departure), "Garagenausfahrt bestätigt · " + departure);
            yield return Wait(() => !villa.InVilla && !villa.IsDirectDrivePending && !villa.IsEntrySequencePlaying &&
                !NeonWorldLoading.IsLoading && map.CanFastTravel, 160, "Ausgefahren und Karte im stehenden Wagen verfügbar");
            var street = NeonExactPoiLayout.MeditationRoadAnchor;
            Check(NeonRoadFastTravel.TrySelect(new Vector2(street.x, street.z), NeonGpsRoute.TargetLevel.Ground,
                18, out var destination, out var reason), "Befahrbare Zielspur beim Makler · " + reason);
            Check(map.OpenFastTravel(), "Öffentliche Schnellreisekarte geöffnet");
            yield return map.StartCoroutine("Travel", destination);
            Check(!NeonWorldMap.TransitionActive && Flat(car.transform.position, destination.Position) < 5,
                "Öffentliche Kartenschnellreise zum Makler abgeschlossen");
            yield return Tap(A.Interact);
            yield return Wait(() => walker.IsOnFoot, 8, "Am Straßenanschluss des Makler-Vorplatzes aussteigen");
            var broker = NeonPropertyBroker.Position;
            var facing = Vector3.ProjectOnPlane(walker.PlayerTransform.forward, Vector3.up).normalized;
            var meet = broker - facing * 2.45f;
            // First get clear of the car on the private access strip.
            yield return Walk(walker, NeonMeditationVilla.Point(new Vector3(0, .06f, -31)), "Öffentliche Zufahrt zum Makler");
            yield return Walk(walker, meet, "Mit Blick auf die Maklerin halten");
            yield return Wait(() => NeonPropertyBroker.CanSpeak(Camera.main, walker.PlayerTransform), 12, "Maklerin sichtbar und in Gesprächsreichweite");
            yield return Tap(A.Interact);
            var dialog = walker.GetComponent<NeonDestinationDialog>();
            yield return Wait(() => dialog.CurrentPage == NeonDestinationDialog.Page.Properties, 5, "Persönliches Maklergespräch geöffnet");
            dialog.Choose(0);
            Check(dialog.CurrentPage == NeonDestinationDialog.Page.PropertyPurchase, "Kaufangebot für die besichtigte Villa geöffnet");
            int before = garage.Credits;
            dialog.Choose(0);
            Check(garage.Credits == before && !NeonVillaGarageStorage.IsOwned(id) && !string.IsNullOrEmpty(dialog.Response),
                "Zu wenig Geld lässt Guthaben und Besitz unverändert · " + dialog.Response);
            const int remainder = 1200;
            int needed = listing.ReferencePrice + remainder - garage.Credits;
            garage.Reward(needed);
            Check(!NeonVillaGarageStorage.IsOwned(id) && garage.Credits == listing.ReferencePrice + remainder,
                $"Isolierte Kaufvorbereitung · {needed} Testcredits über das Belohnungssystem gutgeschrieben");
            dialog.Choose(0);
            Check(NeonVillaGarageStorage.IsOwned(id) && garage.Credits == remainder, $"Einmalig {listing.ReferencePrice:N0} Credits beim Makler bezahlt · " + dialog.Response);
            dialog.Choose(0);
            Check(NeonVillaGarageStorage.IsOwned(id) && garage.Credits == remainder && !string.IsNullOrEmpty(dialog.Response),
                "Wiederholte Kaufbestätigung belastet das Konto kein zweites Mal · " + dialog.Response);
            yield return new WaitForEndOfFrame();
            NeonCareerTestFiles.Capture("Stadtblick-Makler.png");
            dialog.Close();
        }
        finally { NeonInputBindings.EndValidationInput(); }
        Check(NeonSaveSystem.Instance.TryLoad(out var load), "Im Kaufvorgang geschriebener Spielstand ist lesbar · " + load);
        NeonStartMenu.ContinueAfterReload = true;
        yield return SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().buildIndex);
        yield return Wait(() => NeonSaveSystem.SessionRunning && NeonSaveSystem.LocalGarage && NeonWorldLoading.Succeeded &&
            !NeonWorldLoading.IsLoading && !NeonSaveSystem.PositionRestoreActive, 410, "Kauf nach vollständigem Neuladen prüfen");
        Check(NeonVillaGarageStorage.IsOwned(id) && NeonVillaGarageStorage.UsesStarterCaravan &&
            NeonSaveSystem.LocalGarage.Credits == 1200 && NeonSaveSystem.LocalGarage.OwnedVehicleIds.Count == 2,
            "Gekaufte Villa, erster Wohnwagen, beide Autos und Restguthaben sind nach Neustart erhalten");
    }
    static IEnumerator Tap(A action)
    {
        NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(action));
        yield return null; yield return null;
        NeonInputBindings.SetValidationKeys();
        yield return null; yield return null;
    }
}
#endif

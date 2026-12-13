#if NEON_CAREER_QA && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

// Fixed photographic positions in the shipping scene. The separate convoy test drives.
[DefaultExecutionOrder(32000)]
internal sealed class NeonChapterThreePlaceProbe : MonoBehaviour
{
    Camera view;
    Vector3 eye, target;
    bool pin;
    void LateUpdate() { if (pin) PoseCamera(); }
    void PoseCamera()
    {
        view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
        view.fieldOfView = 60;
    }

    internal static IEnumerator Run(PrototypeCarController car, NeonWorldMap map)
    {
        if (!NeonCareerTestFiles.Isolated) throw new InvalidOperationException("Isolierter Fotospielstand erforderlich");
        var controller = car.gameObject.AddComponent<NeonChapterThreePlaceProbe>();
        yield return controller.Photos(car, map);
        Destroy(controller);
    }

    IEnumerator Photos(PrototypeCarController car, NeonWorldMap map)
    {
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker.IsOnFoot && !walker.TryEnterNearbyVehicle(false)) throw new InvalidOperationException("BMW-Einstieg");
        map.ClearWaypoint();
        yield return null;
        var streamer = FindFirstObjectByType<NeonWorldStreamer>();
        var body = car.GetComponent<Rigidbody>();
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        view = follow.GetComponent<Camera>();
        var light = FindFirstObjectByType<NeonCityLighting>();
        var quality = Array.FindIndex(QualitySettings.names, q => q.Equals("Ultra", StringComparison.OrdinalIgnoreCase));
        if (quality < 0 || Screen.width != 1920 || Screen.height != 1080)
            throw new InvalidOperationException("Fotoprofil oder Auflösung fehlt");
        QualitySettings.SetQualityLevel(quality, true);
        NeonGraphicsQuality.Apply(quality);
        var anchor = new GameObject("Fotostandort").transform;
        var previous = streamer.player;
        var burst = streamer.CoveredBurst;
        var garage = NeonFontanellesHouse.Origin;
        var dealer = NeonFirstDrive.Dealer;
        var log = new List<string> { "Ort;KameraX;KameraY;KameraZ;ZielX;ZielY;ZielZ;FOV;Breite;Hoehe;Qualitaet;Nacht" };
        try
        {
            streamer.player = anchor;
            streamer.CoveredBurst = true;
            car.enabled = false;
            body.isKinematic = true;
            var shots = new[]{
                ("Terrasse",new Vector3(-1035,11.6f,647.4f),new Vector3(-1011,8.1f,634.2f),new Vector3(-1027,8,643),false),
                ("Innenstadt",new Vector3(-971,6,602),new Vector3(-855,12,488),new Vector3(-969,1,605),false),
                ("Innenstadt-Nacht",new Vector3(-971,6,602),new Vector3(-855,12,488),new Vector3(-969,1,605),true),
                ("Markthalle",new Vector3(-914,1.75f,637),new Vector3(-889,3.6f,624),new Vector3(-969,1,605),false),
                ("Garage",garage+new Vector3(-8.2f,1.58f,-4.6f),garage+new Vector3(3.9f,1.23f,6.4f),garage+new Vector3(2.6f,.8f,3.5f),false),
                ("Westbogen",dealer.At(-19,39,2.65f),dealer.At(1,64,3.2f),dealer.At(-13,40,.8f),false),
                ("Auslieferung",dealer.At(-28,52,2.4f),dealer.At(-34.5f,68.5f,2),dealer.At(-13,40,.8f),false),
                ("Gleis7",new Vector3(1666,2.8f,-1958),new Vector3(1703,2.9f,-1944),new Vector3(1670,.8f,-1955),false),
                ("Gleis7-Nacht",new Vector3(1666,2.8f,-1958),new Vector3(1703,2.9f,-1944),new Vector3(1670,.8f,-1955),true)
            };
            Vector3? loaded = null;
            foreach (var shot in shots)
            {
                pin = false;
                if (loaded != shot.Item4)
                {
                    anchor.position = body.position = car.transform.position = shot.Item4;
                    Physics.SyncTransforms();
                    yield return NeonWorldLoading.Prepare(shot.Item4, 260);
                    if (!NeonWorldLoading.Succeeded) throw new InvalidOperationException("Fotostandort " + shot.Item1 + ": " + NeonWorldLoading.Error);
                    NeonWorldLoading.DismissCover();
                    NeonLaunchCover.Hide();
                    loaded = shot.Item4;
                }
                if (NeonCityLighting.NightActive != shot.Item5) light.SetNight(shot.Item5);
                follow.enabled = false;
                view.enabled = true;
                pin = true;
                eye = shot.Item2; target = shot.Item3;
                PoseCamera();
                yield return new WaitForSecondsRealtime(5);
                yield return new WaitForEndOfFrame();
                if (Vector3.Distance(view.transform.position,eye)>.01f || Quaternion.Angle(view.transform.rotation,Quaternion.LookRotation(target-eye))>.05f)
                    throw new InvalidOperationException("Fotokamera versetzt: "+shot.Item1);
                NeonCareerTestFiles.Capture(shot.Item1+".png");
                log.Add(FormattableString.Invariant($"{shot.Item1};{eye.x};{eye.y};{eye.z};{target.x};{target.y};{target.z};60;{Screen.width};{Screen.height};{QualitySettings.names[QualitySettings.GetQualityLevel()]};{NeonCityLighting.NightActive}"));
                File.WriteAllLines(Path.Combine(NeonCareerTestFiles.DirectoryPath, "Kameras.csv"), log);
                yield return null; yield return new WaitForEndOfFrame();
                Debug.Log("WINDOWS PHOTO PASS "+shot.Item1);
                if (shot.Item1 == "Westbogen") CheckDealership(dealer);
            }
            // Move only the photo/streaming anchor for this residency check.
            // The photographed sites never need the physical eastern circuit.
            var extensions = FindFirstObjectByType<NeonMapExtensionTerrain>();
            if (!extensions) throw new InvalidOperationException("Außengelände fehlt");
            var east = new Vector3(6400, 2, -1900);
            var cell = new Vector2Int(Mathf.FloorToInt((east.x-NeonWorldBounds.GridMin)/NeonWorldBounds.ChunkSize),
                Mathf.FloorToInt((east.z-NeonWorldBounds.GridMin)/NeonWorldBounds.ChunkSize));
            string name = $"Map extension terrain {cell.x},{cell.y}";
            if (extensions.transform.Find(name))
                throw new InvalidOperationException("Ferne Rennstreckenzelle bereits an den Innenstadtorten gebaut");
            anchor.position = body.position = car.transform.position = east;
            eye = east + Vector3.up * 4; target = eye + Vector3.forward;
            PoseCamera();
            float deadline = Time.realtimeSinceStartup + 180;
            Transform tile;
            do
            {
                yield return null;
                tile = extensions.transform.Find(name);
                if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Physische Rennstreckenzelle "+name);
            } while (!tile || !tile.GetComponentInChildren<MeshCollider>());
            Debug.Log("WINDOWS EXTENSION PASS · Kollisionsmesh nach Annäherung an "+name);
        }
        finally
        {
            pin = false;
            streamer.player = previous;
            streamer.CoveredBurst = burst;
            Destroy(anchor.gameObject);
        }
    }

    static void CheckDealership(NeonDestinations.Site dealer)
    {
        var garage = NeonSaveSystem.LocalGarage;
        var save = NeonSaveSystem.Instance;
        var offer = NeonVehicleTrade.Offer(dealer, "nissan_skyline_rb26");
        if (!save.Purchase(offer).Contains("fehlen")) throw new InvalidOperationException("Kaufkraftprüfung des Händlers");
        garage.RecordDrivenMetres(5000);
        if (!save.Purchase(offer).Contains("Schlüssel") || !save.Purchase(offer).Contains("bereits") || !save.TryLoad(out var message))
            throw new InvalidOperationException("Händlerkauf, Doppelkauf oder Laden fehlgeschlagen");
        garage = NeonSaveSystem.LocalGarage;
        if (!garage.OwnedVehicleIds.Contains(offer.Model) || garage.Credits != 0 ||
            !NeonVillaGarageStorage.Plan(NeonPlayerPropertyCatalog.StarterHomeId, garage.OwnedVehicleIds, "bmw", 2, null).Take(2).Contains(offer.Model))
            throw new InvalidOperationException("Fahrzeug/Guthaben/Stellplatz nach Kauf");
        Debug.Log("WINDOWS DEALER PASS · Westbogen, Kaufpreis, Zweitwagen, Doppelkaufschutz und erneutes Laden · "+message);
    }
}
#endif

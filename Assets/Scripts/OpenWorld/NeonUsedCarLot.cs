using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Own scene object. Detailed stock streams around the visitor independently of Westbogen.
internal sealed class NeonUsedCarLot : MonoBehaviour
{
    private static readonly Vector2[] Bays =
    {
        new(-7.25f, 15.5f), new(7.25f, 15.5f), new(-7.25f, 21.9f),
        new(7.25f, 21.9f), new(-7.25f, 27.2f), new(7.25f, 27.2f)
    };
    internal const float HallFront = 11f, HallRear = 37.80f, HallHalfWidth = 13.1f;
    private const float PadHeight = .045f;
    internal const string ShowroomResource = "UsedCarDealer/showroom";
    private readonly Dictionary<NeonUsedCarMarket.Offer, NeonDealerExhibit> exhibits = new();
    private NeonDestinations.Site site;
    private Transform displayRoot;
    private IReadOnlyList<NeonUsedCarMarket.Offer> shown;
    private Coroutine loading;
    private NeonUsedCarArchitecture architecture;
    private float nextCheck;
    internal static NeonUsedCarLot Active { get; private set; }

    internal static void Install(Transform owner)
    {
        if (Active != null || NeonUsedCarMarket.Lot == null) return;
        var root = new GameObject(NeonUsedCarMarket.Lot.name);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, owner.gameObject.scene);
        var lot = root.AddComponent<NeonUsedCarLot>();
        lot.site = NeonFirstDrive.Dealer; // Keep the persisted offer identity.
        lot.architecture = NeonUsedCarArchitecture.Install(root.transform);
        Active = lot;
    }

    private static NeonUsedCarMarket.Location Location => NeonUsedCarMarket.Lot;
    private static Vector3 Centre => Location.At(0f, Location.depth * .5f);
    internal static bool ClearGround()
    {
        Vector3 origin = Centre;
        return NeonExactRoadLayout.Shared.CorridorClear(new Vector2(origin.x, origin.z), new Vector2(Location.width, Location.depth),
            Location.yaw, .5f, out _);
    }
    internal static Pose Slot(int index)
    {
        var bay = Bays[index];
        return new Pose(Location.At(bay.x, bay.y, PadHeight), Location.Rotation * Quaternion.Euler(0, BayYaw(index), 0));
    }

    internal static int BayCount => Bays.Length;
    internal static Vector2 Bay(int index) => Bays[index];
    internal static float BayHeight => PadHeight;
    internal static float BayYaw(int index) => Bay(index).x < 0f ? 116f : 244f;
    internal static Vector2 PricePoint(int index)
    {
        var bay = Bay(index);
        return new Vector2(bay.x - Mathf.Sign(bay.x) * 2.6f, bay.y - 1.58f);
    }

    internal static bool InsideHall(Vector3 point)
    {
        Vector3 local = Quaternion.Inverse(Location.Rotation) * (point - Location.origin);
        return Mathf.Abs(local.x) < HallHalfWidth && local.z > HallFront && local.z < HallRear && local.y is >= 0 and < 7.4f;
    }

    internal static float IndoorOrbitLimit(Vector3 target, Vector3 direction, float distance)
    {
        if (!InsideHall(target)) return distance;
        var inverse = Quaternion.Inverse(Location.Rotation);
        var local = inverse * (target - Location.origin);
        var ray = inverse * direction;
        const float margin = .29f;
        distance = LimitAxis(local.x, ray.x, -HallHalfWidth + margin, HallHalfWidth - margin, distance);
        distance = LimitAxis(local.z, ray.z, HallFront + margin, HallRear - margin, distance);
        return LimitAxis(local.y, ray.y, margin, 7.4f - margin, distance);
    }

    private static float LimitAxis(float position, float direction, float min, float max, float distance)
    {
        if (direction < -.0001f) return Mathf.Min(distance, (min - position) / direction);
        if (direction > .0001f) return Mathf.Min(distance, (max - position) / direction);
        return distance;
    }

    internal bool ReturnToDisplay(GarageFirstPerson walker, NeonUsedCarMarket.Offer offer)
    {
        var display = Find(offer);
        if (display == null) return walker.TryTransferFoot(Location.At(0f, HallFront + 1.1f, .10f), Location.Rotation);
        var bay = Bay(display.Slot);
        float side = Mathf.Sign(bay.x);
        return walker.TryTransferFoot(Location.At(side * 3.8f, bay.y, .10f),
                   Location.Rotation * Quaternion.Euler(0f, side * 90f, 0f)) ||
            walker.TryTransferFoot(Location.At(0f, HallFront + 1.1f, .10f), Location.Rotation);
    }

    internal NeonDealerExhibit Find(NeonUsedCarMarket.Offer offer)
    {
        return offer != null && exhibits.TryGetValue(offer, out var exhibit) ? exhibit : null;
    }

    private void Update()
    {
        if (site == null || Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + .5f;
        var view = Camera.main;
        bool visible = view != null && (view.transform.position - Centre).sqrMagnitude < 155f * 155f;
        architecture.SetLighting(visible, NeonCityLighting.NightActive);
        if (!visible) { ClearDisplays(); return; }
        var next = NeonUsedCarMarket.VisibleAt(site.Id);
        if (ReferenceEquals(next, shown)) return;
        ClearDisplays();
        shown = next;
        displayRoot = new GameObject("Used stock").transform;
        displayRoot.SetParent(transform, false);
        loading = StartCoroutine(LoadDisplays(next));
    }

    internal void Refresh() { nextCheck = 0f; }

    private void ClearDisplays()
    {
        if (loading != null) StopCoroutine(loading);
        loading = null;
        if (displayRoot != null)
        {
            displayRoot.gameObject.SetActive(false);
            Destroy(displayRoot.gameObject);
        }
        displayRoot = null;
        shown = null;
        exhibits.Clear();
        if (architecture != null) architecture.HidePriceStands();
    }

    private IEnumerator LoadDisplays(IReadOnlyList<NeonUsedCarMarket.Offer> list)
    {
        for (int i = 0; i < list.Count && i < Bays.Length; i++)
        {
            var offer = list[i];
            var request = Resources.LoadAsync<GameObject>(VillaVehicleSelection.ResourcePath(offer.model));
            yield return request;
            var exhibit = Spawn(site, displayRoot, request.asset as GameObject, offer, i);
            if (exhibit != null)
            {
                exhibits.Add(offer, exhibit);
                architecture.ShowPriceStand(i, offer);
            }
            yield return null;
        }
        loading = null;
    }

    internal static NeonDealerExhibit Spawn(NeonDestinations.Site site, Transform parent, GameObject asset,
        NeonUsedCarMarket.Offer offer, int index)
    {
        var model = asset == null ? null :
            VillaVehicleSelection.CreateStaticDisplay(asset, "Used car / " + offer.model, offer.model, false);
        if (model == null) return null;
        var renderers = model.GetComponentsInChildren<Renderer>();
        var bounds = renderers[0].bounds;
        foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        var collider = model.AddComponent<BoxCollider>();
        collider.center = model.transform.InverseTransformPoint(bounds.center);
        collider.size = bounds.size;
        var pose = Slot(index);
        model.transform.SetParent(parent, false);
        model.transform.SetPositionAndRotation(pose.position - Vector3.up * bounds.min.y, pose.rotation);
        NeonVehicleContactShadow.Attach(model);
        var display = model.AddComponent<NeonDealerExhibit>();
        display.Initialize(site, offer.model, index, collider, offer);
        return display;
    }

    private void OnDisable()
    {
        ClearDisplays();
        if (Active == this) Active = null;
    }
}

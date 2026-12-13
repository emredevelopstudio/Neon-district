using System.Collections;
using UnityEngine;

internal sealed class NeonPropertyBroker : MonoBehaviour
{
    static NeonPropertyBroker active;
    Transform agent;
    internal static Vector3 Position => NeonMeditationVilla.Point(new Vector3(-3.15f, .02f, -23));

    internal static bool OnForecourt(Vector3 world)
    {
        Vector3 p = NeonMeditationVilla.Local(world);
        return p.y > -2 && p.y < 4 && Mathf.Abs(p.x) < 10 && p.z > -50 && p.z < -15;
    }

    internal static void Install(Transform villa)
    {
        var office = new GameObject("Stadtblick Immobilien");
        office.transform.SetParent(villa, false);
        office.transform.localPosition = new Vector3(-3.15f, .02f, -23);
        office.transform.localRotation = Quaternion.Euler(0, 155, 0);
        office.AddComponent<NeonPropertyBroker>();
    }

    IEnumerator Start()
    {
        active = this;
        var wait = new WaitForSecondsRealtime(.4f);
        Camera view = null;
        while (true)
        {
            if (view == null || !view.isActiveAndEnabled) view = Camera.main;
            if (view != null && NeonSaveSystem.SessionRunning &&
                (view.transform.position - transform.position).sqrMagnitude < 100 * 100) break;
            yield return wait;
        }
        var request = NeonCharacterRegistry.LoadAsync("lea");
        while (!request.Ready) yield return null;
        var character = NeonCharacterPresence.Create(request.Model, transform);
        if (character == null) yield break;
        character.Ground();
        character.EnableVisitorTracking();
        agent = character.transform;
        var stand = GameObject.CreatePrimitive(PrimitiveType.Cube);
        stand.name = "Besichtigung · Exposés";
        stand.transform.SetParent(transform, false);
        stand.transform.localPosition = new Vector3(.87f, .54f, .32f);
        stand.transform.localScale = new Vector3(.66f, 1.08f, .44f);
        stand.GetComponent<Renderer>().sharedMaterial = NeonCity40.Material("MetalDark");
        var plate = new GameObject("Immobilien · Namensschild");
        plate.transform.SetParent(transform, false);
        plate.transform.localPosition = new Vector3(.87f, .84f, .551f);
        plate.transform.localRotation = Quaternion.Euler(0, 180, 0);
        var title = plate.AddComponent<TextMesh>();
        title.anchor = TextAnchor.MiddleCenter;
        title.alignment = TextAlignment.Center;
        title.fontSize = 64;
        title.characterSize = .006f;
        title.text = "STADTBLICK\nIMMOBILIEN";
        plate.AddComponent<NeonAutobahnDepthText>().Configure(title);
        while (true)
        {
            yield return wait;
            if (view == null || !view.isActiveAndEnabled) view = Camera.main;
            bool nearby = view != null && (view.transform.position - transform.position).sqrMagnitude < 125 * 125;
            if (agent.gameObject.activeSelf == nearby) continue;
            agent.gameObject.SetActive(nearby);
            stand.SetActive(nearby);
            plate.SetActive(nearby);
        }
    }

    internal static bool CanSpeak(Camera camera, Transform walker)
    {
        if (active == null || active.agent == null || !active.agent.gameObject.activeInHierarchy || camera == null || walker == null ||
            !NeonSaveSystem.SessionRunning || NeonVillaPresence.Active != null) return false;
        Vector3 chest = active.agent.position + Vector3.up * 1.3f;
        Vector3 delta = chest - camera.transform.position;
        if ((walker.position - active.agent.position).sqrMagnitude > 3.15f * 3.15f ||
            delta.sqrMagnitude > 3.5f * 3.5f || Vector3.Dot(camera.transform.forward, delta.normalized) < .57f) return false;
        return !Physics.Linecast(camera.transform.position, chest, out var hit, Physics.DefaultRaycastLayers,
                   QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(active.transform) || hit.transform.IsChildOf(walker);
    }

    void OnDestroy() { if (active == this) active = null; }
}

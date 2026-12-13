using UnityEngine;

// Optional presentation at an existing venue. It never owns interaction or progress.
internal sealed class NeonVenueCharacter
{
    private string id;
    private NeonCharacterRegistry.Request request;
    private NeonCharacterPresence actor;

    internal void Show(string who, Vector3 position, Quaternion heading, Transform parent)
    {
        if (id != who)
        {
            Clear();
            id = who;
            request = NeonCharacterRegistry.LoadAsync(who);
        }
        else if (actor == null && request == null) request = NeonCharacterRegistry.LoadAsync(who);
        if (actor != null || request == null || !request.Ready || !NeonCharacterPresence.TryGround(position, out var feet)) return;
        actor = NeonCharacterPresence.Create(request.Model, parent);
        request = null;
        if (actor == null) return;
        actor.transform.SetPositionAndRotation(feet, heading);
        actor.EnableVisitorTracking();
    }

    internal void Clear()
    {
        if (actor != null)
        {
            actor.gameObject.SetActive(false);
            Object.Destroy(actor.gameObject);
        }
        actor = null;
        request = null;
        id = null;
    }
}

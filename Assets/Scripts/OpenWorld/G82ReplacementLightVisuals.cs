using System.Collections.Generic;
using UnityEngine;

// Illuminate the supplied model's own lamp materials; the existing lighting
// system still owns all controls, beam lights and vehicle-switch state.
public sealed class G82ReplacementLightVisuals : MonoBehaviour
{
    private sealed class Slot
    {
        public Renderer renderer;
        public int index;
        public Material original, instance;
        public bool front, outerTail, centerStop;
        public Color originalBaseColor; public bool hasBaseColor;
        public int side;
    }
    private readonly List<Slot> slots = new List<Slot>();
    private NeonVehicleLightingSystem lighting;
    private PrototypeCarController car;
    private bool lastParking, lastHead, lastTail, lastBrake, lastLeftBlink, lastRightBlink, initialized;
    public int LampMaterialCount => slots.Count;

    public void Configure(PrototypeCarController source)
    {
        if (source == null || slots.Count != 0) return;
        car = source;
        lighting = source.GetComponent<NeonVehicleLightingSystem>();
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
            {
                Material original = materials[i];
                if (original == null) continue;
                string name = original.name.ToLowerInvariant();
                bool front = name.Contains("front drl");
                bool tail = name.Contains("tail light");
                if ((!front && !tail) || (!original.HasProperty("_EmissionColor") && !original.HasProperty("emissiveFactor"))) continue;
                var copy = new Material(original) { name = original.name + " (G82 lights)" };
                copy.EnableKeyword("_EMISSION");
                copy.EnableKeyword("_EMISSIVE");
                materials[i] = copy;
                float localX = car.transform.InverseTransformPoint(renderer.bounds.center).x;
                slots.Add(new Slot { renderer = renderer, index = i, original = original, instance = copy, front = front,
                    centerStop = !front && renderer.name=="Mesh.124",
                    outerTail = renderer.name.StartsWith("NeonG82_Tail_Main"), side = localX < 0f ? -1 : 1, hasBaseColor = copy.HasProperty("baseColorFactor"), originalBaseColor = copy.HasProperty("baseColorFactor") ? copy.GetColor("baseColorFactor") : Color.white });
                changed = true;
            }
            if (changed) renderer.sharedMaterials = materials;
        }
        if (slots.Count == 0) Debug.LogWarning("New G82 lamp materials unavailable");
        Refresh();
    }

    private void LateUpdate() => Refresh();

    private void Refresh()
    {
        if (lighting == null && car != null) lighting = car.GetComponent<NeonVehicleLightingSystem>();
        if (lighting == null) return;
        bool head = lighting.FrontLightsOn || lighting.DaytimeRunningLightsOn || lighting.ParkingLightsOn;
        bool tail = lighting.PositionLightsOn;
        bool brake = lighting.BrakeLightsOn;
        bool phase = NeonVehicleLightProfile.BlinkOn;
        bool leftBlink = phase && lighting.LeftIndicatorOn;
        bool rightBlink = phase && lighting.RightIndicatorOn;
        if (initialized && lighting.ParkingLightsOn == lastParking && head == lastHead && tail == lastTail && brake == lastBrake &&
            leftBlink == lastLeftBlink && rightBlink == lastRightBlink) return;
        lastParking = lighting.ParkingLightsOn; lastHead = head; lastTail = tail; lastBrake = brake;
        lastLeftBlink = leftBlink; lastRightBlink = rightBlink; initialized = true;
        foreach (Slot slot in slots)
        {
            if (slot.instance == null) continue;
            Color emission = slot.front ? (head ? new Color(.98f, .975f, .95f) * (lighting.ParkingLightsOn ? .25f : lighting.DaytimeRunningLightsOn ? 1.3f : .65f) : Color.black) :
                (brake ? new Color(1f, .025f, .008f) * 2f : tail && !slot.centerStop ? new Color(.75f, .015f, .005f) : Color.black);
            bool signal = slot.side < 0 ? leftBlink : rightBlink;
            if (signal && slot.front) emission = new Color(1f, .24f, .015f) * 2f;
            if (slot.instance.HasProperty("_EmissionColor")) slot.instance.SetColor("_EmissionColor", emission);
            if (slot.instance.HasProperty("emissiveFactor")) slot.instance.SetColor("emissiveFactor", emission);
            if (slot.front && slot.hasBaseColor) slot.instance.SetColor("baseColorFactor", head && !signal ? new Color(.96f,.98f,1f,slot.originalBaseColor.a) : slot.originalBaseColor);
        }
    }

    private void OnDestroy()
    {
        foreach (Slot slot in slots)
        {
            if (slot.renderer != null)
            {
                Material[] materials = slot.renderer.sharedMaterials;
                if (slot.index < materials.Length && materials[slot.index] == slot.instance)
                { materials[slot.index] = slot.original; slot.renderer.sharedMaterials = materials; }
            }
            if (slot.instance != null) Destroy(slot.instance);
        }
        slots.Clear();
    }
}

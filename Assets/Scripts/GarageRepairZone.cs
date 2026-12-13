using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public sealed class GarageRepairZone : MonoBehaviour
{
    [SerializeField] private bool requireKeyPress;
    [SerializeField] private KeyCode repairKey = KeyCode.R;
    [SerializeField] private AudioSource repairSound;
    [SerializeField] private ParticleSystem repairEffect;

    // Ein Fahrzeug kann die Zone mit mehreren Karosserie-Collidern überlappen.
    private readonly List<Collider> contacts = new List<Collider>();

    private void Reset() => GetComponent<Collider>().isTrigger = true;

    private void OnTriggerEnter(Collider other) => TrackContact(other);

    // Beim Einschalten innerhalb einer bestehenden Überlappung fehlt ein neues Enter.
    private void OnTriggerStay(Collider other) => TrackContact(other);

    private void TrackContact(Collider other)
    {
        if (!isActiveAndEnabled || contacts.Contains(other)) return;
        Rigidbody body = other.attachedRigidbody;
        if (body == null || !body.TryGetComponent(out VehicleDamageController vehicle)) return;

        contacts.RemoveAll(IsInactive);
        bool alreadyInside = contacts.Exists(contact => contact.attachedRigidbody == body);
        contacts.Add(other);
        if (!requireKeyPress && !alreadyInside) Repair(vehicle);
    }

    private void OnTriggerExit(Collider other) => contacts.Remove(other);

    private void OnDisable() => contacts.Clear();

    private static bool IsInactive(Collider contact) =>
        contact == null || !contact.enabled || !contact.gameObject.activeInHierarchy;

    private void Update()
    {
        if (contacts.Count == 0) return;
        // Unity kann beim Deaktivieren eines Colliders das Exit-Ereignis auslassen.
        contacts.RemoveAll(IsInactive);
        if (requireKeyPress && Time.timeScale > 0f && Input.GetKeyDown(repairKey)) RepairVehiclesInside();
    }

    private void RepairVehiclesInside()
    {
        // Erst sammeln, da ein Event-Listener während der Reparatur die Zone schließen kann.
        var vehicles = new HashSet<VehicleDamageController>();
        foreach (Collider contact in contacts)
        {
            Rigidbody body = contact.attachedRigidbody;
            if (body != null && body.TryGetComponent(out VehicleDamageController vehicle))
                vehicles.Add(vehicle);
        }
        foreach (VehicleDamageController vehicle in vehicles) Repair(vehicle);
    }

    private void Repair(VehicleDamageController vehicle)
    {
        if (vehicle == null || !vehicle.isActiveAndEnabled || !vehicle.NeedsRepair) return;
        vehicle.RepairAll();
        if (repairSound != null && repairSound.clip != null)
            repairSound.PlayOneShot(repairSound.clip);
        if (repairEffect != null) repairEffect.Play();
    }
}

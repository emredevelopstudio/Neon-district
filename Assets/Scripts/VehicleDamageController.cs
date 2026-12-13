using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;

// Sichtbarer Unfallschaden ohne Zustandswert: Jeder Aufprall verformt die Karosserie
// an der Trefferstelle, kann Glas brechen und nach mehreren harten Treffern ein
// loses Teil abwerfen - je nach Heftigkeit des Unfalls. Es gibt keine Prozent und
// keinen Totalschaden; das Auto fährt immer. Garage, Tuningwerkstatt und jeder
// Reparatur-Spot (Schnellreisepunkte, Garagenzufahrten) richten es automatisch wieder.
[DisallowMultipleComponent, RequireComponent(typeof(Rigidbody))]
public class VehicleDamageController : MonoBehaviour
{
    [Header("Schaden")]
    [FormerlySerializedAs("minImpactForce"), SerializeField, Min(0f)] private float minImpactVelocity = 3f;
    // 0 schaltet den Schaden ab.
    [SerializeField, Min(0f)] private float damageMultiplier = 5f;

    [Header("Effekte")]
    [SerializeField] private ParticleSystem sparksPrefab;
    // Der frühere Motorrauch hing am Zustandswert und bleibt aus.
    [FormerlySerializedAs("smoke"), SerializeField] private ParticleSystem smokeParticles;
    [SerializeField] private AudioSource crashSound;
    [SerializeField] private AudioClip crashClip;

    [Header("Ereignisse")]
    public UnityEvent<float> OnDamageTaken = new UnityEvent<float>();
    // Bleibt für bestehende Verknüpfungen erhalten, wird aber nicht mehr ausgelöst.
    public UnityEvent OnVehicleDestroyed = new UnityEvent();
    public UnityEvent<float> OnVehicleRepaired = new UnityEvent<float>();

    // Schaden an losen Teilen je Aufprall: ab 14 km/h senkrecht zur Fläche 1,75 je m/s
    // darüber, höchstens 37,5 (Teile halten 80: ein Stoßfänger fällt nach etwa drei
    // harten Treffern an derselben Stelle ab).
    private const float PartDamageThreshold = 4f;
    private const float PartDamagePerMetrePerSecond = 1.75f;
    private const float MaxPartDamagePerHit = 37.5f;
    // Kontakte mehrerer Collider-Paare desselben Aufpralls zählen nur einmal.
    private const float CrashMergeSeconds = .5f;
    private const float RepairSpotRadius = 22f;
    private const float RepairSpotMaxSpeed = 11f;
    private const float RepairScanSeconds = .25f;

    // Kein Zustandswert mehr: für ältere Abfragen immer voll und nie zerstört.
    public bool isDestroyed => false;
    public float HealthFraction => 1f;

    private Rigidbody body;
    private MeshDeformer[] deformers = new MeshDeformer[0];
    private DetachablePart[] parts = new DetachablePart[0];
    private BreakableLightOrGlass[] glass = new BreakableLightOrGlass[0];
    private float crashTime, crashPartDamage, repairScan;
    private VillaGarageTransition villaGarage;
    private VehicleTuning workshop;
    private GarageWorkshopInteractions workshopLift;

    public bool NeedsRepair
    {
        get
        {
            foreach (var deformer in deformers) if (deformer && deformer.IsDeformed) return true;
            foreach (var part in parts) if (part && part.IsDamaged) return true;
            foreach (var item in glass) if (item && item.IsBroken) return true;
            return false;
        }
    }

    protected void Awake()
    {
        body = GetComponent<Rigidbody>();
        if (!crashSound && crashClip)
        {
            crashSound = gameObject.AddComponent<AudioSource>();
            crashSound.playOnAwake = false;
            crashSound.spatialBlend = 1f;
        }
        RefreshModules();
    }

    protected void Start() => RefreshModules();
    protected void OnEnable() => StopSmoke();
    protected void OnDisable() => StopSmoke();

    // Nach dem Einbau eines neuen Fahrzeugmodells aufrufen. Bereits lose Teile gehören
    // bis zur Reparatur weiter zum Fahrzeug, auch außerhalb seiner Transform-Hierarchie.
    public void RefreshModules()
    {
        deformers = GetComponentsInChildren<MeshDeformer>(true);
        var registered = new System.Collections.Generic.List<DetachablePart>(GetComponentsInChildren<DetachablePart>(true));
        foreach (var part in parts)
            if (part && part.IsDetached && !registered.Contains(part)) registered.Add(part);
        parts = registered.ToArray();
        var registeredGlass = new System.Collections.Generic.List<BreakableLightOrGlass>(GetComponentsInChildren<BreakableLightOrGlass>(true));
        foreach (var part in parts)
            if (part && part.IsDetached)
                foreach (var item in part.GetComponentsInChildren<BreakableLightOrGlass>(true))
                    if (!registeredGlass.Contains(item)) registeredGlass.Add(item);
        glass = registeredGlass.ToArray();
    }

    protected void OnCollisionEnter(Collision collision)
    {
        if (!isActiveAndEnabled || collision.contactCount == 0) return;
        if (damageMultiplier <= 0f) return;
        // Eigene abgelöste Karosserieteile verursachen keinen zweiten Fahrzeugtreffer.
        if (collision.rigidbody && collision.rigidbody.TryGetComponent<DetachablePart>(out var debris) &&
            System.Array.IndexOf(parts, debris) >= 0) return;

        ContactPoint hit = collision.GetContact(0);
        // Beim Streifen einer Wand zählt nur die Geschwindigkeit senkrecht zur
        // Fläche. Bei Ecktreffern verwenden wir den stärksten Kontakt.
        Vector3 velocity = collision.relativeVelocity;
        float speed = Mathf.Abs(Vector3.Dot(velocity, hit.normal));
        for (int i = 1; i < collision.contactCount; i++)
        {
            ContactPoint contact = collision.GetContact(i);
            float normalSpeed = Mathf.Abs(Vector3.Dot(velocity, contact.normal));
            if (normalSpeed <= speed) continue;
            hit = contact;
            speed = normalSpeed;
        }
        float severity = speed * ImpactWeight(collision.rigidbody, hit.normal);
        if (severity <= minImpactVelocity) return;
        // Die Kontaktnormale auf diesem Rigidbody zeigt von der Gegenfläche ins Fahrzeug.
        Vector3 inward = hit.normal * severity;

        float partDamage = Mathf.Min(MaxPartDamagePerHit, Mathf.Max(0f, severity - PartDamageThreshold) * PartDamagePerMetrePerSecond);
        float now = Time.time;
        bool sameCrash = crashPartDamage > 0f && now - crashTime < CrashMergeSeconds;
        float appliedPartDamage = sameCrash ? Mathf.Max(0f, partDamage - crashPartDamage) : partDamage;
        if (!sameCrash) crashPartDamage = 0f;
        if (partDamage > 0f) { crashPartDamage = Mathf.Max(crashPartDamage, partDamage); crashTime = now; }

        foreach (var deformer in deformers)
            if (deformer && deformer.isActiveAndEnabled && deformer.transform.IsChildOf(transform))
                deformer.DeformAtPoint(hit.point, inward);
        foreach (var item in glass)
            if (item && item.isActiveAndEnabled && item.transform.IsChildOf(transform)) item.ApplyImpact(hit.point, severity);
        if (appliedPartDamage > 0f)
            foreach (var part in parts)
                if (part && part.isActiveAndEnabled && part.transform.IsChildOf(transform)) part.ApplyImpact(hit.point, inward, appliedPartDamage, body);

        if (sparksPrefab)
        {
            var sparks = Instantiate(sparksPrefab, hit.point, Quaternion.LookRotation(hit.normal));
            var settings = sparks.main;
            settings.loop = false;
            settings.stopAction = ParticleSystemStopAction.Destroy;
            sparks.Play(true);
        }
        if (crashSound)
        {
            var clip = crashClip ? crashClip : crashSound.clip;
            if (clip) crashSound.PlayOneShot(clip);
        }
        OnDamageTaken.Invoke(HealthFraction);
    }

    // Leichte bewegliche Dinge (Pylonen, Schilder, Fußgänger) hinterlassen kaum Spuren,
    // Aufsetzen auf dem Boden (Sprünge, Kuppen) zählt nur zu einem Drittel.
    private float ImpactWeight(Rigidbody other, Vector3 normal)
    {
        float weight = 1f;
        if (other && !other.isKinematic && body)
            weight = Mathf.Clamp01(other.mass / Mathf.Max(1f, body.mass * .5f));
        if (normal.y > .7f) weight *= .35f;
        return weight;
    }

    protected void Update()
    {
        repairScan -= Time.deltaTime;
        if (repairScan > 0f) return;
        repairScan = RepairScanSeconds;
        if (body && NeedsRepair && AtRepairPlace()) RepairAll();
    }

    // Garage, Tuningwerkstatt (Menü oder Hebebühne) und Reparatur-Spots, an denen
    // man langsamer als 40 km/h vorbeifährt.
    private bool AtRepairPlace()
    {
        if (!villaGarage) villaGarage = GetComponent<VillaGarageTransition>();
        if (villaGarage && villaGarage.InVilla) return true;
        if (!workshop) workshop = GetComponent<VehicleTuning>();
        if (workshop && workshop.ShopOpen) return true;
        if (!workshopLift) workshopLift = GetComponent<GarageWorkshopInteractions>();
        if (workshopLift && workshopLift.LiftRaised) return true;

        if (body.linearVelocity.sqrMagnitude >= RepairSpotMaxSpeed * RepairSpotMaxSpeed) return false;
        Vector3 position = body.position;
        foreach (var point in NeonFastTravelPoints.All)
            if (NearRepairSpot(point.Position, position)) return true;
        return NearRepairSpot(NeonTuningWorkshop.BayCenter, position) ||
               NearRepairSpot(NeonMeditationVilla.Point(new Vector3(0f, .8f, 0f)), position) ||
               NearRepairSpot(NeonMeditationVilla.Point(new Vector3(0f, .8f, -21f)), position);
    }

    // Spots auf anderen Ebenen (Brücken, Tunnel) zählen nicht.
    private static bool NearRepairSpot(Vector3 spot, Vector3 position) =>
        Mathf.Abs(position.y - spot.y) < 8f &&
        new Vector2(position.x - spot.x, position.z - spot.z).sqrMagnitude < RepairSpotRadius * RepairSpotRadius;

    public void RepairAll()
    {
        bool wasDamaged = NeedsRepair;
        crashPartDamage = 0f;
        foreach (var part in parts) if (part) part.ReattachPart();
        RefreshModules();
        foreach (var item in glass) if (item) item.Repair();
        foreach (var deformer in deformers) if (deformer) deformer.ResetMeshes();
        StopSmoke();
        if (wasDamaged) OnVehicleRepaired.Invoke(HealthFraction);
    }

    public void RepairVehicle() => RepairAll(); // Bestehende UnityEvent-Verknüpfungen.

    private void StopSmoke()
    {
        if (smokeParticles) smokeParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    protected void OnDestroy()
    {
        foreach (var part in parts)
            if (part && part.IsDetached) Destroy(part.gameObject);
    }
}

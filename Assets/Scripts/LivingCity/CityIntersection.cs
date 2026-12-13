using UnityEngine;

namespace NeonDistrict.LivingCity
{
    public enum CitySignal { Red, Amber, Green }

    // A single conflict-zone reservation keeps every pilot movement mutually
    // exclusive, including those that might later be proven compatible.
    public sealed class CityIntersection : MonoBehaviour
    {
        private enum Phase { NorthSouthGreen, NorthSouthAmber, ClearNorthSouth, EastWestGreen, EastWestAmber, ClearEastWest, PedestriansGreen, ClearPedestrians }
        private Phase phase = Phase.NorthSouthGreen;
        private float elapsed;
        private bool reserved;
        private int owner;
        private int pedestrianCount;
        private const float GreenDuration = 18f;
        private const float AmberDuration = 3f;
        private const float ClearDuration = 2f;
        private const float PedestrianDuration = 12f;

        public bool Failed { get; private set; }
        public bool PedestrianGreen => !Failed && phase == Phase.PedestriansGreen && !reserved;
        public string PhaseName => Failed ? "Failed: all signals red" : phase.ToString();
        public CitySignal Signal(CityApproach approach)
        {
            if (Failed) return CitySignal.Red;
            bool ns = approach == CityApproach.North || approach == CityApproach.South;
            if ((ns && phase == Phase.NorthSouthGreen) || (!ns && phase == Phase.EastWestGreen)) return CitySignal.Green;
            if ((ns && phase == Phase.NorthSouthAmber) || (!ns && phase == Phase.EastWestAmber)) return CitySignal.Amber;
            return CitySignal.Red;
        }
        public void SetFailed()
        {
            if (Failed) return;
            Failed = true;
            elapsed = 0f;
            // A vehicle already inside must retain its reservation until Leave.
        }
        public bool TryEnter(int id, CityApproach approach)
        {
            if (reserved && owner == id) return true;
            if (!Failed)
            {
                if (reserved || pedestrianCount > 0 || PedestrianGreen || Signal(approach) != CitySignal.Green) return false;
                reserved = true; owner = id; return true;
            }
            // Failure displays all-red. German red signals remain binding;
            // waiting two seconds must never grant permission to cross them.
            // The existing owner may still clear the junction (handled above).
            return false;
        }
        public void Leave(int id)
        {
            if (reserved && owner == id) reserved = false;
        }
        public void SetPedestrianOccupancy(int count) { pedestrianCount = Mathf.Max(0, count); }
        private void Update() { Tick(Time.deltaTime); }
        public void Tick(float dt)
        {
            if (dt <= 0f || float.IsNaN(dt) || float.IsInfinity(dt)) return;
            if (Failed) return;
            elapsed += dt;
            // A bounded loop also handles a long frame without hanging.
            for (int n = 0; n < 8; n++)
            {
                float duration = Duration(phase);
                if (elapsed < duration) return;
                // Occupancy blocks the all-red clearance, not the green-to-amber transition.
                // Red clearance phases cannot open to conflicting traffic while
                // a vehicle or pedestrian still occupies the conflict zone.
                if ((phase == Phase.ClearNorthSouth || phase == Phase.ClearEastWest || phase == Phase.ClearPedestrians) && (reserved || pedestrianCount > 0))
                { elapsed = duration; return; }
                elapsed -= duration;
                phase = (Phase)(((int)phase + 1) % 8);
            }
            elapsed = 0f;
        }
        private static float Duration(Phase current)
        {
            switch (current)
            {
                case Phase.NorthSouthGreen:
                case Phase.EastWestGreen: return GreenDuration;
                case Phase.NorthSouthAmber:
                case Phase.EastWestAmber: return AmberDuration;
                case Phase.PedestriansGreen: return PedestrianDuration;
                default: return ClearDuration;
            }
        }
    }
}

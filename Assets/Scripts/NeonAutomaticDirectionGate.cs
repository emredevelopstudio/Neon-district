// Arcade and Simulation automatic: an opposing pedal first stops the car. The driver must
// release it before the same pedal can select the other travel direction.
// This only routes driver intent; braking and gear selection stay in the controller.
internal struct NeonAutomaticDirectionGate
{
    private bool waitingForRelease;

    internal float Filter(float demand, bool automatic, bool requireRelease, bool reverse,
        float speedKmh, out bool holdBrake)
    {
        holdBrake = false;
        if (!automatic || !requireRelease || System.Math.Abs(demand) <= .01f || (demand < 0f) == reverse)
        {
            waitingForRelease = false;
            return demand;
        }

        if (speedKmh > .5f) waitingForRelease = true;
        holdBrake = waitingForRelease;
        return holdBrake ? 0f : demand;
    }
}

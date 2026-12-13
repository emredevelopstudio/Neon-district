using UnityEngine;

// The same physics tick changes the signal, releases the grid and starts timing.
internal sealed class NeonRaceStart
{
    internal const float GridDistance = 6f;
    private const double RedSeconds = 3d;
    private static readonly Color Red = new Color(1f, .09f, .14f);
    private static readonly Color Green = new Color(.12f, 1f, .27f);
    private Rigidbody heldBody;
    private RigidbodyConstraints savedConstraints;
    private NeonRaceSignal signal;
    private double remaining, greenAt = double.NegativeInfinity;
    private GUIStyle label;

    internal bool Holding => heldBody != null;

    internal void Arm(Rigidbody body, PrototypeCarController car, Component circuit,
        Vector3 line, Vector3 forward, float lampHeight, float lampSpacing, float faceDepth)
    {
        Cancel();
        signal = NeonRaceSignal.FindOrMount(circuit.transform, line, forward, lampHeight, lampSpacing, faceDepth);
        savedConstraints = body.constraints;
        heldBody = body;
        car.EngineRunning = true;
        car.ClearDriverInput();
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.constraints = RigidbodyConstraints.FreezeAll;
        remaining = RedSeconds;
        signal.Show(Red);
    }

    internal bool Tick(double now)
    {
        if (!Holding) return false;
        remaining -= Time.fixedDeltaTime;
        if (remaining > .00001d) return false;
        Release();
        greenAt = now;
        if (signal != null) signal.Show(Green);
        return true;
    }

    internal void Cancel()
    {
        Release();
        greenAt = double.NegativeInfinity;
        if (signal != null) signal.Show(Color.clear);
        signal = null;
    }

    private void Release()
    {
        if (heldBody == null) return;
        heldBody.constraints = savedConstraints;
        heldBody.WakeUp();
        heldBody = null;
    }

    internal bool Draw(string clock = null)
    {
        if (!Holding && NeonRaceClock.Now - greenAt > 1.8d) return false;
        Color color = Holding ? Red : Green;
        var area = new Rect((Screen.width - 260f) * .5f, Screen.height * .28f, 260f, 74f);
        if (label == null) label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 19, fontStyle = FontStyle.Bold };
        Color previous = GUI.color;
        GUI.color = new Color(.045f, .065f, .085f, .95f);
        GUI.DrawTexture(area, Texture2D.whiteTexture);
        GUI.color = color;
        for (int i = 0; i < 5; i++)
            GUI.DrawTexture(new Rect(area.x + 62f + i * 29f, area.y + 11f, 20f, 13f), Texture2D.whiteTexture);
        GUI.color = previous;
        GUI.Label(new Rect(area.x, area.y + 28f, area.width, 37f),
            Holding ? "START IN " + Mathf.CeilToInt((float)remaining) : clock == null ? "LOS!" : "LOS!  ·  " + clock, label);
        return true;
    }
}

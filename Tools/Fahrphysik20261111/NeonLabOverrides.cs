using System.Collections.Generic;

// LAB COPY ONLY: switchable calibration variants for the measurement lab.
internal static class NeonLabOverrides
{
    internal static readonly Dictionary<string, float> Values = new Dictionary<string, float>();
    internal static float Get(string key, float fallback) => Values.TryGetValue(key, out float value) ? value : fallback;
}

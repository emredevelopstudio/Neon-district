using UnityEngine;

// Procedural layers that are not recordings: compressor whistle (blade-pass
// tone with slight flutter), band-limited intake rush and a short driveline
// thump for gear changes. Runs on the audio thread; parameters are plain floats.
public sealed class AmgGt63Synth : MonoBehaviour
{
    AudioSource source;
    volatile float gain, whistleHz = 3000f, whistleAmp, intakeAmp, intakeHz = 900f, thump;
    float sampleRate = 48000f, phase, phase2, lp1, lp2, thumpEnv, thumpPhase;
    uint noise = 22222u;

    public void Bind(AudioSource s)
    {
        source = s;
        sampleRate = AudioSettings.outputSampleRate;
        var silence = AudioClip.Create("AMG synth carrier", 1024, 1, Mathf.Max(8000, (int)sampleRate), false);
        silence.SetData(new float[1024], 0);
        s.clip = silence; s.loop = true; s.volume = 1f; s.spatialBlend = .4f;
        s.Play();
    }

    public void Set(float master, float whistleFrequency, float whistle, float intake, float intakeCentre)
    {
        gain = master; whistleHz = whistleFrequency; whistleAmp = whistle; intakeAmp = intake; intakeHz = intakeCentre;
    }

    public void Thump(float strength) { thump = Mathf.Max(thump, strength); }

    void OnAudioFilterRead(float[] data, int channels)
    {
        float g = gain, wHz = whistleHz, wA = whistleAmp, iA = intakeAmp, iHz = intakeHz;
        float k1 = 1f - Mathf.Exp(-2f * Mathf.PI * iHz * 1.6f / sampleRate);
        float k2 = 1f - Mathf.Exp(-2f * Mathf.PI * iHz * .45f / sampleRate);
        if (thump > 0f) { thumpEnv = thump; thump = 0f; thumpPhase = 0f; }
        float decay = Mathf.Exp(-1f / (.045f * sampleRate));
        for (int i = 0; i < data.Length; i += channels)
        {
            phase += 2f * Mathf.PI * wHz / sampleRate; if (phase > 6.2831853f) phase -= 6.2831853f;
            phase2 += 2f * Mathf.PI * 13f / sampleRate; if (phase2 > 6.2831853f) phase2 -= 6.2831853f;
            float flutter = 1f + .08f * Mathf.Sin(phase2);
            float w = (Mathf.Sin(phase) + .22f * Mathf.Sin(phase * 2.003f)) * wA * flutter;
            noise ^= noise << 13; noise ^= noise >> 17; noise ^= noise << 5;
            float n = (noise / 4294967296f) * 2f - 1f;
            lp1 += k1 * (n - lp1); lp2 += k2 * (lp1 - lp2);
            float rush = (lp1 - lp2) * iA * 2.2f;
            thumpPhase += 2f * Mathf.PI * 62f / sampleRate;
            float th = Mathf.Sin(thumpPhase) * thumpEnv * .35f; thumpEnv *= decay;
            float v = (w + rush + th) * g;
            for (int c = 0; c < channels; c++) data[i + c] += v;
        }
    }
}

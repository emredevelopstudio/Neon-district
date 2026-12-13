using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Neon District/Vehicle Audio Profile")]
public sealed class VehicleAudioProfile : ScriptableObject
{
    [Serializable] public sealed class Layer
    {
        public AudioClip clip;
        [Tooltip("RPM at which this recording plays at its original pitch.")]
        public float referenceRpm = 3000f;
        [Range(0f, 1f)] public float volume = .4f;
        public AnimationCurve rpmVolume = AnimationCurve.Linear(0, 1, 1, 1);
        [Range(0f, 2f)] public float throttleInfluence = .5f;
        [Range(0f, 2f)] public float interiorGain = 1f;
    }
    public string vehicleId;
    public bool turbocharged;
    [Tooltip("Used only to normalize RPM curves; actual maximum comes from the car.")]
    public Layer idle = new Layer();
    public Layer low = new Layer();
    public Layer mid = new Layer();
    public Layer high = new Layer();
    public Layer intake = new Layer();
    public Layer exhaust = new Layer();
    public Layer turbo = new Layer();
    [Header("One-shot clips (leave empty until licensed recordings are available)")]
    public AudioClip engineStart, engineStop, gearShift, backfire, pop, limiter, turboRelease;
    [Header("Effects")]
    [Range(0f, 1f)] public float effectVolume = .5f;
    [Range(0f, 1f)] public float liftThrottleThreshold = .16f;
    [Range(0f, 1f)] public float liftPreviousThrottle = .4f;
    [Range(0f, 1f)] public float minimumPopRpm = .35f;
    [Range(0, 4)] public int extraPops = 1;
    [Min(.2f)] public float releaseCooldown = 1.4f;
    [Min(.1f)] public float limiterCooldown = .25f;
    [Header("Spatial and transitions")]
    [Min(.1f)] public float minDistance = 3f;
    [Min(1f)] public float maxDistance = 60f;
    [Range(0f, 1f)] public float doppler = .25f;
    [Min(.1f)] public float fadeSpeed = 3f;
    public bool HasEngineClips => idle.clip != null || low.clip != null || mid.clip != null || high.clip != null || intake.clip != null || exhaust.clip != null;
    public bool HasExhaustClips => backfire != null || pop != null;
}

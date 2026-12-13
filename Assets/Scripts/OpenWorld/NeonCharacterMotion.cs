using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// glTFast's legacy clips and Mecanim imports use the same in-place motion states.
internal sealed class NeonCharacterMotion : IDisposable
{
    internal enum Pose { Idle, Walk, Run, Seat }
    private static readonly string[][] Names = {
        new[] { "Idle_Standing", "Standing Idle", "Idle" },
        new[] { "Walk_Relaxed", "Walking", "Walk" },
        new[] { "Run", "Jog", "Walk_Brisk", "Running" },
        new[] { "Sit_Stand", "Driving Idle", "Seated", "Sitting" }
    };
    private readonly Animation legacy;
    private readonly AnimationClip[] clips = new AnimationClip[4];
    private readonly AnimationClipPlayable[] playables = new AnimationClipPlayable[4];
    private PlayableGraph graph;
    private AnimationMixerPlayable mixer;
    private Pose? playing;
    private float blend;
    private Pose? previous;

    internal NeonCharacterMotion(GameObject model, NeonCharacterRegistry.Model source)
    {
        legacy = model.GetComponentInChildren<Animation>(true);
        var animator = model.GetComponentInChildren<Animator>(true);
        if (legacy == null && animator == null) animator = model.AddComponent<Animator>();
        if (animator != null) animator.applyRootMotion = false;
        var available = new List<AnimationClip>();
        if (legacy != null)
        {
            legacy.playAutomatically = false;
            foreach (AnimationState state in legacy) available.Add(state.clip);
        }
        else
        {
            if (animator.runtimeAnimatorController != null) available.AddRange(animator.runtimeAnimatorController.animationClips);
            available.AddRange(Resources.LoadAll<AnimationClip>(source.Path));
        }
        for (int i = 0; i < Names.Length; i++) clips[i] = Find(available, Names[i]);
        if (legacy != null)
        {
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null) legacy.AddClip(clips[i], StateName((Pose)i));
            return;
        }
        if (Array.TrueForAll(clips, clip => clip == null)) return;
        // The importer may provide an Avatar without a state controller. Play
        // the embedded clips against that Avatar and keep the root stationary.
        graph = PlayableGraph.Create("Neon character motion");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        mixer = AnimationMixerPlayable.Create(graph, clips.Length);
        for (int i = 0; i < clips.Length; i++)
        {
            if (clips[i] == null) continue;
            var clip = AnimationClipPlayable.Create(graph, clips[i]);
            clip.SetApplyFootIK(false);
            playables[i] = clip;
            graph.Connect(clip, 0, mixer, i);
        }
        var output = AnimationPlayableOutput.Create(graph, "Humanoid", animator);
        output.SetSourcePlayable(mixer);
        graph.Play();
    }

    private static AnimationClip Find(List<AnimationClip> clips, string[] names)
    {
        foreach (string name in names)
        {
            var exact = clips.Find(clip => clip != null && string.Equals(clip.name, name, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return exact;
            var named = clips.Find(clip => clip != null && clip.name.EndsWith("|" + name, StringComparison.OrdinalIgnoreCase));
            if (named != null) return named;
        }
        return null;
    }

    private static string StateName(Pose pose) => "NeonMotion_" + pose;
    internal bool Has(Pose pose) => clips[(int)pose] != null;

    internal bool Play(Pose pose, float speed = 1f)
    {
        if (!Has(pose))
        {
            if (playing.HasValue && legacy != null) legacy.Stop();
            if (graph.IsValid()) graph.Stop();
            playing = previous = null;
            return false;
        }
        if (legacy != null)
        {
            var state = legacy[StateName(pose)];
            state.wrapMode = WrapMode.Loop;
            if (playing != pose || !legacy.IsPlaying(state.name))
            {
                state.normalizedTime = SameStride(playing, pose)
                    ? Mathf.Repeat(legacy[StateName(playing.Value)].normalizedTime, 1) : speed < 0f ? 1f : 0f;
                if (playing.HasValue) legacy.CrossFade(state.name, TransitionSeconds(pose));
                else legacy.Play(state.name);
            }
            state.speed = speed;
        }
        else if (graph.IsValid())
        {
            if (!graph.IsPlaying()) graph.Play();
            var clip = playables[(int)pose];
            if (playing != pose)
            {
                previous = playing;
                blend = previous.HasValue ? 0 : 1;
                double fraction = SameStride(previous, pose) ?
                    Mathf.Repeat((float)playables[(int)previous.Value].GetTime() / clips[(int)previous.Value].length, 1) : speed < 0 ? 1 : 0;
                clip.SetTime(fraction * clips[(int)pose].length);
                SetWeights(pose);
            }
            clip.SetSpeed(speed);
        }
        playing = pose;
        return true;
    }

    internal void Tick(float dt)
    {
        if (!graph.IsValid() || !playing.HasValue || playing == Pose.Seat) return;
        var pose = playing.Value;
        blend = Mathf.MoveTowards(blend, 1f, dt / TransitionSeconds(pose));
        SetWeights(pose);
        var clip = playables[(int)pose];
        float duration = clips[(int)pose].length;
        if (duration > 0f && (clip.GetTime() >= duration || clip.GetTime() < 0))
            clip.SetTime(Mathf.Repeat((float)clip.GetTime(), duration));
    }

    private void SetWeights(Pose pose)
    {
        for (int i = 0; i < clips.Length; i++) mixer.SetInputWeight(i, i == (int)pose ? blend : (Pose)i == previous ? 1f - blend : 0f);
    }

    private static bool SameStride(Pose? a, Pose b) => (a is Pose.Walk or Pose.Run) && (b is Pose.Walk or Pose.Run);
    private static float TransitionSeconds(Pose pose) => pose == Pose.Seat ? .22f : .25f;

    internal bool SampleSeat(float progress)
    {
        if (!Play(Pose.Seat, 0)) return false;
        if (legacy != null)
        {
            var state = legacy[StateName(Pose.Seat)];
            state.wrapMode = WrapMode.ClampForever;
            state.normalizedTime = progress;
        }
        else
        {
            blend = 1;
            SetWeights(Pose.Seat);
            playables[(int)Pose.Seat].SetTime(clips[(int)Pose.Seat].length * progress);
        }
        Sample();
        return true;
    }

    internal void Sample()
    {
        if (legacy != null) legacy.Sample();
        else if (graph.IsValid()) graph.Evaluate(0);
    }

    public void Dispose() { if (graph.IsValid()) graph.Destroy(); }
}

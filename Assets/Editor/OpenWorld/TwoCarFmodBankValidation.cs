#if UNITY_EDITOR
using System;
using System.IO;
using System.Threading;
using UnityEditor;
using UnityEngine;

public static class TwoCarFmodBankValidation
{
    private static void Require(FMOD.RESULT result, string stage)
    { if (result != FMOD.RESULT.OK) throw new InvalidOperationException(stage + ": " + result); }
    public static void Run()
    {
        bool ok = false;
        try
        {
            Validate("BMW M5 S63", "BMW-M8-S63.bank", new[]{"{46047091-5136-4cda-8351-f0a8341d5620}", "{a677eeec-ed6d-4f32-8f40-cc6dc252adf8}"});
            Validate("Skyline RB26", "Nissan-Skyline-RB26-mboyd5.bank", new[]{"{ca65dc36-c77e-4578-9f77-acf460dbc333}", "{0f36224e-063b-448b-b8fb-9eede1ef2095}"});
            Debug.Log("TWO-CAR FMOD BANK VALIDATION PASS"); ok = true;
        }
        catch (Exception e) { Debug.LogError("TWO-CAR FMOD BANK VALIDATION FAIL " + e); }
        if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
    }
    private static void Validate(string label, string bankName, string[] ids)
    {
        FMOD.Studio.System studio = default; FMOD.System core = default;
        FMOD.Studio.Bank master = default, bank = default;
        var instances = new FMOD.Studio.EventInstance[2];
        try
        {
            string dir = Path.Combine(Application.streamingAssetsPath, "VehicleAudio");
            Require(FMOD.Studio.System.create(out studio), "create");
            Require(studio.getCoreSystem(out core), "core");
            Require(studio.initialize(64, FMOD.Studio.INITFLAGS.NORMAL, FMOD.INITFLAGS.NORMAL, IntPtr.Zero), "initialize");
            Require(NeonAudioOutput.Register(core), "output");
            Require(core.loadPlugin(Path.Combine(dir, "FMOD-DistanceFilter-2.02.34-x64.dll"), out uint filter), "filter");
            Require(core.loadPlugin(Path.Combine(dir, "Neon-FMOD-Gain-x64.dll"), out uint gain), "gain");
            Require(studio.loadBankFile(Path.Combine(dir, "BOOGAMANKUS-M3E92-V22-common.bank"), FMOD.Studio.LOAD_BANK_FLAGS.NORMAL, out master), "common");
            Require(studio.loadBankFile(Path.Combine(dir, bankName), FMOD.Studio.LOAD_BANK_FLAGS.NORMAL, out bank), label + " bank");
            for (int i = 0; i < ids.Length; i++)
            {
                Require(FMOD.Studio.Util.parseID(ids[i], out var id), "id");
                Require(studio.getEventByID(id, out var desc), label + " event");
                Require(desc.getParameterDescriptionByName("rpms", out var rpm), "rpm");
                Require(desc.getParameterDescriptionByName("throttle", out var throttle), "throttle");
                Require(desc.loadSampleData(), "samples");
                Require(desc.createInstance(out instances[i]), "instance");
                Require(instances[i].setVolume(0), "volume");
                Require(instances[i].setParameterByID(rpm.id, 5000f), "rpm set");
                Require(instances[i].setParameterByID(throttle.id, .7f), "throttle set");
                Require(instances[i].start(), "start");
            }
            for (int i = 0; i < 50; i++) { Require(studio.update(), "update"); Thread.Sleep(20); }
            foreach (var instance in instances)
            {
                Require(instance.getPlaybackState(out var state), "state");
                if (state != FMOD.Studio.PLAYBACK_STATE.PLAYING) throw new Exception(label + " stopped: " + state);
            }
            Debug.Log(label + " audio parameters and event playback PASS");
        }
        finally
        {
            foreach (var instance in instances) if (instance.isValid()) { instance.stop(FMOD.Studio.STOP_MODE.IMMEDIATE); instance.release(); }
            if (bank.isValid()) bank.unload(); if (master.isValid()) master.unload();
            if (studio.isValid()) { studio.flushCommands(); NeonAudioOutput.Unregister(core); studio.release(); }
        }
    }
}
#endif

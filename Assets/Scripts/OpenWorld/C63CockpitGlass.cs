using System;
using System.Collections.Generic;
using UnityEngine;

// The imported tinted windshield obscures the cockpit view. The front and rear
// windshields share one renderer, so hide that renderer only while driving in
// the cockpit. Side windows, light lenses and parked models are untouched.
public sealed class C63CockpitGlass : MonoBehaviour
{
    private PrototypeFollowCamera cameraRig;
    private readonly List<Renderer> glass = new List<Renderer>();
    private readonly List<bool> initialEnabled = new List<bool>();

    public void Configure(PrototypeFollowCamera rig)
    {
        cameraRig = rig;
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (!renderer.name.StartsWith("c63:SM_RearKit_0000_001_SM_RearKit_0000_MAT_Details_MAT_010_c63:MAT_Glass1", StringComparison.Ordinal)) continue;
            glass.Add(renderer);
            initialEnabled.Add(renderer.enabled);
        }
    }

    private void LateUpdate()
    {
        if (cameraRig == null) cameraRig = FindFirstObjectByType<PrototypeFollowCamera>();
        bool hide = cameraRig != null && cameraRig.isActiveAndEnabled && cameraRig.IsFirstPerson;
        for (int i = 0; i < glass.Count; ++i)
            if (glass[i] != null) glass[i].enabled = initialEnabled[i] && !hide;
    }

    private void OnDisable()
    {
        for (int i = 0; i < glass.Count; ++i)
            if (glass[i] != null) glass[i].enabled = initialEnabled[i];
    }
}

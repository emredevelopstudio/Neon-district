using System;
using System.Collections.Generic;
using UnityEngine;

// Ghost shapes on the player car (owner 01.12.2026 on the R34: "das Auto Modell an sich ist irgendwie komisch, die
// Front ist vollkomisch aufgebaut"). QA dump round the R34 headlamp corner: besides the visible Ruleta Z-Tune body, the
// hidden donor model "R34 Z-Tune detailed cabin" (second R34, only its interior is shown) still drew its "Exterior water
// beads" shells - copies of its hood, body kit and window surfaces made by NeonVehicleRainBeads. Their source renderers
// are switched off by SkylineZTuneCabin, but the bead shells stay on (the bead component no longer updates them), so the
// donor's hood vents and bumper edges showed through the real body as dark ghost geometry.
// Here: every bead shell ("Exterior water beads · <part>") under the player car is hidden while the part it was made
// from is not drawn (renderer off, forceRenderingOff, or inactive). Applies to every car - any donor cabin can leave such
// shells. By forceRenderingOff only, so the bead system's own enabled/disabled switching keeps working.
// Off switch -neon-beadghost-off.
[DefaultExecutionOrder(32120)]
public sealed class NeonBeadGhostFix : MonoBehaviour
{
    static readonly bool Off = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-beadghost-off") >= 0;
    const string Prefix = "Exterior water beads";
    public static string Status = "";
    PrototypeCarController car; float next;
    readonly HashSet<Renderer> hidden = new HashSet<Renderer>();
    readonly List<Renderer> scratch = new List<Renderer>();
    string lastLog = "";
    // Ruckler 13.12.2026: each renderer's name is read once (the check read all names twice a second: GC garbage)
    readonly Dictionary<Renderer, bool> isShell = new Dictionary<Renderer, bool>();
    int lastShells = -1, lastGhosts = -1;

    void LateUpdate()
    {
        if (Off) return;
        if (car == null) { car = FindAnyObjectByType<PrototypeCarController>(); if (car == null) return; }
        // re-check after every change of the shown parts (cheap: only bead shells are looked at)
        if (Time.unscaledTime < next) { Keep(); return; }
        next = Time.unscaledTime + .5f;
        scratch.Clear(); car.GetComponentsInChildren(true, scratch);
        int shells = 0, ghosts = 0; string sample = null;
        foreach (var r in scratch)
        {
            if (r == null) continue;
            if (!isShell.TryGetValue(r, out bool shell)) isShell[r] = shell = r.name.StartsWith(Prefix, StringComparison.Ordinal);
            if (!shell) continue;
            shells++;
            var parent = r.transform.parent; var src = parent != null ? parent.GetComponent<Renderer>() : null;
            bool ghost = src == null || !src.enabled || src.forceRenderingOff || !src.gameObject.activeInHierarchy;
            if (ghost) { ghosts++; if (!r.forceRenderingOff) r.forceRenderingOff = true; hidden.Add(r); sample ??= parent != null ? parent.name : "-"; }
            else if (hidden.Remove(r)) r.forceRenderingOff = false;
        }
        hidden.RemoveWhere(x => x == null);
        if (isShell.Count > 4096) isShell.Clear();
        if (shells == lastShells && ghosts == lastGhosts) return;
        lastShells = shells; lastGhosts = ghosts;
        Status = "Tropfenhuellen " + shells + ", davon ohne sichtbares Teil ausgeblendet " + ghosts;
        if (Status != lastLog) { lastLog = Status; Debug.Log("Bead ghost fix: " + Status + (sample != null ? " (z. B. " + (sample.Length > 70 ? sample.Substring(0, 70) : sample) + ")" : "")); }
    }
    void Keep() { foreach (var r in hidden) if (r != null && !r.forceRenderingOff) r.forceRenderingOff = true; }
    void OnDestroy() { foreach (var r in hidden) if (r != null) r.forceRenderingOff = false; }
}

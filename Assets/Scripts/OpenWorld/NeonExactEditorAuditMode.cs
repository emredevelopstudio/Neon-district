#if UNITY_EDITOR
using System;
using UnityEngine;

// An opt-in editor-only test mode. It is absent from Windows players and
// never writes production acceptance or bypasses the final build checks.
public static class NeonExactEditorAuditMode
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Initialize()
    {
        bool audit=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-exact-world-audit")>=0;
        NeonExactRoadWorld.AuditForce=audit;
        NeonExactBuildingLayout.AuditForce=audit;
        NeonExactPoiLayout.AuditForce=audit;
    }
}
#endif

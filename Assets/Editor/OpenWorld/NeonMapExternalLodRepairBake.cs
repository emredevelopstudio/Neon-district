#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

// Explicit post-candidate bank replacement. Never invoked by asset loading.
// The old fully pinned poses are saved before any bank asset changes, then
// rebound without searching/rotating/rescaling a single existing building.
public static class NeonMapExternalLodRepairBake
{
    public static void Run()
    {
        bool force=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;
        try
        {
            NeonExactRoadWorld.AuditForce=true;NeonExactPoiLayout.AuditForce=true;NeonExactRoadProfiles.PrepareAcceptedBake();
            var ticket=NeonMapUrbanLayout.BeginExternalPaletteGeometryRebind();
            NeonMapExternalAssetBuilder.PrepareAndValidate();
            NeonMapUrbanLayout.CompleteExternalPaletteGeometryRebind(ticket);
            var parcel=NeonMapUrbanLayoutValidation.Export();if(!parcel.sourceAndParcelPass)throw new InvalidOperationException("Rebound original parcels no longer pass actual source checks");
            var mesh=NeonMapUrbanGeometryValidation.Export();if(!mesh.actualMeshColliderPass)throw new InvalidOperationException("Repaired LOD-bank original placements fail actual mesh/collider checks");
            NeonMapUrbanBakeBuilder.PublishFromCurrentReview();
            Debug.Log("SOURCE-DERIVED LOD REPAIR + BIT-IDENTICAL POSE REBIND + CURRENT ACTUAL URBAN MESH REVIEW COMPLETE; Windows visual/drive/FPS review still required");
            if(Application.isBatchMode)EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
        finally{NeonExactRoadWorld.AuditForce=force;NeonExactPoiLayout.AuditForce=poi;}
    }
}
#endif

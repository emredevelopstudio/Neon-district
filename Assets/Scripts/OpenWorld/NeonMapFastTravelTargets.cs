using System;
using System.Collections.Generic;
using UnityEngine;

// Rebinds destinations to original, already built facility surfaces. Does not
// create geometry, project onto arbitrary roads, or mutate original points.
public static class NeonMapFastTravelTargets
{
    static readonly IReadOnlyList<Vector3> racewayApron=Array.AsReadOnly(new[]{
        new Vector3(2000f,NeonOpenWorldRoads.RoadHeight,650f),
        new Vector3(2021f,NeonOpenWorldRoads.RoadHeight,650f)
    });
    // Exact same two source coordinates as the original access:raceway Spec.
    public static IReadOnlyList<Vector3> RacewayApron=>racewayApron;
    public static Vector3 RacewayPosition=>NeonEuropeanRoadNetwork.Sample(RacewayApron,10.5f)+Vector3.up*.8f;
    public static float RacewayHeading=>90f;
    // Existing Entrance is the original access centreline at station 75 m.
    public static Vector3 RingPosition=>NeonRingCircuit.Entrance+Vector3.up*.8f;
    public static float RingHeading
    {
        get
        {
            var source=NeonRingCircuit.AccessLine;
            Vector3 direction=NeonEuropeanRoadNetwork.Sample(source,76f)-NeonEuropeanRoadNetwork.Sample(source,74f);
            return Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
        }
    }
}

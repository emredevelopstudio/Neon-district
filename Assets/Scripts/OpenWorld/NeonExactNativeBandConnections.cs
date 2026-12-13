using System;
using System.Collections.Generic;
using UnityEngine;

// Measured original-source band overlap only, no drawn link/snap. Every
// resulting internal movement must be independently collider/radius tested.
public static class NeonExactNativeBandConnections
{
    public sealed class Definition
    {public string Id,First,Second;public int SegmentA,SegmentB;public float TA,TB;}
    public static IReadOnlyList<Definition> All {get;}=Array.AsReadOnly(new[]{
        // Original one-way track's easternmost vertex. Its 14m asphalt band
        // overlaps the existing 11m Main band; the centrelines stay 7.037109m
        // apart. The circuit's original forward order remains authoritative.
        new Definition{Id="track-main-east-band",First="map:track:af788974d310/track",Second="map:road:a86bc582b0cf/line",SegmentA=27,TA=1f,SegmentB=4,TB=.27504175359552557f},
        // Original9m Minor and11m Main bands overlap by2.4807m. Endpoints
        // remain7.5193m apart; actual native C1/radius/wheel support must certify movements.
        new Definition{Id="road186-main665-original-band",First="map:road:18616929f8b3/line",Second="map:road:665d54333b5f/line",SegmentA=0,TA=0f,SegmentB=11,TB=.3215240049175425f},
        // Bind the original terminal cap to the already-existing x=-600 Main
        // crossing station, not its nearest projection4.6cm along Main (which
        // would create a near-zero split).5.8757m separation;4.1243m band overlap.
        // The terminal source stub remains present. No movement bypasses native certification.
        new Definition{Id="road77-main96-original-band",First="map:road:77fadf86162c/line",Second="map:road:96f3cb77365c/line",SegmentA=0,TA=1f,SegmentB=7,TB=.45884770486274545f},
    });
    public static Vector3 Point(string id,int segment,float t)
    {var l=NeonExactCloverConnections.Line(id);return NeonExactRoadWorld.Point(Vector2.LerpUnclamped(l.PointsXZ[segment],l.PointsXZ[segment+1],t));}
}

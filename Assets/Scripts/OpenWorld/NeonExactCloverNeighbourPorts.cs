using System;
using System.Collections.Generic;
using UnityEngine;
public static class NeonExactCloverNeighbourPorts
{
    public sealed class Definition {public string Id,First,Second;public int SegmentA,SegmentB;public float TA,TB;}
    public static IReadOnlyList<Definition> All {get;}=Array.AsReadOnly(new[]{
        new Definition{Id="0",First="map:clover:5b7284aca78f/loop/-1/-1",Second="map:clover:5b7284aca78f/loop/-1/1",SegmentA=5,TA=1f,SegmentB=17,TB=1f},
        new Definition{Id="1",First="map:clover:5b7284aca78f/loop/-1/-1",Second="map:clover:5b7284aca78f/loop/1/-1",SegmentA=0,TA=0f,SegmentB=11,TB=1f},
        new Definition{Id="2",First="map:clover:5b7284aca78f/loop/-1/1",Second="map:clover:5b7284aca78f/loop/1/1",SegmentA=0,TA=0f,SegmentB=11,TB=1f},
        new Definition{Id="3",First="map:clover:5b7284aca78f/loop/1/-1",Second="map:clover:5b7284aca78f/loop/1/1",SegmentA=5,TA=1f,SegmentB=17,TB=1f},
        new Definition{Id="4",First="map:clover:de2eec27cc44/loop/-1/-1",Second="map:clover:de2eec27cc44/loop/-1/1",SegmentA=5,TA=1f,SegmentB=17,TB=1f},
        new Definition{Id="5",First="map:clover:de2eec27cc44/loop/-1/-1",Second="map:clover:de2eec27cc44/loop/1/-1",SegmentA=0,TA=0f,SegmentB=11,TB=1f},
        new Definition{Id="6",First="map:clover:de2eec27cc44/loop/-1/1",Second="map:clover:de2eec27cc44/loop/1/1",SegmentA=0,TA=0f,SegmentB=11,TB=1f},
        new Definition{Id="7",First="map:clover:de2eec27cc44/loop/1/-1",Second="map:clover:de2eec27cc44/loop/1/1",SegmentA=5,TA=1f,SegmentB=17,TB=1f},
        new Definition{Id="8",First="map:clover:bd387669f671/loop/-1/-1",Second="map:clover:bd387669f671/loop/-1/1",SegmentA=5,TA=1f,SegmentB=17,TB=1f},
        new Definition{Id="9",First="map:clover:bd387669f671/loop/-1/-1",Second="map:clover:bd387669f671/loop/1/-1",SegmentA=0,TA=0f,SegmentB=11,TB=1f},
        new Definition{Id="10",First="map:clover:bd387669f671/loop/-1/1",Second="map:clover:bd387669f671/loop/1/1",SegmentA=0,TA=0f,SegmentB=11,TB=1f},
        new Definition{Id="11",First="map:clover:bd387669f671/loop/1/-1",Second="map:clover:bd387669f671/loop/1/1",SegmentA=5,TA=1f,SegmentB=17,TB=1f},
        new Definition{Id="12",First="map:clover:8c229e381ded/loop/-1/-1",Second="map:clover:8c229e381ded/loop/-1/1",SegmentA=5,TA=1f,SegmentB=17,TB=1f},
        new Definition{Id="13",First="map:clover:8c229e381ded/loop/-1/-1",Second="map:clover:8c229e381ded/loop/1/-1",SegmentA=0,TA=0f,SegmentB=11,TB=1f},
        new Definition{Id="14",First="map:clover:8c229e381ded/loop/-1/1",Second="map:clover:8c229e381ded/loop/1/1",SegmentA=0,TA=0f,SegmentB=11,TB=1f},
        new Definition{Id="15",First="map:clover:8c229e381ded/loop/1/-1",Second="map:clover:8c229e381ded/loop/1/1",SegmentA=5,TA=1f,SegmentB=17,TB=1f},
        new Definition{Id="16",First="map:clover:8dd1f5d82fe7/loop/-1/-1",Second="map:clover:8dd1f5d82fe7/loop/-1/1",SegmentA=5,TA=1f,SegmentB=17,TB=1f},
        new Definition{Id="17",First="map:clover:8dd1f5d82fe7/loop/-1/-1",Second="map:clover:8dd1f5d82fe7/loop/1/-1",SegmentA=0,TA=0f,SegmentB=11,TB=1f},
        new Definition{Id="18",First="map:clover:8dd1f5d82fe7/loop/-1/1",Second="map:clover:8dd1f5d82fe7/loop/1/1",SegmentA=0,TA=0f,SegmentB=11,TB=1f},
        new Definition{Id="19",First="map:clover:8dd1f5d82fe7/loop/1/-1",Second="map:clover:8dd1f5d82fe7/loop/1/1",SegmentA=5,TA=1f,SegmentB=17,TB=1f},
    });
    public static Vector3 Point(string id,int segment,float t)
    {var l=NeonExactCloverConnections.Line(id);return NeonExactRoadWorld.Point(Vector2.LerpUnclamped(l.PointsXZ[segment],l.PointsXZ[segment+1],t));}
}

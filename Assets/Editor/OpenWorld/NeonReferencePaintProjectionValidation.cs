#if UNITY_EDITOR
using System;
using UnityEngine;

/// <summary>Independent ray probes against actual production road colliders,
/// including graded mountain hairpins and all eight motorway ramps.</summary>
public static class NeonReferencePaintProjectionValidation
{
    public static void Run()
    {
        var mountain=new GameObject("Temporary mountain paint conformity");
        var ramps=new GameObject("Temporary ramp paint conformity");
        int probes=0,triangles=0,pairs=0;float min=float.PositiveInfinity,max=float.NegativeInfinity;
        try
        {
            mountain.transform.position=new Vector3(3000,0,3000);
            NeonPhase5A3MountainRoad.BuildChunk(mountain.transform,8,8,NeonRoadSurface.Shared,NeonRoadSurface.WhitePaint);
            var lifetime=ramps.AddComponent<NeonPhase5A3HighwayOwner>();
            NeonAutobahnConnections.Build(ramps.transform,Vector3.zero,-4000,4000,
                NeonRoadSurface.Shared,NeonRoadSurface.WhitePaint,NeonRoadSurface.WhitePaint,NeonRoadSurface.Shared,lifetime);
            Physics.SyncTransforms();
            var mountainRoad=Find(mountain,"Mountain roadway").GetComponent<MeshCollider>();
            Probe(Find(mountain,"Mountain markings"),mountainRoad);pairs++;
            foreach(MeshFilter paint in ramps.GetComponentsInChildren<MeshFilter>())
            {
                const string prefix="A7 ramp edge markings ";
                if(!paint.name.StartsWith(prefix,StringComparison.Ordinal))continue;
                string road="Motorway 2.0 connected ramp "+paint.name.Substring(prefix.Length);
                Probe(paint,Find(ramps,road).GetComponent<MeshCollider>());pairs++;
            }
            Require(pairs==9&&triangles>1000&&probes>4000,"Incomplete mountain/ramp conformity coverage");
            Debug.Log($"REFERENCE PAINT PROJECTION PASS: sources={pairs}; triangles={triangles}; independent collider rays={probes}; minimum separation={min:F6}m; maximum={max:F6}m; expected=0.003m.");
        }
        finally { UnityEngine.Object.DestroyImmediate(mountain);UnityEngine.Object.DestroyImmediate(ramps); }

        void Probe(MeshFilter paint,MeshCollider road)
        {
            Require(road!=null,"Production road collider missing for "+paint.name);
            Require(paint.GetComponent<Collider>()==null,"Paint unexpectedly changed collision");
            Vector3[] vertices=paint.sharedMesh.vertices;int[] indices=paint.sharedMesh.triangles;
            for(int i=0;i<indices.Length;i+=3)
            {
                Vector3 a=paint.transform.TransformPoint(vertices[indices[i]]),b=paint.transform.TransformPoint(vertices[indices[i+1]]),c=paint.transform.TransformPoint(vertices[indices[i+2]]);
                if(Vector3.Cross(b-a,c-a).sqrMagnitude<.0000000001f)continue;
                triangles++;
                foreach(Vector3 weights in new[]{new Vector3(1f/3,1f/3,1f/3),new Vector3(.7f,.15f,.15f),new Vector3(.15f,.7f,.15f),new Vector3(.15f,.15f,.7f)})
                {
                    Vector3 p=a*weights.x+b*weights.y+c*weights.z;
                    Require(road.Raycast(new Ray(p+Vector3.up,Vector3.down),out RaycastHit hit,2f),"Paint escaped source road at "+p+" on "+paint.name);
                    float gap=p.y-hit.point.y;min=Mathf.Min(min,gap);max=Mathf.Max(max,gap);probes++;
                    Require(gap>=.0015f&&gap<=.0045f,$"Paint penetrates/floats above source: {paint.name}; position={p}; gap={gap:F6}m");
                }
            }
        }
    }
    static MeshFilter Find(GameObject root,string name)
    {
        foreach(MeshFilter filter in root.GetComponentsInChildren<MeshFilter>())if(filter.name==name)return filter;
        throw new InvalidOperationException("Production surface missing: "+name);
    }
    static void Require(bool value,string reason){if(!value)throw new InvalidOperationException(reason);}
}
#endif

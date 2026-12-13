#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public static class NeonRidgeCircuitValidation
{
    private static void CheckCurbGeometryAndPaint(NeonRidgeCircuit circuit)
    {
        int paintedSamples = 0, expectedPieces = 0;
        for (int i = 0; i < NeonRidgeCircuit.Samples; i++)
        {
            bool painted = circuit.HasCurbsAt(i);
            if ((i <= 55 || i >= 655) && painted) throw new Exception("painted curb in pit or start zone at " + i);
            if (!painted) continue;
            paintedSamples++;
            expectedPieces += Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(circuit.Point(i), circuit.Point(i + 1)) / 1.8f));
        }
        if (paintedSamples < 10 || paintedSamples > NeonRidgeCircuit.Samples / 2 || !circuit.HasCurbsAt(425))
            throw new Exception("curb coverage not limited to curves: " + paintedSamples);
        foreach (int sign in new[] { -1, 1 })
        {
            string side = sign < 0 ? "Left" : "Right";
            var collider = circuit.transform.Find("Road")?.GetComponent<MeshCollider>();
            if(collider==null||collider.sharedMesh==null)throw new Exception("Missing welded road and curb collider");
            var vertices=collider.sharedMesh.vertices;
            if(vertices.Length!=(NeonRidgeCircuit.Samples+1)*8)throw new Exception("Welded cross-section missing");
            float[] offsets=sign<0?new[]{-6.1f,-5.8f,-5.5f}:new[]{5.5f,5.8f,6.1f};int first=sign<0?1:4;
            for(int i=0;i<=NeonRidgeCircuit.Samples;i++)
            {
                int n=i%NeonRidgeCircuit.Samples;Vector3 f=circuit.Forward(n);f.y=0;f.Normalize();Vector3 sideVector=new Vector3(-f.z,0,f.x);
                for(int c=0;c<3;c++)
                {Vector3 expected=circuit.Centre[n]+sideVector*offsets[c]+Vector3.up*NeonRidgeCircuit.CurbHeight(offsets[c]);
                 if((vertices[i*8+first+c]-expected).sqrMagnitude>1e-6f)throw new Exception("Curb edge/crown detached from asphalt");}
            }
            var red = circuit.transform.Find(side + " curb paint red")?.GetComponent<MeshFilter>();
            var white = circuit.transform.Find(side + " curb paint white")?.GetComponent<MeshFilter>();
            if (red == null || white == null || red.sharedMesh == null || white.sharedMesh == null ||
                red.sharedMesh.triangles.Length == 0 || white.sharedMesh.triangles.Length == 0 ||
                (red.sharedMesh.triangles.Length + white.sharedMesh.triangles.Length) / 12 != expectedPieces)
                throw new Exception("curb colour or segment coverage incorrect " + side);
        }
        Debug.Log("NEON RIDGE CURB PASS collider geometry preserved; selectedSamples=" + paintedSamples + " paintPieces=" + expectedPieces);
    }
    private static void CheckSurfaceTangents(NeonRidgeCircuit circuit)
    {
        foreach (string name in new[] { "Road", "Pit lane", "Paddock floor" })
        {
            var filter = circuit.transform.Find(name)?.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) throw new Exception("missing textured surface " + name);
            Mesh mesh=filter.sharedMesh; Vector3[] normals=mesh.normals; Vector4[] tangents=mesh.tangents; int[] triangles=mesh.triangles;
            if (tangents.Length != mesh.vertexCount) throw new Exception("missing tangents " + name);
            foreach (int index in triangles)
            {
                Vector4 t=tangents[index]; Vector3 direction=new Vector3(t.x,t.y,t.z);
                if (float.IsNaN(t.x) || float.IsNaN(t.y) || float.IsNaN(t.z) || float.IsNaN(t.w) ||
                    float.IsInfinity(t.x) || float.IsInfinity(t.y) || float.IsInfinity(t.z) || float.IsInfinity(t.w) ||
                    direction.sqrMagnitude < .9f || Mathf.Abs(Vector3.Dot(direction,normals[index])) > .01f || Mathf.Abs(Mathf.Abs(t.w)-1f) > .01f)
                    throw new Exception("invalid tangent on " + name + " vertex=" + index);
            }
        }
        Debug.Log("NEON RIDGE SURFACE TANGENTS PASS asphalt normal-map surfaces");
    }
    private static void CheckEnvironmentTangents(GameObject root)
    {
        foreach (string name in new[] { "Ridge hills", "Left grassy embankment", "Right grassy embankment",
            "Ridge PBR garage 1", "Ridge PBR garage 2", "Ridge PBR garage 3" })
        {
            var part = root.transform.Find(name);
            var filter = part != null ? part.GetComponent<MeshFilter>() : null;
            var renderer = part != null ? part.GetComponent<MeshRenderer>() : null;
            if (filter == null || filter.sharedMesh == null || renderer == null || renderer.sharedMaterial == null ||
                !renderer.sharedMaterial.HasProperty("_BumpMap") || renderer.sharedMaterial.GetTexture("_BumpMap")==null)
                throw new Exception("missing normal-mapped environment mesh " + name);
            Mesh mesh = filter.sharedMesh; Vector3[] normals = mesh.normals; Vector4[] tangents = mesh.tangents;
            bool needsTangents=renderer.sharedMaterial.IsKeywordEnabled("_NORMALMAP");
            if ((needsTangents&&tangents.Length != mesh.vertexCount) || normals.Length != mesh.vertexCount)
                throw new Exception("missing environment tangent basis " + name);
            foreach (int index in mesh.triangles)
            {
                if(!needsTangents)
                {Vector3 n=normals[index];if(float.IsNaN(n.x)||n.sqrMagnitude<.9f)throw new Exception("World-projected normal invalid");continue;}
                Vector4 t = tangents[index]; Vector3 direction = new Vector3(t.x, t.y, t.z);
                if (float.IsNaN(t.x) || float.IsNaN(t.y) || float.IsNaN(t.z) || float.IsNaN(t.w) ||
                    float.IsInfinity(t.x) || float.IsInfinity(t.y) || float.IsInfinity(t.z) || float.IsInfinity(t.w) ||
                    direction.sqrMagnitude < .9f || Mathf.Abs(Vector3.Dot(direction, normals[index])) > .01f ||
                    Mathf.Abs(Mathf.Abs(t.w)-1f) > .01f)
                    throw new Exception("invalid environment tangent on " + name + " vertex=" + index);
            }
        }
        Debug.Log("NEON RIDGE ENVIRONMENT TANGENTS PASS actual normal-mapped grass and garage concrete");
    }
    private static void CheckWallRenderNormals(GameObject root)
    {
        int walls = 0;
        foreach(var filter in root.GetComponentsInChildren<MeshFilter>())
        {
            string name=filter.name;
            if(name!="Left barrier"&&name!="Right barrier"&&name!="Pit outside barrier"&&name!="Pit barrier end"&&name!="Paddock outer barrier"&&name!="Paddock end barrier")continue;
            walls++;var mesh=filter.sharedMesh;var positions=mesh.vertices;var normals=mesh.normals;var indices=mesh.triangles;
            var used=new bool[positions.Length];foreach(int index in indices)used[index]=true;
            int half=positions.Length/2;
            for(int i=0;i<half;i++)
            {
                if(positions[i]!=positions[i+half])throw new Exception("Wall backface moved");
                if(used[i]&&(normals[i].sqrMagnitude<.9f||normals[i+half].sqrMagnitude<.9f||Vector3.Dot(normals[i],normals[i+half])>-.99f))
                    throw new Exception("Wall normal cancelled: "+name);
            }
        }
        if (walls != 8) throw new Exception("unexpected wall mesh count: " + walls);
        Debug.Log("NEON RIDGE WALL NORMALS PASS 8 visual meshes; collision vertices and topology preserved");
    }
    private static void CheckTerrainBelow(Vector3 point,string label)
    {
        foreach(var hit in Physics.RaycastAll(point+Vector3.up*12f,Vector3.down,24f))
            if((hit.collider.name=="Ridge hills" || hit.collider.name.EndsWith("grassy embankment")) && hit.point.y>point.y-.04f)
                throw new Exception("terrain intersects "+label+" delta="+(hit.point.y-point.y));
    }
    public static void Run()
    {
        try {Check();EditorApplication.Exit(0);}
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    public static void Check()
    {
        var root = new GameObject("Neon Ridge validation");
        try
        {
            var circuit = root.AddComponent<NeonRidgeCircuit>();
            var asphalt = NeonCircuitSurface.Asphalt;
            if (asphalt == null || asphalt.GetTexture("_BumpMap")==null) throw new Exception("test asphalt material or normal map unavailable");
            circuit.Build(asphalt, new Vector3(0, 2500, 0));
            var grass = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/grass005.mat");
            var concrete = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/concrete_wall_001.mat");
            if (grass == null || concrete == null || !grass.IsKeywordEnabled("_NORMALMAP") || !concrete.IsKeywordEnabled("_NORMALMAP"))
                throw new Exception("test grass or concrete normal map unavailable");
            root.AddComponent<NeonRidgeEnvironment>().Build(circuit, grass, null, null, concrete);
            Physics.SyncTransforms();
            CheckCurbGeometryAndPaint(circuit);
            CheckSurfaceTangents(circuit);
            CheckEnvironmentTangents(root);
            CheckWallRenderNormals(root);
            if (circuit.Length < 4000 || circuit.Length > 4500) throw new Exception("Length: " + circuit.Length);
            if (circuit.ElevationRange < 10 || circuit.ElevationRange > 24) throw new Exception("Elevation: " + circuit.ElevationRange);
            float climb=0f, maxUp=0f, maxDown=0f;
            for(int i=0;i<NeonRidgeCircuit.Samples;i++)
            {
                Vector3 d=circuit.Point(i+1)-circuit.Point(i);float horizontal=new Vector2(d.x,d.z).magnitude;
                if(d.y>0) climb+=d.y;
                float grade=d.y/Mathf.Max(.01f,horizontal);maxUp=Mathf.Max(maxUp,grade);maxDown=Mathf.Min(maxDown,grade);
            }
            if(maxUp > .04f || maxDown < -.04f) throw new Exception("Excessive slope " + maxUp + "/" + maxDown);
            Debug.Log($"NEON RIDGE PROFILE climb={climb:F2} maxUp={maxUp*100:F1}% maxDown={maxDown*100:F1}%");
            for (int i = 0; i < NeonRidgeCircuit.Samples; i++)
            {
                var point = circuit.Point(i);
                if (!Physics.Raycast(point + Vector3.up * 4f, Vector3.down, out var hit, 8f) || hit.collider.name != "Road")
                    throw new Exception("Missing road collider at sample " + i);
                if (Vector3.Dot(hit.normal, Vector3.up) < .8f) throw new Exception("Road normal at " + i);
                // Terrain and embankment collision may support a vehicle
                // outside barriers but must never protrude through the road.
                foreach(var h in Physics.RaycastAll(point + Vector3.up*12f, Vector3.down, 24f))
                    if((h.collider.name=="Ridge hills" || h.collider.name.EndsWith("grassy embankment")) && h.point.y>point.y-.04f)
                        throw new Exception("terrain collider intersects road at "+i+" delta="+(h.point.y-point.y));

                Vector3 f = circuit.Forward(i); Vector3 side = new Vector3(-f.z, 0f, f.x).normalized;
                foreach (int sign in new[] { -1, 1 })
                    if (!Physics.Raycast(point + side * (7f * sign) + Vector3.up * 4f, Vector3.down, out var shoulder, 8f) || !(shoulder.collider.name == "Road" || shoulder.collider.name == "Pit lane"))
                        throw new Exception("Missing shoulder at " + i + " side " + sign);
                foreach(float lateral in new[] { -5f, 5f })
                {
                    CheckTerrainBelow(point+side*lateral, "road edge " + i);
                    bool roadFound = false;
                    foreach (var roadEdge in Physics.RaycastAll(point + side*lateral + Vector3.up*4f, Vector3.down, 8f))
                        if (roadEdge.collider.name == "Road") roadFound = true;
                    if (!roadFound)
                        throw new Exception("Missing road edge at " + i + " lateral " + lateral);
                }
                // Probe each wall segment midway between samples; openings on
                // the left are intentional pit access and are checked below.
                Vector3 nextPoint = circuit.Point(i+1);
                Vector3 midpoint = (point + nextPoint) * .5f;
                Vector3 nextForward = circuit.Forward(i+1); nextForward.y = 0; nextForward.Normalize();
                Vector3 nextSide = new Vector3(-nextForward.z, 0, nextForward.x);
                Vector3 middleSide = (side + nextSide).normalized;
                foreach (int sign in new[] { -1, 1 })
                {
                    bool opening = sign < 0 && ((i >= 655 && i < 690) || (i >= 20 && i < 55));
                    if (!opening)
                    {
                        bool found = false;
                        foreach (var wallHit in Physics.RaycastAll(midpoint + Vector3.up*.5f, middleSide*sign, 12f))
                            if (wallHit.collider.name == (sign < 0 ? "Left barrier solid section" : "Right barrier solid section")) found = true;
                        if (!found) throw new Exception("Missing barrier at segment " + i + " side " + sign);
                    }
                    bool groundFound = false;
                    foreach (var groundHit in Physics.RaycastAll(point + side*(20f*sign) + Vector3.up*12f, Vector3.down, 28f))
                        if (groundHit.collider.name == "Ridge hills" || groundHit.collider.name.EndsWith("grassy embankment")) groundFound = true;
                    if (!groundFound) throw new Exception("Missing terrain support at " + i + " side " + sign);
                }
                if (i>=655 || i<=55)
                {
                    Vector3 pitPoint=circuit.PitPoint(i);
                    foreach(float lateral in new[] { -4f, 0f, 4f }) CheckTerrainBelow(pitPoint+side*lateral, "pit " + i);
                }
                if(i>=713 || i<=7)
                    foreach(float lateral in new[] { -26f, -32f, -37f }) CheckTerrainBelow(point+side*lateral, "paddock " + i);
            }
            // Inspect the overlapping seam, rather than just the pit centre.
            // Both surfaces must meet vertically along the whole opening.
            for(int i=716;i<724;i++)
            {
                int n=i%NeonRidgeCircuit.Samples, next=(n+1)%NeonRidgeCircuit.Samples;
                Vector3 p0=circuit.Point(n),p1=circuit.Point(next);
                Vector3 f0=circuit.Forward(n),f1=circuit.Forward(next);f0.y=f1.y=0;f0.Normalize();f1.Normalize();
                Vector3 side0=new Vector3(-f0.z,0,f0.x),side1=new Vector3(-f1.z,0,f1.x);
                Vector3 probe=(p0+side0*-24.85f+p1+side1*-24.85f)*.5f+Vector3.up*4f;
                float roadY=float.NaN,paddockY=float.NaN;
                foreach(var h in Physics.RaycastAll(probe,Vector3.down,8f))
                {
                    if(h.collider.name=="Pit lane")roadY=h.point.y;
                    if(h.collider.name=="Paddock floor")paddockY=h.point.y;
                }
                if(float.IsNaN(roadY)||float.IsNaN(paddockY)||Mathf.Abs(roadY-paddockY)>.08f)
                    throw new Exception("pit/paddock seam gap at sample "+n+" road="+roadY+" paddock="+paddockY);
            }
            if (!Physics.Raycast(circuit.PitSpawn + Vector3.up * 4f, Vector3.down, out var pit, 8f) || pit.collider.name != "Pit lane") throw new Exception("pit spawn has no pit surface");
            foreach (int n in new[] { 670, 35 })
            {
                Vector3 f = circuit.Forward(n); f.y = 0; f.Normalize(); Vector3 side = new Vector3(-f.z, 0, f.x);
                foreach (var hit in Physics.RaycastAll(circuit.Point(n) + Vector3.up*.6f, -side, 12f))
                    if (hit.collider.name == "Left barrier solid section") throw new Exception("pit entrance or exit is blocked at " + n);
            }
            Debug.Log($"NEON RIDGE GEOMETRY PASS length={circuit.Length:F2} elevation={circuit.ElevationRange:F2} samples={NeonRidgeCircuit.Samples}; pit surface, openings and paddock seam");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }
}
#endif

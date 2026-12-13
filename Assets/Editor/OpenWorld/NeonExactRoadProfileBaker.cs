#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using Debug=UnityEngine.Debug;
using Profiles=NeonExactRoadProfiles;

/// <summary>Exports an unaccepted civil control solution. It never writes a
/// Resources profile, activates previews, or modifies a scene/terrain/mesh.</summary>
public static class NeonExactRoadProfileBaker
{
    const string Folder="Projektmaterial/Strassenausbau/ExakteKarte/Hoehenanalyse";
    [Serializable] public sealed class MemoResult
    {
        public int format=1,samples,bitMismatches,originalTerrainVertices;
        public bool bitIdentical,geometryChanged=false;
        public string worldMode;
        public float maximumError;
        public double seconds;
        public Vector2 firstMismatch;
        public int originalBits,memoBits;
    }
    public static void Run()
    {
        try{ExportControl();if(Application.isBatchMode)EditorApplication.Exit(0);}
        catch(Exception error){Debug.LogException(error);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static void BaselineRun()
    {
        try{ValidateBaseline();if(Application.isBatchMode)EditorApplication.Exit(0);}
        catch(Exception error){Debug.LogException(error);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static MemoResult ValidateBaseline()
    {
        var timer=Stopwatch.StartNew();var sampler=new Profiles.BaselineSampler();var result=new MemoResult{worldMode=NeonMapRebuildMode.Enabled?"fresh-native-map-dry-reference":"original-world-baseline"};
        void Check(Vector2 p)
        {
            float original=NeonMapRebuildMode.Enabled?NeonExactMapTerrain.RoadReferenceHeightUncached(p.x,p.y):OpenWorldLandscape.BaseGroundSurfaceHeight(p.x,p.y)+NeonExactRoadWorld.GroundLift,memo=sampler.Height(p);
            int a=NeonExactRoadLayout.Bits(original),b=NeonExactRoadLayout.Bits(memo);result.samples++;
            if(a!=b)
            {
                if(result.bitMismatches++==0){result.firstMismatch=p;result.originalBits=a;result.memoBits=b;}
                result.maximumError=Mathf.Max(result.maximumError,Mathf.Abs(original-memo));
            }
        }
        foreach(var line in NeonExactRoadLayout.Shared.Lines)
            for(int segment=0;segment+1<line.PointCount;segment++)
            {
                double length=line.StationAtPoint(segment+1)-line.StationAtPoint(segment);int count=Math.Max(1,(int)Math.Ceiling(length/5));
                for(int k=0;k<=count;k++)
                {
                    double t=k/(double)count;Vector2 p=Profiles.Point(line,segment,t),normal=Vector2.LerpUnclamped(line.NormalsXZ[segment],line.NormalsXZ[segment+1],(float)t)*line.Width*.5f;
                    Check(p);Check(p+normal);Check(p-normal);
                }
            }
        // Explicit coarse/fine boundaries and both sides of their original
        // terrain diagonal. Values here are test queries, never source edits.
        for(int z=-5000;z<=-2000;z+=20)for(int x=3500;x<=5000;x+=20)
            if(NeonRingSite.RefinesTerrainCell(x,z))
                foreach(var offset in new[]{new Vector2(0,0),new Vector2(2,2),new Vector2(8.125f,11.875f),new Vector2(8.125f,11.876f),new Vector2(20,7.25f),new Vector2(9.75f,20)})Check(new Vector2(x,z)+offset);
        result.originalTerrainVertices=NeonMapRebuildMode.Enabled?NeonExactMapTerrain.CachedDryVertexCount:sampler.VertexCount;result.bitIdentical=result.bitMismatches==0;result.seconds=timer.Elapsed.TotalSeconds;
        Directory.CreateDirectory(Folder);File.WriteAllText(Path.Combine(Folder,NeonMapRebuildMode.Enabled?"NeueKarte-RoadReference-Memo-Bitvergleich.json":"Baseline-Memo-Bitvergleich.json"),JsonUtility.ToJson(result,true),new UTF8Encoding(false));
        if(!result.bitIdentical)throw new InvalidOperationException("Original terrain memo differs: "+result.bitMismatches+" binary32 samples, first="+result.firstMismatch+" originalBits="+result.originalBits+" memoBits="+result.memoBits);
        Debug.Log("EXACT BASELINE MEMO PASS samples="+result.samples+" originalVertices="+result.originalTerrainVertices+" seconds="+result.seconds.ToString("F3",CultureInfo.InvariantCulture));return result;
    }
    public static void ExportControl()
    {
        bool force=NeonExactRoadWorld.AuditForce;var timer=Stopwatch.StartNew();
        try
        {
            NeonExactRoadWorld.AuditForce=true;ValidateBaseline();
            var legacy=NeonExactRoadProfileBuilder.CollectLegacyFaces();
            Debug.Log("EXACT CIVIL CONTROL START native="+NeonExactRoadLayout.Shared.NativeLineCount+" additions="+NeonExactRoadLayout.Shared.AdditionLineCount+" legacyFaces="+legacy.Count);
            var bake=NeonExactRoadProfileBuilder.BuildControl(legacy);ValidateNativeStations(bake);bake.producerSourceFingerprint=ProducerFingerprint();bake.profileHash=Profiles.ProfileFingerprint(bake);
            if(bake.accepted||bake.isProductionReady||bake.geometryChanged)throw new InvalidOperationException("Control export must remain unaccepted and geometry-read-only.");
            if(bake.lines.Count!=NeonExactRoadLayout.Shared.Lines.Count||bake.nativeLines!=NeonExactRoadLayout.Shared.NativeLineCount||bake.additionLines!=NeonExactRoadLayout.Shared.AdditionLineCount)throw new InvalidOperationException("Control export lost a native/addition source component.");
            Directory.CreateDirectory(Folder);File.WriteAllText(Path.Combine(Folder,"Civil-ControlBake.json"),JsonUtility.ToJson(bake),new UTF8Encoding(false));
            ExportIntervals(bake);ExportSummary(bake,timer.Elapsed.TotalSeconds,legacy.Count);
            Debug.Log("EXACT CIVIL CONTROL EXPORTED converged="+bake.constraintsConverged+" lines="+bake.lines.Count+" nodes="+bake.nodes+" iterations="+bake.iterations+" maxCut="+bake.maximumCut+" maxFill="+bake.maximumFill+" levelsUnresolved="+bake.levelCrossings.Count+" issues="+bake.issues.Count+" hash="+bake.profileHash+" seconds="+timer.Elapsed.TotalSeconds.ToString("F3",CultureInfo.InvariantCulture));
        }
        finally{NeonExactRoadWorld.AuditForce=force;}
    }
    static void ValidateNativeStations(Profiles.Bake bake)
    {
        var byId=new Dictionary<string,Profiles.Line>(StringComparer.Ordinal);foreach(var line in bake.lines)byId.Add(line.id,line);int originals=0,stations=0;
        foreach(var native in NeonExactRoadLayout.Shared.Lines)
        {
            if(!byId.TryGetValue(native.Id,out var line))throw new InvalidOperationException("Missing control line "+native.Id);
            var at=new Dictionary<double,Profiles.Knot>();
            foreach(var knot in line.knots)
            {
                at.Add(knot.station,knot);stations++;Vector2 source=Profiles.Point(native,knot.nativeSegment,knot.t);
                if(NeonExactRoadLayout.Bits(source.x)!=NeonExactRoadLayout.Bits(knot.x)||NeonExactRoadLayout.Bits(source.y)!=NeonExactRoadLayout.Bits(knot.z))throw new InvalidOperationException("Control station moved from its native segment "+native.Id+"@"+N(knot.station));
                if(Mathf.Abs(knot.x)<=1000&&Mathf.Abs(knot.z)<=1000&&NeonExactRoadLayout.Bits(knot.height)!=NeonExactRoadLayout.Bits(.025f))throw new InvalidOperationException("Hard city height changed at "+native.Id+"@"+N(knot.station));
            }
            for(int i=0;i<native.PointCount;i++)
            {
                if(!at.TryGetValue(native.StationAtPoint(i),out var knot)||NeonExactRoadLayout.Bits(knot.x)!=NeonExactRoadLayout.Bits(native.PointsXZ[i].x)||NeonExactRoadLayout.Bits(knot.z)!=NeonExactRoadLayout.Bits(native.PointsXZ[i].y))throw new InvalidOperationException("An original native control is missing/warped: "+native.Id+" point="+i);originals++;
            }
            for(int i=1;i<line.knots.Count;i++)if(line.knots[i].station-line.knots[i-1].station>bake.policy.stationStep+.00000001)throw new InvalidOperationException("Control station gap exceeds policy: "+native.Id);
        }
        Debug.Log("EXACT CIVIL SOURCE STATIONS PASS lines="+bake.lines.Count+" originalControls="+originals+" derivedStations="+stations+"; all original binary32 XZ and hard city Y preserved");
    }
    static string ProducerFingerprint()
    {
        var files=new SortedSet<string>(StringComparer.Ordinal);
        foreach(var file in Directory.GetFiles("Assets/Scripts/OpenWorld","*.cs"))
        {
            string name=Path.GetFileName(file);
            if(name.StartsWith("OpenWorldLandscape",StringComparison.Ordinal)||name.StartsWith("NeonExactRoad",StringComparison.Ordinal)||name.StartsWith("NeonPhase5",StringComparison.Ordinal)||name.StartsWith("NeonDestinations",StringComparison.Ordinal)||name=="NeonRoadTerrainModel.cs"||name=="NeonOpenWorldRoads.cs"||name=="NeonWorldExpansionPlan.cs"||name=="NeonExactMapTerrain.cs"||name=="NeonMapRebuildMode.cs"||name=="NeonMapRoadReferences.cs")files.Add(file.Replace('\\','/'));
        }
        files.Add("Assets/Scripts/NeonRing/NeonRingSite.cs");files.Add("Assets/Scripts/NeonRing/NeonRingCircuit.cs");files.Add("Assets/Scripts/Suzuka/NeonSuzukaCircuit.cs");files.Add("Assets/Editor/OpenWorld/NeonExactRoadProfileBaker.cs");
        var text=new StringBuilder();using(var hash=SHA256.Create())
        {
            foreach(var file in files){if(!File.Exists(file))throw new FileNotFoundException("Control producer provenance source missing",file);text.Append(file).Append('|').Append(BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(file)))).Append('\n');}
            return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-","").ToLowerInvariant();
        }
    }
    static void ExportIntervals(Profiles.Bake bake)
    {
        var text=new StringBuilder("lineId;start_m;end_m;intent;maximumCut_m;maximumFill_m;reviewed\n");
        foreach(var span in bake.intervals)text.Append(span.lineId).Append(';').Append(N(span.start)).Append(';').Append(N(span.end)).Append(';').Append(span.intent).Append(';').Append(N(span.maximumCut)).Append(';').Append(N(span.maximumFill)).Append(';').Append(span.reviewed).Append('\n');
        File.WriteAllText(Path.Combine(Folder,"Civil-ControlBake-Intervalle.csv"),text.ToString(),new UTF8Encoding(false));
    }
    static void ExportSummary(Profiles.Bake bake,double seconds,int faces)
    {
        var kinds=new SortedDictionary<string,int>(StringComparer.Ordinal);foreach(var issue in bake.issues){if(!kinds.ContainsKey(issue.kind))kinds[issue.kind]=0;kinds[issue.kind]++;}
        var text=new StringBuilder("NEON DISTRICT – CIVIL-CONTROLBAKE\n\n");
        text.Append("Status: ausschließlich Kontrollentwurf; nicht aktiviert, kein Terrain/Mesh verändert.\nNative XZ und Normalen unverändert; Höhen sind separate Quellstationen.\n")
            .Append("Linien: ").Append(bake.nativeLines).Append(" native + ").Append(bake.additionLines).Append(" dokumentierte Verbindungen; vorhandene Flächendreiecke: ").Append(faces).Append(".\n")
            .Append("Konvergenz: ").Append(bake.constraintsConverged).Append("; Iterationen: ").Append(bake.iterations).Append("; Knoten: ").Append(bake.nodes).Append("; Grade-Residual: ").Append(N(bake.maximumGradeResidual)).Append("; Gradraten-Residual: ").Append(N(bake.maximumRateResidual)).Append(".\n")
            .Append("Maximaler Einschnitt: ").Append(N(bake.maximumCut)).Append(" m; maximaler Auftrag: ").Append(N(bake.maximumFill)).Append(" m (Mitte und beide Originalränder).\n")
            .Append("Motorway/Track-XZ-Überlagerungen ohne belegten Port: ").Append(bake.levelCrossings.Count).Append("; Level bleibt unknown, keine falsche Knotenverschmelzung.\n")
            .Append("Profilhash: ").Append(bake.profileHash).Append("\nQuellenhash: ").Append(bake.inputFingerprint).Append("\nProducerhash: ").Append(bake.producerSourceFingerprint).Append("\nLaufzeit: ").Append(N(seconds)).Append(" s.\n\nOffene Befunde:\n");
        foreach(var pair in kinds)text.Append(pair.Key).Append(": ").Append(pair.Value).Append('\n');
        text.Append("\nStrukturentscheidungen müssen konkrete Intervalle als Einschnitt/Stützwand/Tunnel/Deck freigeben. Keine automatische globale Bergabflachung. Nach Realisierung sind Mesh-/Collider-Grade, Querneigung, Übergänge und Zufahrten erneut zu messen.\n");
        File.WriteAllText(Path.Combine(Folder,"Civil-ControlBake-Bericht.txt"),text.ToString(),new UTF8Encoding(false));
    }
    static string N(double value)=>value.ToString("R",CultureInfo.InvariantCulture);
}
#endif

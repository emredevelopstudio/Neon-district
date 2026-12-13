#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Read-only native height/crossfall inventory before civil profiling.
/// Does not generate terrain/roads, change samples or grant drive acceptance.</summary>
public static class NeonExactRoadHeightSurvey
{
    const string Folder="Projektmaterial/Strassenausbau/ExakteKarte/Hoehenanalyse";
    [Serializable] sealed class Sample
    {
        public int nativeSegment;public float t,x,z,centerY,leftY,rightY,longitudinalGrade,leftCrossfall,rightCrossfall;
        public double station;
    }
    [Serializable] sealed class Line
    {
        public string id,sourceKind,@class;
        public float width,minY=float.PositiveInfinity,maxY=float.NegativeInfinity,maxLongitudinalGrade,maxCrossfall;
        public Sample steepest,crossfallWitness;
        public List<Sample> samples=new List<Sample>();
    }
    [Serializable] sealed class Anchor
    {
        public string sourceLineId,id,layer,certification="Existing source profile candidate; confirm intersection/actual surface before hard anchoring.";
        public Vector3 point;public float horizontalDistance,width;
    }
    [Serializable] sealed class TerrainWitness
    {
        public Vector2 witness=new Vector2(3402.22314453125f,2614.693359375f);
        public float roadY,eastDerivative,northDerivative,gradientMagnitude,rawGroundY;
        public Vector3[] coarseTerrainVertices;
    }
    [Serializable] sealed class Report
    {
        public int format=1;public bool isProductionReady=false,geometryChanged=false;
        public string utc,mapSha256,parserSha256,scope="Actual current Unity height sampler at unchanged native centerlines, five-metre derived stations and both native ribbon edges. No heights are altered. Partial legacy anchor inventory only.";
        public float sampleStepMetres=5,globalMaximumLongitudinalGrade,globalMaximumCrossfall;
        public string steepestLine,crossfallLine;
        public int linesOver12Percent,linesOver5PercentCrossfall;
        public TerrainWitness reportedSteepWitness;
        public List<Line> lines=new List<Line>();public List<Anchor> partialLegacyAnchorCandidates=new List<Anchor>();
    }
    public static void Run()
    {
        try{Export();if(Application.isBatchMode)EditorApplication.Exit(0);}
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static void Export()
    {
        bool force=NeonExactRoadWorld.AuditForce;
        try
        {
            NeonExactRoadWorld.AuditForce=true;
            var layout=NeonExactRoadLayout.Shared;
            var report=new Report{utc=DateTime.UtcNow.ToString("o"),mapSha256=layout.SourceMapSha256,parserSha256=layout.SourceParserSha256};
            foreach(var line in layout.Lines)
            {
                var row=new Line{id=line.Id,sourceKind=line.SourceKind,@class=line.Class.ToString(),width=line.Width};Sample previous=null;
                for(int i=0;i+1<line.PointCount;i++)
                {
                    Vector2 a=line.PointsXZ[i],b=line.PointsXZ[i+1];double start=line.StationAtPoint(i),length=line.StationAtPoint(i+1)-start;
                    if(length<=0)continue;int count=Mathf.Max(1,Mathf.CeilToInt((float)length/report.sampleStepMetres));
                    for(int k=0;k<=count;k++)
                    {
                        if(k==0&&previous!=null)continue;float t=k/(float)count;
                        Vector2 p=k==0?a:k==count?b:Vector2.LerpUnclamped(a,b,t),normal=Vector2.LerpUnclamped(line.NormalsXZ[i],line.NormalsXZ[i+1],t);
                        float half=line.Width*.5f,reach=normal.magnitude*half;
                        var sample=new Sample{nativeSegment=i,t=t,x=p.x,z=p.y,station=start+length*t,centerY=NeonExactRoadWorld.Height(p),leftY=NeonExactRoadWorld.Height(p+normal*half),rightY=NeonExactRoadWorld.Height(p-normal*half)};
                        sample.leftCrossfall=reach>0?(sample.leftY-sample.centerY)/reach:0;sample.rightCrossfall=reach>0?(sample.rightY-sample.centerY)/reach:0;
                        if(previous!=null)
                        {
                            float distance=new Vector2(sample.x-previous.x,sample.z-previous.z).magnitude;
                            sample.longitudinalGrade=distance>0?(sample.centerY-previous.centerY)/distance:0;
                            if(Mathf.Abs(sample.longitudinalGrade)>row.maxLongitudinalGrade){row.maxLongitudinalGrade=Mathf.Abs(sample.longitudinalGrade);row.steepest=sample;}
                        }
                        float cross=Mathf.Max(Mathf.Abs(sample.leftCrossfall),Mathf.Abs(sample.rightCrossfall));
                        if(cross>row.maxCrossfall){row.maxCrossfall=cross;row.crossfallWitness=sample;}
                        row.minY=Mathf.Min(row.minY,sample.centerY);row.maxY=Mathf.Max(row.maxY,sample.centerY);row.samples.Add(sample);previous=sample;
                    }
                }
                if(row.maxLongitudinalGrade>.12f)report.linesOver12Percent++;
                if(row.maxCrossfall>.05f)report.linesOver5PercentCrossfall++;
                if(row.maxLongitudinalGrade>report.globalMaximumLongitudinalGrade){report.globalMaximumLongitudinalGrade=row.maxLongitudinalGrade;report.steepestLine=row.id;}
                if(row.maxCrossfall>report.globalMaximumCrossfall){report.globalMaximumCrossfall=row.maxCrossfall;report.crossfallLine=row.id;}
                report.lines.Add(row);
                foreach(var at in new[]{line.PointsXZ[0],line.PointsXZ[line.PointCount-1],row.steepest!=null?new Vector2(row.steepest.x,row.steepest.z):line.PointsXZ[0]})
                    foreach(var anchor in NeonRoadTerrainModel.GetRoadProfiles(at.x,at.y,60))
                        report.partialLegacyAnchorCandidates.Add(new Anchor{sourceLineId=line.Id,id=anchor.Id,layer=anchor.Layer.ToString(),point=anchor.CenterlinePoint,horizontalDistance=anchor.HorizontalDistance,width=anchor.Width});
            }
            var w=new TerrainWitness();Vector2 p0=w.witness;
            w.roadY=NeonExactRoadWorld.Height(p0);w.rawGroundY=OpenWorldLandscape.GroundHeight(p0.x,p0.y);
            w.eastDerivative=(NeonExactRoadWorld.Height(p0+Vector2.right*.5f)-NeonExactRoadWorld.Height(p0-Vector2.right*.5f));
            w.northDerivative=(NeonExactRoadWorld.Height(p0+Vector2.up*.5f)-NeonExactRoadWorld.Height(p0-Vector2.up*.5f));
            w.gradientMagnitude=Mathf.Sqrt(w.eastDerivative*w.eastDerivative+w.northDerivative*w.northDerivative);
            float x0=Mathf.Floor(p0.x/20)*20,z0=Mathf.Floor(p0.y/20)*20;
            w.coarseTerrainVertices=new[]{new Vector3(x0,OpenWorldLandscape.GroundHeight(x0,z0),z0),new Vector3(x0+20,OpenWorldLandscape.GroundHeight(x0+20,z0),z0),
                new Vector3(x0,OpenWorldLandscape.GroundHeight(x0,z0+20),z0+20),new Vector3(x0+20,OpenWorldLandscape.GroundHeight(x0+20,z0+20),z0+20)};
            report.reportedSteepWitness=w;Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder,"Native-Hoehen-und-Querneigungsinventar.json"),JsonUtility.ToJson(report,false));
            Debug.Log("EXACT CIVIL HEIGHT SURVEY PASS lines="+report.lines.Count+" above12percent="+report.linesOver12Percent+" crossfallAbove5percent="+report.linesOver5PercentCrossfall+
                " maxLongitudinal="+report.globalMaximumLongitudinalGrade+" maxCrossfall="+report.globalMaximumCrossfall+" knownWitnessGradient="+w.gradientMagnitude+"; read only, no profile acceptance.");
        }
        finally{NeonExactRoadWorld.AuditForce=force;}
    }
}
#endif

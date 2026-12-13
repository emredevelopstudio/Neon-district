#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class NeonWorldExpansionValidation
{
    public static void Run()
    {
        try{Validate();EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    public static void Build()
    {
        try
        {
            Validate();NeonGraphicsOptionsValidation.ValidateBeforeBuild();
            NeonOpenWorldEditor.BuildWindowsGraphicsComparison();
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
    public static void Validate()
    {
        string output=Path.GetFullPath("Projektmaterial/Weltausbau-20261109/Plan");Directory.CreateDirectory(output);
        var report=new StringBuilder("x;z;district;character;originalBuildings;newRoads;newRoadMetres;newPlots;districtRoads;districtPlots;status\n");
        int streets=0,plots=0,empty=0;float length=0;int checks=0;
        var old=NeonOpenWorldRoads.GetMapRoadSurfaces();
        for(int z=0;z<10;z++)for(int x=0;x<10;x++)
        {
            var c=NeonWorldExpansionPlan.ForCell(x,z);float metres=0;
            foreach(var road in c.roads)
            {
                streets++;metres+=road.length;length+=road.length;
                foreach(int index in new[]{0,road.points.Length-1})
                {
                    var p=road.points[index];bool connected=false;foreach(var r in old)if(r.Contains(new Vector2(p.x,p.z)))connected=true;
                    Require(connected,road.id+" missing original-road port");checks++;
                    Require(Mathf.Abs(p.y-.025f)<.001f,road.id+" port height");checks++;
                }
                for(int i=1;i<road.points.Length;i++)
                {
                    Vector3 a=road.points[i-1],b=road.points[i];float horizontal=new Vector2(b.x-a.x,b.z-a.z).magnitude;
                    Require(horizontal>.01f&&Mathf.Abs(b.y-a.y)/horizontal<=.101f,road.id+" grade");checks++;
                }
            }
            foreach(var p in c.plots)
            {
                foreach(var existing in c.existing){Require(!p.bounds.Overlaps(existing),p.id+" overlaps existing building");checks++;}
                plots++;
            }
            if(c.plots.Count+c.roads.Count==0)empty++;
            int districtRoads=0,districtPlots=0;
            foreach(var road in c.roads)if(road.districtExtension)districtRoads++;
            foreach(var plot in c.plots)if(plot.districtExtension)districtPlots++;
            report.AppendLine(FormattableString.Invariant($"{x};{z};{c.district};{c.character};{c.existing.Count};{c.roads.Count};{metres:F1};{c.plots.Count};{districtRoads};{districtPlots};{c.note.Replace(';',',')}"));
        }
        Require(NeonWorldExpansionPlan.RetainedRoadCount==37,"Accepted 37-road stage changed before extension");
        Require(NeonWorldExpansionPlan.RetainedPlotCount==365,"Accepted 365-plot stage changed before extension");
        Require(NeonWorldExpansionPlan.PreviousRoadCount==63,"Previous 63-road plan changed");
        Require(NeonWorldExpansionPlan.PreviousPlotCount==374,"Previous 374-plot plan changed");
        File.WriteAllText(Path.Combine(output,"100-Chunks.csv"),report.ToString());
        File.WriteAllText(Path.Combine(output,"Summary.txt"),FormattableString.Invariant($"Cells=100\nNewRoads={streets}\nNewRoadMetres={length:F1}\nNewPlots={plots}\nRetainedPriorRoads={NeonWorldExpansionPlan.RetainedRoadCount}\nRetainedPriorPlots={NeonWorldExpansionPlan.RetainedPlotCount}\nPreviousRoads={NeonWorldExpansionPlan.PreviousRoadCount}\nPreviousPlots={NeonWorldExpansionPlan.PreviousPlotCount}\nProtectedNoInfillCells={empty}\nChecks={checks}\nPhysicalDrive=False\n"));
        Debug.Log("WORLD EXPANSION PLAN: roads="+streets+" metres="+length+" plots="+plots+" protectedCells="+empty+" checks="+checks);
        Require(streets>0&&plots>0,"No safe additions were planned");
        ValidateTurningHead(output);
        ValidateDistrictNavigation(output);
    }
    static void ValidateDistrictNavigation(string output)
    {
        var network=NeonEuropeanRoadNetwork.Shared;
        var csv=new StringBuilder("road;laneParts;arrivalMovements;departureMovements\n");
        foreach(var road in NeonWorldExpansionPlan.Roads)
        {
            int lanes=0,arrive=0,leave=0;
            foreach(var lane in network.Lanes)if(lane.Road.SourceId==road.id)lanes++;
            foreach(var movement in network.Movements)
            {
                if(movement.To.Road.SourceId==road.id&&movement.From.Road.SourceId!=road.id)arrive++;
                if(movement.From.Road.SourceId==road.id&&movement.To.Road.SourceId!=road.id)leave++;
            }
            csv.AppendLine($"{road.id};{lanes};{arrive};{leave}");
            Require(lanes>=2&&arrive>0&&leave>0,"Navigation cannot enter/leave "+road.id);
        }
        File.WriteAllText(Path.Combine(output,"Navigation.csv"),csv.ToString());
    }
    static void ValidateTurningHead(string output)
    {
        if(!NeonMotorsportTurningHead.Enabled)return;
        var road=NeonMotorsportTurningHead.Road;var center=NeonMotorsportTurningHead.Center;
        Require(Vector3.Distance(road.Centerline[0],NeonMotorsportTurningHead.Tie)<.001f,"Turning head road port");
        Require(Vector3.Distance(road.Centerline[0],road.Point(0))>150,"Former southern connection still present");
        foreach(var rect in OpenWorldLandscape.ExistingExpansionFootprints(7,1))
            Require(NeonWorldExpansionPlan.Distance(rect,center.x,center.z)>NeonMotorsportTurningHead.Radius+1,"Turning head overlaps an original building");
        foreach(var p in NeonMotorsportTurningHead.Outline())Require(p.z>-3990,"Turning head touches southern main road");
        var outline=NeonMotorsportTurningHead.Outline();
        Vector3 incoming=(road.Centerline[0]-road.Centerline[1]).normalized,right=new Vector3(incoming.z,0,-incoming.x);
        var path=NeonMotorsportTurningHead.TurnPath(road.Centerline[0]+right*3.5f,road.Centerline[0]-right*3.5f);
        int sweptSamples=0;
        for(int i=0;i<path.Length;i++)
        {
            var tangent=path[Mathf.Min(path.Length-1,i+1)]-path[Mathf.Max(0,i-1)];
            var across=new Vector3(tangent.z,0,-tangent.x).normalized;
            foreach(float offset in new[]{-1.2f,0,1.2f})
            {
                Vector3 p=path[i]+across*offset;
                bool inside=Inside(p,outline);
                // The retained road owns the cut plane at the exact tie.
                for(int j=1;!inside&&j<road.Centerline.Count;j++)
                    inside=SegmentDistance(p,road.Centerline[j-1],road.Centerline[j])<6.9f;
                Require(inside,"Turning head wheel envelope outside paving: "+p);sweptSamples++;
            }
        }
        var network=NeonEuropeanRoadNetwork.Shared;bool arrive=false,leave=false;
        foreach(var move in network.Movements)
        {
            if(move.From.Road.SourceId==NeonMotorsportTurningHead.RoadId&&move.To.Road.SourceId==NeonMotorsportTurningHead.TurnId)arrive=true;
            if(move.From.Road.SourceId==NeonMotorsportTurningHead.TurnId&&move.To.Road.SourceId==NeonMotorsportTurningHead.RoadId)leave=true;
        }
        Require(arrive&&leave,"Turning head GPS return connections missing");
        File.WriteAllText(Path.Combine(output,"Wendeplatz.txt"),FormattableString.Invariant($"Center={center}\nTie={NeonMotorsportTurningHead.Tie}\nRadius=16m\nOriginalBuildingsClear=True\nFormerMergeRemoved=True\nGpsArrival=True\nGpsDeparture=True\nSweptPavingSamples={sweptSamples}\n"));
    }
    static float SegmentDistance(Vector3 p,Vector3 a,Vector3 b)
    {p.y=a.y=b.y=0;var d=b-a;return Vector3.Distance(p,a+d*Mathf.Clamp01(Vector3.Dot(p-a,d)/d.sqrMagnitude));}
    static bool Inside(Vector3 p,System.Collections.Generic.List<Vector3> polygon)
    {
        bool inside=false;
        for(int i=0,j=polygon.Count-1;i<polygon.Count;j=i++)
        {
            var a=polygon[j];var b=polygon[i];
            if(SegmentDistance(p,a,b)<.005f)return true;
            if((a.z>p.z)!=(b.z>p.z)&&p.x<(b.x-a.x)*(p.z-a.z)/(b.z-a.z)+a.x)inside=!inside;
        }
        return inside;
    }
    static void Require(bool value,string detail){if(!value)throw new InvalidOperationException(detail);}
}
#endif

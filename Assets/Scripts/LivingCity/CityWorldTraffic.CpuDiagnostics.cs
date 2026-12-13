using System;
using System.Diagnostics;
using UnityEngine;

namespace NeonDistrict.LivingCity
{
    public sealed partial class CityWorldTraffic
    {
        // Opt-in measurement only. Nested subtotals overlap; never sum them to
        // infer wall time. MotorMs excludes PhysX's later native simulation.
        [Serializable] public struct CpuFrameSample
        {
            public int Frame,FixedSteps,DriverFixedCalls,ActiveVehicles;
            public int UpdateCalls,DecideCalls,SampleCalls,TangentCalls,ProjectCalls;
            public int ReservationCalls,ActorQueriesCalls,RoadAtCalls,NativeClearanceCalls,NativePlayerCalls,VisualCalls,MotorCalls,SpawnCalls;
            public long SampleSegmentVisits,TangentSegmentVisits,ProjectSegmentVisits,ClosestPointCalls;
            public int MaximumRoutePoints;
            public double UpdateMs,DriverFixedMs,DecideMs,SampleMs,TangentMs,ProjectMs;
            public double ReservationMs,ActorQueriesMs,RoadAtMs,NativeClearanceMs,NativePlayerMs,VisualMs,MotorMs,SpawnMs;
        }
        internal enum CpuArea { Update,DriverFixed,Decide,Sample,Tangent,Project,Reservation,ActorQueries,RoadAt,NativeClearance,NativePlayer,Visual,Motor,Spawn }
        internal readonly struct CpuSpan : IDisposable
        {
            readonly CpuArea area;readonly long start;
            internal CpuSpan(CpuArea a)
            {
                area=a;start=CpuProfilingEnabled?CpuBegin(a):0;
            }
            public void Dispose()
            {
                if(start==0)return;
                double ms=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;
                switch(area)
                {
                    case CpuArea.Update:cpuFrame.UpdateMs+=ms;cpuFrame.UpdateCalls++;break;
                    case CpuArea.DriverFixed:cpuFrame.DriverFixedMs+=ms;cpuFrame.DriverFixedCalls++;break;
                    case CpuArea.Decide:cpuFrame.DecideMs+=ms;cpuFrame.DecideCalls++;break;
                    case CpuArea.Sample:cpuFrame.SampleMs+=ms;cpuFrame.SampleCalls++;break;
                    case CpuArea.Tangent:cpuFrame.TangentMs+=ms;cpuFrame.TangentCalls++;break;
                    case CpuArea.Project:cpuFrame.ProjectMs+=ms;cpuFrame.ProjectCalls++;break;
                    case CpuArea.Reservation:cpuFrame.ReservationMs+=ms;cpuFrame.ReservationCalls++;break;
                    case CpuArea.ActorQueries:cpuFrame.ActorQueriesMs+=ms;cpuFrame.ActorQueriesCalls++;break;
                    case CpuArea.RoadAt:cpuFrame.RoadAtMs+=ms;cpuFrame.RoadAtCalls++;break;
                    case CpuArea.NativeClearance:cpuFrame.NativeClearanceMs+=ms;cpuFrame.NativeClearanceCalls++;break;
                    case CpuArea.NativePlayer:cpuFrame.NativePlayerMs+=ms;cpuFrame.NativePlayerCalls++;break;
                    case CpuArea.Visual:cpuFrame.VisualMs+=ms;cpuFrame.VisualCalls++;break;
                    case CpuArea.Motor:cpuFrame.MotorMs+=ms;cpuFrame.MotorCalls++;break;
                    case CpuArea.Spawn:cpuFrame.SpawnMs+=ms;cpuFrame.SpawnCalls++;break;
                }
            }
        }
        public static bool CpuProfilingEnabled {get;private set;}
        static CpuFrameSample cpuFrame;
        static float cpuLastFixed=float.NegativeInfinity;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCpuDiagnostics()
        {
            CpuProfilingEnabled=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-map-world-profile-traffic")>=0;
            cpuFrame=default;cpuFrame.Frame=-1;cpuLastFixed=float.NegativeInfinity;
        }
        public static CpuFrameSample CaptureCpuFrame()=>cpuFrame;
        static void CpuEnsureFrame()
        {
            if(cpuFrame.Frame==Time.frameCount)return;
            cpuFrame=default;cpuFrame.Frame=Time.frameCount;cpuLastFixed=float.NegativeInfinity;
        }
        internal static CpuSpan CpuTrace(CpuArea area)=>new CpuSpan(area);
        static long CpuBegin(CpuArea area)
        {
            CpuEnsureFrame();
            if(area==CpuArea.DriverFixed&&cpuLastFixed!=Time.fixedTime)
            {cpuLastFixed=Time.fixedTime;cpuFrame.FixedSteps++;}
            return Stopwatch.GetTimestamp();
        }
        internal static void CpuRouteVisits(CpuArea area,int segments,int points)
        {
            if(!CpuProfilingEnabled)return;CpuEnsureFrame();
            cpuFrame.MaximumRoutePoints=Math.Max(cpuFrame.MaximumRoutePoints,points);
            if(area==CpuArea.Sample)cpuFrame.SampleSegmentVisits+=segments;
            else if(area==CpuArea.Tangent)cpuFrame.TangentSegmentVisits+=segments;
            else if(area==CpuArea.Project)cpuFrame.ProjectSegmentVisits+=segments;
        }
        internal static void CpuClosestPoint()
        {if(CpuProfilingEnabled){CpuEnsureFrame();cpuFrame.ClosestPointCalls++;}}
        internal static void CpuPopulation(int count)
        {if(CpuProfilingEnabled){CpuEnsureFrame();cpuFrame.ActiveVehicles=count;}}
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using NeonDistrict.LivingCity;

public sealed partial class NeonPerformanceQa
{
    [Serializable] sealed class ProjectionBuildRow {public string model;public bool indexed,bufferedChambers;public double totalMs,materialMs;public long managedBytes;}
    [Serializable] sealed class ProjectionBuildRows
    {
        public string method="Actual Windows-player constructor calls in a frozen scene. Original/indexed calls alternate at the same pose; these are constructor wall timings, not gameplay FPS. Native full-frame images and bitwise point verification assess appearance separately.";
        public List<ProjectionBuildRow> rows=new List<ProjectionBuildRow>();
    }
    IEnumerator SurveyTrafficProjection(Site city)
    {
        Require(NeonSaveSystem.IsDiagnosticRun,"Unprotected projection fixture");
        site=city;SetStartPose();
        yield return NeonWorldLoading.Prepare(city.start);
        Require(NeonWorldLoading.Succeeded,"Projection scene preload failed");
        follow.enabled=false;SetStartPose();
        yield return SettleTraffic();
        float oldTime=Time.timeScale;Time.timeScale=0;
        var builds=new ProjectionBuildRows();
        bool chamberSuite=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-traffic-chamber-suite")>=0;
        if(chamberSuite)builds.method="Actual native Windows-player constructor calls, alternating original/reusable polygon buffers. The approved spatial projection index stays enabled in both cases. Constructor wall times and current-thread managed allocations are not gameplay FPS. All clipped polygon vertices are separately compared bit for bit; native photographs compare appearance.";
        Vector3 fixture=new Vector3(3.5f,.85f,120);
        try
        {
            foreach(string id in chamberSuite?CityTrafficVehicleCatalog.Ids:new[]{"traffic_golf_2025","traffic_fox","traffic_bmw_e46"})
            {
                CityVehiclePresentation.SetProjectionModeForDiagnostic(chamberSuite);
                if(chamberSuite)CityVehiclePresentation.SetChamberBuffersForDiagnostic(false);
                var original=new GameObject("Projection reference "+id);original.transform.position=fixture;
                var before=CityVehiclePresentation.Create(original.transform,id,4.5f,1.8f,0);
                Require(before.ModelAvailable,"Reference traffic model unavailable: "+id);
                original.SetActive(false);
                CityVehiclePresentation.SetProjectionModeForDiagnostic(true,!chamberSuite);
                if(chamberSuite)CityVehiclePresentation.SetChamberBuffersForDiagnostic(true,true);
                var candidate=new GameObject("Projection candidate "+id);candidate.transform.position=fixture;
                var after=CityVehiclePresentation.Create(candidate.transform,id,4.5f,1.8f,0);
                Require(after.ModelAvailable,"Candidate traffic model unavailable: "+id);
                candidate.SetActive(false);
                Require(CityVehiclePresentation.ProjectionVerificationMismatches==0,"Indexed lamp points differ from original geometry");
                Require(CityVehiclePresentation.ChamberVerificationMismatches==0,"Reusable chamber buffers changed polygon vertices");
                foreach(bool front in new[]{true,false})
                foreach(bool reverse in new[]{false,true})
                {
                    live.transform.position=fixture+new Vector3(front?2.5f:-2.5f,1.35f,front?5f:-5f);
                    live.transform.LookAt(fixture+Vector3.up*.8f);
                    foreach(bool indexed in new[]{false,true})
                    {
                        original.SetActive(!indexed);candidate.SetActive(indexed);
                        var view=indexed?after:before;
                        view.Apply(0,0,!reverse,0,reverse,0);
                        for(int frame=0;frame<4;frame++)yield return EndFrame;
                        string name=id+"-"+(front?"Front":"Heck")+"-"+(reverse?"Rueckwaerts":"Bremse")+"-"+(indexed?(chamberSuite?"Buffered":"Index"):"Original")+".png";
                        Require(CaptureFramebuffer(name),"Projection image capture failed");
                    }
                }
                original.SetActive(false);candidate.SetActive(false);Destroy(original);Destroy(candidate);
                yield return null;
            }
            Require(chamberSuite?CityVehiclePresentation.ChamberVerifiedPolygons>0&&CityVehiclePresentation.ChamberVerificationMismatches==0:CityVehiclePresentation.ProjectionVerifiedQueries>0&&CityVehiclePresentation.ProjectionVerificationMismatches==0,"No successful bitwise geometry verification");
            foreach(string model in chamberSuite?CityTrafficVehicleCatalog.Ids:new[]{"traffic_golf_2025"})
            for(int repeatIndex=0;repeatIndex<3;repeatIndex++)foreach(bool indexed in new[]{false,true})
            {
                CityVehiclePresentation.SetProjectionModeForDiagnostic(chamberSuite||indexed,false);
                if(chamberSuite)CityVehiclePresentation.SetChamberBuffersForDiagnostic(indexed);
                var root=new GameObject("Golf projection constructor measurement");root.transform.position=fixture;
                long started=System.Diagnostics.Stopwatch.GetTimestamp();
                long bytesBefore=GC.GetAllocatedBytesForCurrentThread();
                var view=CityVehiclePresentation.Create(root.transform,model,4.5f,1.8f,0);
                long managedBytes=GC.GetAllocatedBytesForCurrentThread()-bytesBefore;
                double elapsed=(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;
                Require(view.ModelAvailable,"Benchmark Golf unavailable");
                builds.rows.Add(new ProjectionBuildRow{model=model,indexed=chamberSuite||indexed,bufferedChambers=chamberSuite&&indexed,totalMs=elapsed,materialMs=CityVehiclePresentation.LastMaterialPreparationMs,managedBytes=managedBytes});
                root.SetActive(false);Destroy(root);yield return null;
            }
        }
        finally
        {
            Time.timeScale=oldTime;
            File.WriteAllText(Path.Combine(output,chamberSuite?"Chamber-constructor-comparison.json":"Projection-constructor-comparison.json"),JsonUtility.ToJson(builds,true));
        }
        report.method=builds.method;
    }
}

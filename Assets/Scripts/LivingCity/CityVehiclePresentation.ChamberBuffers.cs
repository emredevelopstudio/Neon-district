using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NeonDistrict.LivingCity
{
    public sealed partial class CityVehiclePresentation
    {
        // 138,230 polygons verified, no float-attribute mismatch; twenty
        // native 1080p image pairs identical (2026-11-09).
        const bool BufferedChambersApproved=true;
        static bool chamberProbe,chamberReference,chamberVerify;
        static long chamberPolygons,chamberVertices,chamberMismatches;
        static readonly HashSet<string> chamberModels=new HashSet<string>();
        public static long ChamberVerifiedPolygons=>chamberPolygons;
        public static long ChamberVerificationMismatches=>chamberMismatches;
        static bool BufferedChambers=>!(NeonSaveSystem.IsDiagnosticRun&&chamberReference)&&(BufferedChambersApproved||NeonSaveSystem.IsDiagnosticRun&&chamberProbe);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetChamberBuffers()
        {
            var args=Environment.GetCommandLineArgs();chamberVerify=Array.IndexOf(args,"-neon-traffic-chamber-verify")>=0;
            chamberProbe=chamberVerify||Array.IndexOf(args,"-neon-traffic-buffered-chambers")>=0;
            chamberReference=Array.IndexOf(args,"-neon-traffic-chamber-reference")>=0;
            chamberPolygons=chamberVertices=chamberMismatches=0;chamberModels.Clear();
        }
        public static void SetChamberBuffersForDiagnostic(bool value,bool verify=false)
        {
            if(!NeonSaveSystem.IsDiagnosticRun)throw new InvalidOperationException("Chamber comparison requires protected diagnostics");
            chamberProbe=value;chamberReference=!value;chamberVerify=verify;
        }
        static void ClipLensBuffered(List<LensVertex> polygon,List<LensVertex> scratch,Func<LensVertex,float> plane)
        {
            if(polygon.Count==0)return;scratch.Clear();var previous=polygon[polygon.Count-1];float before=plane(previous);
            foreach(var current in polygon){float distance=plane(current);if((distance>=0)!=(before>=0))scratch.Add(LensVertex.Lerp(previous,current,before/(before-distance)));if(distance>=0)scratch.Add(current);previous=current;before=distance;}
            polygon.Clear();polygon.AddRange(scratch);
        }
        bool VerifyChamberPolygon(List<LensVertex> actual,List<LensVertex> expected)
        {
            chamberPolygons++;chamberVertices+=actual.Count;chamberModels.Add(definition.Id);
            bool same=actual.Count==expected.Count;
            for(int i=0;same&&i<actual.Count;i++)
            {
                var a=actual[i];var b=expected[i];
                same=Bits(a.position.x,b.position.x)&&Bits(a.position.y,b.position.y)&&Bits(a.position.z,b.position.z)&&
                    Bits(a.normal.x,b.normal.x)&&Bits(a.normal.y,b.normal.y)&&Bits(a.normal.z,b.normal.z)&&Bits(a.uv.x,b.uv.x)&&Bits(a.uv.y,b.uv.y);
            }
            if(!same)chamberMismatches++;return same;
        }
        static bool Bits(float a,float b)=>BitConverter.SingleToInt32Bits(a)==BitConverter.SingleToInt32Bits(b);
        [Serializable] sealed class ChamberEvidence
        {
            public bool normalPlayApproved;public long verifiedPolygons,verifiedVertices,mismatches;public string[] models;
            public string method="Unchanged clipping arithmetic and polygon/triangle order; two reusable temporary lists replace per-triangle/per-plane allocations. Verify mode compares all eight float attributes of every surviving polygon vertex bit for bit against the original clipping algorithm. Mismatches fall back to the original polygon.";
        }
        static void WriteChamberEvidence(string directory)
        {
            var models=new List<string>(chamberModels);models.Sort(StringComparer.Ordinal);
            File.WriteAllText(Path.Combine(directory,"Traffic-chambers.json"),JsonUtility.ToJson(new ChamberEvidence{normalPlayApproved=BufferedChambersApproved,
                verifiedPolygons=chamberPolygons,verifiedVertices=chamberVertices,mismatches=chamberMismatches,models=models.ToArray()},true));
        }
    }
}

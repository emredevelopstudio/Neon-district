using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NeonDistrict.LivingCity
{
    public sealed partial class CityVehiclePresentation
    {
        // Geometry and the original barycentric test are unchanged. Only faces
        // whose conservative XY bounds can contain a point enter that test.
        // Native DX12/1080p: 7,285 bitwise point comparisons, zero mismatches;
        // all 12 full-frame lamp-state pairs identical (2026-11-08).
        const bool ProjectionIndexApprovedForNormalPlay=true;
        const float CoverCellSize=.05f;
        Dictionary<Vector2Int,List<int>> coverCells;
        List<int> broadCoverFaces;
        bool coverIndexReady;
        static bool projectionProbe,projectionVerify,projectionReference;
        static long indexedQueries,possibleTests,actualTests,verifiedQueries,projectionMismatches;
        static readonly HashSet<string> verifiedModels=new HashSet<string>();
        public static long ProjectionVerificationMismatches=>projectionMismatches;
        public static long ProjectionVerifiedQueries=>verifiedQueries;
        public static double LastMaterialPreparationMs=>materialMs;
        public static void SetProjectionModeForDiagnostic(bool indexed,bool verify=false)
        {
            if(!NeonSaveSystem.IsDiagnosticRun)throw new InvalidOperationException("Projection comparison requires protected diagnostics");
            projectionProbe=indexed;projectionReference=!indexed;projectionVerify=verify;
        }
        [Serializable] sealed class ProjectionEvidence
        {
            public bool normalPlayApproved,indexEnabled,verification;
            public long queries,possibleFaceTests,actualFaceTests,verifiedQueries,mismatches;
            public string[] models;
            public string method="Same original face intersection arithmetic and original face order. Spatial bins only omit faces outside conservative XY bounds. Verify mode compares the resulting floating-point coordinates bit for bit with the original exhaustive scan; mismatches return the original result.";
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetProjectionProbe()
        {
            var args=Environment.GetCommandLineArgs();
            projectionVerify=Array.IndexOf(args,"-neon-traffic-projection-verify")>=0;
            projectionProbe=projectionVerify||Array.IndexOf(args,"-neon-traffic-projection-index")>=0;
            projectionReference=Array.IndexOf(args,"-neon-traffic-projection-reference")>=0;
            indexedQueries=possibleTests=actualTests=verifiedQueries=projectionMismatches=0;
            verifiedModels.Clear();
        }
        static bool IndexedProjection=>!(NeonSaveSystem.IsDiagnosticRun&&projectionReference)&&
            (ProjectionIndexApprovedForNormalPlay||NeonSaveSystem.IsDiagnosticRun&&projectionProbe);
        static bool FiniteCover(Vector3 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z);

        void BuildLampCoverIndex()
        {
            coverIndexReady=false;
            if(!IndexedProjection)return;
            if(coverCells==null)coverCells=new Dictionary<Vector2Int,List<int>>(256);else coverCells.Clear();
            if(broadCoverFaces==null)broadCoverFaces=new List<int>();else broadCoverFaces.Clear();
            for(int i=0;i<lampCovers.Count;i++)
            {
                var face=lampCovers[i];var e0=face.b-face.a;var e1=face.c-face.a;
                float determinant=e0.x*e1.y-e1.x*e0.y;
                // The reference always skips these degenerate projections.
                if(Mathf.Abs(determinant)<.0000001f)continue;
                float edgeProduct=(Mathf.Abs(e0.x)+Mathf.Abs(e0.y))*(Mathf.Abs(e1.x)+Mathf.Abs(e1.y));
                if(!FiniteCover(face.a)||!FiniteCover(face.b)||!FiniteCover(face.c)||
                   !float.IsFinite(determinant)||Mathf.Abs(determinant)<edgeProduct*.0001f)
                {broadCoverFaces.Add(i);continue;}
                // The original u/v tests accept a .001 barycentric margin.
                // Enclose its expanded triangle plus a conservative 1mm guard.
                float padX=.0022f*(Mathf.Abs(e0.x)+Mathf.Abs(e1.x))+.001f;
                float padY=.0022f*(Mathf.Abs(e0.y)+Mathf.Abs(e1.y))+.001f;
                int x0=Mathf.FloorToInt((Mathf.Min(face.a.x,Mathf.Min(face.b.x,face.c.x))-padX)/CoverCellSize);
                int x1=Mathf.FloorToInt((Mathf.Max(face.a.x,Mathf.Max(face.b.x,face.c.x))+padX)/CoverCellSize);
                int y0=Mathf.FloorToInt((Mathf.Min(face.a.y,Mathf.Min(face.b.y,face.c.y))-padY)/CoverCellSize);
                int y1=Mathf.FloorToInt((Mathf.Max(face.a.y,Mathf.Max(face.b.y,face.c.y))+padY)/CoverCellSize);
                long width=(long)x1-x0+1,height=(long)y1-y0+1;
                if(width<=0||height<=0||width>256||height>256||width*height>256||x1==int.MaxValue||y1==int.MaxValue)
                {broadCoverFaces.Add(i);continue;}
                for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
                {
                    var key=new Vector2Int(x,y);
                    if(!coverCells.TryGetValue(key,out var list)){list=new List<int>(8);coverCells.Add(key,list);}
                    list.Add(i);
                }
            }
            coverIndexReady=true;
        }
        Vector3 VisibleLampPoint(Vector3 p)
        {
            if(!IndexedProjection||!coverIndexReady||!FiniteCover(p))return ProjectLampPointReference(p);
            coverCells.TryGetValue(new Vector2Int(Mathf.FloorToInt(p.x/CoverCellSize),Mathf.FloorToInt(p.y/CoverCellSize)),out var local);
            int near=0,broad=0,count=local!=null?local.Count:0;
            float outer=p.z;bool front=p.z>0;
            // Both lists are in source order; merge rather than reorder faces.
            while(near<count||broad<broadCoverFaces.Count)
            {
                int index=broad>=broadCoverFaces.Count||near<count&&local[near]<broadCoverFaces[broad]?local[near++]:broadCoverFaces[broad++];
                var face=lampCovers[index];
                var v0=face.b-face.a;var v1=face.c-face.a;var v2=p-face.a;
                float determinant=v0.x*v1.y-v1.x*v0.y;if(Mathf.Abs(determinant)<.0000001f)continue;
                float u=(v2.x*v1.y-v1.x*v2.y)/determinant,v=(v0.x*v2.y-v2.x*v0.y)/determinant;
                if(u<-.001f||v<-.001f||u+v>1.001f)continue;
                float z=face.a.z+u*v0.z+v*v1.z;
                if(Mathf.Abs(z-p.z)>.25f)continue;
                outer=front?Mathf.Max(outer,z):Mathf.Min(outer,z);
            }
            var result=p;result.z=outer+(front?.003f:-.003f);
            if(profileConstruction||projectionVerify)
            {indexedQueries++;possibleTests+=lampCovers.Count;actualTests+=count+broadCoverFaces.Count;}
            if(projectionVerify)
            {
                var original=ProjectLampPointReference(p);verifiedQueries++;verifiedModels.Add(definition.Id);
                if(BitConverter.SingleToInt32Bits(result.z)!=BitConverter.SingleToInt32Bits(original.z))
                {projectionMismatches++;return original;}
            }
            return result;
        }
        static void WriteProjectionEvidence(string directory)
        {
            if(!profileConstruction&&!projectionVerify)return;
            var models=new List<string>(verifiedModels);models.Sort(StringComparer.Ordinal);
            var data=new ProjectionEvidence{normalPlayApproved=ProjectionIndexApprovedForNormalPlay,indexEnabled=IndexedProjection,
                verification=verifiedQueries>0,queries=indexedQueries,possibleFaceTests=possibleTests,actualFaceTests=actualTests,
                verifiedQueries=verifiedQueries,mismatches=projectionMismatches,models=models.ToArray()};
            File.WriteAllText(Path.Combine(directory,"Traffic-projection.json"),JsonUtility.ToJson(data,true));
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public static partial class NeonExactRoadWorld
{
    sealed partial class Source
    {
        const string AsphaltPreparation="Exact source asphalt partitions";
        const string SidewalkPreparation="Exact source sidewalk partitions";
        const string MarkingPreparation="Exact source marking partitions";
        static bool PreparationBudgetReached(long start,double budgetMilliseconds)
            =>(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency>=budgetMilliseconds;

        // RefreshAccessCuts clears/replaces these polygon references. Comparing
        // their identities as well as the public tuple detects an explicit
        // refresh and A->B->A changes between yields, without changing the old
        // synchronous source or adding a generation counter to its core file.
        bool PreparationGenerationChanged(int revision,bool enabled,bool mode,List<List<P>> cuts)
        {
            EnsureAccessCuts();
            if(!canonical)return false;
            if(mouthRevision!=revision||mouthEnabled!=enabled||mouthMode!=mode||AccessCuts.Count!=cuts.Count)return true;
            for(int i=0;i<cuts.Count;i++)if(!ReferenceEquals(cuts[i],AccessCuts[i]))return true;
            return false;
        }

        // Same polygon arithmetic, source order and per-face/dash subtraction as
        // Chunk(x,z,true). Only complete transactions enter the shared cache.
        // A face/dash and final list publication are indivisible soft-budget
        // operations; the immutable source-index constructor remains separate.
        public IEnumerator ChunkStreamed(int x,int z,double budgetMilliseconds,Action<ChunkPolygons> completed)
        {
            if(!(budgetMilliseconds>0)||double.IsInfinity(budgetMilliseconds))throw new ArgumentOutOfRangeException(nameof(budgetMilliseconds));
            if(completed==null)throw new ArgumentNullException(nameof(completed));
            var key=new Vector2Int(x,z);var bounds=new Rect(-5000f+x*1000f,-5000f+z*1000f,1000,1000);
            while(true)
            {
                EnsureAccessCuts();
                if(chunks.TryGetValue(key,out var existing)&&existing.Finished){completed(existing);yield break;}
                int revision=mouthRevision;bool enabled=mouthEnabled,mode=mouthMode;
                var cuts=new List<List<P>>(AccessCuts);var staged=new ChunkPolygons();bool retry=false;
                long started=System.Diagnostics.Stopwatch.GetTimestamp();
                if(existing!=null)
                {
                    // Access refresh never mutates basic asphalt/island lists
                    // or their polygons. Do not copy or re-simplify points.
                    staged.Asphalt.AddRange(existing.Asphalt);staged.Islands.AddRange(existing.Islands);
                }
                else
                {
                    foreach(var face in Asphalt.Query(bounds))
                    {
                        var p=ClipRect(face.Polygon,bounds);
                        if(p.Count>=3)
                        {
                            var parts=new List<List<P>>{p};
                            foreach(var other in Asphalt.Query(Bounds(p)))
                            {if(other.Index>=face.Index)break;parts=Difference(parts,other.Polygon);if(parts.Count==0)break;}
                            staged.Asphalt.AddRange(RemoveIslands(parts));
                        }
                        if(PreparationBudgetReached(started,budgetMilliseconds))
                        {
                            yield return AsphaltPreparation;
                            if(PreparationGenerationChanged(revision,enabled,mode,cuts)){retry=true;break;}
                            started=System.Diagnostics.Stopwatch.GetTimestamp();
                        }
                    }
                    if(retry)continue;
                    foreach(var h in holes)
                    {
                        var p=ClipRect(h,bounds);if(p.Count>=3)staged.Islands.Add(p);
                        if(PreparationBudgetReached(started,budgetMilliseconds))
                        {
                            yield return AsphaltPreparation;
                            if(PreparationGenerationChanged(revision,enabled,mode,cuts)){retry=true;break;}
                            started=System.Diagnostics.Stopwatch.GetTimestamp();
                        }
                    }
                    if(retry)continue;
                }
                yield return AsphaltPreparation;
                if(PreparationGenerationChanged(revision,enabled,mode,cuts))continue;
                started=System.Diagnostics.Stopwatch.GetTimestamp();
                foreach(var face in Paving.Query(bounds))
                {
                    var p=ClipRect(face.Polygon,bounds);
                    if(p.Count>=3)
                    {
                        var parts=new List<List<P>>{p};
                        foreach(var a in Asphalt.Query(Bounds(p))){parts=Difference(parts,a.Polygon);if(parts.Count==0)break;}
                        foreach(var previous in Paving.Query(Bounds(p)))
                        {if(previous.Index>=face.Index||parts.Count==0)break;parts=Difference(parts,previous.Polygon);}
                        staged.Paving.AddRange(RemoveAccess(RemoveIslands(parts)));
                    }
                    if(PreparationBudgetReached(started,budgetMilliseconds))
                    {
                        yield return SidewalkPreparation;
                        if(PreparationGenerationChanged(revision,enabled,mode,cuts)){retry=true;break;}
                        started=System.Diagnostics.Stopwatch.GetTimestamp();
                    }
                }
                if(retry)continue;
                yield return SidewalkPreparation;
                if(PreparationGenerationChanged(revision,enabled,mode,cuts))continue;
                started=System.Diagnostics.Stopwatch.GetTimestamp();
                foreach(var run in runs)
                {
                    if(!(run.Piece.Width<8||!Overlaps(run.Bounds,bounds)))
                    {
                        var road=run.Piece;int i=run.Segment;
                        for(double dash=Math.Floor(run.Station/8)*8;dash<run.Station+run.Length;dash+=8)
                        {
                            double from=Math.Max(run.Station,dash),to=Math.Min(run.Station+run.Length,dash+3);
                            if(!(to<=from))
                            {
                                float t0=(float)((from-run.Station)/run.Length),t1=(float)((to-run.Station)/run.Length);
                                var a=Vector2.LerpUnclamped(road.Points[i],road.Points[i+1],t0);var b=Vector2.LerpUnclamped(road.Points[i],road.Points[i+1],t1);
                                var na=Vector2.LerpUnclamped(road.Normals[i],road.Normals[i+1],t0)*.055f;var nb=Vector2.LerpUnclamped(road.Normals[i],road.Normals[i+1],t1)*.055f;
                                var p=ClipRect(Quad(a+na,b+nb,b-nb,a-na),bounds);
                                if(p.Count>=3)
                                {
                                    var parts=new List<List<P>>{p};
                                    foreach(var other in Asphalt.Query(Bounds(p)))
                                    {if(other.Owner==run.Owner)continue;parts=Difference(parts,other.Polygon);if(parts.Count==0)break;}
                                    staged.Paint.AddRange(RemoveAccess(RemoveIslands(parts)));
                                }
                            }
                            if(PreparationBudgetReached(started,budgetMilliseconds))
                            {
                                yield return MarkingPreparation;
                                if(PreparationGenerationChanged(revision,enabled,mode,cuts)){retry=true;break;}
                                started=System.Diagnostics.Stopwatch.GetTimestamp();
                            }
                        }
                        if(retry)break;
                    }
                    if(PreparationBudgetReached(started,budgetMilliseconds))
                    {
                        yield return MarkingPreparation;
                        if(PreparationGenerationChanged(revision,enabled,mode,cuts)){retry=true;break;}
                        started=System.Diagnostics.Stopwatch.GetTimestamp();
                    }
                }
                if(retry)continue;
                yield return MarkingPreparation;
                if(PreparationGenerationChanged(revision,enabled,mode,cuts))continue;

                // No yield or user callback within publication. Preserve an
                // existing basic chunk's identity for readers holding it.
                // A synchronous finishing reader of this generation wins.
                if(chunks.TryGetValue(key,out var current))
                {
                    if(!current.Finished)
                    {
                        current.Paving.Clear();current.Paving.AddRange(staged.Paving);
                        current.Paint.Clear();current.Paint.AddRange(staged.Paint);
                        current.Finished=true;
                    }
                    completed(current);yield break;
                }
                staged.Finished=true;chunks.Add(key,staged);completed(staged);yield break;
            }
        }
    }
}

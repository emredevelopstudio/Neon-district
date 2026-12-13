using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

internal sealed partial class NeonDistrictSurroundings
{
    struct Mark
    {
        public int tile;
        public Vector3 p, size;
        public Quaternion rotation;
    }
    readonly Dictionary<Vector2Int,List<Mark>> markBins=new();
    readonly List<DecalProjector> marks=new();
    readonly List<Mark> candidates=new(160);
    Material weathering;
    ReflectionProbe districtProbe;
    sealed class DistrictCapture
    {
        public ReflectionProbe probe;
        public Vector2Int block;
        public bool night,ready;
        public int level,lastSeen;
    }
    readonly List<DistrictCapture> districtCaptures=new(4);
    DistrictCapture currentCapture;
    int captureId=-1;

    void IndexWall(NeonMapUrbanLayout.Building b)
    {
        var shape=NeonMapBuildingPhysicalEnvelope.For(b);
        for(int side=-1;side<=1;side+=2)
        {
            // Hit the solid return near a corner, keeping the entrance clear.
            Vector2 normal=shape.Front;
            Vector2 point=shape.Center+normal*(shape.Size.y*.5f)+shape.Right*(shape.Size.x*.34f*side);
            var p=new Vector3(point.x,.75f,point.y);
            Bin(markBins,point,new Mark{tile=4,p=p,size=new Vector3(Mathf.Clamp(shape.Size.x*.18f,1.15f,4.8f),1.42f,1.05f),
                rotation=Quaternion.LookRotation(new Vector3(-normal.x,0,-normal.y),Vector3.up)});
        }
    }
    void IndexVerges()
    {
        weathering=Resources.Load<Material>("NeonDistrictAtmosphere/StreetWeathering");
        foreach(var s in NeonExactRoadLayout.Shared.Segments)
        {
            Vector2 delta=s.B-s.A;
            float length=delta.magnitude;
            if(length<.1f)continue;
            Vector2 tangent=delta/length,normal=new Vector2(-tangent.y,tangent.x);
            float angle=Mathf.Atan2(tangent.x,tangent.y)*Mathf.Rad2Deg;
            // Use line station so splitting the baked centre line adds no duplicate marks.
            int first=Mathf.CeilToInt((float)s.StationStart/9.7f);
            for(int j=first;j*9.7<s.StationEnd;j++){
                float t=(float)((j*9.7-s.StationStart)/(s.StationEnd-s.StationStart));
                Vector2 centre=Vector2.Lerp(s.A,s.B,t);
                int style=(j+s.Line.SourcePlanIndex)&7;
                float sign=(style&1)==0?1:-1;
                bool shoulder=s.SidewalkWidth<.75f;
                float offset=shoulder?s.HalfCorridorWidth+1.65f:s.Width*.5f+s.SidewalkWidth*.52f;
                Vector2 p=centre+normal*sign*offset;
                int tile=shoulder ? (style%3==0?5:3) : style==0?0:style==5?6:style%3==0?2:1;
                float width=tile==0?.74f:tile==6?.64f:shoulder?1.55f:Mathf.Min(s.SidewalkWidth*.73f,1.15f);
                float height=tile==0?.74f:tile==6?.95f:shoulder?3.9f:2.25f;
                var point=new Vector3(p.x,shoulder?.035f:.13f,p.y);
                Bin(markBins,p,new Mark{tile=tile,p=point,size=new Vector3(width,height,shoulder?.65f:.55f),
                    rotation=Quaternion.Euler(90,angle+(tile==0?j%31:0),0)});
            }
        }
    }
    float Distance(Mark mark)=> (new Vector2(mark.p.x,mark.p.z)-eye).sqrMagnitude;
    int CompareMarks(Mark a,Mark b)=>Distance(a).CompareTo(Distance(b));
    void RefreshMarks(int level)
    {
        if(!weathering)return;
        var cell=Cell(eye);candidates.Clear();
        float range=level>=5?80:43;
        for(int j=-1;j<=1;j++)for(int i=-1;i<=1;i++)
            if(markBins.TryGetValue(cell+new Vector2Int(i,j),out var bin))
                foreach(var mark in bin)if(Distance(mark)<range*range && stream.IsChunkLoaded(NeonWorldStreamer.Cell(mark.p)))candidates.Add(mark);
        candidates.Sort(CompareMarks);
        int used=Mathf.Min(level>=5?80:26,candidates.Count);
        while(marks.Count<used){
            var go=new GameObject("Surface weathering");go.SetActive(false);go.transform.SetParent(transform,false);
            var projector=go.AddComponent<DecalProjector>();projector.material=weathering;
            projector.pivot=Vector3.zero;projector.uvScale=new Vector2(.25f,.5f);projector.fadeScale=.80f;
            projector.startAngleFade=60;projector.endAngleFade=83;
            marks.Add(projector);go.SetActive(true);
        }
        for(int i=0;i<marks.Count;i++){
            var projector=marks[i];
            if(i>=used){projector.enabled=false;continue;}
            var m=candidates[i];
            m.p.y+=NeonExactMapTerrain.SurfaceHeight(m.p.x,m.p.z);
            projector.transform.SetPositionAndRotation(m.p,m.rotation);projector.size=m.size;
            projector.uvBias=new Vector2((m.tile%4)*.25f,m.tile<4?.5f:0f);
            projector.drawDistance=range;projector.fadeFactor=m.tile==4?.62f:1f;projector.enabled=true;
        }
    }
    void UpdateDistrictProbe(int level)
    {
        // Time-sliced, box-projected capture of actual opaque surroundings. Keep
        // a stable capture until the player leaves the district or lighting changes.
        if(NeonWorldLoading.IsLoading)return;
        if(captureId>=0)
        {
            if(!districtProbe.IsFinishedRendering(captureId))return;
            currentCapture.ready=true;
            captureId=-1;
        }
        bool night=NeonCityLighting.NightActive;
        var key=Vector2Int.FloorToInt((eye+Vector2.one*48)/96);
        DistrictCapture next=null,oldest=null;
        foreach(var slot in districtCaptures)
        {
            if(slot.block==key)next=slot;
            if(oldest==null || slot.lastSeen<oldest.lastSeen)oldest=slot;
            // A daylight cube can never illuminate a neighbouring night block.
            if(slot.night!=night || slot.level!=level)slot.probe.enabled=false;
        }
        if(next==null)
        {
            int capacity=level>=5?4:2;
            if(districtCaptures.Count>=capacity)next=oldest;
            else{
                var owner=new GameObject("District sky and ground bounce");owner.transform.SetParent(transform,false);
                next=new DistrictCapture{probe=owner.AddComponent<ReflectionProbe>()};districtCaptures.Add(next);
                var p=next.probe;
                p.mode=ReflectionProbeMode.Realtime;p.refreshMode=ReflectionProbeRefreshMode.ViaScripting;
                p.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces;p.hdr=true;p.boxProjection=true;
                p.size=new Vector3(138,34,138);p.center=Vector3.up*8;p.blendDistance=12f;p.importance=0;p.intensity=.76f;
                p.clearFlags=ReflectionProbeClearFlags.Skybox;p.nearClipPlane=.45f;p.farClipPlane=104;p.shadowDistance=28;
            }
            next.block=key;next.ready=false;
        }
        next.lastSeen=Time.frameCount;districtProbe=next.probe;currentCapture=next;
        districtProbe.enabled=true;
        if(next.ready && next.night==night && next.level==level)return;
        // The anchor belongs to the block, so revisiting from another street
        // retrieves the same view without a second six-face capture.
        var centre=(Vector2)key*96;
        var foot=NeonExactRoadLayout.Shared.Nearest(centre);
        if(foot.Segment==null)return;
        var site=foot.Position3D;
        if((foot.PositionXZ-centre).sqrMagnitude>35*35)site=Ground(centre);
        districtProbe.transform.position=site+Vector3.up*3.5f;
        districtProbe.resolution=level>=5?256:night?64:128;
        districtProbe.intensity=night?.76f:1.62f;
        districtProbe.cullingMask=view.cullingMask & ~(1<<2) & ~(1<<5);
        next.night=night;next.level=level;next.ready=false;
        captureId=districtProbe.RenderProbe();
    }
}

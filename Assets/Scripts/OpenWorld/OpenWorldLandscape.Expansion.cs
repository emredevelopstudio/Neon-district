using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public static partial class OpenWorldLandscape
{
    // Generated meshes, colliders and instanced vegetation remain owned by the
    // existing streaming chunk. No scene assets or original layouts are moved.
    public static IEnumerator BuildExpansion(Transform parent,int x,int z)
    {
        // Map-derived buildings/private courts are built by the fresh urban
        // stage. Do not overlay the inherited infill streets or old plots.
        if(NeonMapRebuildMode.Enabled)yield break;
        if(!NeonWorldExpansionPlan.Enabled)yield break;
        var cell=NeonWorldExpansionPlan.ForCell(x,z);
        if(NeonExactRoadWorld.Enabled)
        {
            var exact=NeonExactRoadWorld.Build(parent,x,z);
            while(exact.MoveNext())yield return exact.Current;
            (exact as System.IDisposable)?.Dispose();
        }
        foreach(var road in cell.roads){if(NeonExactRoadWorld.Enabled&&road.masterPlan)continue;ExpansionRoad(parent,road);yield return "Connected infill road";}
        foreach(var plot in cell.plots){ExpansionPlot(parent,plot);yield return "Detailed infill parcel";}
        foreach(var road in cell.roads)
            if(!NeonExactRoadWorld.Enabled||!road.masterPlan)
            if(NeonWorldExpansionPlan.DistrictExtensionEnabled||road.masterPlan)
            {ExpansionStreetLife(parent,cell,road);yield return "District street furniture and planting";}
    }
    static MeshRenderer ExpansionMesh(Transform owner,RegionalBatch batch,string name,Material material,bool collision,bool shadows=true,bool glazing=false,NeonWorldExpansionPlan.Road cleanRoad=null)
    {
        var mesh=batch.Build(name,glazing,owner.position);if(mesh==null)return null;
        if(cleanRoad!=null)CleanExpansionAsphaltSlivers(mesh,owner.position,CreateExpansionJunctionWarp(cleanRoad));
        var go=new GameObject(name);go.transform.SetParent(owner,false);
        go.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
        renderer.shadowCastingMode=shadows?ShadowCastingMode.On:ShadowCastingMode.Off;
        if(collision){go.AddComponent<MeshCollider>().sharedMesh=mesh;var tag=go.AddComponent<NeonExpansionSurface>();tag.PublicRoad=name=="Infill asphalt";tag.AccessibleDriveway=name=="Infill driveway";}
        go.AddComponent<OpenWorldGeneratedMesh>().mesh=mesh;return renderer;
    }
    static void ExpansionRoad(Transform parent,NeonWorldExpansionPlan.Road road)
    {
        var root=new GameObject("Infill road "+road.id);root.transform.SetParent(parent,false);root.transform.position=road.points[0];
        var asphalt=new RegionalBatch();var paving=new RegionalBatch();var edges=new RegionalBatch();var paint=new RegionalBatch();var bank=new RegionalBatch();var rails=new RegionalBatch();
        var junctionWarp=CreateExpansionJunctionWarp(road);
        float run=0;
        for(int i=1;i<road.points.Length;i++)
        {
            Vector3 a=road.points[i-1],b=road.points[i];
            Vector3 rightA=ExpansionRight(road.points,i-1),rightB=ExpansionRight(road.points,i);
            float half=road.width*.5f;
            Vector3 origin=root.transform.position;
            void Strip(RegionalBatch batch,float lo,float hi,float lift)
            {
                Vector3 d=Vector3.up*lift;
                Vector3 p=a+rightA*lo+d,q=b+rightB*lo+d,r=b+rightB*hi+d,s=a+rightA*hi+d;
                if(road.masterPlan)
                {
                    // Junction mouths: keep only the part outside the joined road.
                    ExpansionJunctionStrip(batch,p,q,r,s,road,junctionWarp,origin,lift,i);
                    return;
                }
                if(!road.alley&&ReferenceEquals(batch,asphalt))
                {
                    // Clip the actual ribbon, not just its centreline. A
                    // centreline cut leaves triangular slivers beside curved
                    // ports, even when both nominal road ends touch.
                    bool vertical=Mathf.Abs(road.points[0].x-road.points[road.points.Length-1].x)<.01f;
                    float axis=vertical?road.points[0].x:road.points[0].z;
                    var middle=road.points[road.points.Length/2];
                    float side=Mathf.Sign((vertical?middle.x:middle.z)-axis);
                    float Distance(Vector3 v)=>((vertical?v.x:v.z)-axis)*side-7;
                    if(Distance(p)<0||Distance(q)<0||Distance(r)<0||Distance(s)<0)
                    {
                        var input=new[]{p,q,r,s};var clipped=new List<Vector3>(5);
                        Vector3 previous=input[3];float previousDistance=Distance(previous);
                        foreach(var current in input)
                        {
                            float currentDistance=Distance(current);
                            if((currentDistance>=0)!=(previousDistance>=0))
                                clipped.Add(Vector3.Lerp(previous,current,previousDistance/(previousDistance-currentDistance)));
                            if(currentDistance>=0)clipped.Add(current);
                            previous=current;previousDistance=currentDistance;
                        }
                        for(int k=1;k+1<clipped.Count;k++)batch.Triangle(clipped[0]-origin,clipped[k]-origin,clipped[k+1]-origin);
                        return;
                    }
                }
                batch.Quad(p-origin,q-origin,r-origin,s-origin);
            }
            Strip(asphalt,-half,half,road.alley?.004f:0);
            bool port=(road.portStart&&Vector3.Distance(a,road.points[0])<14)||(road.portEnd&&Vector3.Distance(b,road.points[road.points.Length-1])<14)||
                NeonWorldExpansionPlan.IsPlanJunction((a+b)*.5f,10f+Vector3.Distance(a,b)*.5f);
            bool driveway=false;
            foreach(var plot in NeonWorldExpansionPlan.ForCell(road.cellX,road.cellZ).plots)
            {Vector3 delta=b-a;float t=Mathf.Clamp01(Vector3.Dot(plot.entry-a,delta)/Mathf.Max(.001f,delta.sqrMagnitude));if((Vector3.Lerp(a,b,t)-plot.entry).sqrMagnitude<36)driveway=true;}
            if(!port&&!driveway)
            {
                float sidewalk=road.alley?.9f:road.width>=10?1.7f:1.4f;
                Strip(paving,-half-sidewalk,-half,.10f);Strip(paving,half,half+sidewalk,.10f);
                Strip(edges,-half-.15f,-half,.115f);Strip(edges,half,half+.15f,.115f);
                for(int side=-1;side<=1;side+=2)
                {
                    var aTop=a+rightA*(half+sidewalk)*side+Vector3.up*.10f;
                    var bTop=b+rightB*(half+sidewalk)*side+Vector3.up*.10f;
                    aTop=junctionWarp.Warp(aTop,.10f);bTop=junctionWarp.Warp(bTop,.10f);
                    var aGround=aTop;var bGround=bTop;
                    aGround.y=BaseGroundSurfaceHeight(aGround.x,aGround.z)-.05f;bGround.y=BaseGroundSurfaceHeight(bGround.x,bGround.z)-.05f;
                    if(side>0)bank.Quad(aTop-origin,bTop-origin,bGround-origin,aGround-origin);
                    else bank.Quad(bTop-origin,aTop-origin,aGround-origin,bGround-origin);
                    // Master-plan roads on an embankment get a steel guardrail.
                    if(road.masterPlan&&Mathf.Min(aTop.y-aGround.y,bTop.y-bGround.y)>.9f)
                    {
                        Vector3 ra=aTop-rightA*side*.25f,rb=bTop-rightB*side*.25f;
                        Vector3 lo=Vector3.up*.55f,hi=Vector3.up*.85f;
                        rails.Quad(ra+lo-origin,rb+lo-origin,rb+hi-origin,ra+hi-origin);
                        rails.Quad(ra+hi-origin,rb+hi-origin,rb+lo-origin,ra+lo-origin);
                        rails.Quad(ra+hi-origin,ra+hi-rightA*side*.06f-origin,rb+hi-rightB*side*.06f-origin,rb+hi-origin);
                        if((i&1)==0)rails.Box(ra+Vector3.up*.42f+rightA*side*.05f-origin,new Vector3(.12f,.84f,.12f));
                    }
                }
            }
            float length=Vector3.Distance(a,b);
            if(!road.alley&&!port&&road.width>=8)
            {
                // Exact metre-based 3 m dashes / 5 m gaps, independent of
                // tessellation and the number of terrain-profile samples.
                float first=Mathf.Floor(run/8f)*8f;
                for(float dash=first;dash<run+length;dash+=8f)
                {
                    float from=Mathf.Max(run,dash),to=Mathf.Min(run+length,dash+3f);
                    if(to<=from)continue;
                    Vector3 sa=Vector3.Lerp(a,b,(from-run)/Mathf.Max(.001f,length)),sb=Vector3.Lerp(a,b,(to-run)/Mathf.Max(.001f,length));
                    Vector3 ra=Vector3.Lerp(rightA,rightB,(from-run)/Mathf.Max(.001f,length)),rb=Vector3.Lerp(rightA,rightB,(to-run)/Mathf.Max(.001f,length));
                    var poly=new List<Vector3>{sa-ra*.055f+Vector3.up*.008f,sb-rb*.055f+Vector3.up*.008f,sb+rb*.055f+Vector3.up*.008f,sa+ra*.055f+Vector3.up*.008f};
                    ExpansionJunctionStrip(paint,poly[0],poly[1],poly[2],poly[3],road,junctionWarp,origin,.008f,i);
                }
                var character=NeonWorldExpansionPlan.ForCell(road.cellX,road.cellZ).character;
                if(road.masterPlan&&road.width>=9&&character!=NeonWorldExpansionPlan.Character.Urban&&character!=NeonWorldExpansionPlan.Character.Residential)
                {Strip(paint,-half+.22f,-half+.34f,.008f);Strip(paint,half-.34f,half-.22f,.008f);}
            }
            run+=length;
        }
        ExpansionMesh(root.transform,asphalt,"Infill asphalt",NeonRoadSurface.Shared,true,false,cleanRoad:road.masterPlan?road:null);
        ExpansionMesh(root.transform,paving,"Infill footways",NeonLandscapeSurface.Paving,true,false);
        ExpansionMesh(root.transform,edges,"Infill kerbs",NeonCity50Materials.Get("Granite"),false,false);
        ExpansionMesh(root.transform,bank,"Infill retaining edges",NeonCity50Materials.Get("StoneCool"),true,false);
        ExpansionMesh(root.transform,paint,"Infill road markings",NeonRoadSurface.WhitePaint,false,false);
        ExpansionMesh(root.transform,rails,"Infill guardrails",NeonCity50Materials.Get("MetalDark"),true,false);
    }
    // Sutherland-Hodgman against one half-plane: keep n.xz . p >= offset.
    static List<Vector3> ClipPlan(List<Vector3> input,Vector4 plane)
    {
        var output=new List<Vector3>(input.Count+1);if(input.Count==0)return output;
        float D(Vector3 v)=>plane.x*v.x+plane.y*v.z-plane.z;
        Vector3 previous=input[input.Count-1];float pd=D(previous);
        foreach(var current in input)
        {
            float cd=D(current);
            if((cd>=0)!=(pd>=0))output.Add(Vector3.Lerp(previous,current,pd/(pd-cd)));
            if(cd>=0)output.Add(current);
            previous=current;pd=cd;
        }
        return output;
    }
    static Vector3 ExpansionRight(Vector3[] p,int i)
    {var d=p[Mathf.Min(p.Length-1,i+1)]-p[Mathf.Max(0,i-1)];return new Vector3(d.z,0,-d.x).normalized;}
    static void ExpansionPlot(Transform parent,NeonWorldExpansionPlan.Plot plot)
    {
        var root=new GameObject("Infill parcel "+plot.id);root.transform.SetParent(parent,false);root.transform.position=plot.center;
        // Mesh coordinates are local translations; yaw is baked into geometry,
        // so photographic window coordinates retain the true world origin.
        Quaternion yaw=Quaternion.Euler(0,plot.yaw,0);
        Vector3 P(float x,float y,float z)=>yaw*new Vector3(x,y,z);
        var wall=new RegionalBatch();var roof=new RegionalBatch();var frames=new RegionalBatch();var glass=new RegionalBatch();
        var details=new RegionalBatch();var paving=new RegionalBatch();var tarmac=new RegionalBatch();var soil=new RegionalBatch();var parkingPaint=new RegionalBatch();var emitters=new RegionalBatch();var foundation=new RegionalBatch();var garageDoor=new RegionalBatch();
        float w=plot.width,d=plot.depth,h=plot.height;
        bool industry=plot.character==NeonWorldExpansionPlan.Character.Industrial;
        bool pitched=!industry&&plot.character!=NeonWorldExpansionPlan.Character.Urban;
        if(plot.districtExtension&&(plot.character==NeonWorldExpansionPlan.Character.Coastal||
            plot.character==NeonWorldExpansionPlan.Character.Residential&&plot.style>=3))pitched=false;
        // Closed opaque envelope and a foundation extending to every terrain
        // corner. A single box retains simple reliable vehicle collision.
        float minGround=plot.center.y;
        for(int i=0;i<4;i++){var q=plot.center+P((i&1)==0?-w*.5f:w*.5f,0,(i&2)==0?-d*.5f:d*.5f);minGround=Mathf.Min(minGround,BaseGroundSurfaceHeight(q.x,q.z)-.12f);}
        float bottom=minGround-plot.center.y;
        void Box(RegionalBatch batch,float x,float y,float z,float sx,float sy,float sz)
        {
            // All lot yaws may follow curved streets. Rotate the entire box's
            // corners rather than rotating only its axis-aligned bounds.
            Vector3 a=P(x-sx/2,y-sy/2,z-sz/2),b=P(x-sx/2,y-sy/2,z+sz/2),c=P(x+sx/2,y-sy/2,z+sz/2),e=P(x+sx/2,y-sy/2,z-sz/2);
            Vector3 up=Vector3.up*sy;
            batch.Quad(e,c,b,a);batch.Quad(b+up,c+up,e+up,a+up);
            batch.Quad(a+up,e+up,e,a);batch.Quad(e+up,c+up,c,e);batch.Quad(c+up,b+up,b,c);batch.Quad(b+up,a+up,a,b);
        }
        Box(wall,0,(h+bottom)*.5f,0,w,h-bottom,d);
        // Rotate collider on a child, preserving the world-space mesh origin.
        var body=new GameObject("Infill building collision");body.transform.SetParent(root.transform,false);body.transform.localRotation=yaw;
        var collider=body.AddComponent<BoxCollider>();collider.center=new Vector3(0,(h+bottom)*.5f,0);collider.size=new Vector3(w,h-bottom,d);
        Box(roof,0,h+.10f,0,w+.38f,.22f,d+.38f);
        float rise=pitched?Mathf.Min(2.8f,w*.19f):.22f;
        if(pitched)
        {
            roof.Quad(P(-w*.5f-.35f,h,d*.5f+.35f),P(0,h+rise,d*.5f+.35f),P(0,h+rise,-d*.5f-.35f),P(-w*.5f-.35f,h,-d*.5f-.35f));
            roof.Quad(P(0,h+rise,d*.5f+.35f),P(w*.5f+.35f,h,d*.5f+.35f),P(w*.5f+.35f,h,-d*.5f-.35f),P(0,h+rise,-d*.5f-.35f));
            wall.Triangle(P(-w*.5f,h,d*.5f),P(w*.5f,h,d*.5f),P(0,h+rise,d*.5f));
            wall.Triangle(P(w*.5f,h,-d*.5f),P(-w*.5f,h,-d*.5f),P(0,h+rise,-d*.5f));
            Box(details,-w*.5f-.25f,h-.08f,0,.13f,.16f,d+.8f);Box(details,w*.5f+.25f,h-.08f,0,.13f,.16f,d+.8f);
        }
        else
        {
            foreach(float side in new[]{-1f,1f}){Box(frames,0,h+.34f,side*d*.5f,w+.2f,.42f,.20f);Box(frames,side*w*.5f,h+.34f,0,.20f,.42f,d);}
            Box(details,w*.25f,h+.48f,-d*.2f,1.7f,.75f,1.25f);
        }
        int floors=Mathf.Max(1,Mathf.FloorToInt(h/3));
        for(int face=0;face<4;face++)
        {
            bool sideways=face>=2;float span=sideways?d:w;float sign=(face&1)==0?1:-1;
            int columns=Mathf.Max(2,Mathf.FloorToInt(span/(industry?4.8f:3.3f)));
            for(int floor=0;floor<floors;floor++)for(int col=0;col<columns;col++)
            {
                float across=(col+.5f)*span/columns-span*.5f,y=1.9f+floor*3;
                if(face==0&&floor==0&&Mathf.Abs(across)<(industry?3.5f:2))continue;
                float ww=industry?2.3f:1.35f,hh=industry?1.05f:1.5f;
                float px=sideways?sign*(w*.5f+.035f):across,pz=sideways?across:sign*(d*.5f+.035f);
                for(int edge=-1;edge<=1;edge+=2)
                {
                    Box(frames,px+(sideways?0:edge*(ww*.5f+.055f)),y,pz+(sideways?edge*(ww*.5f+.055f):0),
                        sideways?.13f:.11f,hh,sideways?.11f:.13f);
                    Box(frames,px,y+edge*(hh*.5f+.055f),pz,sideways?.13f:ww+.22f,.11f,sideways?ww+.22f:.13f);
                }
                var pane=new Vector3(px+(sideways?sign*.045f:0),y,pz+(!sideways?sign*.045f:0));
                var normal=sideways?Vector3.right*sign:Vector3.forward*sign;var u=Vector3.Cross(normal,Vector3.up);
                var a=pane-u*ww*.5f-Vector3.up*hh*.5f;
                glass.Quad(yaw*a,yaw*(a+Vector3.up*hh),yaw*(a+Vector3.up*hh+u*ww),yaw*(a+u*ww));
                Box(details,px,y-hh*.5f-.13f,pz,sideways?.28f:ww+.30f,.15f,sideways?ww+.30f:.28f);
                if(!industry)Box(details,px,y,pz,sideways?.16f:.055f,hh,sideways?.055f:.16f);
            }
        }
        float doorWidth=industry?4.05f:1.12f,doorHeight=industry?3.35f:2.2f;
        for(int side=-1;side<=1;side+=2)Box(frames,side*(doorWidth*.5f+.06f),doorHeight*.5f,d*.5f+.06f,.12f,doorHeight,.18f);
        Box(frames,0,doorHeight+.06f,d*.5f+.06f,doorWidth+.24f,.12f,.18f);
        Box(industry?garageDoor:details,0,industry?1.75f:1.15f,d*.5f+.07f,industry?4.05f:1.12f,industry?3.35f:2.2f,.08f);
        Box(roof,0,industry?3.85f:2.64f,d*.5f+.75f,industry?4.7f:2.1f,.12f,1.55f);
        if(plot.districtExtension)
        {
            if(industry)
            {
                // Loading-door rails, wall ventilators and parapet equipment
                // distinguish service yards from domestic frontages.
                for(int vent=0;vent<3;vent++)Box(details,-w*.32f+vent*1.2f,h-.85f,d*.5f+.09f,.8f,.40f,.14f);
                Box(frames,0,4.45f,d*.5f+.05f,Mathf.Min(w-2,7),.50f,.14f);
                Box(details,-w*.22f,h+.42f,-d*.2f,2.4f,.75f,1.4f);
            }
            else if(!pitched&&h>6)
            {
                // Shallow balcony over the door stays inside the protected
                // forecourt and above the full vehicle clearance envelope.
                float balcony=Mathf.Min(w-2,6.2f);
                Box(roof,0,3.18f,d*.5f+.60f,balcony,.16f,1.25f);
                Box(frames,0,4.12f,d*.5f+1.18f,balcony,.075f,.075f);
                for(int post=0;post<=6;post++)Box(details,-balcony*.5f+post*balcony/6,3.65f,d*.5f+1.18f,.045f,.94f,.045f);
            }
            if(plot.character==NeonWorldExpansionPlan.Character.Urban)
            {
                Box(frames,0,3.02f,d*.5f+.18f,w-.6f,.48f,.14f);
                Box(roof,0,2.64f,d*.5f+.75f,w-.8f,.13f,1.5f);
            }
        }
        if(plot.style%2==0)for(int side=-1;side<=1;side+=2)
            Box(frames,side*w*.5f,3.13f,0,.10f,.17f,d+.16f);
        Box(paving,0,.015f,d*.5f+1.25f,industry?6:3.8f,.06f,2.5f);
        float forecourtWidth=Mathf.Min(w-.8f,16);
        float forecourtBottom=float.PositiveInfinity;
        for(int corner=0;corner<4;corner++)
        {
            Vector3 q=plot.center+P(((corner&1)==0?-1:1)*forecourtWidth*.5f,0,d*.5f+3.10f+((corner&2)==0?-3:3));
            forecourtBottom=Mathf.Min(forecourtBottom,BaseGroundSurfaceHeight(q.x,q.z)-plot.center.y-.12f);
        }
        Box(foundation,0,(forecourtBottom-.005f)*.5f,d*.5f+3.10f,forecourtWidth,-.005f-forecourtBottom,6);
        Box(tarmac,0,.015f,d*.5f+3.10f,forecourtWidth,.05f,6.0f);
        int bays=forecourtWidth>=11?2:1;
        for(int bay=0;bay<bays;bay++)
        {
            float x=(forecourtWidth*.5f-1.7f)*(bay==0?1:-1);
            foreach(float side in new[]{-1f,1f})Box(parkingPaint,x+side*1.31f,.044f,d*.5f+3.1f,.09f,.006f,5.25f);
        }
        float lampX=-w*.5f+1.5f,lampZ=d*.5f+2.5f;
        Box(details,lampX,1.65f,lampZ,.105f,3.3f,.105f);
        Box(details,lampX,3.33f,lampZ,.56f,.13f,.46f);Box(emitters,lampX,3.25f,lampZ,.43f,.025f,.34f);
        var fixture=new GameObject("Infill courtyard lamp");fixture.transform.SetParent(root.transform,false);fixture.transform.localPosition=P(lampX,0,lampZ);
        if(Application.isPlaying)NeonCityLighting.RegisterCourtyardLamp(fixture.transform);
        // Grade the driveway continuously from the road, then add a small
        // parking bay. Shared main-road asphalt avoids mismatched patches.
        Vector3 entry=plot.entry-plot.center,door=NeonWorldExpansionPlan.DriveEnd(plot)-plot.center;
        Vector3 direction=(door-entry).normalized,right=new Vector3(direction.z,0,-direction.x).normalized*2.5f;
        int steps=Mathf.Max(2,Mathf.CeilToInt(Vector3.Distance(entry,door)/2));
        Vector3 extension=(door-entry);extension.y=0;extension.Normalize();
        DriveSegment(entry-extension*2,entry,0,0);
        for(int i=0;i<steps;i++)
        {
            DriveSegment(Vector3.Lerp(entry,door,i/(float)steps),Vector3.Lerp(entry,door,(i+1f)/steps),i/(float)steps,(i+1f)/steps);
        }
        DriveSegment(door,door+extension*.40f,1,1);
        void DriveSegment(Vector3 a,Vector3 b,float from,float to)
        {
            a+=Vector3.up*.014f;b+=Vector3.up*.014f;
            Vector3 Edge(Vector3 point,int side,float t)
            {point+=right*side;point.y+=Vector3.Dot(right*side,plot.roadTangent)*plot.roadGradient*(1-t);return point;}
            tarmac.Quad(Edge(a,-1,from),Edge(b,-1,to),Edge(b,1,to),Edge(a,1,from));
            for(int side=-1;side<=1;side+=2)
            {
                var atop=Edge(a,side,from);var btop=Edge(b,side,to);var lowA=atop;var lowB=btop;
                lowA.y=BaseGroundSurfaceHeight(atop.x+plot.center.x,atop.z+plot.center.z)-plot.center.y-.10f;
                lowB.y=BaseGroundSurfaceHeight(btop.x+plot.center.x,btop.z+plot.center.z)-plot.center.y-.10f;
                if(side>0)foundation.Quad(atop,btop,lowB,lowA);else foundation.Quad(btop,atop,lowA,lowB);
            }
        }
        for(int side=-1;side<=1;side+=2)
        {
            float bedX=side*(w*.5f+1.8f),low=float.PositiveInfinity;
            for(int corner=0;corner<4;corner++)
            {
                var q=plot.center+P(bedX+((corner&1)==0?-1.15f:1.15f),0,((corner&2)==0?-1:1)*(d*.5f+1));
                low=Mathf.Min(low,BaseGroundSurfaceHeight(q.x,q.z)-plot.center.y-.12f);
            }
            Box(foundation,bedX,(low+.035f)*.5f,0,2.30f,.035f-low,d+2);
            Box(soil,bedX,.055f,0,2.24f,.04f,d+1.94f);
        }
        // Boundary rails and downpipes belong to the detail LOD, while the
        // silhouette, openings, roof and collision remain at distance.
        for(int side=-1;side<=1;side+=2)
        {
            Box(details,side*(w*.5f+.12f),h*.5f,-d*.5f+.15f,.10f,h,.10f);
            for(int post=0;post<5;post++)Box(details,side*(w*.5f+3),.55f,-d*.5f+post*d/4,.11f,1.2f,.11f);
            Box(details,side*(w*.5f+3),.72f,0,.10f,.10f,d);Box(details,side*(w*.5f+3),.35f,0,.10f,.10f,d);
        }
        var main=new List<Renderer>();var near=new List<Renderer>();var distant=new List<Renderer>();
        void Add(RegionalBatch batch,string name,Material m,bool collision,bool detail=false,bool shadow=true,bool glazing=false)
        {var renderer=ExpansionMesh(root.transform,batch,name,m,collision,shadow,glazing);if(renderer!=null){(detail?near:main).Add(renderer);
            if(!detail&&name!="Infill joinery"&&name!="Infill garden soil"&&name!="Infill loading shutters")distant.Add(renderer);}}
        string finish=industry?(plot.style%3==0?"BrickPale":plot.style%3==1?"BrickRed":"PlasterCream"):plot.style switch{0=>"BrickRed",1=>"PlasterSage",2=>"BrickPale",_=>"PlasterCream"};
        if(plot.districtExtension)
        {
            if(plot.character==NeonWorldExpansionPlan.Character.Coastal)finish=plot.style%2==0?"PlasterCream":"StoneWarm";
            if((plot.character==NeonWorldExpansionPlan.Character.Woodland||plot.character==NeonWorldExpansionPlan.Character.Mountain||
                plot.character==NeonWorldExpansionPlan.Character.Rural)&&plot.style<2)finish="Wood";
        }
        Add(wall,"Infill closed facades",NeonCity50Materials.Get(finish),false);
        Add(roof,"Infill detailed roof",pitched?(Resources.Load<Material>("NeonRegional/ClayTiles")??NeonCity50Materials.Get("Roof")):NeonCity50Materials.Get("Roof"),false);
        Add(frames,"Infill joinery",NeonCity50Materials.Get("MetalDark"),false);
        Add(glass,"Infill glazing",NeonCity50Materials.Get(industry?"GlassBlue":plot.style%2==0?"GlassWarm":"GlassSlate"),false,false,false,true);
        Add(garageDoor,"Infill loading shutters",Resources.Load<Material>("Workshop50/Shutter")??NeonCity50Materials.Get("MetalDark"),false);
        Add(details,"Infill gutters doors and boundaries",NeonCity50Materials.Get("MetalDark"),false,true);
        Add(tarmac,"Infill driveway",NeonRoadSurface.Shared,true,false,false);
        Add(paving,"Infill entrance paving",NeonLandscapeSurface.Paving,true,false,false);
        Add(soil,"Infill garden soil",NeonCity50Materials.Get("Soil"),true,false,false);
        Add(foundation,"Infill terrace retaining walls",NeonCity50Materials.Get("Granite"),true,false,false);
        Add(parkingPaint,"Infill parking bays",NeonRoadSurface.WhitePaint,false,true,false);
        var glow=ExpansionMesh(root.transform,emitters,"Infill lamp lens",NeonCity50Materials.Get("MetalDark"),false,false);
        if(glow!=null){NeonCityLighting.RegisterEmissive(glow,new Color(.7f,.73f,.71f),new Color(2.1f,1.91f,1.58f));near.Add(glow);}
        var bushes=new NeonPilotBatch(root.transform,"Infill planted garden shrubs",NeonCity40.Material("Leaf"));
        var random=new System.Random(plot.style+Mathf.RoundToInt(plot.center.x)*13+Mathf.RoundToInt(plot.center.z)*17);
        for(int side=-1;side<=1;side+=2)for(int clump=0;clump<3;clump++)
        {
            Vector3 foot=plot.center+P(side*(w*.5f+1.8f),.12f,-d*.10f+clump*d*.22f);
            for(int leaf=0;leaf<22;leaf++)
            {
                float angle=(float)random.NextDouble()*Mathf.PI*2,level=(float)random.NextDouble();
                Vector3 normal=new Vector3(Mathf.Cos(angle),.25f,Mathf.Sin(angle)).normalized;
                bushes.Leaf(foot+normal*(.32f+.26f*level)+Vector3.up*(level*.7f),normal,.17f+(float)random.NextDouble()*.09f);
            }
        }
        var garden=bushes.Finish();if(garden!=null)near.Add(garden);
        near.AddRange(main);var lod=root.AddComponent<LODGroup>();
        lod.SetLODs(plot.districtExtension?
            new[]{new LOD(.12f,near.ToArray()),new LOD(.045f,main.ToArray()),new LOD(.018f,distant.ToArray())}:
            new[]{new LOD(.045f,near.ToArray()),new LOD(.008f,main.ToArray())});lod.RecalculateBounds();
        var trees=new List<Matrix4x4>();
        for(int side=-1;side<=1;side+=2)
        {
            Vector3 q=plot.center+P(side*(w*.5f+2),0,d*.28f);q.y=plot.center.y+.075f;
            trees.Add(Matrix4x4.TRS(q,Quaternion.Euler(0,plot.style*71+side*23,0),Vector3.one*(industry?.50f:.64f)));
        }
        if(Application.isPlaying)NeonNaturePresentation.RegisterCityTreeInstances(root.transform,trees,plot.districtExtension);
    }
}

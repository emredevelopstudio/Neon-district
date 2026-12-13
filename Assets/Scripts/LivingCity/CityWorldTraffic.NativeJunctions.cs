using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonDistrict.LivingCity
{
    public sealed partial class CityWorldTraffic
    {
        // Operational reservations only. These records retain the actual directed
        // movement, source node (including height), and priority; they add no roads.
        sealed class NativeMove
        {
            public NeonEuropeanRoadNetwork.Movement Source;
            public Lane From, Via, To;
            public NativeGroup Group;
            public Vector3 Heading;
            public Bounds Bounds;
            public float CornerSpeed;
        }
        sealed class NativeGroup
        {
            public string Id;
            public Bounds Bounds;
        }
        sealed class NativeIntent
        {
            public NativeMove Move;
            public float Remaining, Speed, FirstSeen, LastSeen;
            public int Order;
        }
        sealed class NativeLease
        {
            public NativeGroup Group;
            public CityWorldTrafficDriver Driver;
            public NativeMove Move;
            public Lane Exit;
            public bool Entered;
        }
        readonly Dictionary<string,NativeMove> nativeTurns=new Dictionary<string,NativeMove>();
        readonly Dictionary<string,NativeMove> nativeDirect=new Dictionary<string,NativeMove>();
        readonly Dictionary<string,List<NativeMove>> nativeApproaches=new Dictionary<string,List<NativeMove>>();
        readonly Dictionary<Vector2Int,List<Lane>> nativeApproachCells=new Dictionary<Vector2Int,List<Lane>>();
        readonly Dictionary<string,NativeGroup> nativeGroups=new Dictionary<string,NativeGroup>();
        readonly Dictionary<string,NativeLease> nativeOwners=new Dictionary<string,NativeLease>();
        readonly Dictionary<CityWorldTrafficDriver,NativeIntent> nativeIntents=new Dictionary<CityWorldTrafficDriver,NativeIntent>();
        readonly List<string> nativeReleased=new List<string>();
        readonly Dictionary<string,string> nativeParents=new Dictionary<string,string>();
        NativeIntent playerIntent;
        Rigidbody nativePlayerBody;
        Vector3 observedPlayerPosition;
        float playerObservedAt=-100f;
        int nativeIntentOrder;
        public int NativeReservationCount=>nativeOwners.Count;
        public int NativePriorityWaits{get;private set;}
        public int NativeOccupiedWaits{get;private set;}
        public int NativePlayerSafetyWaits{get;private set;}
        bool NativeJunctionsEnabled=>NeonMapRebuildMode.Enabled&&nativeApproaches.Count>0;

        void ResetNativeJunctions()
        {
            nativeTurns.Clear();nativeDirect.Clear();nativeApproaches.Clear();nativeApproachCells.Clear();
            nativeGroups.Clear();nativeOwners.Clear();nativeIntents.Clear();nativeParents.Clear();
            playerIntent=null;nativePlayerBody=null;nativeIntentOrder=0;
        }
        string NativeFind(string id)
        {
            if(!nativeParents.TryGetValue(id,out var p)){nativeParents[id]=id;return id;}
            if(p==id)return id;return nativeParents[id]=NativeFind(p);
        }
        void NativeUnion(string a,string b)
        {
            a=NativeFind(a);b=NativeFind(b);if(a==b)return;
            if(string.CompareOrdinal(a,b)<0)nativeParents[b]=a;else nativeParents[a]=b;
        }
        void AddNativeMovement(NeonEuropeanRoadNetwork.Movement source,Lane from,Lane via,Lane to)
        {
            if(!NeonMapRebuildMode.Enabled)return;
            var m=new NativeMove{Source=source,From=from,Via=via,To=to,Heading=from.Tangent(from.Length)};
            m.CornerSpeed=Mathf.Sqrt(1.8f*NeonVehicleTurnGeometry.Radius(source.Points));
            m.Bounds=new Bounds(source.Points[0],Vector3.zero);
            foreach(var p in source.Points)m.Bounds.Encapsulate(p);
            m.Bounds.Expand(new Vector3(6,4,6));
            NativeUnion(source.From.End,source.To.Start); // Existing permitted band ports may have separate source nodes.
            if(via==to)nativeDirect[from.Id+">"+to.Id]=m;else nativeTurns.Add(via.Id,m);
            if(!nativeApproaches.TryGetValue(from.Id,out var list))nativeApproaches.Add(from.Id,list=new List<NativeMove>());
            list.Add(m);
        }
        void FinishNativeJunctions(Dictionary<string,NeonEuropeanRoadNetwork.Lane> sources,Dictionary<string,Lane> imported)
        {
            if(!NeonMapRebuildMode.Enabled)return;
            // A car cannot clear its rear on a 1.55 m stem before entering the
            // next junction. Such existing short links share one conflict lease.
            // Do not union spatial neighbours, different levels or long roads.
            foreach(var pair in sources)
            {
                var lane=pair.Value;
                if(!nativeParents.ContainsKey(lane.Start)||!nativeParents.ContainsKey(lane.End))continue;
                var points=lane.Road.Points;
                if(NativeShortSharedLease(imported[pair.Key].Length,points[0].y,points[points.Count-1].y))NativeUnion(lane.Start,lane.End);
            }
            foreach(var list in nativeApproaches.Values)foreach(var move in list)
            {
                string key=NativeFind(move.Source.From.End);
                if(!nativeGroups.TryGetValue(key,out var group))nativeGroups.Add(key,group=new NativeGroup{Id=key,Bounds=move.Bounds});
                else group.Bounds.Encapsulate(move.Bounds);
                move.Group=group;
            }
            foreach(var pair in nativeApproaches)
            {
                Lane lane=imported[pair.Key];
                // Only the real last 180 m of each approach enter the index.
                // Queries project those same segments, never all world lanes.
                var cells=new HashSet<Vector2Int>();
                for(float s=Mathf.Max(0,lane.Length-180f);s<lane.Length;s+=12f)cells.Add(NativeCell(lane.Sample(s)));
                cells.Add(NativeCell(lane.Sample(lane.Length)));
                foreach(var cell in cells)
                    for(int x=-1;x<=1;x++)for(int z=-1;z<=1;z++)
                    {
                        var c=cell+new Vector2Int(x,z);
                        if(!nativeApproachCells.TryGetValue(c,out var list))nativeApproachCells.Add(c,list=new List<Lane>());
                        if(!list.Contains(lane))list.Add(lane);
                    }
            }
        }
        static Vector2Int NativeCell(Vector3 p)=>new Vector2Int(Mathf.FloorToInt(p.x/64f),Mathf.FloorToInt(p.z/64f));
        bool NativeMoveFor(Lane from,Lane next,out NativeMove move)
        {
            move=null;if(!NativeJunctionsEnabled||from==null||next==null)return false;
            if(nativeTurns.TryGetValue(next.Id,out move)&&move.From==from)return true;
            return nativeDirect.TryGetValue(from.Id+">"+next.Id,out move);
        }
        public bool UsesNativeJunctions(Lane lane)=>NativeJunctionsEnabled&&lane!=null&&
            (nativeApproaches.ContainsKey(lane.Id)||nativeTurns.ContainsKey(lane.Id));
        public float NativeJunctionSpeed(Lane from,Lane next,float remaining,float comfortBrake)
        {
            if(!NativeJunctionsEnabled)return float.PositiveInfinity;
            if(nativeTurns.TryGetValue(from.Id,out var inside))return inside.CornerSpeed;
            return NativeMoveFor(from,next,out var move)?NativeApproachSpeed(move.CornerSpeed,remaining,comfortBrake):float.PositiveInfinity;
        }
        static float NativeApproachSpeed(float cornerSpeed,float remaining,float comfortBrake)=>
            Mathf.Sqrt(cornerSpeed*cornerSpeed+2f*comfortBrake*Mathf.Max(0,remaining-1.5f));
        public bool NativePermission(CityWorldTrafficDriver driver,Lane from,Lane next)
        {
            if(!NativeJunctionsEnabled||next==null)return false;
            if(nativeTurns.TryGetValue(from.Id,out var inside))
                return inside.To==next&&nativeOwners.TryGetValue(inside.Group.Id,out var own)&&own.Driver==driver;
            if(!NativeMoveFor(from,next,out var move)||!nativeOwners.TryGetValue(move.Group.Id,out var lease)||lease.Driver!=driver)return false;
            // Finish an entered crossing under its existing exclusive lease.
            // A shared group can also cover a later, distinct movement.
            if(lease.Entered)return lease.Move==move||NativeQueueHasRoom(driver,move);
            if(lease.Move!=move||!NativeQueueHasRoom(driver,move))
            {
                nativeOwners.Remove(move.Group.Id);
                nativeIntents.Remove(driver);
                return false;
            }
            return !NativePlayerApproaching(move);
        }
        public void NativeTransition(CityWorldTrafficDriver driver,Lane from,Lane to)
        {
            if(!NativeJunctionsEnabled)return;
            if(nativeTurns.TryGetValue(from.Id,out var exiting)&&exiting.To==to&&nativeOwners.TryGetValue(exiting.Group.Id,out var lease)&&lease.Driver==driver)
            {lease.Entered=true;lease.Exit=to;lease.Move=exiting;}
            else if(NativeMoveFor(from,to,out var entering)&&nativeOwners.TryGetValue(entering.Group.Id,out lease)&&lease.Driver==driver)
            {lease.Entered=true;lease.Exit=to==entering.To?to:null;lease.Move=entering;}
            nativeIntents.Remove(driver);
        }
        public void UpdateNativeLease(CityWorldTrafficDriver driver)
        {
            using var cpu=CpuTrace(CpuArea.Reservation);
            if(!NativeJunctionsEnabled)return;
            nativeReleased.Clear();
            foreach(var pair in nativeOwners)
            {
                var lease=pair.Value;if(lease.Driver==null){nativeReleased.Add(pair.Key);continue;}
                if(lease.Driver!=driver)continue;
                // Release only after the whole real vehicle has crossed its
                // outgoing stop-line plane; changing Route does not reset 18 m.
                if(NativeRearCleared(lease.Entered,lease.Exit==driver.Route,driver.Progress,driver.Motor.Configuration.Length))
                    nativeReleased.Add(pair.Key);
            }
            foreach(var key in nativeReleased)nativeOwners.Remove(key);
        }
        void ReleaseNative(CityWorldTrafficDriver driver)
        {
            nativeIntents.Remove(driver);nativeReleased.Clear();
            foreach(var pair in nativeOwners)if(pair.Value.Driver==null||pair.Value.Driver==driver)nativeReleased.Add(pair.Key);
            foreach(var key in nativeReleased)nativeOwners.Remove(key);
        }
        bool NativeQueueHasRoom(CityWorldTrafficDriver driver,NativeMove move)
        {
            // The driver list includes cars that have not submitted an intent yet.
            // On the exit the whole car must be able to clear the stop line while
            // preserving its usual following gap to a real vehicle already there.
            foreach(var other in vehicles)
            {
                if(other==null||other==driver||!other.gameObject.activeInHierarchy)continue;
                if(NativeQueueBlocks(driver,move,other))return false;
            }
            return true;
        }
        static bool NativeQueueBlocks(CityWorldTrafficDriver driver,NativeMove move,CityWorldTrafficDriver other)
        {
            if(driver.Route!=move.From)return false;
            if(other.Route==move.From&&other.Progress>driver.Progress)return true;
            if(other.Route!=move.To)return false;
            var car=driver.Motor.Configuration;
            return other.Progress-other.Motor.Configuration.Length*.5f<=car.Length+2f+car.StandstillGap;
        }
        public bool TryReserveNative(CityWorldTrafficDriver driver,Lane next)
        {
            using var cpu=CpuTrace(CpuArea.Reservation);
            if(NativePermission(driver,driver.Route,next))return true;
            if(!NativeMoveFor(driver.Route,next,out var move))return false;
            if(!NativeQueueHasRoom(driver,move))
            {
                nativeIntents.Remove(driver);
                return false;
            }
            float now=Time.time;
            if(!nativeIntents.TryGetValue(driver,out var intent))nativeIntents.Add(driver,intent=new NativeIntent{FirstSeen=now,Order=++nativeIntentOrder});
            intent.Move=move;intent.Remaining=Mathf.Max(0,driver.Route.Length-driver.Progress);intent.Speed=driver.Motor.Speed;intent.LastSeen=now;
            if(nativeOwners.TryGetValue(move.Group.Id,out var occupied)&&occupied.Driver!=null&&occupied.Driver!=driver)
            {
                // A new front car may now block this unentered reservation,
                // either on its approach or in the pocket it intended to enter.
                if(occupied.Entered||!NativeQueueBlocks(occupied.Driver,occupied.Move,driver))return false;
                nativeIntents.Remove(occupied.Driver);
                nativeOwners.Remove(move.Group.Id);
            }
            foreach(var pair in nativeIntents)
            {
                if(pair.Key==driver||pair.Key==null||now-pair.Value.LastSeen>.4f)continue;
                if(NativeQueueBlocks(pair.Key,pair.Value.Move,driver))continue;
                if(NativeMustYield(intent,pair.Value,now)){NativePriorityWaits++;return false;}
            }
            if(playerIntent!=null&&now-playerObservedAt<.4f&&PlayerConflicts(move))
            {
                // Legal priority never permits driving into a real fast car.
                // The player query sees the same intent and NPC lease owner.
                bool approaching=playerIntent.Speed>1f&&NativeEta(playerIntent)<4f;
                bool entered=Vector3.Dot(observedPlayerPosition-playerIntent.Move.From.Points[playerIntent.Move.From.Points.Length-1],playerIntent.Move.Heading)>.2f;
                if(entered||approaching||NativeMustYield(intent,playerIntent,now)) {NativePlayerSafetyWaits++;return false;}
            }
            if(NativeOccupied(driver,move)){NativeOccupiedWaits++;return false;}
            // Do not reserve a distant node for the whole braking approach.
            if(intent.Remaining>Mathf.Max(12f,intent.Speed*2f))return false;
            nativeOwners[move.Group.Id]=new NativeLease{Group=move.Group,Driver=driver,Move=move};
            return true;
        }
        static float NativeEta(NativeIntent intent)=>Mathf.Max(0,intent.Remaining)/Mathf.Max(2f,intent.Speed);
        static int NativePriorityRank(NativeMove move)
        {
            switch(move.Source.Rule)
            {
                case NeonEuropeanRoadNetwork.Priority.Circulating:return 3;
                case NeonEuropeanRoadNetwork.Priority.YieldToCirculating:
                case NeonEuropeanRoadNetwork.Priority.MergeYield:
                case NeonEuropeanRoadNetwork.Priority.PublicRoad:
                case NeonEuropeanRoadNetwork.Priority.LaneChangeYield:return 0;
                default:return move.From.Motorway?3:1;
            }
        }
        static bool NativeMustYield(NativeIntent own,NativeIntent other,float now)
        {
            if(own.Move.Group!=other.Move.Group||NativeEta(other)>Mathf.Max(4f,NativeEta(own)+2f))return false;
            int a=NativePriorityRank(own.Move),b=NativePriorityRank(other.Move);
            if(a!=b)return b>a;
            // A four-way standstill is resolved deterministically after every
            // participant has stopped, never by preempting an occupied lease.
            if(own.Speed<.3f&&other.Speed<.3f&&now-own.FirstSeen>3f&&now-other.FirstSeen>3f)
                return other.FirstSeen<own.FirstSeen||(other.FirstSeen==own.FirstSeen&&other.Order<own.Order);
            float heading=Vector3.Dot(own.Move.Heading,other.Move.Heading);
            if(heading<-.5f)return own.Move.Source.YieldToOncoming&&!other.Move.Source.YieldToOncoming;
            Vector3 fromRight=NeonEuropeanRoadNetwork.Right(own.Move.Heading);
            // The other approach points toward the node, hence its location is
            // opposite its heading. This remains meaningful for offset ports.
            return Vector3.Dot(fromRight,-other.Move.Heading)>.25f;
        }
        bool NativeOccupied(CityWorldTrafficDriver driver,NativeMove move)
        {
            using var cpu=CpuTrace(CpuArea.ActorQueries); using var clearanceCpu=CpuTrace(CpuArea.NativeClearance);
            int count=Physics.OverlapBoxNonAlloc(move.Bounds.center,move.Bounds.extents,overlaps,Quaternion.identity,Physics.AllLayers,QueryTriggerInteraction.Ignore);
            if(count>=overlaps.Length)return true;
            float half=driver.Motor.Configuration.Width*.5f+.25f;
            for(int i=0;i<count;i++)
            {
                var c=overlaps[i];if(c==null||c.transform.IsChildOf(driver.transform))continue;
                if(c.attachedRigidbody==null&&c.GetComponentInParent<CharacterController>()==null)continue;
                // Test the actual planned corridor, not an occupied neighbour
                // stop-line elsewhere inside a 50 m rounded grid square.
                var points=move.Source.Points;
                for(int j=1;j<points.Count;j++)
                {
                    float distance=Vector3.Distance(points[j-1],points[j]);int steps=Mathf.Max(1,Mathf.CeilToInt(distance/1.5f));
                    for(int k=0;k<=steps;k++)
                    {
                        var p=Vector3.Lerp(points[j-1],points[j],(float)k/steps)+Vector3.up*.65f;
                        CpuClosestPoint();if((c.ClosestPoint(p)-p).sqrMagnitude<half*half)return true;
                    }
                }
            }
            return false;
        }
        bool PlayerConflicts(NativeMove move)=>playerIntent!=null&&move.Group==playerIntent.Move.Group;
        bool NativePlayerApproaching(NativeMove move)=>playerIntent!=null&&Time.time-playerObservedAt<.4f&&
            PlayerConflicts(move)&&playerIntent.Speed>1f&&NativeEta(playerIntent)<4f;
        static bool NativeRearCleared(bool entered,bool onExit,float progress,float vehicleLength)=>
            entered&&onExit&&progress>vehicleLength*.5f+2f;
        static bool NativeShortSharedLease(float laneLength,float fromY,float toY)=>laneLength<=12f&&Mathf.Abs(fromY-toY)<1f;
        void ObserveRealPlayer()
        {
            if(!NativeJunctionsEnabled||player==null||Time.time-playerObservedAt<.05f)return;
            if(nativePlayerBody==null)nativePlayerBody=player.GetComponent<Rigidbody>();
            float speed=nativePlayerBody!=null?nativePlayerBody.linearVelocity.magnitude:0f;
            ObservePlayerJunction(player.position,player.forward,speed,player.position+player.forward*Mathf.Clamp(15+2*speed,15,70));
        }
        // Intention only: observing a real player never grants artificial right
        // of way or a second reservation mutex. Query itself changes no state.
        public void ObservePlayerJunction(Vector3 position,Vector3 forward,float speedMps,Vector3 routeAhead)
        {
            using var cpu=CpuTrace(CpuArea.NativePlayer);
            if(!NativeJunctionsEnabled)return;
            var found=FindPlayerApproach(position,forward,routeAhead,out float remaining);
            if(found==null&&playerIntent!=null&&NativeOnMovement(playerIntent.Move,position,forward))
            {found=playerIntent.Move;remaining=0;}
            float now=Time.time,first=playerIntent!=null&&found!=null&&playerIntent.Move.Group==found.Group?playerIntent.FirstSeen:now;
            if(found==null)playerIntent=null;
            else
            {
                if(playerIntent==null)playerIntent=new NativeIntent();
                playerIntent.Move=found;playerIntent.Remaining=remaining;playerIntent.Speed=Mathf.Max(0,speedMps);
                playerIntent.FirstSeen=first;playerIntent.LastSeen=now;playerIntent.Order=int.MaxValue;
            }
            observedPlayerPosition=position;playerObservedAt=now;
        }
        public bool QueryPlayerJunction(Vector3 position,Vector3 forward,float speedMps,Vector3 routeAhead,out float stopDistance,out string blockerId,out string reason)
        {
            using var cpu=CpuTrace(CpuArea.NativePlayer);
            stopDistance=float.PositiveInfinity;blockerId=reason="";
            if(!NativeJunctionsEnabled)return false;
            var move=FindPlayerApproach(position,forward,routeAhead,out stopDistance);
            if(move==null&&playerIntent!=null&&Time.time-playerObservedAt<.4f&&NativeOnMovement(playerIntent.Move,position,forward))
            {move=playerIntent.Move;stopDistance=0;}
            if(move==null)return false;
            if(nativeOwners.TryGetValue(move.Group.Id,out var lease)&&lease.Driver!=null)
            {blockerId=lease.Move.Source.Id;reason="native-junction-reserved";return true;}
            var intent=new NativeIntent{Move=move,Remaining=stopDistance,Speed=Mathf.Max(0,speedMps),FirstSeen=playerIntent?.FirstSeen??Time.time,Order=int.MaxValue};
            foreach(var pair in nativeIntents)
                if(pair.Key!=null&&Time.time-pair.Value.LastSeen<.4f&&NativeMustYield(intent,pair.Value,Time.time))
                {blockerId=pair.Value.Move.Source.Id;reason="native-"+pair.Value.Move.Source.Rule;return true;}
            return false;
        }
        NativeMove FindPlayerApproach(Vector3 position,Vector3 forward,Vector3 ahead,out float remaining)
        {
            remaining=float.PositiveInfinity;NativeMove best=null;float score=9f;forward.y=0;forward.Normalize();
            if(!nativeApproachCells.TryGetValue(NativeCell(position),out var lanes))return null;
            foreach(var lane in lanes)
            {
                float station=NativeProjectTail(lane,position,out float lateral);
                if(lateral>3.5f||lane.Length-station>180f||Mathf.Abs(lane.Sample(station).y-position.y)>2f)continue;
                float heading=Vector3.Dot(forward,lane.Tangent(station));if(heading<.55f)continue;
                // Once beyond an incoming endpoint, do not claim its next node
                // indefinitely. The small allowance covers centre/front seam.
                float beyond=Vector3.Dot(position-lane.Points[lane.Points.Length-1],lane.Tangent(lane.Length));
                if(beyond>5f)continue;
                float approachScore=lateral+(1f-heading)*3f;
                foreach(var candidate in nativeApproaches[lane.Id])
                {
                    NativeProjectRange(candidate.To,ahead,0,Mathf.Min(100f,candidate.To.Length),out float routeDistance);
                    float value=approachScore+Mathf.Min(20f,routeDistance)*.02f;
                    if(value>=score)continue;score=value;best=candidate;remaining=Mathf.Max(0,lane.Length-station);
                }
            }
            return best;
        }
        static float NativeProjectTail(Lane lane,Vector3 p,out float lateral)
            =>NativeProjectRange(lane,p,Mathf.Max(0,lane.Length-180f),lane.Length,out lateral);
        static float NativeProjectRange(Lane lane,Vector3 p,float start,float end,out float lateral)
        {
            using var cpu=CpuTrace(CpuArea.Project);
            float best=float.PositiveInfinity,station=end;
            int first=Array.BinarySearch(lane.Distances,start);if(first<0)first=Mathf.Max(1,~first);else first=Mathf.Max(1,first);
            for(int i=first;i<lane.Points.Length;i++)
            {
                if(lane.Distances[i-1]>end)break;
                CpuRouteVisits(CpuArea.Project,1,lane.Points.Length);
                Vector3 a=lane.Points[i-1],v=lane.Points[i]-a;
                float length=lane.Distances[i]-lane.Distances[i-1];
                float lo=length>.000001f?Mathf.Clamp01((start-lane.Distances[i-1])/length):0;
                float hi=length>.000001f?Mathf.Clamp01((end-lane.Distances[i-1])/length):1;
                float t=v.sqrMagnitude>.000001f?Mathf.Clamp(Vector3.Dot(p-a,v)/v.sqrMagnitude,lo,hi):0;
                Vector3 q=a+v*t;float d=(q-p).sqrMagnitude;
                if(d<best){best=d;station=Mathf.Lerp(lane.Distances[i-1],lane.Distances[i],t);}
            }
            lateral=Mathf.Sqrt(best);return station;
        }
        static bool NativeOnMovement(NativeMove move,Vector3 position,Vector3 forward)
        {
            using var cpu=CpuTrace(CpuArea.Project);
            var points=move.Source.Points;
            for(int i=1;i<points.Count;i++)
            {
                CpuRouteVisits(CpuArea.Project,1,points.Count);
                Vector3 a=points[i-1],v=points[i]-a;float t=v.sqrMagnitude>.000001f?Mathf.Clamp01(Vector3.Dot(position-a,v)/v.sqrMagnitude):0;
                if((position-a-v*t).sqrMagnitude<12.25f&&Vector3.Dot(forward,v.normalized)>.5f)return true;
            }
            return false;
        }
    }
}

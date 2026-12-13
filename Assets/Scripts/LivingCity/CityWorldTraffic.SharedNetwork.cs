using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonDistrict.LivingCity
{
    public sealed partial class CityWorldTraffic
    {
        // Traffic and GPS consume one measured network, including the exact
        // stop-line offsets and continuous junction curves. The population cap,
        // vehicle physics and loaded-asphalt/clearance checks remain in force.
        // The public lane ends at the gate of the south maintenance yard. A journey
        // which finishes here leaves its car in the only access to the private yard.
        const string WorkshopEndLane = "map:road:c2c70e70fc11/line:part:0:r:0";
        readonly Dictionary<string,List<Lane>> sharedContinuations=new Dictionary<string,List<Lane>>();
        bool sharedInventoryReady;
        int sharedChoice;

        void BuildSharedPublicInventory()
        {
            Lanes.Clear();sharedContinuations.Clear();turningSuccessors.Clear();ResetNativeJunctions();sharedInventoryReady=true;
            var imported=new Dictionary<string,Lane>();
            var sources=new Dictionary<string,NeonEuropeanRoadNetwork.Lane>();
            foreach(var source in NeonEuropeanRoadNetwork.Shared.Lanes)
            {
                var kind=source.Road.Kind;
                if(kind!=NeonEuropeanRoadNetwork.RoadKind.Street&&kind!=NeonEuropeanRoadNetwork.RoadKind.Roundabout&&
                   kind!=NeonEuropeanRoadNetwork.RoadKind.Motorway&&kind!=NeonEuropeanRoadNetwork.RoadKind.Ramp&&
                   source.Road.SourceId!=NeonMotorsportTurningHead.TurnId)continue;
                var lane=new Lane(source.Id,source.Points,kind==NeonEuropeanRoadNetwork.RoadKind.Motorway);
                if(lane.Length<.05f)continue;
                imported.Add(source.Id,lane);sources.Add(source.Id,source);Lanes.Add(lane);
                sharedContinuations.Add(lane.Id,new List<Lane>());
            }
            var workshopEntrances = new List<(Lane approach, Lane connection)>();
            foreach(var movement in NeonEuropeanRoadNetwork.Shared.Movements)
            {
                if(!imported.TryGetValue(movement.From.Id,out var from)||!imported.TryGetValue(movement.To.Id,out var to))continue;
                // The connector itself is not a spawn lane. It is reserved and
                // driven between the incoming lane and its legal outgoing lane.
                bool motorway=movement.From.Road.Kind==NeonEuropeanRoadNetwork.RoadKind.Motorway&&movement.To.Road.Kind==NeonEuropeanRoadNetwork.RoadKind.Motorway;
                var connector=new Lane("shared-turn:"+movement.Id,movement.Points,motorway);
                Lane connection = connector.Length < .05f ? to : connector;
                sharedContinuations[from.Id].Add(connection);
                if (connection == connector) sharedContinuations.Add(connection.Id, new List<Lane> { to });
                AddNativeMovement(movement, from, connection, to);
                if (to.Id == WorkshopEndLane) workshopEntrances.Add((from, connection));
            }
            FinishNativeJunctions(sources,imported);
            if (NeonMapRebuildMode.Enabled && imported.TryGetValue(WorkshopEndLane, out var workshop))
            {
                foreach (var (approach, connection) in workshopEntrances)
                    KeepWorkshopEntranceFree(sharedContinuations[approach.Id], connection, workshop);
            }
        }

        // Restrict the random traffic chooser. The complete legal movements stay
        // available to navigation, junction arbitration, and destination-bound cars.
        internal void KeepWorkshopEntranceFree(List<Lane> choices, Lane entrance, Lane workshop)
        {
            if (workshop.Id != WorkshopEndLane || sharedContinuations[workshop.Id].Count != 0 || choices.Count < 2)
                return;
            foreach (var candidate in choices)
            {
                if (candidate == entrance) continue;
                var exit = nativeTurns.TryGetValue(candidate.Id, out var turn) ? turn.To : candidate;
                if (sharedContinuations.TryGetValue(exit.Id, out var onward) && onward.Count > 0)
                {
                    choices.Remove(entrance);
                    return;
                }
            }
        }

        bool TrySharedContinuation(Lane current,out Lane next)
        {
            next=null;
            if(!sharedContinuations.TryGetValue(current.Id,out var choices))return false;
            if(choices.Count>0)next=choices[(sharedChoice++&int.MaxValue)%choices.Count];
            return true;
        }
    }
}

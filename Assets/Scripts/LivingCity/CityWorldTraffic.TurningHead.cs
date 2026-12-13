using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonDistrict.LivingCity
{
    public sealed partial class CityWorldTraffic
    {
        readonly Dictionary<string,Lane> turningSuccessors=new Dictionary<string,Lane>();
        public bool UsesPlannedContinuation(Lane lane)=>lane.Id.StartsWith("infill-loop:",StringComparison.Ordinal)||turningSuccessors.ContainsKey(lane.Id)||sharedContinuations.ContainsKey(lane.Id);
        void AddTurningHeadTraffic()
        {
            turningSuccessors.Clear();if(!NeonMotorsportTurningHead.Enabled)return;
            Lane arrival=null,departure=null;Vector3 tie=NeonMotorsportTurningHead.Tie;
            foreach(var lane in Lanes)
            {
                if(!lane.Id.StartsWith(NeonMotorsportTurningHead.RoadId+":",StringComparison.Ordinal))continue;
                if((lane.Points[lane.Points.Length-1]-tie).sqrMagnitude<100)arrival=lane;
                if((lane.Points[0]-tie).sqrMagnitude<100)departure=lane;
            }
            if(arrival==null||departure==null){Debug.LogError("Turning head AI ports missing; no unsafe fallback connection created");return;}
            var path=NeonMotorsportTurningHead.TurnPath(arrival.Points[arrival.Points.Length-1],departure.Points[0]);
            var turn=new Lane(NeonMotorsportTurningHead.TurnId,path,false);Lanes.Add(turn);
            turningSuccessors[arrival.Id]=turn;turningSuccessors[turn.Id]=departure;
        }
    }
}

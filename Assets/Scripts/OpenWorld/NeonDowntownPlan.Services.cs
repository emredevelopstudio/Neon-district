using System.Collections.Generic;
using UnityEngine;

public static partial class NeonDowntownPlan
{
    public sealed class ServicePad
    {
        public string prop;
        public Rect bounds;
        public Vector2 position;
        public float top=.0935f;
    }
    static void PlanServicePads(List<Block> blocks,NeonWorldExpansionPlan.Cell accepted,List<Rect> occupied)
    {
        foreach(var block in blocks)
        {
            float axis=block.bounds.yMin;
            foreach(var road in baseRoads)
            {
                if(road.width<=road.height||Mathf.Abs(road.center.y-axis)>.01f)continue;
                float edge=road.yMax;
                foreach(bool utility in new[]{true,false})
                {
                    float along=block.bounds.center.x+(utility?6f:-6f);
                    if(!NeonCityRoadDetails.HasDowntownFootway(axis,along))continue;
                    var position=new Vector2(along,edge+(utility?3.2f:2.8f));
                    var pad=Rect.MinMaxRect(along-.8f,edge+1.9f,along+.8f,edge+4.1f);
                    if(!Clear(pad,occupied,accepted,0,1.7f))continue;
                    block.servicePads.Add(new ServicePad{prop=utility?"UtilityBox":"Hydrant",bounds=pad,position=position});
                    occupied.Add(pad);
                }
                break;
            }
        }
    }
}

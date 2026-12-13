using UnityEngine;

public sealed partial class NeonCityLighting
{
    // Both Light components already belong to the original day/night pool.
    // This extends their reach to authored outer-city poles, not their count.
    private bool TryDowntownStreetLights()
    {
        if(!NeonCityRoadDetails.TryDowntownLampPair(player.position,out Vector3 first,out Vector3 second,out int count))return false;
        for(int i=0;i<streetLights.Length;i++)
        {
            Light lamp=streetLights[i];
            if(lamp==null)continue;
            lamp.enabled=i<count;
            if(i>=count)continue;
            lamp.type=LightType.Spot;
            lamp.intensity=66f;
            lamp.range=22f;
            lamp.spotAngle=124f;
            lamp.innerSpotAngle=68f;
            lamp.transform.SetPositionAndRotation(i==0?first:second,Quaternion.Euler(90f,0f,0f));
        }
        return true;
    }
}

using System.Collections;
using NeonDistrict.LivingCity;
using UnityEngine;

public sealed class NeonRegionalPedestrian : MonoBehaviour
{
    private Collider pavement;
    private Vector3[] path;
    private int clothing;
    private readonly Plane[] viewPlanes = new Plane[6];
    private readonly Collider[] spawnOverlaps = new Collider[24];

    public void Configure(Collider walkway, Vector3[] route, int variant)
    {
        pavement = walkway;
        path = route;
        clothing = variant;
    }

    public static bool AllowsDensity(int density, Vector3 centre, bool night = false)
    {
        int bucket = (int)(StablePositionHash(centre) % 6u);
        int count=density==3?0:density==0?(night?1:2):density==1?(night?2:4):(night?4:6);
        return bucket<count;
    }

    // Mix high bits into low bits before taking small moduli. Grid-aligned
    // roads otherwise make adjacent frontages collapse into the same buckets.
    public static uint StablePositionHash(Vector3 position)
    {
        unchecked
        {
            uint value=(uint)Mathf.RoundToInt(position.x*3f)*73856093u ^ (uint)Mathf.RoundToInt(position.z*3f)*19349663u;
            value^=value>>16;value*=0x7feb352du;value^=value>>15;value*=0x846ca68bu;value^=value>>16;
            return value;
        }
    }

    private IEnumerator Start()
    {
        var interval = new WaitForSeconds(.35f);
        CityPedestrian visitor = null;
        var view = Camera.main;
        Vector3 centre = (path[0] + path[1]) * .5f;
        while (pavement != null)
        {
            if (view == null) view = Camera.main;
            float distance = view != null ? (view.transform.position - centre).sqrMagnitude : float.MaxValue;
            // Stable per-frontage selection avoids a different random crowd on every frame.
            int density=NeonGameSettings.TrafficDensity;
            bool allowed=AllowsDensity(density,centre,NeonCityLighting.NightActive);
            if (!allowed && visitor != null && (density==3 || HiddenFromView(view,visitor.transform.position)))
            {
                Destroy(visitor.gameObject);
                visitor=null;
            }
            else if (allowed && visitor == null && distance < 95f * 95f && CityPedestrian.VisualResourcesReady && pavement.enabled && HiddenFromView(view,path[0]) && SpawnSpaceClear(path[0]))
                visitor = CityPedestrian.Create(transform, null, path, clothing, pavement);
            else if (visitor != null && distance > 135f * 135f && HiddenFromView(view,visitor.transform.position))
            {
                Destroy(visitor.gameObject);
                visitor = null;
            }
            yield return interval;
        }
    }

    private bool HiddenFromView(Camera view, Vector3 position)
    {
        if(view==null || !view.isActiveAndEnabled || (view.transform.position-position).sqrMagnitude<30f*30f)return false;
        GeometryUtility.CalculateFrustumPlanes(view,viewPlanes);
        return !GeometryUtility.TestPlanesAABB(viewPlanes,new Bounds(position+Vector3.up*.9f,new Vector3(1.5f,2f,1.5f)));
    }

    private bool SpawnSpaceClear(Vector3 position)
    {
        int count=Physics.OverlapCapsuleNonAlloc(position+Vector3.up*.4f,position+Vector3.up*1.35f,.28f,spawnOverlaps,~0,QueryTriggerInteraction.Ignore);
        if(count>=spawnOverlaps.Length)return false;
        for(int i=0;i<count;i++)if(spawnOverlaps[i]!=null && spawnOverlaps[i]!=pavement)return false;
        return true;
    }
}



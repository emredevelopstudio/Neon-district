using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace NeonDistrict.LivingCity
{
    public sealed partial class CityWorldTraffic
    {
        const int WarmCopiesPerModel=3,MaximumCachedPerModel=4;
        readonly Dictionary<string,Queue<CityWorldTrafficDriver>> cachedVehicles=new Dictionary<string,Queue<CityWorldTrafficDriver>>();
        Transform cacheRoot;
        bool cachePrepared,preparingCache;
        public int ReusedVehicleCount{get;private set;}
        public int CachedVehicleCount
        {
            get {int count=0;foreach(var queue in cachedVehicles.Values)count+=queue.Count;return count;}
        }

        // Called by the existing opaque loading gate. Geometry, materials,
        // wheels, weather and audio are prepared once, outside interactive play.
        public IEnumerator PrepareVehicleCache()
        {
            if(!NeonWorldQualityPackage.Enabled || cachePrepared || Lanes.Count==0)yield break;
            while(preparingCache)yield return null;
            if(cachePrepared)yield break;
            preparingCache=true;
            try
            {
                if(cacheRoot==null)
                {
                    cacheRoot=new GameObject("Inactive prepared traffic vehicles").transform;
                    cacheRoot.SetParent(transform,false);
                }
                for(int model=0;model<CityTrafficVehicleCatalog.Ids.Length;model++)
                {
                    var config=CityVehicleConfiguration.For(model);
                    if(config==null)continue;
                    var queue=CacheFor(config.ResourceId);
                    while(queue.Count<WarmCopiesPerModel)
                    {
                        var root=new GameObject("Prepared public road NPC "+config.ResourceId);
                        root.transform.SetParent(cacheRoot,false);
                        // Geometry-based axle measurement deliberately rejects
                        // inactive renderers. Construct synchronously off-map,
                        // then deactivate before yielding/rendering/physics.
                        root.transform.localPosition=Vector3.down*2500f;
                        var driver=root.AddComponent<CityWorldTrafficDriver>();
                        driver.Initialize(this,Lanes[0],0,config,model);
                        root.SetActive(false);driver.Motor.Body.isKinematic=true;
                        queue.Enqueue(driver);
                        yield return null;
                    }
                }
                cachePrepared=true;
                Debug.Log("WORLD TRAFFIC CACHE READY: "+CachedVehicleCount+" inactive vehicles; original model, wheels, lights and audio retained");
            }
            finally {preparingCache=false;}
        }
        Queue<CityWorldTrafficDriver> CacheFor(string id)
        {
            if(!cachedVehicles.TryGetValue(id,out var queue))
            {queue=new Queue<CityWorldTrafficDriver>();cachedVehicles.Add(id,queue);}
            return queue;
        }
        bool TryRent(string id,out CityWorldTrafficDriver driver)
        {
            var queue=CacheFor(id);
            while(queue.Count>0)
            {
                driver=queue.Dequeue();
                if(driver==null)continue;
                ReusedVehicleCount++;return true;
            }
            driver=null;return false;
        }
        void Recycle(CityWorldTrafficDriver driver)
        {
            if(!NeonWorldQualityPackage.Enabled || driver.Motor==null || cacheRoot==null)
            {Destroy(driver.gameObject);return;}
            var queue=CacheFor(driver.Motor.Configuration.ResourceId);
            if(queue.Count>=MaximumCachedPerModel){Destroy(driver.gameObject);return;}
            var body=driver.Motor.Body;
            if(!body.isKinematic)body.linearVelocity=body.angularVelocity=Vector3.zero;
            driver.gameObject.SetActive(false);body.isKinematic=true;
            driver.transform.SetParent(cacheRoot,false);
            queue.Enqueue(driver);
        }
    }
}

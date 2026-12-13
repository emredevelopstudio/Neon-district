using UnityEngine;
namespace NeonDistrict.LivingCity
{
    public static class CityTrafficVehicleCatalog
    {
        public const string NikoSkyline = "story_niko_r34";
        public static readonly string[] Ids={"traffic_fox","traffic_golf_2025","traffic_bmw_e46","traffic_vw_polo","traffic_toyota_yaris"};
        private static readonly CityTrafficVehicleSpec[] definitions=new CityTrafficVehicleSpec[Ids.Length];
        public static CityTrafficVehicleSpec Get(string id)
        {
            // Named story cars are available on request, outside the random traffic pool.
            if (id == NikoSkyline) return Resources.Load<CityTrafficVehicleSpec>("TrafficVehicles/" + id);
            int index=System.Array.IndexOf(Ids,id); if(index<0)return null;
            if(definitions[index]==null)definitions[index]=Resources.Load<CityTrafficVehicleSpec>("TrafficVehicles/"+id);
            return definitions[index];
        }
        public static CityTrafficVehicleSpec ForVariant(int variant)=>Get(Ids[Mathf.Abs(variant)%Ids.Length]);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset(){for(int i=0;i<definitions.Length;i++)definitions[i]=null;}
    }
}

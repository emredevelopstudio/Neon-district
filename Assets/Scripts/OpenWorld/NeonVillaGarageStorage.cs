using System;
using System.Collections.Generic;
using UnityEngine;

// Central snapshot data only. Ownership remains in GarageVehicleCollection;
// entries beyond the physical bays remain selectable through either tablet.
public static class NeonVillaGarageStorage
{
    public const string PrimaryHomeId="sa_cala";
    [Serializable] public sealed class Home {public string homeId;public List<string> vehicles=new List<string>();public bool hasOwnership;public bool owned;}
    [Serializable] public sealed class State {public int version=1;public List<Home> homes=new List<Home>();public bool starterCaravan;public bool skylineAndM5Added;public bool audiRs6AndR8Added;public bool ferrariLaFerrariAdded;public bool porscheGt3Rs992Added;public bool gtrR35NismoAdded;public bool supraA80Added;}
    static State state=new State();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]static void Reset(){state=new State();}
    static bool KnownHome(string id)=>NeonPlayerPropertyCatalog.Find(id)!=null;
    static Home Find(string id)=>state.homes.Find(h=>h.homeId==id);
    public static bool UsesStarterCaravan => state.version >= 2 && state.starterCaravan;
    internal static State NewStarter()
    {
        var fresh = new State { version = 2, starterCaravan = true };
        foreach (var property in NeonPlayerPropertyCatalog.All)
            fresh.homes.Add(new Home { homeId = property.Id, hasOwnership = true, owned = property.StarterHome });
        return fresh;
    }
    public static bool IsOwned(string id)
    {
        var property=NeonPlayerPropertyCatalog.Find(id);if(property==null)return false;
        var home=Find(id);return home!=null&&home.hasOwnership?home.owned:property.InitiallyOwned;
    }
    public static void SetOwned(string id,bool owned)
    {
        if(!KnownHome(id))throw new ArgumentException("Unknown property");
        var home=Find(id);if(home==null){home=new Home{homeId=id};state.homes.Add(home);}
        home.hasOwnership=true;home.owned=owned;
    }
    public static List<string> Plan(string home,IReadOnlyList<string> owned,string incoming,int capacity,IReadOnlyList<string> preferred=null)
    {
        var ids=new List<string>();var old=Find(home);
        IEnumerable<string> source=old!=null?(IEnumerable<string>)old.vehicles:preferred??owned;
        foreach(string id in source)if(!string.IsNullOrEmpty(id) && Contains(owned,id) && !ids.Contains(id))ids.Add(id);
        // Existing second-villa saves predate these two included cars. Add
        // them once, keeping the previous ordering and overflow records.
        if(home==NeonMeditationVilla.PropertyId && old!=null && !state.skylineAndM5Added)
        {
            var additions=new List<string>();
            foreach(string id in new[]{"bmw_m5_f90","nissan_skyline_rb26"})
                if(Contains(owned,id)){ids.Remove(id);additions.Add(id);}
            // Reserve a bay for the entering vehicle as well as both additions.
            int reserved=additions.Count+(Contains(owned,incoming)&&!additions.Contains(incoming)?1:0);
            int insert=capacity>0?Mathf.Min(ids.Count,Mathf.Max(0,capacity-reserved)):ids.Count;
            foreach(string id in additions)ids.Insert(insert++,id);
        }
        // Upgrade saved second-villa layouts once, reserving a real bay for the R8.
        // Existing entries remain in the overflow list and remain owned.
        if(home==NeonMeditationVilla.PropertyId && old!=null && !state.audiRs6AndR8Added &&
           Contains(owned,"audi_r8_v10_gt"))
        {
            var additions=new[]{"audi_r8_v10_gt"};
            foreach(string id in additions) ids.Remove(id);
            int reserved=1+(Contains(owned,incoming)&&incoming!=additions[0]?1:0);
            int insert=capacity>0?Mathf.Min(ids.Count,Mathf.Max(0,capacity-reserved)):ids.Count;
            foreach(string id in additions) ids.Insert(insert++,id);
        }
        if(home==NeonMeditationVilla.PropertyId && old!=null && !state.ferrariLaFerrariAdded && Contains(owned,"ferrari_laferrari"))
        {
            ids.Remove("ferrari_laferrari");
            int reserved=1+(Contains(owned,incoming)&&incoming!="ferrari_laferrari"?1:0);
            int insert=capacity>0?Mathf.Min(ids.Count,Mathf.Max(0,capacity-reserved)):ids.Count;
            ids.Insert(insert,"ferrari_laferrari");
        }
        if(home==NeonMeditationVilla.PropertyId && old!=null && !state.porscheGt3Rs992Added && Contains(owned,"porsche_911_gt3_rs_992"))
        {
            ids.Remove("porsche_911_gt3_rs_992");
            int reserved=1+(Contains(owned,incoming)&&incoming!="porsche_911_gt3_rs_992"?1:0);
            int insert=capacity>0?Mathf.Min(ids.Count,Mathf.Max(0,capacity-reserved)):ids.Count;
            ids.Insert(insert,"porsche_911_gt3_rs_992");
        }
        if(home==NeonMeditationVilla.PropertyId && old!=null && !state.gtrR35NismoAdded && Contains(owned,GarageVehicleCollection.NismoId))
        {
            ids.Remove(GarageVehicleCollection.NismoId);
            int reserved=1+(Contains(owned,incoming)&&incoming!=GarageVehicleCollection.NismoId?1:0);
            int insert=capacity>0?Mathf.Min(ids.Count,Mathf.Max(0,capacity-reserved)):ids.Count;
            ids.Insert(insert,GarageVehicleCollection.NismoId);
        }
        if(home==NeonMeditationVilla.PropertyId && old!=null && !state.supraA80Added && Contains(owned,GarageVehicleCollection.SupraId))
        {
            ids.Remove(GarageVehicleCollection.SupraId);
            int reserved=1+(Contains(owned,incoming)&&incoming!=GarageVehicleCollection.SupraId?1:0);
            int insert=capacity>0?Mathf.Min(ids.Count,Mathf.Max(0,capacity-reserved)):ids.Count;
            ids.Insert(insert,GarageVehicleCollection.SupraId);
        }
#if UNITY_EDITOR || NEON_LOCAL_DEVELOPER
        if (NeonDeveloperMode.Active && home == NeonMeditationVilla.PropertyId)
            foreach (string id in owned)
                if (!ids.Contains(id)) ids.Add(id);
#endif
        if(Contains(owned,incoming))
        {
            int at=ids.IndexOf(incoming);if(at<0){ids.Add(incoming);at=ids.Count-1;}
            if(capacity>0 && at>=capacity){ids.RemoveAt(at);ids.Insert(capacity-1,incoming);}
        }
        return ids;
    }
    public static void Commit(string home,IReadOnlyList<string> visible,IReadOnlyList<string> owned)
    {
        if(!KnownHome(home))throw new ArgumentException("Unknown villa");
        var ids=new List<string>();foreach(string id in visible)if(Contains(owned,id)&&!ids.Contains(id))ids.Add(id);
        var old=Find(home);if(old!=null)foreach(string id in old.vehicles)if(Contains(owned,id)&&!ids.Contains(id))ids.Add(id);
        // Retain overflow records, including the seventh-slot Turbo S when a
        // later arrival uses that display bay. No vehicle is removed from ownership.
        if(home==PrimaryHomeId)foreach(string id in owned)if(!ids.Contains(id))ids.Add(id);
        if(old==null){old=new Home{homeId=home};state.homes.Add(old);}old.vehicles=ids;
        if(home==NeonMeditationVilla.PropertyId && Contains(owned,"bmw_m5_f90") && Contains(owned,"nissan_skyline_rb26") &&
           ids.Contains("bmw_m5_f90") && ids.Contains("nissan_skyline_rb26")) state.skylineAndM5Added=true;
        if(home==NeonMeditationVilla.PropertyId && Contains(visible,"ferrari_laferrari")) state.ferrariLaFerrariAdded=true;
        if(home==NeonMeditationVilla.PropertyId && Contains(visible,"porsche_911_gt3_rs_992")) state.porscheGt3Rs992Added=true;
        if(home==NeonMeditationVilla.PropertyId && Contains(visible,GarageVehicleCollection.NismoId)) state.gtrR35NismoAdded=true;
        if(home==NeonMeditationVilla.PropertyId && Contains(visible,GarageVehicleCollection.SupraId)) state.supraA80Added=true;
        if(home==NeonMeditationVilla.PropertyId && Contains(visible,"audi_r8_v10_gt"))
            state.audiRs6AndR8Added=true;
    }
    static bool Contains(IReadOnlyList<string> values,string id){if(values==null)return false;foreach(string value in values)if(value==id)return true;return false;}
    public static string Describe(string home,string id,int capacity)
    {
        var h=Find(home);int at=h!=null?h.vehicles.IndexOf(id):-1;
        return at>=0 && at<capacity?"Stellplatz "+(at+1).ToString("00"):"Sammlung · am Tablet verfügbar";
    }
    public static State Capture()=>JsonUtility.FromJson<State>(JsonUtility.ToJson(state));
    public static bool Validate(State data,IReadOnlyList<string> owned)
    {
        if(data==null)return true;if(data.version<1 || data.version>2 || data.homes==null || data.homes.Count>NeonPlayerPropertyCatalog.All.Count)return false;
        if(data.starterCaravan && (data.version!=2 || data.homes.Count!=NeonPlayerPropertyCatalog.All.Count))return false;
        var homes=new HashSet<string>();foreach(var home in data.homes)
        {
            if(home==null || !KnownHome(home.homeId) || !homes.Add(home.homeId) || home.vehicles==null || home.vehicles.Count>300)return false;
            if(data.starterCaravan && (!home.hasOwnership || home.homeId==NeonPlayerPropertyCatalog.StarterHomeId && !home.owned))return false;
            var ids=new HashSet<string>();foreach(string id in home.vehicles)if(string.IsNullOrEmpty(id)||!Contains(owned,id)||!ids.Add(id))return false;
        }return true;
    }
    public static void Restore(State data,IReadOnlyList<string> owned)
    {
        state=data==null?new State():JsonUtility.FromJson<State>(JsonUtility.ToJson(data));
        if(owned!=null)foreach(var home in state.homes)home.vehicles.RemoveAll(id=>!Contains(owned,id));
    }
}

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Exercise migration of an existing full second-villa garage without touching
// the player's save, then verify that each source model is available to load.
public static class NeonM5SkylineGarageValidation
{
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    public static void Run()
    {
        var original = NeonVillaGarageStorage.Capture();
        try
        {
            string home = NeonMeditationVilla.PropertyId;
            var owned = new List<string>{"bmw", "bmw_m8_f92", "porsche_911_gt2_rs", "mercedes_s65_w222", "c63_coupe", "bmw_m4_f82", "bmw_m5_f90", "nissan_skyline_rb26"};
            var saved = new NeonVillaGarageStorage.State();
            saved.homes.Add(new NeonVillaGarageStorage.Home {homeId=home, vehicles=new List<string>{"bmw_m8_f92", "porsche_911_gt2_rs", "mercedes_s65_w222", "c63_coupe", "bmw_m4_f82", "bmw"}});
            NeonVillaGarageStorage.Restore(saved,owned);
            var planned=NeonVillaGarageStorage.Plan(home,owned,"bmw",6);
            Require(planned.IndexOf("bmw_m5_f90")>=0 && planned.IndexOf("bmw_m5_f90")<6,"M5 not in physical garage");
            Require(planned.IndexOf("nissan_skyline_rb26")>=0 && planned.IndexOf("nissan_skyline_rb26")<6,"Skyline not in physical garage");
            Require(planned.IndexOf("bmw")>=0 && planned.IndexOf("bmw")<6,"incoming vehicle not in physical garage");
            foreach(var id in owned)Require(planned.Contains(id),"Lost owned vehicle: "+id);
            NeonVillaGarageStorage.Commit(home,planned.GetRange(0,6),owned);
            Require(NeonVillaGarageStorage.Capture().skylineAndM5Added,"migration not recorded");
            foreach(var id in new[]{"bmw_m5_f90","nissan_skyline_rb26"})
                Require(Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(id))!=null,"missing resource "+id);
            Debug.Log("M5 SKYLINE GARAGE VALIDATION PASS: existing full garage migrated with ownership retained, and both models load");
        }
        finally { NeonVillaGarageStorage.Restore(original,null); }
        EditorApplication.Exit(0);
    }
}
#endif

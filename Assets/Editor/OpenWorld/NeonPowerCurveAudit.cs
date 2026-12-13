#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public static class NeonPowerCurveAudit
{
    [Serializable] sealed class MotorRow {
        public string vehicle,part,variant;public int stage;public float ps,nm,mass,dragArea,brakeReferenceG,curvePeakPS;
    }
    [Serializable] sealed class Audit { public bool passed;public List<MotorRow> rows=new List<MotorRow>(); }
    public static void Run()
    {
        var audit=new Audit();
        foreach(string id in GarageVehicleCollection.StandardFleetIds) {
            var profile=NeonVehicleCalibration.ForVehicle(id);
            int[] levels=new int[NeonTuningProfile.CategoryCount];
            for(int i=0;i<levels.Length;i++)levels[i]=NeonTuningProfile.DefaultLevel(id,i);
            // Explicit stock replaces every catalogue engine share. An inherited
            // old part is not allowed to mask an ineffective new part in this audit.
            for(int i=NeonWorkshopCatalog.First;i<=NeonWorkshopCatalog.Exhaust;i++)levels[i]=1;
            float Resolve(string part,int stage,string variant) {
                var setup=NeonTuningProfile.PowertrainFromLevels(id,levels,true,0);
                if(!NeonPowertrainModel.TryResolve(setup,out var metrics))throw new InvalidOperationException("Invalid build "+id+" "+part);
                float peak=0;
                for(float rpm=0;rpm<=metrics.RedlineRpm;rpm+=5){float torque=metrics.TorqueNmAtRpm(rpm);peak=Mathf.Max(peak,torque*rpm*2f*Mathf.PI/60f/735.49875f);if(torque<0 || float.IsNaN(torque))throw new InvalidOperationException("Invalid torque");}
                if(Mathf.Abs(peak-metrics.PeakPowerPS)>.2f)throw new InvalidOperationException("Displayed/curve power mismatch "+id);
                audit.rows.Add(new MotorRow {vehicle=id,part=part,variant=variant,stage=stage,ps=metrics.PeakPowerPS,nm=metrics.PeakTorqueNm,mass=profile.massKg,dragArea=metrics.DragAreaM2,brakeReferenceG=NeonVehicleCalibration.BrakeReferenceG(id),curvePeakPS=peak});
                return metrics.PeakPowerPS;
            }
            float stock=Resolve("Serie",0,"Serie");
            for(int item=NeonWorkshopCatalog.First;item<=NeonWorkshopCatalog.Exhaust;item++) {
                int before=levels[item];
                var variants=NeonWorkshopCatalog.Get(item).Variants;
                float previous=stock;
                for(int index=1;index<variants.Length;index++) {
                    var v=variants[index];levels[item]=index+1;
                    float power=Resolve(NeonWorkshopCatalog.Get(item).Name,v.Stage,v.Name);
                    if(power<stock-.01f)throw new InvalidOperationException("Upgrade reduces power "+id+" "+v.Name);
                    // Compare turbo and compressor families separately; both
                    // must alter the actual curve while keeping one engine budget.
                    if(power<=stock+.001f)throw new InvalidOperationException("Ineffective engine part "+id+" "+v.Name);
                    if(item!=NeonWorkshopCatalog.Induction && power<previous-.01f)throw new InvalidOperationException("Non-monotonic tier "+id+" "+v.Name);
                    previous=power;
                }
                levels[item]=before;
            }
        }
        audit.passed=true;Directory.CreateDirectory("Projektmaterial/Leistung-Fahrphysik-20261108");
        File.WriteAllText("Projektmaterial/Leistung-Fahrphysik-20261108/Teile-Leistungskurven.json",JsonUtility.ToJson(audit,true));
        Debug.Log("POWER CURVE AUDIT PASS rows="+audit.rows.Count);
    }
}
#endif

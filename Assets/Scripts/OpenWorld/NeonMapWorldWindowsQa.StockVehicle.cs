using System;
using UnityEngine;

public sealed partial class NeonMapWorldWindowsQa
{
    VillaVehicleSelection stockQaSelection;
    void InitializeStockQaVehicle()
    {
        result.stockVehicleIsolation=NeonCityQaPlayerPrefs.Isolated;
        if(!result.stockVehicleIsolation)return;
        Require(NeonCityQaPlayerPrefs.LaunchValid,"Invalid stock QA launch: "+NeonCityQaPlayerPrefs.LaunchReason);
        stockQaSelection=car.GetComponent<VillaVehicleSelection>();
        PinCamera();
        result.initialVehicle=NeonCityQaVehicleWitness.Capture(car,cameraView);
        NeonCityQaVehicleWitness.AssertStock(result.initialVehicle,true);
        result.method+=" Explicit stock-Porsche process-memory preferences are seeded before Awake; native PlayerPrefs are never read/written by the audited city closure. Existing source car meshes/normal visual binders/controller/WheelColliders/preset values are retained. Source mesh reference/layout/index counts, stock loadout, physics configuration and actual camera are recorded before/after every Measure and immediately before every screenshot, outside measured intervals. Unreadable source geometry is reported explicitly, not claimed as a byte-content hash.";
    }
    void BeforeStockQaMeasure()
    {
        if(!result.stockVehicleIsolation)return;
        active.vehicleBefore=NeonCityQaVehicleWitness.Capture(car,cameraView);
        NeonCityQaVehicleWitness.AssertSameConfig(result.initialVehicle,active.vehicleBefore,true);
        NeonCityQaVehicleWitness.AssertCameraConfig(result.initialVehicle,active.vehicleBefore);
    }
    void AfterStockQaMeasure()
    {
        if(!result.stockVehicleIsolation)return;
        active.vehicleAfter=NeonCityQaVehicleWitness.Capture(car,cameraView);
        NeonCityQaVehicleWitness.AssertSameConfig(active.vehicleBefore,active.vehicleAfter,true);
        NeonCityQaVehicleWitness.AssertCameraConfig(active.vehicleBefore,active.vehicleAfter);
    }
    void BeforeStockQaPhoto()
    {
        if(!result.stockVehicleIsolation)return;
        active.vehiclePhoto=NeonCityQaVehicleWitness.Capture(car,cameraView);
        NeonCityQaVehicleWitness.AssertSameConfig(active.vehicleAfter??active.vehicleBefore??result.initialVehicle,active.vehiclePhoto,true);
        NeonCityQaVehicleWitness.AssertCameraConfig(active.vehicleAfter??active.vehicleBefore??result.initialVehicle,active.vehiclePhoto);
    }
    void AfterStockQaPhoto()
    {
        if(!result.stockVehicleIsolation)return;
        active.vehiclePhotoAfter=NeonCityQaVehicleWitness.Capture(car,cameraView);
        NeonCityQaVehicleWitness.AssertSameConfig(active.vehiclePhoto,active.vehiclePhotoAfter,true);
        NeonCityQaVehicleWitness.AssertCameraConfig(active.vehiclePhoto,active.vehiclePhotoAfter);
    }
    string StockQaVehicleFailure()
    {
        if(!result.stockVehicleIsolation)return null;
        if(!NeonCityQaPlayerPrefs.Isolated||!NeonCityQaPlayerPrefs.LaunchValid||NeonCityQaPlayerPrefs.ForwardedCalls!=0)return "City QA preference isolation changed";
        if(stockQaSelection==null||stockQaSelection.ActiveVehicleId!=NeonCityQaPlayerPrefs.VehicleId)return "Actual selected stock Porsche changed";
        return null;
    }
}

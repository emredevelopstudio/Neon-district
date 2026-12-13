using System;
using UnityEngine;

namespace NeonDistrict.LivingCity
{
    public enum CityTrafficLampKind { Headlight, Tail, Brake, Reverse, IndicatorLeft, IndicatorRight }
    [Serializable]
    public sealed class CityTrafficLampBinding
    {
        public string RendererPath;
        public CityTrafficLampKind Kind;
        public Material OffMaterial, OnMaterial;
    }
    // Prepared vehicle-only data. It never inherits from, or loads, a garage vehicle.
    public sealed class CityTrafficVehicleSpec : ScriptableObject
    {
        public string Id, DisplayName;
        public GameObject Prefab;
        public Vector3 Size;
        public float Mass=1450f, WheelRadius=.34f, Wheelbase=2.65f;
        // FL, FR, RL, RR in the normalised model's chassis reference frame.
        public Vector3[] WheelPositions=new Vector3[4];
        public string[] WheelPaths={"Wheel_FL","Wheel_FR","Wheel_RL","Wheel_RR"};
        public string BodyRendererPath;
        public int PaintMaterialSlot;
        public Material[] PaintVariants;
        public CityTrafficLampBinding[] Lamps;
        public AudioClip EngineLoop;
    }
}

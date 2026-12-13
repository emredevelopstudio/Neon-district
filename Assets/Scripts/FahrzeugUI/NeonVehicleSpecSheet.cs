using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// Read-only vehicle data for the garage showroom. Everything that the game
// simulates (power, torque, mass, drivetrain, gears, 0-100, Vmax, braking,
// PI) is read from the installed configuration through NeonVehiclePerformance,
// so workshop upgrades change the shown values. Only descriptive series facts
// the physics does not model (body style, engine layout, displacement, gearbox
// type, tyre sizes, brake hardware) live in the table below. Unknown facts stay
// null and are shown as "k. A." instead of being invented.
public static class NeonVehicleSpecSheet
{
    public sealed class Series
    {
        public readonly string Maker, Model, Body, Layout, Aspiration, Gearbox, TyresFront, TyresRear, Brakes;
        public readonly int DisplacementCc;
        internal Series(string maker, string model, string body, string layout, int cc, string aspiration,
            string gearbox, string front, string rear, string brakes = null)
        {
            Maker = maker; Model = model; Body = body; Layout = layout; DisplacementCc = cc; Aspiration = aspiration;
            Gearbox = gearbox; TyresFront = front; TyresRear = rear; Brakes = brakes;
        }
    }

    // Series (factory) facts for the stock variant the calibration models.
    private static readonly Dictionary<string, Series> Table = new Dictionary<string, Series>(StringComparer.Ordinal)
    {
        // GTS engine, mass and Cup tyres; the game keeps the six-speed ratios.
        { "bmw", new Series("BMW", "M3 GTS (E92)", "Sportcoupé", "V8", 4361, "Saugmotor", "Schaltgetriebe", "255/35 R19", "285/30 R19") },
        // The C63 variant is not confirmed by the calibration notes; do not
        // claim a displacement or tyre size for it.
        { "c63_coupe", new Series("Mercedes-AMG", "C 63 Coupé", "Sportcoupé", "V8", 0, "Biturbo", "Automatik (AMG Speedshift MCT)", null, null) },
        { "bmw_m4_f82", new Series("BMW", "M4 Coupé (F82)", "Sportcoupé", "Reihensechszylinder", 2979, "Biturbo", "Schaltgetriebe", "255/40 R18", "275/40 R18") },
        { "bmw_m4_g82", new Series("BMW", "M4 Competition Coupé (G82)", "Sportcoupé", "Reihensechszylinder", 2993, "Biturbo", "Automatik (M Steptronic)", "275/35 R19", "285/30 R20") },
        { "bugatti_chiron", new Series("Bugatti", "Chiron", "Hypersportwagen", "W16", 7993, "Quad-Turbo", "Doppelkupplung (DSG)", "285/30 R20", "355/25 R21", "Carbon-Keramik") },
        { "lamborghini_svj", new Series("Lamborghini", "Aventador SVJ", "Supersportwagen", "V12", 6498, "Saugmotor", "Automatisiert (ISR)", "255/30 R20", "355/25 R21", "Carbon-Keramik") },
        { "porsche_911_turbo_s", new Series("Porsche", "911 Turbo S (992)", "Sportwagen", "Boxer-Sechszylinder", 3745, "Biturbo", "Doppelkupplung (PDK)", "255/35 R20", "315/30 R21", "Carbon-Keramik (PCCB)") },
        { "bmw_m8_f92", new Series("BMW", "M8 Coupé (F92)", "Gran Turismo", "V8", 4395, "Biturbo", "Automatik (M Steptronic)", "275/35 R20", "285/35 R20") },
        { "porsche_911_gt2_rs", new Series("Porsche", "911 GT2 RS (991.2)", "Sportwagen", "Boxer-Sechszylinder", 3800, "Biturbo", "Doppelkupplung (PDK)", "265/35 R20", "325/30 R21", "Carbon-Keramik (PCCB)") },
        { "bmw_m5_f90", new Series("BMW", "M5 (F90)", "Sportlimousine", "V8", 4395, "Biturbo", "Automatik (M Steptronic)", "275/40 R19", "285/40 R19") },
        { "nissan_skyline_rb26", new Series("Nissan", "Skyline GT-R (R34)", "Sportcoupé", "Reihensechszylinder", 2568, "Biturbo", "Schaltgetriebe", "245/40 R18", "245/40 R18") },
        { "nissan_gtr_r35_nismo", new Series("Nissan", "GT-R (R35)", "Sportcoupé", "V6", 3799, "Biturbo", "Doppelkupplung", "255/40 R20", "285/35 R20") },
        { "toyota_supra_a80", new Series("Toyota", "Supra Turbo (A80)", "Sportcoupé", "Reihensechszylinder", 2997, "Biturbo", "Schaltgetriebe", "235/45 R17", "255/40 R17") },
        { "audi_r8_v10_gt", new Series("Audi", "R8 V10 GT RWD", "Supersportwagen", "V10", 5204, "Saugmotor", "Doppelkupplung (S tronic)", "245/30 R20", "305/30 R20", "Carbon-Keramik") },
        { "ferrari_laferrari", new Series("Ferrari", "LaFerrari", "Hypersportwagen", "V12 + Elektromotor", 6262, "Saugmotor + HY-KERS", "Doppelkupplung", "265/30 R19", "345/30 R20", "Carbon-Keramik") },
        { MercedesAmgGt63Visuals.Id, new Series("Mercedes-AMG", "GT 63 S 4-Türer Coupé", "Gran Turismo", "V8", 3982, "Biturbo", "Automatik (AMG Speedshift MCT)", "265/40 R20", "295/35 R20") },
        { "porsche_911_gt3_rs_992", new Series("Porsche", "911 GT3 RS (992)", "Sportwagen", "Boxer-Sechszylinder", 3996, "Saugmotor", "Doppelkupplung (PDK)", "275/35 R20", "335/30 R21") },
    };

    public static bool HasSeries(string id) => id != null && Table.ContainsKey(id);

    public static Series SeriesFor(string id)
    {
        if (id != null && Table.TryGetValue(id, out var series)) return series;
        return new Series(null, id ?? "Unbekannt", null, null, 0, null, null, null, null);
    }

    public static string FullName(string id)
    {
        var s = SeriesFor(id);
        return string.IsNullOrEmpty(s.Maker) ? s.Model : s.Maker + " " + s.Model;
    }

    // One immutable, fully computed snapshot per vehicle and refresh.
    public sealed class Snapshot
    {
        public string Id;
        public Series Series;
        public bool Valid;
        public string Error;
        public int PI, StockPI;
        public string ClassLabel, StockClassLabel;
        public float PowerPS, PowerKw, TorqueNm, MassKg, ZeroTo100, TopSpeedKmh, BrakingG, CorneringG;
        public float StockPowerPS, StockZeroTo100, StockTopSpeedKmh, StockBrakingG;
        public float PowerRpm, TorqueRpm, RedlineRpm;
        public int Gears, InstalledParts;
        public bool Awd, StockAwd, ForcedInduction;
        public float KgPerPS => PowerPS > 1f ? MassKg / PowerPS : 0f;
        // 0-100 ratings over the game's own range (not a physical unit).
        public float Acceleration01 => Mathf.Clamp01((7.6f - ZeroTo100) / 5.4f);
        public float Speed01 => Mathf.Clamp01((TopSpeedKmh - 140f) / 290f);
        public float Braking01 => Mathf.Clamp01((BrakingG - .80f) / .62f);
        public float StockAcceleration01 => Mathf.Clamp01((7.6f - StockZeroTo100) / 5.4f);
        public float StockSpeed01 => Mathf.Clamp01((StockTopSpeedKmh - 140f) / 290f);
        public float StockBraking01 => Mathf.Clamp01((StockBrakingG - .80f) / .62f);
        public bool Tuned => InstalledParts > 0 || PI != StockPI;
    }

    public static Snapshot Read(string id)
    {
        var snap = new Snapshot { Id = id, Series = SeriesFor(id) };
        try
        {
            var build = NeonVehiclePerformance.SavedBuild(id);
            var rating = NeonVehiclePerformance.Evaluate(build);
            // Stock reference = the same car with every workshop category at
            // its factory default (ride height, drivetrain, neutral setup).
            var defaults = new int[NeonTuningProfile.CategoryCount];
            for (int i = 0; i < defaults.Length; i++) defaults[i] = NeonTuningProfile.DefaultLevel(id, i);
            var stockBuild = NeonVehiclePerformance.StockBuild(id);
            NeonVehiclePerformance.SetChassis(stockBuild, defaults);
            var stock = NeonVehiclePerformance.Evaluate(stockBuild);
            snap.PI = rating.PI; snap.ClassLabel = rating.Label;
            snap.StockPI = stock.PI; snap.StockClassLabel = stock.Label;
            snap.PowerKw = rating.PowerKw; snap.PowerPS = rating.PowerKw / NeonPowertrainModel.PsToKw;
            snap.TorqueNm = rating.TorqueNm; snap.MassKg = rating.MassKg;
            snap.ZeroTo100 = rating.AccelerationSeconds; snap.TopSpeedKmh = rating.TopSpeedKmh;
            snap.BrakingG = rating.BrakingG; snap.CorneringG = rating.CorneringG;
            snap.StockPowerPS = stock.PowerKw / NeonPowertrainModel.PsToKw;
            snap.StockZeroTo100 = stock.AccelerationSeconds; snap.StockTopSpeedKmh = stock.TopSpeedKmh;
            snap.StockBrakingG = stock.BrakingG;
            snap.Gears = build.GearCount;
            snap.Awd = build.Drivetrain == PrototypeCarController.DrivetrainMode.Awd;
            snap.StockAwd = stockBuild.Drivetrain == PrototypeCarController.DrivetrainMode.Awd;
            if (NeonVehicleCalibration.TryForVehicle(id, out var calibration))
            {
                snap.ForcedInduction = calibration.usesForcedInduction;
                // Series curve anchors; replaced below by the installed curve when available.
                snap.RedlineRpm = calibration.redlineRpm;
                snap.TorqueRpm = calibration.peakFromRpm;
                snap.PowerRpm = calibration.powerFromRpm;
            }
            int[] levels = NeonTuningProfile.ReadSavedLevels(id);
            if (levels != null)
                for (int i = 0; i < levels.Length && i < defaults.Length; i++) if (levels[i] != defaults[i]) snap.InstalledParts++;
            // Peak positions on the installed curve; unavailable for the
            // historical legacy arithmetic, which has no torque curve.
            if (build.ComponentMotor && NeonPowertrainModel.TryResolve(build.Motor, out PowertrainMetrics motor))
            {
                snap.RedlineRpm = motor.RedlineRpm;
                float bestTorque = 0f, bestPower = 0f;
                for (float rpm = 1000f; rpm <= motor.RedlineRpm; rpm += 50f)
                {
                    float torque = motor.TorqueNmAtRpm(rpm);
                    if (torque > bestTorque + .5f) { bestTorque = torque; snap.TorqueRpm = rpm; }
                    float power = torque * rpm;
                    if (power > bestPower) { bestPower = power; snap.PowerRpm = rpm; }
                }
            }
            snap.Valid = true;
        }
        catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException ||
                                          exception is NullReferenceException || exception is IndexOutOfRangeException)
        {
            snap.Valid = false; snap.Error = exception.Message;
        }
        return snap;
    }

    // ---- formatting (German) ----
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    public static string Number(float value, string format) => value.ToString(format, German);
    public static string OrUnknown(string value) => string.IsNullOrEmpty(value) ? "k. A." : value;
    public static string Drivetrain(bool awd) => awd ? "Allradantrieb" : "Hinterradantrieb";
    public static string Displacement(Series s) => s.DisplacementCc > 0 ? Number(s.DisplacementCc, "#,0") + " cm³" : "k. A.";
    public static string Engine(Series s, Snapshot snap)
    {
        string layout = string.IsNullOrEmpty(s.Layout) ? "Motor" : s.Layout;
        string aspiration = !string.IsNullOrEmpty(s.Aspiration) ? s.Aspiration : snap != null && snap.ForcedInduction ? "Turbo" : null;
        return aspiration == null ? layout : layout + " · " + aspiration;
    }
}

using System;
using UnityEngine;

// Optical calibration belongs to a model. Geometry remains the model's original
// lens/guide polygons in NeonVehicleLightingSystem and its existing adapters.
public sealed class NeonVehicleLightProfile
{
    public readonly string Id, Signature, Reference;
    public readonly bool HasDrl, SequentialIndicators;
    public readonly Color BeamColour;
    public readonly float LowRange, HighRange, LowAngle, HighAngle;
    public readonly float LowPower, HighPower;
    // Local fraction of the existing left combination lamp, used only when
    // an export has no separately named fog chamber. It adds no external lens.
    public Rect CombinationFogRegion
    {
        get
        {
            switch(Id)
            {
                case "bmw_m3_e46":
                case "bmw":return new Rect(.02f,.36f,.30f,.40f);
                case "c63_coupe":return new Rect(.05f,.22f,.24f,.42f);
                case "bmw_m4_f82":return new Rect(.04f,.55f,.26f,.32f);
                case "bmw_m4_g82":return new Rect(.02f,.15f,.23f,.65f);
                case "lamborghini_svj":return new Rect(.05f,.1f,.35f,.75f);
                case "bugatti_chiron":return new Rect(.28f,0,.12f,1);
                case "porsche_911_turbo_s":return new Rect(.02f,.15f,.25f,.60f);
                case "bmw_m8_f92":return new Rect(.04f,.05f,.30f,.70f);
                case "porsche_911_gt2_rs":return new Rect(0,.1f,.22f,.65f);
                case "bmw_m5_f90":return new Rect(.05f,.15f,.25f,.45f);
                case "audi_r8_v10_gt":return new Rect(.02f,0,.23f,1);
                default:return new Rect(0,0,.25f,.5f);
            }
        }
    }
    public static bool BlinkOn => BlinkPhase < .5f;
    public static float BlinkPhase => Mathf.Repeat(Time.time,2f/3f)/(2f/3f);

    NeonVehicleLightProfile(string id,string signature,string reference,bool drl,
        float low,float high,float spread,float highSpread,bool sequential=false,bool halogen=false)
    {
        Id=id;Signature=signature;Reference=reference;HasDrl=drl;SequentialIndicators=sequential;
        LowRange=low;HighRange=high;LowAngle=spread;HighAngle=highSpread;
        LowPower=1400;HighPower=2700;
        BeamColour=id=="nissan_skyline_rb26"?new Color(1f,.99f,.97f):halogen?new Color(1f,.93f,.82f):new Color(1f,.99f,.98f);
    }
    static readonly NeonVehicleLightProfile[] profiles = {
        // NeonE46 renders the model-specific lamps. Keep the production BMW beam calibration.
        new NeonVehicleLightProfile("bmw_m3_e46","E46: original projector and rear light meshes","NeonE46",true,75,130,52,29),
        new NeonVehicleLightProfile("bmw","E92 GTS: corona rings; separate horizontal red guides and brake chambers","https://www.press.bmwgroup.com/belux/photo/detail/P90215432/E92-BMW-M3-GTS-04-2016?language=nl",true,75,130,52,29),
        new NeonVehicleLightProfile("c63_coupe","C205: swept eyebrow; two curved rear light guides","https://media.mbusa.com/news/the-new-2017-mercedes-amg-c63-coupe-the-sportiest-c-class-ever",true,80,140,54,28),
        new NeonVehicleLightProfile("bmw_m4_f82","F82: twin corona optics and original split L rear guides","https://www.press.bmwgroup.com/global/article/detail/T0159784EN/the-new-bmw-m3-sedan-and-new-bmw-m4-coupe?language=en",true,78,135,52,28),
        new NeonVehicleLightProfile("bmw_m4_g82","G82 pre-LCI: angular twin front guides and split L rear lamps","https://www.press.bmwgroup.com/usa/article/detail/T0317577EN_US/the-new-2021-bmw-m3-sedan-and-m4-coupe?language=en_US",true,85,150,54,27),
        new NeonVehicleLightProfile("lamborghini_svj","SVJ: original Y front/rear LED elements","https://www.lamborghini.com/en-en/models/aventador/aventador-svj",true,78,135,50,28),
        new NeonVehicleLightProfile("bugatti_chiron","Chiron: eight square front optical units and continuous thin rear guide","https://newsroom.bugatti.com/en/press-releases/geneva-international-motor-show-2016",true,90,155,54,27),
        new NeonVehicleLightProfile("porsche_911_turbo_s","992 Turbo S: four-point front optics, continuous original rear guide","https://newsroom.porsche.com/en/2020/products/porsche-new-911-turbo-s-coupe-cabriolet-top-of-the-range-premiere-20110.html",true,85,145,54,28),
        new NeonVehicleLightProfile("bmw_m8_f92","F92: double angular front guides and narrow sweeping rear guides","https://www.press.bmwgroup.com/india/photo/detail/P90388660/The-first-ever-BMW-M8-Coupe-05-2020",true,85,150,54,27),
        new NeonVehicleLightProfile("porsche_911_gt2_rs","991.2 GT2 RS: four-point front optics and two slim original rear clusters","https://newsroom.porsche.com/en_US/media-resources/press-kits.html",true,80,140,52,28),
        new NeonVehicleLightProfile("porsche_911_gt3_rs_992","992 GT3 RS: four-point front LEDs and continuous original rear guide","https://newsroom.porsche.com/en/2022/products/porsche-911-gt3-rs-world-premiere-29177.html",true,85,145,54,28),
        new NeonVehicleLightProfile("bmw_m5_f90","F90: original twin front guides and split L rear signature","https://www.press.bmwgroup.com/usa/article/detail/T0273727EN_US/the-all-new-2018-bmw-m5%3A-the-quintessential-high-performance-sedan",true,82,145,54,28),
        new NeonVehicleLightProfile("nissan_skyline_rb26","BNR34: reflector/projector front; four red circular rear units","https://www.nissan-global.com/EN/HERITAGE_COLLECTION/skyline_gt-r_2000.html",false,75,125,48,30),
        new NeonVehicleLightProfile("nissan_gtr_r35_nismo","R35: projector headlamps and four original circular rear lenses","https://usa.nissannews.com/en-US/releases/us-2015-nissan-gt-r-press-kit",true,78,135,52,28),
        new NeonVehicleLightProfile("toyota_supra_a80","A80: original projector lenses and separate rear lamp chambers","https://media.toyota.co.uk/wp-content/uploads/sites/5/pdf/Supra-Gen4-UK-launch-pack-1993.pdf",false,75,125,48,30),
        new NeonVehicleLightProfile("audi_r8_v10_gt","R8 2023: angular front/rear guides and inside-to-outside amber sweep","https://www.audi-technology-portal.de/en/electrics-electronics/lighting-technology/audi-r8-v10-plus-led-headlights-with-audi-laser-light",true,85,150,52,27,sequential:true),
        new NeonVehicleLightProfile(MercedesAmgGt63Visuals.Id,"X290: LED torch contour, twin MULTIBEAM projectors; slim split LED rear lamps","Mercedes-AMG GT 4-Door Coupe press kit 2018, group-media.mercedes-benz.com",true,90,155,56,27),
        new NeonVehicleLightProfile("ferrari_laferrari","LaFerrari: vertical front LED elements and circular red rear lamps","https://www.ferrari.com/en-EN/auto/laferrari",true,78,135,50,29)
    };
    public static NeonVehicleLightProfile For(string id)
    {
        foreach(var profile in profiles)if(profile.Id==id)return profile;
        throw new ArgumentException("No lighting profile for vehicle: "+id);
    }
}

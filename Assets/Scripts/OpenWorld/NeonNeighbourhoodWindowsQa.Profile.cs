using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public sealed partial class NeonNeighbourhoodWindowsQa
{
    IEnumerator ProfileWorld()
    {
        var positions=new[]{new Vector3(3.5f,0,-20),new Vector3(-246.5f,0,-175),new Vector3(-1996.5f,0,1451)};
        var cameras=new[]{new Vector3(6.5f,1.7f,-17),new Vector3(-246.5f,1.7f,-175),new Vector3(-1996.5f,1.7f,1451)};
        var targets=new[]{new Vector3(-27,6.6f,2),new Vector3(-205,7,-160),new Vector3(-2050,4.2f,1484)};
        string[] places={"Villa","Wohnblock","Wohnhof"};
        var pipeline=QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
        var vegetation=typeof(NeonPerformanceQa).GetProperty("HideVegetation",BindingFlags.Static|BindingFlags.NonPublic);
        for(int site=0;site<places.Length;site++)
        {
            yield return Place(positions[site]);
            var district=new List<Renderer>();var displays=new List<Renderer>();var additions=new List<Renderer>();
            foreach(var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if(r.name.StartsWith("City40 ",StringComparison.Ordinal)||r.name.StartsWith("Distant avenue",StringComparison.Ordinal))district.Add(r);
                for(Transform p=r.transform;p!=null;p=p.parent)
                    if(p.name.StartsWith("Villa parked - ",StringComparison.Ordinal) || p.name.StartsWith("Meditation parked - ",StringComparison.Ordinal)){displays.Add(r);break;}
                if(r.transform.parent!=null && (r.transform.parent.name=="Villa district exterior details" || r.transform.parent.name=="Exterior fine fittings LOD"))additions.Add(r);
            }
            Report($"ISOLATION {places[site]} districtRenderers={district.Count}, parkedRenderers={displays.Count}, villaAdditionRenderers={additions.Count}, LODBias={QualitySettings.lodBias}");
            yield return Photo(places[site]+"-00-Full",positions[site],cameras[site],targets[site]);
            foreach(var r in district)r.forceRenderingOff=true;
            yield return Photo(places[site]+"-01-NoDistrict",positions[site],cameras[site],targets[site]);
            foreach(var r in district)r.forceRenderingOff=false;
            var shadows=new ShadowCastingMode[district.Count];
            for(int i=0;i<district.Count;i++){shadows[i]=district[i].shadowCastingMode;district[i].shadowCastingMode=ShadowCastingMode.Off;}
            yield return Photo(places[site]+"-02-NoDistrictShadows",positions[site],cameras[site],targets[site]);
            for(int i=0;i<district.Count;i++)district[i].shadowCastingMode=shadows[i];
            foreach(var r in displays)r.forceRenderingOff=true;
            yield return Photo(places[site]+"-03-NoParkedCars",positions[site],cameras[site],targets[site]);
            foreach(var r in displays)r.forceRenderingOff=false;
            vegetation.SetValue(null,true);
            yield return Photo(places[site]+"-04-NoVegetation",positions[site],cameras[site],targets[site]);
            vegetation.SetValue(null,false);
            float distance=pipeline.shadowDistance;pipeline.shadowDistance=0;
            yield return Photo(places[site]+"-05-NoShadows",positions[site],cameras[site],targets[site]);
            pipeline.shadowDistance=distance;
            int lights=pipeline.maxAdditionalLightsCount;pipeline.maxAdditionalLightsCount=0;
            yield return Photo(places[site]+"-06-NoAdditionalLights",positions[site],cameras[site],targets[site]);
            pipeline.maxAdditionalLightsCount=lights;
            foreach(var r in additions)r.forceRenderingOff=true;
            yield return Photo(places[site]+"-07-NoVillaAdditions",positions[site],cameras[site],targets[site]);
            foreach(var r in additions)r.forceRenderingOff=false;
            yield return Photo(places[site]+"-08-FullRepeat",positions[site],cameras[site],targets[site]);
        }
    }
}

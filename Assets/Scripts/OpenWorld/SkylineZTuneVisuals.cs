using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Appearance and original wheel groups of the supplied Z-Tune export.
public sealed class SkylineZTuneVisuals : MonoBehaviour
{
    readonly List<Material> ownedMaterials = new List<Material>();
    readonly List<NeonWheelVisualPose> wheelPoses = new List<NeonWheelVisualPose>();
    public int ConnectedWheelCount => wheelPoses.Count;
    public void ConfigureAppearance()
    {
        Material glazing = null;
        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
        {
            string name=renderer.name;
            if (name.StartsWith("r3n:Engine_Geo_",StringComparison.OrdinalIgnoreCase)) { renderer.enabled=false; continue; }
            var mats=renderer.sharedMaterials;
            for(int i=0;i<mats.Length;i++)
            {
                var m=mats[i];if(m==null)continue;
                if(m.name.IndexOf("2002Window_Material",StringComparison.OrdinalIgnoreCase)>=0)
                {
                    if(glazing==null)
                    {
                        var template=Resources.Load<Material>("NeonAutomotiveGlazing");
                        if(template==null){Debug.LogWarning("Skyline Z-Tune glass template missing");continue;}
                        glazing=new Material(template){name="Skyline Z-Tune clear glazing"};
                        glazing.SetColor("_BaseColor",new Color(.72f,.82f,.9f,.15f));
                        glazing.SetColor("_Color",new Color(.72f,.82f,.9f,.15f));
                        glazing.SetFloat("_Cull",(float)CullMode.Off);ownedMaterials.Add(glazing);
                    }
                    mats[i]=glazing;
                }
            }
            renderer.sharedMaterials=mats;
        }
    }
    public void Configure(PrototypeCarController car)
    {
        ConfigureAppearance();
        if(car==null || car.wheels==null || car.wheels.Length!=4)return;
        var groups=new List<Transform>();
        foreach(var t in GetComponentsInChildren<Transform>(true))
            if(t.name=="W1" || t.name=="W2" || t.name=="W3" || t.name=="W4")groups.Add(t);
        if(groups.Count!=4){Debug.LogWarning("Skyline Z-Tune: expected four original wheel groups, got "+groups.Count);return;}
        var used=new HashSet<Transform>();
        foreach(var wheel in car.wheels)
        {
            var wc=wheel?.collider;if(wc==null)continue;
            Vector3 target=wc.transform.TransformPoint(wc.center);Transform best=null;float distance=float.MaxValue;
            foreach(var group in groups)
            {
                if(used.Contains(group))continue;
                Renderer rim=null;
                foreach(var r in group.GetComponentsInChildren<Renderer>(true))
                    if(r.name.StartsWith("WHEEL18 x 10.5J",StringComparison.OrdinalIgnoreCase) && r.name.EndsWith("Nismo alloy_0",StringComparison.OrdinalIgnoreCase)){rim=r;break;}
                if(rim==null)continue;Vector3 d=rim.bounds.center-target;d.y=0;
                if(d.sqrMagnitude<distance){distance=d.sqrMagnitude;best=group;}
            }
            if(best==null || distance>.25f){Debug.LogWarning("Skyline Z-Tune: unable to match wheel group");continue;}
            used.Add(best);
            var steer=new GameObject("Z-Tune wheel steering").transform;steer.SetParent(transform,false);steer.position=target;
            var roll=new GameObject("Z-Tune wheel rotation").transform;roll.SetParent(steer,false);
            best.SetParent(roll,true);
            wheelPoses.Add(new NeonWheelVisualPose(wc,steer,roll));
        }
        Debug.Log("Skyline Z-Tune wheel groups connected="+wheelPoses.Count);
    }
    void LateUpdate(){foreach(var p in wheelPoses)p.Update();}
    void OnDestroy(){foreach(var m in ownedMaterials)if(m!=null)Destroy(m);}
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Presentation of the supplied LaFerrari asset. Original wheel geometry stays intact.
public sealed class FerrariLaFerrariVisuals : MonoBehaviour
{
    sealed class Wheel { public WheelCollider collider; public Transform steer, roll; public NeonWheelVisualPose pose; }
    readonly List<Wheel> wheels = new List<Wheel>();
    readonly Dictionary<Material,Material> copies = new Dictionary<Material,Material>();
    public int ConnectedWheelCount => wheels.Count;

    public void ConfigureAppearance()
    {
        Material glass = Resources.Load<Material>("NeonVillaOutlookGlass");
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            var slots = renderer.sharedMaterials; bool changed = false;
            for (int i=0; i<slots.Length; i++)
            {
                var source=slots[i]; if(source==null) continue;
                string n=source.name.ToLowerInvariant();
                foreach(string key in new[]{"baseColorTexture","metallicRoughnessTexture","normalTexture"})
                    if(source.HasProperty(key) && source.GetTexture(key) is Texture texture && texture.mipmapCount>1)
                    { texture.filterMode=FilterMode.Trilinear; texture.anisoLevel=Mathf.Max(texture.anisoLevel,8); }
                bool window=n=="glasses" || n=="engine_glass";
                bool paint=n=="body", carbon=n=="carbon_fiber";
                bool trim = !NeonFleetLedWindowsQa.UseOriginalMaterials && (n is "interior_2.001" or "material.009");
                bool instruments = NeonWorldQualityPackage.Enabled && n == "inside_stickers";
                bool controls = NeonWorldQualityPackage.Enabled && n == "sreerean_wheel_buttons";
                if(!window&&!paint&&!carbon&&!trim&&!instruments&&!controls) continue;
                if(!copies.TryGetValue(source,out Material copy))
                {
                    if(window && glass!=null)
                    {
                        copy = NeonWorldQualityPackage.Enabled ? NeonAutomotiveGlass.Create(source.name,
                            new Color(.10f,.14f,.17f,n=="glasses"?.10f:.15f), .91f, CullMode.Back) : null;
                        if(copy == null) copy=new Material(glass){name=source.name};
                        if(!NeonWorldQualityPackage.Enabled)
                        {
                        copy.SetColor("_BaseColor",new Color(.20f,.23f,.26f,n=="glasses"?.20f:.27f));
                        copy.SetFloat("_Surface",1);copy.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);
                        copy.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);copy.SetFloat("_ZWrite",0);
                        copy.SetFloat("_Cull",(float)CullMode.Off);copy.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        copy.SetOverrideTag("RenderType","Transparent");copy.renderQueue=(int)RenderQueue.Transparent;
                        }
                    }
                    else
                    {
                        copy=new Material(source){name=source.name};
                        if(copy.HasProperty("roughnessFactor"))copy.SetFloat("roughnessFactor",trim ? .64f : paint?.22f:.28f);
                        if(paint&&copy.HasProperty("metallicFactor"))copy.SetFloat("metallicFactor",.16f);
                        if (trim)
                        {
                            copy.name = source.name + " cabin graphite";
                            copy.SetFloat("metallicFactor", 0f);
                            copy.SetColor("baseColorFactor", n == "interior_2.001" ? new Color(.11f,.10f,.087f,1f) :
                                new Color(.080f,.077f,.069f,1f));
                            if(NeonWorldQualityPackage.Enabled)
                                copy.SetColor("baseColorFactor",n=="interior_2.001" ? new Color(.18f,.17f,.15f,1) : new Color(.12f,.115f,.105f,1));
                        }
                        if(NeonWorldQualityPackage.Enabled && carbon && copy.HasProperty("metallicFactor"))
                            copy.SetFloat("metallicFactor",.06f);
                        if(controls)
                        {
                            copy.SetFloat("metallicFactor",0);
                            copy.SetFloat("roughnessFactor",.65f);
                            copy.SetColor("baseColorFactor",new Color(.035f,.038f,.042f,1));
                        }
                        if(instruments)
                        {
                            // The supplied gauge/legend atlas was a metal with
                            // no backlight. Keep its UVs and original pixels.
                            copy.SetFloat("metallicFactor",0);
                            copy.SetFloat("roughnessFactor",.6f);
                            copy.SetColor("baseColorFactor",Color.white);
                            if(copy.HasProperty("emissiveTexture") && copy.HasProperty("baseColorTexture"))
                                copy.SetTexture("emissiveTexture",copy.GetTexture("baseColorTexture"));
                            if(copy.HasProperty("emissiveFactor"))copy.SetColor("emissiveFactor",new Color(.14f,.14f,.14f,1));
                            copy.EnableKeyword("_EMISSIVE");
                        }
                        // The supplied base colour is pink under game lighting;
                        // keep the glTF clearcoat and use a saturated Ferrari red.
                        if(paint&&copy.HasProperty("baseColorFactor"))copy.SetColor("baseColorFactor",new Color(.68f,.012f,.006f,1f));
                    }
                    copies.Add(source,copy);
                }
                if(window)renderer.shadowCastingMode=ShadowCastingMode.Off;
                slots[i]=copy;changed=true;
            }
            if(changed)renderer.sharedMaterials=slots;
        }
    }
    public void Configure(PrototypeCarController car)
    {
        ConfigureAppearance();
        if(car==null || car.wheels==null || car.wheels.Length!=4) return;
        var groups=new Transform[4];
        foreach(Transform t in GetComponentsInChildren<Transform>(true))
            for(int j=0;j<4;j++) if(t.name.StartsWith("tire "+(j+1)+"_",StringComparison.OrdinalIgnoreCase) && t.parent!=null && !t.parent.name.StartsWith("tire ",StringComparison.OrdinalIgnoreCase)) groups[j]=t;
        var centers=new Vector3[4];
        for(int i=0;i<4;i++)
        {
            if(groups[i]==null){Debug.LogWarning("LaFerrari missing source wheel "+(i+1));return;}
            var renderers=groups[i].GetComponentsInChildren<Renderer>();
            if(renderers.Length==0)return;
            Bounds b=renderers[0].bounds;foreach(var r in renderers)b.Encapsulate(r.bounds);centers[i]=b.center;
        }
        var match=new int[4];var remaining=new List<int>{0,1,2,3};
        for(int i=0;i<4;i++)
        {
            var wc=car.wheels[i]?.collider;if(wc==null)return;
            Vector3 p=wc.transform.TransformPoint(wc.center);float best=float.PositiveInfinity;int chosen=-1;
            foreach(int k in remaining){Vector3 d=centers[k]-p;d.y=0;float dist=d.sqrMagnitude;if(dist<best){best=dist;chosen=k;}}
            if(chosen<0||best>.6f*.6f){Debug.LogWarning("LaFerrari wheel/collider alignment failed");return;}
            match[i]=chosen;remaining.Remove(chosen);
        }
        for(int i=0;i<4;i++)
        {
            int k=match[i];var steer=new GameObject("LaFerrari steering pivot "+i).transform;steer.SetParent(transform,false);steer.position=centers[k];
            var roll=new GameObject("LaFerrari rolling pivot "+i).transform;roll.SetParent(steer,false);
            groups[k].SetParent(roll,true);
            wheels.Add(new Wheel{collider=car.wheels[i].collider,steer=steer,roll=roll});
        }
        // Keep the original fixed calipers with their steering corners before
        // lowering the authored body. They do not spin with the wheel rims.
        foreach(var renderer in GetComponentsInChildren<Renderer>(true))
        {
            if(renderer.sharedMaterial==null)continue;
            string name=renderer.sharedMaterial.name;
            if(name!="Material.144"&&name!="Material.145"&&name!="Material.146"&&name!="Material.147")continue;
            Transform group=renderer.transform.parent!=null?renderer.transform.parent.parent:null;
            if(group==null||!group.name.StartsWith("BrakeRearLeft.",StringComparison.Ordinal))continue;
            Vector3 pos=renderer.bounds.center;Wheel closest=null;float distance=float.PositiveInfinity;
            foreach(var wheel in wheels){Vector3 delta=wheel.steer.position-pos;delta.y=0;float d=delta.sqrMagnitude;if(d<distance){distance=d;closest=wheel;}}
            if(closest!=null&&distance<.5f*.5f)group.SetParent(closest.steer,true);
        }
        // At rest the shared suspension drops the four wheel pivots. Lower
        // only the body by 7 cm to keep the factory arches close to the tyres.
        if(wheels.Count==4 && transform.childCount>0)transform.GetChild(0).localPosition+=Vector3.down*.07f;
        Debug.Log("LaFerrari original wheels connected: "+wheels.Count);
    }
    void LateUpdate(){foreach(var wheel in wheels){if(wheel.pose==null)wheel.pose=new NeonWheelVisualPose(wheel.collider,wheel.steer,wheel.roll);wheel.pose.Update();}}
    void OnDestroy(){foreach(var material in copies.Values)if(material!=null)Destroy(material);}
}

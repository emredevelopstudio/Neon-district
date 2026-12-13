using System;
using System.Collections;
using UnityEngine;

// Saved architectural/furniture overlays remain authoritative. Replacements
// explicitly address legacy objects; other authored and player changes survive.
public sealed class NeonVillaCompletionFinish : MonoBehaviour
{
    [Serializable] public sealed class SurfaceChange
    {
        public string name; public bool prefix,hide,disableCollision; public Material material;
    }
    public bool meditation,replaceLegacyVisuals=true,tameLegacyPointGlare=true;
    public SurfaceChange[] surfaces=Array.Empty<SurfaceChange>();
    public string[] legacyLights=Array.Empty<string>();
    public Transform doorHinge; public BoxCollider doorLeaf;
    private Light[] lights; private Transform[] fish; private Vector3[] origins;
    private float nextCheck;
    private void Awake()
    {
        if(doorHinge!=null && doorLeaf!=null)GetComponentInChildren<NeonVillaDoor>().Initialize(doorHinge,doorLeaf);
    }
    private IEnumerator Start()
    {
        for(int i=0;i<7;i++)yield return null;
        var building=transform.parent;
        if(replaceLegacyVisuals && building!=null)
        {
            foreach(var item in building.GetComponentsInChildren<Transform>(true))
            {
                if(item.IsChildOf(transform))continue;
                foreach(var change in surfaces)
                {
                    if(!(change.prefix?item.name.StartsWith(change.name,StringComparison.Ordinal):item.name==change.name))continue;
                    var renderer=item.GetComponent<Renderer>();
                    if(change.hide){foreach(var r in item.GetComponentsInChildren<Renderer>(true))r.enabled=false;}
                    else if(renderer!=null && change.material!=null)renderer.sharedMaterial=change.material;
                    if(change.disableCollision)foreach(var collision in item.GetComponentsInChildren<Collider>(true))collision.enabled=false;
                }
                var light=item.GetComponent<Light>();if(light!=null && Array.IndexOf(legacyLights,item.name)>=0)light.enabled=false;
                if(tameLegacyPointGlare && !meditation && light!=null && item.name=="Villa interior light" && light.type==LightType.Point)
                {
                    Vector3 p=building.InverseTransformPoint(light.transform.position);
                    if(p.y>VillaInteriorEnvironment.HouseElevation+.8f && p.z>14f){light.intensity=Mathf.Min(light.intensity,.7f);light.range=Mathf.Min(light.range,6f);}
                }
            }
        }
        lights=GetComponentsInChildren<Light>(true);
        var tank=transform.Find("Aquarium living fish");
        if(tank!=null){fish=new Transform[tank.childCount];origins=new Vector3[fish.Length];for(int i=0;i<fish.Length;i++){fish[i]=tank.GetChild(i);origins[i]=fish[i].localPosition;}}
        var camera=Camera.main;
        if(camera!=null)foreach(var probe in building.GetComponentsInChildren<ReflectionProbe>())
            if(Vector3.Distance(probe.transform.position,camera.transform.position)<60f){probe.RenderProbe();yield return null;}
    }
    private void Update()
    {
        if(lights==null)return;
        if(Time.unscaledTime>=nextCheck)
        {
            nextCheck=Time.unscaledTime+.7f;var view=Camera.main;
            foreach(var light in lights)if(light!=null)light.enabled=view!=null && Vector3.Distance(light.transform.position,view.transform.position)<45f;
        }
        if(fish!=null)for(int i=0;i<fish.Length;i++)
        {
            float phase=Time.time*.22f+i*.8f;
            fish[i].localPosition=origins[i]+new Vector3(Mathf.Sin(phase)*.38f,Mathf.Sin(phase*.63f)*.05f,Mathf.Cos(phase)*.09f);
            fish[i].localRotation=Quaternion.Slerp(fish[i].localRotation,Quaternion.Euler(0,Mathf.Cos(phase)>=0?0:180,Mathf.Sin(phase*2)*2f),Time.deltaTime*1.2f);
        }
    }
    // Old saves on newly enclosed wall/door footprints get a supported clear
    // point in the vestibule; stair and room poses keep their exact location.
    public static Vector3 ResolveMeditationFoot(Vector3 world,bool hasDoorState)
    {
        Vector3 p=NeonMeditationVilla.Local(world);
        if(p.y>NeonMeditationVilla.HouseFloor-.2f && p.y<NeonMeditationVilla.HouseFloor+.75f &&
            p.x>5.3f && p.x<11.9f && p.z>30.5f && p.z<31.9f)
            return NeonMeditationVilla.Point(new Vector3(5f,NeonMeditationVilla.HouseFloor+.08f,30.3f));
        if(p.y>-.2f && p.y<.75f && p.x>8.5f && p.x<14.9f && p.z>12.05f && p.z<13.55f)
            return NeonMeditationVilla.Point(new Vector3(11.7f,.10f,11.4f));
        if(p.y<-.2f || p.y>.75f || p.z<10f || p.z>14.3f)return world;
        bool wall=Mathf.Abs(p.x+11.65f)<.55f || Mathf.Abs(p.x+8.35f)<.55f;
        bool portal=!hasDoorState && Mathf.Abs(p.z-10.55f)<.65f && Mathf.Abs(p.x+10f)<1.2f;
        return wall || portal?NeonMeditationVilla.Point(new Vector3(-10,.10f,12.4f)):world;
    }
}

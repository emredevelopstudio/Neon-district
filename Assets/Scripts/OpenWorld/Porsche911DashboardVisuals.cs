using System;
using UnityEngine;

// Instance-local instruments on the existing Porsche. The physics controller is
// the sole source of RPM and speed; no drivetrain or audio state is changed.
public sealed class Porsche911DashboardVisuals : MonoBehaviour
{
    const int AtlasSize=1024;
    const float MaxSpeed=330f, DialMaxRpm=8000f;
    static readonly byte[,] Digits={
        {14,17,19,21,25,17,14},{4,12,4,4,4,4,14},{14,17,1,2,4,8,31},
        {30,1,1,14,1,1,30},{2,6,10,18,31,2,2},{31,16,16,30,1,1,30},
        {14,16,16,30,17,17,14},{31,1,2,4,8,8,8},{14,17,17,14,17,17,14},
        {14,17,17,15,1,1,14}
    };
    PrototypeCarController car;
    Material material, digitMaterial;
    Texture2D atlas;
    Color32[] clean,pixels;
    Transform needle,needleParent,needlePivot;
    Quaternion needleRest;
    int lastSpeed=-1;
    float nextUpdate;
    public bool Ready=>material!=null && atlas!=null;
    public float DisplaySpeed{get;private set;}
    public float DisplayRpm{get;private set;}
    public bool RpmNeedleReady=>needle!=null && needlePivot!=null;
    public bool DigitalSpeedReady=>digitMaterial!=null;

    public void Configure(PrototypeCarController controller)
    {
        if(controller==null||Ready)return;
        var image=Resources.Load<TextAsset>("PorscheCockpit/SpeedAtlas");
        if(image==null){Debug.LogWarning("Porsche speedometer atlas is missing.");return;}
        atlas=new Texture2D(2,2,TextureFormat.RGBA32,true,false){name="Porsche live instrument atlas"};
        if(!ImageConversion.LoadImage(atlas,image.bytes,false)||atlas.width!=AtlasSize||atlas.height!=AtlasSize)
        {Debug.LogWarning("Porsche instrument atlas has unexpected dimensions.");Destroy(atlas);atlas=null;return;}
        clean=atlas.GetPixels32();pixels=new Color32[clean.Length];car=controller;
        Renderer needleRenderer=null, dialRenderer=null;
        foreach(var part in GetComponentsInChildren<Renderer>(true))
        {
            if(part.name=="Mesh.408")needleRenderer=part;
            if(part.name=="Mesh.299")dialRenderer=part;
            var slots=part.sharedMaterials;bool changed=false;
            for(int i=0;i<slots.Length;i++)
            {
                var source=slots[i];if(source==null)continue;
                bool dashboard=source.name.Equals("Dash",StringComparison.OrdinalIgnoreCase);
                bool digits=part.name=="Mesh.381" && source.name.Equals("Gauges",StringComparison.OrdinalIgnoreCase);
                if(!dashboard&&!digits)continue;
                if(dashboard)
                {
                    if(material==null)
                    {
                        material=new Material(source){name="Porsche live dashboard"};
                        Texture original=source.HasProperty("baseColorTexture")?source.GetTexture("baseColorTexture"):
                            source.HasProperty("_BaseMap")?source.GetTexture("_BaseMap"):source.mainTexture;
                        if(original!=null){atlas.filterMode=original.filterMode;atlas.wrapMode=original.wrapMode;atlas.anisoLevel=original.anisoLevel;}
                        BindAtlas(material);
                    }
                    slots[i]=material;
                }
                else
                {
                    if(digitMaterial==null){digitMaterial=new Material(source){name="Porsche live digital speed"};BindAtlas(digitMaterial);}
                    slots[i]=digitMaterial;
                }
                changed=true;
            }
            if(changed)part.sharedMaterials=slots;
        }
        if(material==null){Debug.LogWarning("Porsche dashboard material not found; original instruments retained.");Destroy(atlas);atlas=null;return;}
        if(digitMaterial==null)Debug.LogWarning("Porsche digital speed surface not found; original digits retained.");
        if(needleRenderer!=null&&dialRenderer!=null)
        {
            needle=needleRenderer.transform;needleParent=needle.parent;
            var direction=controller.transform.forward;
            Vector3 center=dialRenderer.bounds.center;
            center+=direction*Vector3.Dot(needleRenderer.bounds.center-center,direction);
            needlePivot=new GameObject("Porsche tachometer needle pivot").transform;
            needlePivot.SetParent(needleParent,false);needlePivot.SetPositionAndRotation(center,controller.transform.rotation);
            needle.SetParent(needlePivot,true);needleRest=needlePivot.localRotation;
        }
        else Debug.LogWarning("Porsche tachometer needle or dial not found; original gauge retained.");
        UpdateReadings(car.SpeedKmh,car.EngineRpm);
    }
    void BindAtlas(Material target)
    {
        if(target.HasProperty("baseColorTexture"))target.SetTexture("baseColorTexture",atlas);
        else if(target.HasProperty("_BaseMap"))target.SetTexture("_BaseMap",atlas);
        else target.mainTexture=atlas;
        // glTFast uses emissiveTexture, not the URP Lit _EmissionMap.
        if(target.HasProperty("emissiveTexture"))target.SetTexture("emissiveTexture",atlas);
        else if(target.HasProperty("_EmissionMap"))target.SetTexture("_EmissionMap",atlas);
    }
    void LateUpdate()
    {
        if(!Ready||car==null)return;
        DisplayRpm=Safe(car.EngineRpm,DialMaxRpm);
        if(needlePivot!=null)needlePivot.localRotation=needleRest*Quaternion.AngleAxis(-30f*DisplayRpm/1000f,Vector3.forward);
        if(Time.unscaledTime<nextUpdate)return;
        nextUpdate=Time.unscaledTime+.10f;
        UpdateSpeed(car.SpeedKmh);
    }
    static float Safe(float value,float max)=>float.IsNaN(value)||float.IsInfinity(value)?0f:Mathf.Clamp(Mathf.Abs(value),0f,max);
    // Explicit sample entry points allow deterministic diagnostics without a second engine model.
    public void UpdateReadings(float speedKmh,float rpm)
    {
        if(!Ready)return;
        DisplayRpm=Safe(rpm,DialMaxRpm);
        if(needlePivot!=null)needlePivot.localRotation=needleRest*Quaternion.AngleAxis(-30f*DisplayRpm/1000f,Vector3.forward);
        UpdateSpeed(speedKmh);
    }
    public void UpdateSpeed(float speedKmh)
    {
        if(!Ready)return;
        DisplaySpeed=Safe(speedKmh,999f);int speed=Mathf.RoundToInt(DisplaySpeed);
        if(speed==lastSpeed)return;lastSpeed=speed;Array.Copy(clean,pixels,clean.Length);
        float angle=(144f+250f*Mathf.Min(DisplaySpeed,MaxSpeed)/MaxSpeed)*Mathf.Deg2Rad;
        float ux=Mathf.Cos(angle),uy=Mathf.Sin(angle),nx=-uy,ny=ux;
        Color32 white=new Color32(235,235,235,255);
        for(float r=88f;r<=105f;r+=.35f)for(float w=-2.5f;w<=2.5f;w+=.45f)
            Plot(Mathf.RoundToInt(344f+ux*r+nx*w),Mathf.RoundToInt(206f+uy*r+ny*w),white);
        // Original 0 is printed in the transparent gauge atlas. Replace only
        // its small numeric area, leaving km/h, gear and all other art intact.
        for(int y=0;y<27;y++)for(int x=463;x<508;x++)Plot(x,y,new Color32(0,0,0,0));
        string value=speed.ToString();int start=503-(value.Length*12-2);
        for(int n=0;n<value.Length;n++)
        {
            int digit=value[n]-'0';
            for(int row=0;row<7;row++)for(int col=0;col<5;col++)
                if((Digits[digit,row]&(1<<(4-col)))!=0)
                    for(int yy=0;yy<3;yy++)for(int xx=0;xx<2;xx++)Plot(start+n*12+col*2+xx,3+row*3+yy,white);
        }
        atlas.SetPixels32(pixels);atlas.Apply(true,false);
    }
    void Plot(int x,int topY,Color32 color)
    {if((uint)x<AtlasSize&&(uint)topY<AtlasSize)pixels[(AtlasSize-1-topY)*AtlasSize+x]=color;}
    void OnDestroy()
    {
        if(needle!=null&&needleParent!=null&&needlePivot!=null)needle.SetParent(needleParent,true);
        if(needlePivot!=null)Destroy(needlePivot.gameObject);
        if(material!=null)Destroy(material);if(digitMaterial!=null)Destroy(digitMaterial);if(atlas!=null)Destroy(atlas);
    }
}

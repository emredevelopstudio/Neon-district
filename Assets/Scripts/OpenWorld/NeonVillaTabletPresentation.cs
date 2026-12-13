using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Read-only presentation of the existing owned fleet and saved PI/engine data.
// Selection, confirmation, save and departure stay in the existing controllers.
public sealed class NeonVillaTabletPresentation : MonoBehaviour
{
    public sealed class Entry
    {
        public string Id,Model;public NeonVehiclePerformance.Rating Rating;public Texture2D Preview;
        public int PowerPs=>Mathf.RoundToInt(Rating.PowerKw/.73549875f);
    }
    readonly List<Entry> entries=new List<Entry>();
    readonly Dictionary<string,Texture2D> cache=new Dictionary<string,Texture2D>();
    readonly List<Texture2D> uiTextures=new List<Texture2D>();
    NeonVillaTablet owner;Coroutine loading;GameObject studio,model;Camera camera;RenderTexture target;
    string focus,query="";int sort;Vector2 scroll;float progress;
    GUIStyle panel,card,activeCard,button,primary,title,label,small,muted,metric,badge,search;
    Font font;
    static readonly Color Cyan=new Color(.13f,.90f,.94f),Ink=new Color(.035f,.055f,.075f),Soft=new Color(.56f,.65f,.70f);
    public bool IsLoading {get;private set;}
    public float LoadProgress=>IsLoading?progress:1f;
    public IReadOnlyList<Entry> Entries=>entries;
    public string FocusedVehicleId=>focus;
    public void Initialize(NeonVillaTablet controller){owner=controller;}
    public void Begin(IEnumerable<string> owned)
    {
        End();entries.Clear();query="";scroll=Vector2.zero;progress=0;IsLoading=true;
        foreach(string id in owned)if(owner.CanUseVehicle(id))
        {
            try{entries.Add(new Entry{Id=id,Model=VillaVehicleSelection.DisplayName(id),Rating=NeonVehiclePerformance.Saved(id)});}
            catch(ArgumentException){Debug.LogWarning("Tablet skipped unsupported owned vehicle: "+id);}
        }
        focus=entries.Exists(e=>e.Id==owner.ActiveVehicleId)?owner.ActiveVehicleId:entries.Count>0?entries[0].Id:null;
        loading=StartCoroutine(Prepare());
    }
    public void FocusVehicle(string id){if(entries.Exists(e=>e.Id==id))focus=id;}
    IEnumerator Prepare()
    {
        float started=Time.unscaledTime;
        for(int i=0;i<entries.Count;i++)
        {
            var entry=entries[i];
            if(!cache.TryGetValue(entry.Id,out entry.Preview))
            {
                try{entry.Preview=RenderVehicle(entry.Id);if(entry.Preview!=null)cache[entry.Id]=entry.Preview;}
                catch(Exception e){Debug.LogWarning("Tablet model preview unavailable for "+entry.Id+": "+e.Message);}
            }
            progress=.12f+.80f*(i+1)/Mathf.Max(1,entries.Count);yield return null;
        }
        DisposeStudio();
        while(Time.unscaledTime-started<1.15f){progress=Mathf.Max(progress,Mathf.Lerp(.12f,.98f,(Time.unscaledTime-started)/1.15f));yield return null;}
        progress=1;IsLoading=false;loading=null;
    }
    Texture2D RenderVehicle(string id)
    {
        var asset=Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(id));if(asset==null)return null;
        if(studio==null)
        {
            studio=new GameObject("Tablet preview studio"){hideFlags=HideFlags.HideAndDontSave};studio.transform.position=new Vector3(0,-450,0);
            var c=new GameObject("Tablet preview camera"){hideFlags=HideFlags.HideAndDontSave};c.transform.SetParent(studio.transform,false);camera=c.AddComponent<Camera>();camera.enabled=false;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.035f,.06f,.085f);camera.cullingMask=1<<31;camera.fieldOfView=35;camera.nearClipPlane=.05f;camera.farClipPlane=35;camera.useOcclusionCulling=false;
            var data=camera.GetUniversalAdditionalCameraData();data.renderShadows=false;data.renderPostProcessing=false;
            foreach(var spec in new[]{new Vector4(4,5,4,6),new Vector4(-4,3,2,4),new Vector4(0,4,-5,5)})
            {
                var lamp=new GameObject("Preview softbox"){hideFlags=HideFlags.HideAndDontSave};lamp.transform.SetParent(studio.transform,false);lamp.transform.localPosition=new Vector3(spec.x,spec.y,spec.z);
                lamp.transform.LookAt(studio.transform.position);var light=lamp.AddComponent<Light>();light.type=LightType.Spot;light.spotAngle=95;light.range=18;light.intensity=spec.w;light.cullingMask=1<<31;light.color=new Color(.91f,.95f,1f);light.shadows=LightShadows.None;
            }
            target=new RenderTexture(640,360,24,RenderTextureFormat.ARGB32){name="Tablet model presentation",antiAliasing=2};target.Create();
        }
        // Imported models have different native units and root rotations. Use
        // the garage's existing normalization and appearance instead of raw GLB bounds.
        model=VillaVehicleSelection.CreateModel(asset,0,"Preview - "+id,id);if(model==null)return null;
        // The Ciasny R35 import is sideways until its shared body alignment
        // is applied, just as for the garage and the driven vehicle.
        if(id=="nissan_gtr_r35_nismo")NissanGtrCiasnyCabin.AlignBody(model,0f);
        if(id=="ferrari_laferrari")model.AddComponent<FerrariLaFerrariVisuals>().ConfigureAppearance();
        if(id=="porsche_911_gt2_rs")model.AddComponent<PorscheGt2Appearance>().Configure();
        if(id=="audi_r8_v10_gt")model.AddComponent<AudiOriginalAppearance>().Configure();
        if(id==MercedesAmgGt63Visuals.Id)model.AddComponent<MercedesAmgGt63Visuals>().ConfigureAppearance();
        model.transform.SetParent(studio.transform,false);model.transform.localPosition=Vector3.zero;
        foreach(var child in model.GetComponentsInChildren<Transform>(true)){child.gameObject.layer=31;child.gameObject.hideFlags=HideFlags.HideAndDontSave;}
        foreach(var behaviour in model.GetComponentsInChildren<MonoBehaviour>(true))behaviour.enabled=false;
        foreach(var collision in model.GetComponentsInChildren<Collider>(true))collision.enabled=false;
        foreach(var body in model.GetComponentsInChildren<Rigidbody>(true))body.isKinematic=true;
        var renderers=model.GetComponentsInChildren<Renderer>(true);if(renderers.Length==0){Destroy(model);model=null;return null;}
        Bounds bounds=renderers[0].bounds;foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
        model.transform.position+=studio.transform.position-bounds.center;
        float radius=Mathf.Max(bounds.size.x,Mathf.Max(bounds.size.y,bounds.size.z))*.5f;
        camera.transform.position=studio.transform.position+new Vector3(1.16f,.52f,1.45f)*Mathf.Max(1.2f,radius)*1.5f;camera.transform.LookAt(studio.transform.position+Vector3.up*.10f);
        var active=RenderTexture.active;Texture2D image=null;
        try
        {
            RenderPipeline.SubmitRenderRequest(camera,new UniversalRenderPipeline.SingleCameraRequest{destination=target});
            RenderTexture.active=target;image=new Texture2D(640,360,TextureFormat.RGB24,false){name="Tablet "+id};image.ReadPixels(new Rect(0,0,640,360),0,0);image.Apply();
        }
        finally{RenderTexture.active=active;Destroy(model);model=null;}
        return image;
    }
    void DisposeStudio(){if(model!=null)Destroy(model);if(target!=null){target.Release();Destroy(target);}if(studio!=null)Destroy(studio);model=null;target=null;studio=null;camera=null;}
    public void End(){if(loading!=null)StopCoroutine(loading);loading=null;IsLoading=false;DisposeStudio();}
    void OnDestroy(){End();foreach(var texture in cache.Values)if(texture!=null)Destroy(texture);foreach(var texture in uiTextures)if(texture!=null)Destroy(texture);if(font!=null)Destroy(font);}
    Texture2D Rounded(Color top,Color bottom,Color border)
    {
        const int size=48;var pixels=new Color32[size*size];
        for(int y=0;y<size;y++)for(int x=0;x<size;x++)
        {
            float dx=Mathf.Max(Mathf.Abs(x-23.5f)-14f,0),dy=Mathf.Max(Mathf.Abs(y-23.5f)-14f,0),distance=Mathf.Sqrt(dx*dx+dy*dy);
            Color value=distance>8.0f?border:Color.Lerp(bottom,top,y/47f);value.a*=Mathf.Clamp01(10f-distance);pixels[y*size+x]=value;
        }
        var texture=new Texture2D(size,size,TextureFormat.RGBA32,false){name="Tablet rounded panel"};texture.SetPixels32(pixels);texture.Apply();uiTextures.Add(texture);return texture;
    }
    GUIStyle Text(int size,Color color,FontStyle weight=FontStyle.Normal,TextAnchor alignment=TextAnchor.MiddleLeft)
    {var s=new GUIStyle(GUI.skin.label){font=font,fontSize=size,fontStyle=weight,alignment=alignment,wordWrap=true};s.normal.textColor=color;return s;}
    void Styles()
    {
        if(panel!=null)return;font=Font.CreateDynamicFontFromOSFont(new[]{"Segoe UI","Arial"},24);
        panel=Text(14,Color.white);panel.normal.background=Rounded(new Color(.065f,.09f,.12f,.99f),new Color(.025f,.045f,.065f,.99f),new Color(.24f,.34f,.40f));panel.border=new RectOffset(12,12,12,12);
        card=new GUIStyle(panel);card.normal.background=Rounded(new Color(.09f,.12f,.15f),new Color(.055f,.075f,.10f),new Color(.15f,.22f,.27f));
        activeCard=new GUIStyle(card);activeCard.normal.background=Rounded(new Color(.09f,.20f,.23f),new Color(.04f,.11f,.14f),Cyan);
        button=Text(14,Color.white,FontStyle.Bold,TextAnchor.MiddleCenter);button.normal.background=card.normal.background;button.hover.background=activeCard.normal.background;button.active.background=activeCard.normal.background;button.border=card.border;
        primary=new GUIStyle(button);primary.normal.background=Rounded(new Color(.16f,.85f,.87f),new Color(.03f,.47f,.54f),Cyan);primary.hover.background=Rounded(new Color(.3f,1f,1f),new Color(.08f,.66f,.72f),Color.white);primary.active.background=primary.hover.background;primary.normal.textColor=Color.white;
        title=Text(29,Color.white,FontStyle.Bold);label=Text(16,new Color(.88f,.94f,.96f));small=Text(12,Soft);muted=Text(14,Soft);metric=Text(24,Color.white,FontStyle.Bold);badge=Text(15,Cyan,FontStyle.Bold,TextAnchor.MiddleCenter);
        search=Text(15,Color.white);search.normal.background=card.normal.background;search.focused.background=activeCard.normal.background;search.border=card.border;search.padding=new RectOffset(14,12,7,7);
    }
    static void Fill(Rect rect,Color color){Color old=GUI.color;GUI.color=color;GUI.DrawTexture(rect,Texture2D.whiteTexture);GUI.color=old;}
    void Panel(Rect rect,GUIStyle style){GUI.Box(rect,GUIContent.none,style);}
    Entry Focused(){return entries.Find(e=>e.Id==focus)??(entries.Count>0?entries[0]:null);}
    void Progress(Rect area)
    {
        GUI.Label(new Rect(area.x,area.y,area.width,50),"NEON DISTRICT",title);
        GUI.Label(new Rect(area.x,area.y+58,area.width,30),"Deine Fahrzeugsammlung wird vorbereitet",label);
        var track=new Rect(area.x,area.y+119,area.width,10);Fill(track,new Color(.10f,.17f,.21f));
        float width=track.width*Mathf.Clamp01(progress);Fill(new Rect(track.x-2,track.y-3,width+4,16),new Color(Cyan.r,Cyan.g,Cyan.b,.12f));Fill(new Rect(track.x,track.y,width,10),Cyan);
        float scan=Mathf.PingPong(Time.unscaledTime*.55f,1);Fill(new Rect(track.x+Mathf.Max(0,width-30)*scan,track.y,Mathf.Min(30,width),10),new Color(.7f,1,1,.65f));
        GUI.Label(new Rect(area.x,area.y+142,area.width,25),Mathf.RoundToInt(progress*100)+" %  ·  FAHRZEUGWAHL",small);
    }
    public void Draw(string message)
    {
        Styles();Fill(new Rect(0,0,1280,720),new Color(.008f,.015f,.025f,.88f));
        Panel(new Rect(72,45,1136,630),panel);Fill(new Rect(92,65,3,38),Cyan);
        GUI.Label(new Rect(110,61,400,32),"NEON  /  FAHRZEUGSAMMLUNG",Text(21,Color.white,FontStyle.Bold));
        string fleet = owner.Online ? "Fahrzeuge der Multiplayer-Flotte  ·  Villa Stadtblick" :
            "Fahrzeuge im Besitz  ·  " + (owner.HomeId==NeonMeditationVilla.PropertyId?"Aquarium-Villa":"Sa-Cala-Villa") + "  ·  Gesamte Sammlung";
        GUI.Label(new Rect(110,96,650,23),entries.Count + " " + fleet,small);
        if(GUI.Button(new Rect(1140,63,45,38),"×",button))owner.Close();
        Fill(new Rect(96,132,1088,1),new Color(.17f,.24f,.29f));
        if(IsLoading){Progress(new Rect(358,235,560,210));GUI.Label(new Rect(101,628,800,25),"ESC  Schließen",small);return;}
        if(entries.Count==0){GUI.Label(new Rect(130,210,900,60),"Keine Fahrzeuge verfügbar.",title);return;}
        bool originalEnabled=GUI.enabled;GUI.enabled=originalEnabled&&owner.PendingVehicleId==null;
        query=GUI.TextField(new Rect(100,153,330,36),query,64,search);
        if(query.Length==0)GUI.Label(new Rect(115,158,300,28),"Modell suchen …",muted);
        string[] modes={"Modell","Rang","Leistung"};for(int i=0;i<3;i++)if(GUI.Button(new Rect(100+i*111,200,105,29),modes[i],sort==i?primary:button))sort=i;
        var visible=entries.FindAll(e=>string.IsNullOrWhiteSpace(query)||e.Model.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0);
        visible.Sort((a,b)=>sort==1?b.Rating.PI.CompareTo(a.Rating.PI):sort==2?b.PowerPs.CompareTo(a.PowerPs):string.Compare(a.Model,b.Model,StringComparison.OrdinalIgnoreCase));
        scroll=GUI.BeginScrollView(new Rect(96,242,350,363),scroll,new Rect(0,0,326,Mathf.Max(360,visible.Count*91)),false,true);
        for(int i=0;i<visible.Count;i++)
        {
            var item=visible[i];var rect=new Rect(4,i*91,318,84);Panel(rect,item.Id==focus?activeCard:card);
            if(item.Preview!=null)GUI.DrawTexture(new Rect(10,i*91+11,104,59),item.Preview,ScaleMode.ScaleToFit);
            GUI.Label(new Rect(123,i*91+4,187,38),item.Model,Text(14,Color.white,FontStyle.Bold));
            GUI.Label(new Rect(123,i*91+42,185,20),item.Rating.Label+"   ·   "+item.PowerPs+" PS",small);
            GUI.Label(new Rect(123,i*91+64,187,16),owner.StorageLabel(item.Id),Text(10,new Color(.64f,.81f,.83f)));
            if(GUI.Button(rect,GUIContent.none,GUIStyle.none)){focus=item.Id;owner.SelectVehicle(item.Id);}
        }
        GUI.EndScrollView();
        var selected=Focused();if(selected!=null)
        {
            Panel(new Rect(470,152,712,246),card);
            if(selected.Preview!=null)GUI.DrawTexture(new Rect(480,154,692,240),selected.Preview,ScaleMode.ScaleToFit);
            GUI.Label(new Rect(490,163,300,22),"MODELLVORSCHAU",small);
            Panel(new Rect(1066,163,96,33),activeCard);GUI.Label(new Rect(1066,163,96,33),selected.Rating.Label,badge);
            GUI.Label(new Rect(474,412,700,45),selected.Model,title);
            Metric(new Rect(474,469,222,73),"LEISTUNG",selected.PowerPs+" PS");Metric(new Rect(711,469,222,73),"RANG / PI",selected.Rating.Label);Metric(new Rect(948,469,222,73),"DREHMOMENT",Mathf.RoundToInt(selected.Rating.TorqueNm)+" Nm");
            GUI.Label(new Rect(477,552,690,24),Mathf.RoundToInt(selected.Rating.MassKg)+" kg  ·  Werte inklusive deiner gespeicherten Upgrades",small);
            GUI.Label(new Rect(477,575,690,14),owner.StorageLabel(selected.Id),Text(11,Cyan));
            bool enabled=GUI.enabled;GUI.enabled=enabled&&owner.CanUseVehicle(selected.Id);
            if(GUI.Button(new Rect(474,589,696,49),"Dieses Fahrzeug fahren   ›",primary))owner.SelectVehicle(selected.Id);GUI.enabled=enabled;
        }
        GUI.Label(new Rect(102,630,332,22),"ESC  Zurück / Schließen",small);
        if(!string.IsNullOrEmpty(message))GUI.Label(new Rect(474,645,696,24),message,Text(13,new Color(1,.70f,.34f)));
        GUI.enabled=originalEnabled;if(owner.PendingVehicleId!=null)Confirmation(owner.PendingVehicleId,message);
    }
    void Metric(Rect rect,string caption,string value){Panel(rect,card);GUI.Label(new Rect(rect.x+14,rect.y+6,rect.width-28,22),caption,small);GUI.Label(new Rect(rect.x+14,rect.y+28,rect.width-28,37),value,metric);}
    void Confirmation(string id,string message)
    {
        bool online = owner.Online;
        Fill(new Rect(72,45,1136,630),new Color(0,.005f,.012f,.78f));Panel(new Rect(350,196,580,330),activeCard);
        GUI.Label(new Rect(381,221,520,33),"BEREIT FÜR DIE STRASSE",Text(24,Color.white,FontStyle.Bold));
        GUI.Label(new Rect(381,266,520,52),online ? "Mit diesem Fahrzeug zur gemeinsamen Ausfahrt starten?" : "Möchtest du dieses Fahrzeug wirklich fahren?",label);
        GUI.Label(new Rect(381,317,520,44),VillaVehicleSelection.DisplayName(id),Text(22,Cyan,FontStyle.Bold));
        GUI.Label(new Rect(381,363,520,36),online ? "Das Tor öffnet sich. Draußen siehst du die Autos der anderen Spieler." : "Nach der Bestätigung öffnet das Tor. Du startest draußen mit deinem Fahrzeug.",muted);
        if(GUI.Button(new Rect(381,428,250,49),"Bestätigen & fahren",primary))owner.ConfirmSelection();
        if(GUI.Button(new Rect(649,428,250,49),"Zurück",button))owner.CancelSelection();
        if(!string.IsNullOrEmpty(message))GUI.Label(new Rect(381,484,520,30),message,Text(12,new Color(1,.70f,.34f)));
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

// Presentation only: the existing controllers remain responsible for all data.
internal sealed class NeonLeaderboardPresentation
{
    readonly NeonLeaderboardTablet owner;
    readonly List<Texture2D> textures=new List<Texture2D>();
    readonly Dictionary<string,GUIStyle> styles=new Dictionary<string,GUIStyle>();
    readonly List<NeonRaceLeaderboard.Result> rows=new List<NeonRaceLeaderboard.Result>();
    readonly List<string> classes=new List<string>();
    static readonly Color Cyan=new Color(.35f,.93f,.86f),White=new Color(.92f,.96f,.96f),Muted=new Color(.66f,.77f,.79f),Line=new Color(.13f,.22f,.25f);
    Font font,digits;
    GUIStyle shell,screen,card,selected,subtle,button,primary,input,time,largeTime,shadow;
    Vector2 scroll,filterScroll;
    bool classPopup,editProfile;
    string draft="",search="";
    int frame=-1,dragControl;float dragOffset;
    public NeonLeaderboardPresentation(NeonLeaderboardTablet owner){this.owner=owner;}
    bool Training => owner.Online && NeonRankedClient.TrainingOnly;
    public void Reset(){ResetScroll();classPopup=editProfile=false;search="";}
    public void ResetScroll(){scroll=Vector2.zero;frame=-1;classPopup=false;}
    public void Dispose(){foreach(var t in textures)if(t!=null)UnityEngine.Object.Destroy(t);if(font!=null)UnityEngine.Object.Destroy(font);if(digits!=null)UnityEngine.Object.Destroy(digits);}
    GUIStyle Text(int size,Color color,FontStyle weight=FontStyle.Normal,TextAnchor anchor=TextAnchor.MiddleLeft)
    {
        string key=size+"/"+color.GetHashCode()+"/"+(int)weight+"/"+(int)anchor;
        if(styles.TryGetValue(key,out var s))return s;
        s=new GUIStyle{font=font,fontSize=size,fontStyle=weight,alignment=anchor,clipping=TextClipping.Clip,wordWrap=false,richText=false};s.normal.textColor=color;styles.Add(key,s);return s;
    }
    GUIStyle Surface(Color color,Color edge)
    {
        const int size=48;var pixels=new Color32[size*size];
        for(int y=0;y<size;y++)for(int x=0;x<size;x++)
        {
            float dx=Mathf.Max(Mathf.Abs(x-23.5f)-13.5f,0),dy=Mathf.Max(Mathf.Abs(y-23.5f)-13.5f,0),d=Mathf.Sqrt(dx*dx+dy*dy);
            Color c=Color.Lerp(color,edge,Mathf.Clamp01(d-8));c.a*=Mathf.Clamp01(10-d);pixels[y*size+x]=c;
        }
        var texture=new Texture2D(size,size,TextureFormat.RGBA32,false){name="Timing tablet surface",hideFlags=HideFlags.HideAndDontSave};texture.SetPixels32(pixels);texture.Apply();textures.Add(texture);
        var s=new GUIStyle{border=new RectOffset(12,12,12,12)};s.normal.background=texture;return s;
    }
    void Initialize()
    {
        if(shell!=null)return;
        font=Font.CreateDynamicFontFromOSFont(new[]{"Segoe UI","Arial"},20);digits=Font.CreateDynamicFontFromOSFont(new[]{"Consolas","Courier New"},24);
        shell=Surface(new Color(.055f,.075f,.087f),new Color(.27f,.34f,.36f));screen=Surface(new Color(.025f,.052f,.065f),new Color(.075f,.13f,.15f));
        card=Surface(new Color(.046f,.084f,.10f),new Color(.10f,.18f,.20f));selected=Surface(new Color(.055f,.17f,.18f),new Color(.16f,.40f,.39f));subtle=Surface(new Color(.035f,.065f,.078f),new Color(.065f,.12f,.14f));shadow=Surface(new Color(0,.005f,.01f,.45f),Color.clear);
        time=new GUIStyle(Text(16,White,FontStyle.Bold,TextAnchor.MiddleRight)){font=digits};largeTime=new GUIStyle(Text(29,White,FontStyle.Bold)){font=digits};
        button=new GUIStyle(Text(13,White,FontStyle.Bold,TextAnchor.MiddleCenter)){border=card.border};button.normal.background=card.normal.background;button.hover.background=selected.normal.background;button.active.background=selected.normal.background;
        primary=new GUIStyle(button);primary.normal.background=Surface(Cyan,Cyan).normal.background;primary.hover.background=Surface(new Color(.63f,1,.93f),Cyan).normal.background;primary.active.background=primary.hover.background;primary.normal.textColor=new Color(.025f,.12f,.12f);
        input=new GUIStyle(Text(14,White)){border=card.border,padding=new RectOffset(13,10,7,7)};input.normal.background=card.normal.background;input.focused.background=selected.normal.background;
    }
    static void Fill(Rect r,Color color){var c=GUI.color;GUI.color=color;GUI.DrawTexture(r,Texture2D.whiteTexture);GUI.color=c;}
    static void Box(Rect r,GUIStyle style){GUI.Box(r,GUIContent.none,style);}
    void Label(Rect r,string value,int size=14,Color? color=null,bool bold=false,TextAnchor anchor=TextAnchor.MiddleLeft)=>GUI.Label(r,value??"",Text(size,color??White,bold?FontStyle.Bold:FontStyle.Normal,anchor));
    void Fitted(Rect r,string value,int size=14,Color? color=null,bool bold=false)
    {
        var style=Text(size,color??White,bold?FontStyle.Bold:FontStyle.Normal);while(size>10&&style.CalcSize(new GUIContent(value)).x>r.width)style=Text(--size,color??White,bold?FontStyle.Bold:FontStyle.Normal);GUI.Label(r,value??"",style);
    }
    void Number(Rect r,string value,GUIStyle style,Color color){var old=style.normal.textColor;int size=style.fontSize;style.normal.textColor=color;while(style.fontSize>10&&style.CalcSize(new GUIContent(value)).x>r.width)style.fontSize--;GUI.Label(r,value,style);style.normal.textColor=old;style.fontSize=size;}
    bool Tap(Rect r,string value,bool active=false)=>GUI.Button(r,value,active?primary:button);
    void Stroke(Vector2 a,Vector2 b,Color color,float width=1.5f)
    {var m=GUI.matrix;Vector2 d=b-a;GUI.matrix=m*Matrix4x4.TRS(a,Quaternion.Euler(0,0,Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg),Vector3.one);Fill(new Rect(0,-width*.5f,d.magnitude,width),color);GUI.matrix=m;}
    void Data()
    {
        if(frame==Time.frameCount)return;frame=Time.frameCount;rows.Clear();classes.Clear();classes.Add("");
        if(owner.Online)foreach(string c in NeonRankedClient.Classes)if(!string.IsNullOrEmpty(c)&&!classes.Contains(c))classes.Add(c);
        foreach(var row in owner.SourceRows()){if(!classes.Contains(row.Class))classes.Add(row.Class);if(string.IsNullOrEmpty(owner.ClassFilter)||row.Class==owner.ClassFilter)rows.Add(row);}
    }
    static string Circuit(int c)=>c==7?"Suzuka Circuit":c==5?"Neon Ring Circuit":c==6?"Kurzstrecke":"Neon Ridge Raceway";
    static string Mode(int c)=>c>=1&&c<=4?"Rennen · "+new[]{1,3,5,10}[c-1]+" "+(c==1?"Runde":"Runden"):c==6?"Zeitfahren":"Rundenzeit";
    static string ClassName(string key)
    {
        if(string.IsNullOrEmpty(key))return "Alle Fahrzeuge & Fahrmodi";if(key=="legacy")return "Frühere Wertungen";
        string[] p=key.Split('-');return p.Length>=3?VillaVehicleSelection.DisplayName(p[0])+"  ·  "+p[1]+"  ·  "+p[2]:key;
    }
    static string ClassDetail(NeonRaceLeaderboard.Result row)
    {string key=row.Class,prefix=row.vehicle+"-";if(key=="legacy")return "Frühere Wertung";if(key.StartsWith(prefix,StringComparison.Ordinal))key=key.Substring(prefix.Length);return key.Replace("-","  ·  ");}
    public void DrawPrompt()
    {
        Initialize();Box(new Rect(448,629,384,55),screen);Box(new Rect(461,640,32,32),selected);
        Label(new Rect(461,640,32,32),NeonInputBindings.Key(NeonInputBindings.Action.Interact).ToString(),14,Cyan,true,TextAnchor.MiddleCenter);
        Label(new Rect(507,638,300,20),"BESTENLISTEN",10,Cyan,true);Label(new Rect(507,655,300,20),"Runden, Rekorde und Platzierungen",12,Muted);
    }
    public void Draw()
    {
        Initialize();Data();Fill(new Rect(0,0,1280,720),new Color(.005f,.014f,.023f,.78f));
        Box(new Rect(68,33,1152,672),shadow);Box(new Rect(64,24,1152,672),shell);Box(new Rect(82,45,1116,617),screen);
        Fill(new Rect(108,76,3,26),Cyan);Label(new Rect(121,70,230,27),"NEON DISTRICT",17,White,true);Label(new Rect(121,97,270,18),"TIMING  /  "+owner.PropertyName,10,Muted,true);
        bool unavailable=owner.Online&&NeonRankedClient.BoardStatus!=null&&NeonRankedClient.BoardStatus.Contains("nicht erreichbar");
        Color badge=unavailable?new Color(1,.72f,.4f):owner.Online?Cyan:Muted;
        Box(new Rect(955,75,160,28),owner.Online?selected:card);Fill(new Rect(968,87,5,5),badge);
        Label(new Rect(983,76,123,25),unavailable?"VERBINDUNG PRÜFEN":owner.Online?(NeonRankedClient.BoardStatus==null?"ONLINE · LADEN":Training?"ONLINE · TRAINING":"ONLINE · LIVE"):"LOKALES PROFIL",10,badge,true);
        var close=new Rect(1137,72,38,34);if(Tap(close,""))owner.Close();Stroke(close.center+new Vector2(-4,-4),close.center+new Vector2(4,4),White);Stroke(close.center+new Vector2(-4,4),close.center+new Vector2(4,-4),White);
        Fill(new Rect(104,128,1072,1),Line);Fill(new Rect(331,151,1,443),Line);
        bool enabled=GUI.enabled;GUI.enabled=enabled&&!classPopup&&!editProfile;Sidebar();Content();GUI.enabled=enabled;
        Fill(new Rect(354,610,812,1),Line);
        string status=owner.Online?(NeonRankedClient.BoardStatus??"Online-Zeiten werden geladen …"):
            string.IsNullOrEmpty(owner.Message)?"Nur deine eigenen, lokal gespeicherten Zeiten.":owner.Message;
        Label(new Rect(355,619,640,22),status,12,Muted);Box(new Rect(1068,619,36,22),card);Label(new Rect(1068,619,36,22),"ESC",10,Muted,true,TextAnchor.MiddleCenter);Label(new Rect(1113,619,58,22),"Schließen",12,Muted);
        Label(new Rect(500,670,280,18),"NEON  /  TIMING TERMINAL",9,Muted,true,TextAnchor.MiddleCenter);
        if(classPopup)FilterPopup();if(editProfile)ProfilePopup();
    }
    void Sidebar()
    {
        Label(new Rect(108,151,200,24),"STRECKEN",10,Muted,true);
        int[] choices={7,5,0,6};string[] names={"Suzuka Circuit","Neon Ring","Neon Ridge","Kurzstrecke"};string[] subtitles={"Grand-Prix-Strecke","Grand-Prix-Strecke","Runde & Mehr-Runden-Rennen","Zeitfahren"};
        for(int i=0;i<4;i++)
        {
            bool active=i==2?owner.Course<=4:owner.Course==choices[i];var r=new Rect(104,187+i*67,209,58);
            if(active)Box(r,selected);else if(r.Contains(Event.current.mousePosition))Box(r,card);if(active)Fill(new Rect(r.x+1,r.y+15,2,28),Cyan);
            Label(new Rect(r.x+15,r.y+8,180,24),names[i],14,active?Cyan:White);Label(new Rect(r.x+15,r.y+32,180,18),subtitles[i],10,Muted);
            if(GUI.Button(r,GUIContent.none,GUIStyle.none))owner.PickCourse(choices[i]);
        }
        Box(new Rect(104,503,209,88),card);Label(new Rect(118,512,180,18),owner.Online?"ANGEMELDET ALS":"DEIN PROFIL",10,Muted,true);
        Fitted(new Rect(118,535,181,26),owner.AccountName,15,White,true);
        if(!owner.Online){if(GUI.Button(new Rect(117,566,177,18),"Profilname bearbeiten  ›",Text(11,Cyan))){draft=owner.AccountName;editProfile=true;}}
        else Label(new Rect(118,565,180,18),Training?"Online-Training":"Gemeinsame Bestenliste",10,Muted);
    }
    void Content()
    {
        Label(new Rect(354,146,480,43),Circuit(owner.Course),30,White,true);if(owner.Course>4)Label(new Rect(356,191,470,23),Mode(owner.Course),12,Muted);
        var filter=new Rect(853,158,313,40);Box(filter,classPopup?selected:card);Fitted(new Rect(filter.x+14,filter.y,filter.width-47,filter.height),ClassName(owner.ClassFilter),12);
        Stroke(new Vector2(1142,176),new Vector2(1147,181),Muted);Stroke(new Vector2(1147,181),new Vector2(1152,176),Muted);
        if(GUI.Button(filter,GUIContent.none,GUIStyle.none)){classPopup=!classPopup;search="";filterScroll=Vector2.zero;}
        if(owner.Course<=4){string[] modes={"Rundenzeit","1 Runde","3 Runden","5 Runden","10 Runden"};for(int i=0;i<5;i++)if(Tap(new Rect(354+i*100,207,94,27),modes[i],owner.Course==i))owner.PickCourse(i);}
        else Label(new Rect(356,215,750,18),string.IsNullOrEmpty(owner.ClassFilter)?"Übersicht · wähle Fahrzeug und Fahrmodus zum direkten Vergleich.":ClassName(owner.ClassFilter),10,Muted,true);
        NeonRaceLeaderboard.Result own=null;foreach(var r in rows)if(owner.IsOwn(r)&&(own==null||r.milliseconds<own.milliseconds))own=r;
        Metric(new Rect(354,246,261,82),"BESTZEIT DIESER WERTUNG",rows.Count>0?NeonRaceLeaderboard.Time(rows[0].milliseconds):"--:--.---",rows.Count>0?rows[0].driver:"Noch keine Zeit",true);
        Metric(new Rect(629,246,261,82),"DEINE BESTZEIT",own!=null?NeonRaceLeaderboard.Time(own.milliseconds):"--:--.---",own!=null?VillaVehicleSelection.DisplayName(own.vehicle):Training?"Online-Wertung gesperrt":"Deine nächste Runde zählt",false);
        Box(new Rect(904,246,262,82),card);Label(new Rect(920,254,230,20),"GEWERTETE ZEITEN",10,Muted,true);Number(new Rect(920,276,90,31),rows.Count.ToString("00"),largeTime,White);Label(new Rect(984,290,165,20),owner.Online?"gemeinsam · Top 100":"in deinem Profil",12,Muted);Table();
    }
    void Metric(Rect r,string caption,string value,string detail,bool highlight)
    {Box(r,highlight?selected:card);Label(new Rect(r.x+16,r.y+8,r.width-32,16),caption,10,Muted,true);Number(new Rect(r.x+15,r.y+29,r.width-30,32),value,largeTime,highlight?Cyan:White);Label(new Rect(r.x+17,r.y+61,r.width-34,16),detail,10,Muted);}
    void Table()
    {
        string[] headings={"PLATZ","FAHRER","FAHRZEUG / MODUS","FAHRZEIT","STRAFE","GESAMT"};float[] xs={12,58,228,435,565,684},ws={42,158,195,103,101,102};
        for(int i=0;i<6;i++)Label(new Rect(354+xs[i],347,ws[i],25),headings[i],10,Muted,true,i>=3?TextAnchor.MiddleRight:TextAnchor.MiddleLeft);
        Fill(new Rect(354,376,812,1),Line);
        if(rows.Count==0)
        {
            Box(new Rect(354,389,812,205),subtle);Label(new Rect(380,421,750,34),owner.Online&&NeonRankedClient.Loading?"Zeiten werden geladen …":Training?"Abgesichertes Training":"Hier beginnt die nächste Bestzeit.",23,White,true,TextAnchor.MiddleCenter);
            Label(new Rect(386,467,748,48),Training?"Runden bleiben Training. Online-Bestzeiten benötigen unabhängige Serverphysik.":owner.Online?"Schließe eine gültige Runde ab. Deine bestätigte Zeit erscheint automatisch.":"Schließe eine gültige Runde ab. Deine Zeit bleibt in deinem lokalen Profil.",13,Muted,false,TextAnchor.MiddleCenter);return;
        }
        float height=rows.Count*56;Scrollbar(new Rect(1160,386,4,212),height,212,ref scroll);
        scroll=GUI.BeginScrollView(new Rect(354,386,812,212),scroll,new Rect(0,0,794,Mathf.Max(212,height)),false,false,GUIStyle.none,GUIStyle.none);
        int first=Mathf.Max(0,Mathf.FloorToInt(scroll.y/56)),last=Mathf.Min(rows.Count,first+6);
        for(int i=first;i<last;i++)
        {
            var row=rows[i];float y=i*56;bool own=owner.IsOwn(row);Box(new Rect(0,y,794,50),own?selected:(i%2==0?card:subtle));if(own)Fill(new Rect(1,y+12,2,26),Cyan);
            Label(new Rect(12,y+9,36,31),(i+1).ToString("00"),17,i==0?Cyan:Muted,true);Fitted(new Rect(58,y+6,158,26),row.driver,14,White,true);
            if(own)Label(new Rect(58,y+30,155,15),owner.Online?"DEINE ZEIT":"EIGENES PROFIL",9,Cyan,true);
            Fitted(new Rect(228,y+5,195,25),string.IsNullOrEmpty(row.vehicle)?"Frühere Bestzeit":VillaVehicleSelection.DisplayName(row.vehicle));Label(new Rect(228,y+29,195,17),ClassDetail(row),10,Muted);
            Number(new Rect(435,y+8,103,32),NeonRaceLeaderboard.Time(row.Raw),time,new Color(.73f,.81f,.83f));Number(new Rect(565,y+8,101,32),NeonRaceLeaderboard.Time(row.Penalty),time,row.Penalty>0?new Color(1,.72f,.4f):Muted);Number(new Rect(684,y+8,102,32),NeonRaceLeaderboard.Time(row.milliseconds),time,i==0?Cyan:White);
        }
        GUI.EndScrollView();
    }
    void Scrollbar(Rect bar,float content,float visible,ref Vector2 position)
    {
        float max=Mathf.Max(0,content-visible);position.y=Mathf.Clamp(position.y,0,max);if(max<=0)return;
        float h=Mathf.Max(26,bar.height*visible/content),travel=bar.height-h;var thumb=new Rect(bar.x,bar.y+travel*position.y/max,bar.width,h);int id=GUIUtility.GetControlID(FocusType.Passive);var e=Event.current;
        if(GUI.enabled&&e.type==EventType.MouseDown&&new Rect(bar.x-7,bar.y,18,bar.height).Contains(e.mousePosition)){dragControl=id;GUIUtility.hotControl=id;dragOffset=thumb.Contains(e.mousePosition)?e.mousePosition.y-thumb.y:h*.5f;position.y=Mathf.Clamp01((e.mousePosition.y-bar.y-dragOffset)/travel)*max;e.Use();}
        if(GUI.enabled&&e.type==EventType.MouseDrag&&GUIUtility.hotControl==dragControl&&dragControl!=0){position.y=Mathf.Clamp01((e.mousePosition.y-bar.y-dragOffset)/travel)*max;e.Use();}
        if(e.type==EventType.MouseUp&&GUIUtility.hotControl==dragControl&&dragControl!=0){GUIUtility.hotControl=0;dragControl=0;e.Use();}Fill(bar,Line);Fill(thumb,Cyan*.7f);
    }
    void FilterPopup()
    {
        Fill(new Rect(84,130,1112,526),new Color(.008f,.02f,.03f,.9f));Box(new Rect(420,173,670,385),shell);Label(new Rect(444,188,590,30),"Fahrzeug & Fahrmodus",22,White,true);
        if(Tap(new Rect(1035,187,32,30),"×"))classPopup=false;
        search=GUI.TextField(new Rect(444,233,622,36),search,64,input);if(search.Length==0)Label(new Rect(458,238,590,26),"Fahrzeug oder Fahrmodus suchen …",12,Muted);
        var list=classes.FindAll(c=>string.IsNullOrEmpty(c)||ClassName(c).IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0);
        Scrollbar(new Rect(1058,282,4,236),list.Count*43,236,ref filterScroll);
        filterScroll=GUI.BeginScrollView(new Rect(444,282,622,236),filterScroll,new Rect(0,0,600,Mathf.Max(236,list.Count*43)),false,false,GUIStyle.none,GUIStyle.none);
        int first=Mathf.Max(0,Mathf.FloorToInt(filterScroll.y/43));for(int i=first;i<Mathf.Min(list.Count,first+7);i++)
        {
            string key=list[i];var r=new Rect(0,i*43,598,37);bool current=key==owner.ClassFilter;Box(r,current?selected:card);Fitted(new Rect(14,r.y,555,37),ClassName(key));if(current)Label(new Rect(563,r.y,25,37),"✓",14,Cyan);
            if(GUI.Button(r,GUIContent.none,GUIStyle.none)){owner.PickClass(key);classPopup=false;}
        }
        GUI.EndScrollView();Label(new Rect(445,527,600,20),owner.Online?"Jede Wertung trennt Fahrzeugmodell und Fahrmodus.":"Deine Modell-, PI- und Fahrmoduswertungen.",12,Muted);
    }
    void ProfilePopup()
    {
        Fill(new Rect(84,130,1112,526),new Color(.008f,.02f,.03f,.9f));Box(new Rect(408,219,560,262),shell);Label(new Rect(436,240,500,35),"Dein lokales Profil",24,White,true);Label(new Rect(437,286,500,23),"So erscheint dein Name neben deinen gespeicherten Zeiten.",12,Muted);
        draft=GUI.TextField(new Rect(436,328,504,42),draft??"",24,input);if(Tap(new Rect(436,392,240,44),"Speichern",true)&&owner.Rename(draft))editProfile=false;if(Tap(new Rect(692,392,248,44),"Zurück"))editProfile=false;
        if(!string.IsNullOrEmpty(owner.Message))Label(new Rect(437,446,500,22),owner.Message,11,new Color(1,.72f,.4f));
    }
}

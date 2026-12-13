using System.Collections.Generic;
using UnityEngine;

/// <summary>Shared, driver-facing race entry presentation for all circuits.</summary>
public static class NeonRaceMenuUI
{
    public enum Choice { None, TimeTrial, FreeDrive, Continue, RaceOne, RaceThree, RaceFive }
    static readonly Choice[] StandardChoices = { Choice.TimeTrial, Choice.FreeDrive, Choice.Continue };
    static readonly Choice[] RidgeChoices = { Choice.TimeTrial, Choice.RaceOne, Choice.RaceThree, Choice.RaceFive, Choice.FreeDrive, Choice.Continue };

    internal static int TimedRaceLaps(Choice choice) => choice switch
    {
        Choice.RaceOne => 1,
        Choice.RaceThree => 3,
        Choice.RaceFive => 5,
        _ => 0
    };
    static readonly Color Ink = new Color(.055f, .075f, .105f, .98f);
    static readonly Color Cyan = new Color(.25f, .91f, .94f, 1f);
    static readonly Color White = new Color(.94f, .97f, .98f, 1f);
    static readonly Color Muted = new Color(.64f, .73f, .78f, 1f);
    static readonly Dictionary<string, Vector3[]> Previews = new Dictionary<string, Vector3[]>();
    static GUIStyle title, label, eyebrow, description, buttonTitle, buttonDescription, hint;
    static string lastTrack;
    static int selected;

    public static string TrackName(string trackId)
    {
        switch (trackId) {
            case "ring": return "NEON RING CIRCUIT";
            case "suzuka": return "SUZUKA CIRCUIT";
            default: return "NEON RIDGE RACEWAY";
        }
    }
    public static string TrackInfo(string trackId)
    {
        switch (trackId) {
            case "ring": return (NeonRingCircuit.Length / 1000f).ToString("F2") + " KM   /   13 M BREIT";
            case "suzuka": return "5,81 KM   /   14 M BREIT";
            default: return "4,20 KM   /   11 M BREIT";
        }
    }
    static string TrackDescription(string trackId)
    {
        switch (trackId) {
            case "ring": return "Grand-Prix-Kurs und flüssige Waldpassagen";
            case "suzuka": return "Technischer Rundkurs mit legendärer Acht";
            default: return "Abwechslungsreicher Kurs durch die Hügellandschaft";
        }
    }
    static void EnsureStyles()
    {
        if (title != null) return;
        title = Style(31, FontStyle.Bold, White); label = Style(15, FontStyle.Normal, White);
        eyebrow = Style(11, FontStyle.Bold, Cyan); description = Style(14, FontStyle.Normal, Muted);
        buttonTitle = Style(19, FontStyle.Bold, White); buttonDescription = Style(12, FontStyle.Normal, Muted);
        hint = Style(11, FontStyle.Normal, Muted);
        title.clipping = TextClipping.Clip; description.wordWrap = true; buttonDescription.wordWrap = true;
    }
    static GUIStyle Style(int size, FontStyle weight, Color color)
    {
        var style = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = weight, padding = new RectOffset(), margin = new RectOffset(), alignment = TextAnchor.MiddleLeft };
        style.normal.textColor = color; return style;
    }
    static void Fill(Rect rect, Color color)
    {
        Color prior = GUI.color; GUI.color = color; GUI.DrawTexture(rect, Texture2D.whiteTexture); GUI.color = prior;
    }
    static void Line(Vector2 a, Vector2 b, float width, Color color)
    {
        Vector2 d = b-a;
        if (d.sqrMagnitude < .0001f) return;
        Matrix4x4 oldMatrix = GUI.matrix; Color oldColor = GUI.color;
        // Compose in the panel's local coordinates so nested menu scaling does
        // not rotate or translate line segments around the wrong screen origin.
        GUI.matrix = oldMatrix * Matrix4x4.TRS(new Vector3(a.x, a.y, 0f),
            Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg), Vector3.one);
        GUI.color = color; GUI.DrawTexture(new Rect(0f, -width*.5f, d.magnitude, width), Texture2D.whiteTexture);
        GUI.color = oldColor; GUI.matrix = oldMatrix;
    }
    static Vector3[] PreviewPoints(string trackId)
    {
        if (Previews.TryGetValue(trackId, out Vector3[] result)) return result;
        if (trackId == "ring" || trackId == "suzuka")
        {
            IReadOnlyList<Vector3> source = trackId == "ring" ? NeonRingCircuit.Centerline : NeonSuzukaCircuit.Centerline;
            int count = Mathf.Min(240, source.Count-1); result = new Vector3[count];
            for (int i=0;i<count;i++) result[i] = source[(int)((long)i * (source.Count-1) / count)];
        }
        else
        {
            // Survey points match the existing Ridge circuit; use the built survey when present.
            var circuit = Object.FindFirstObjectByType<NeonRidgeCircuit>();
            if (circuit != null && circuit.Centre != null && circuit.Centre.Length > 0)
            {
                result = new Vector3[240];
                for (int i=0;i<result.Length;i++) result[i]=circuit.Centre[i*circuit.Centre.Length/result.Length];
            }
            else
            {
                Vector2[] p = { new Vector2(-450,-360), new Vector2(-200,-430), new Vector2(100,-410), new Vector2(350,-370), new Vector2(480,-250), new Vector2(500,-40), new Vector2(460,160), new Vector2(420,350), new Vector2(300,440), new Vector2(150,400), new Vector2(60,280), new Vector2(25,100), new Vector2(-20,-100), new Vector2(-80,-145), new Vector2(-140,-100), new Vector2(-160,100), new Vector2(-190,300), new Vector2(-300,400), new Vector2(-430,300), new Vector2(-490,120), new Vector2(-460,-100), new Vector2(-480,-250) };
                result = new Vector3[p.Length*10];
                for(int i=0;i<result.Length;i++)
                {
                    int n=i/10; float t=(i%10)/10f; Vector2 a=p[(n+p.Length-1)%p.Length], b=p[n], c=p[(n+1)%p.Length], d=p[(n+2)%p.Length];
                    Vector2 q=.5f*(2*b+(-a+c)*t+(2*a-5*b+4*c-d)*t*t+(-a+3*b-3*c+d)*t*t*t);
                    result[i]=new Vector3(q.x,0,q.y);
                }
            }
        }
        Previews[trackId] = result; return result;
    }
    /// <summary>Draws a route preview from the surveyed centerline, also usable by the race setup flow.</summary>
    public static void DrawPreview(Rect area, string trackId)
    {
        if (Event.current.type != EventType.Repaint) return;
        Fill(area, new Color(.045f,.10f,.13f,1f));
        // Subtle topographic grid gives the route graphic a sense of scale.
        for(int i=1;i<8;i++) Fill(new Rect(area.x+area.width*i/8f,area.y,1f,area.height),new Color(.18f,.34f,.37f,.18f));
        for(int i=1;i<5;i++) Fill(new Rect(area.x,area.y+area.height*i/5f,area.width,1f),new Color(.18f,.34f,.37f,.18f));
        var points=PreviewPoints(trackId); if(points==null||points.Length<2)return;
        // Rotate the particularly narrow north-south Ring to use the landscape
        // preview area; rotation preserves the real proportions and crossings.
        Vector2 PreviewPosition(Vector3 p) => trackId == "ring" ? new Vector2(p.z, -p.x) : new Vector2(p.x, p.z);
        float minX=float.PositiveInfinity,maxX=float.NegativeInfinity,minZ=float.PositiveInfinity,maxZ=float.NegativeInfinity;
        foreach(Vector3 p in points){Vector2 q=PreviewPosition(p);minX=Mathf.Min(minX,q.x);maxX=Mathf.Max(maxX,q.x);minZ=Mathf.Min(minZ,q.y);maxZ=Mathf.Max(maxZ,q.y);}
        float spanX=Mathf.Max(1,maxX-minX),spanZ=Mathf.Max(1,maxZ-minZ);
        float scale=Mathf.Min((area.width-90f)/spanX,(area.height-86f)/spanZ);
        Vector2 Project(Vector3 p){Vector2 q=PreviewPosition(p);return new Vector2(area.center.x+(q.x-(minX+maxX)*.5f)*scale,area.center.y-(q.y-(minZ+maxZ)*.5f)*scale);}
        for(int pass=0;pass<3;pass++)
        {
            float width=pass==0?12f:pass==1?7f:3.6f;
            Color color=pass==0?new Color(.10f,.42f,.45f,.30f):pass==1?new Color(.05f,.08f,.10f,1f):new Color(.55f,.96f,.96f,1f);
            for(int i=0;i<points.Length;i++)Line(Project(points[i]),Project(points[(i+1)%points.Length]),width,color);
        }
        Vector2 start=Project(points[0]); Fill(new Rect(start.x-4,start.y-4,8,8),new Color(1,.86f,.40f,1));
    }
    static bool Action(Rect rect, int index, string headline, string subline)
    {
        bool active=selected==index||rect.Contains(Event.current.mousePosition);
        Fill(rect,active?new Color(.105f,.22f,.25f,1):new Color(.085f,.12f,.16f,1));
        Fill(new Rect(rect.x,rect.y,active?4f:2f,rect.height),active?Cyan:new Color(.25f,.35f,.39f,1));
        float top = rect.y + (rect.height - 44f) * .5f;
        GUI.Label(new Rect(rect.x+18,top,rect.width-32,24),headline,buttonTitle);
        GUI.Label(new Rect(rect.x+18,top+23f,rect.width-32,20),subline,buttonDescription);
        return GUI.Button(rect,GUIContent.none,GUIStyle.none);
    }
    public static Choice Draw(string trackId, string notice = null)
    {
        if(string.IsNullOrEmpty(trackId))trackId="ridge";
        EnsureStyles();
        if(lastTrack!=trackId){lastTrack=trackId;selected=0;}
        bool ridge = trackId == "ridge";
        var choices = ridge ? RidgeChoices : StandardChoices;
        Choice choice=Choice.None;
        Event e=Event.current;
        if(e.type==EventType.KeyDown)
        {
            if(e.keyCode==KeyCode.UpArrow||e.keyCode==KeyCode.W){selected=(selected+choices.Length-1)%choices.Length;e.Use();}
            else if(e.keyCode==KeyCode.DownArrow||e.keyCode==KeyCode.S){selected=(selected+1)%choices.Length;e.Use();}
            else if(e.keyCode==KeyCode.Return||e.keyCode==KeyCode.KeypadEnter){choice=choices[selected];e.Use();}
        }
        Matrix4x4 old=GUI.matrix; Color oldColor=GUI.color;
        Fill(new Rect(0,0,Screen.width,Screen.height),new Color(.01f,.02f,.03f,.76f));
        float scale=Mathf.Min(Screen.width/1280f,Screen.height/720f);
        GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-1280f*scale)*.5f,(Screen.height-720f*scale)*.5f,0),Quaternion.identity,new Vector3(scale,scale,1))*old;
        Rect panel=new Rect(105,76,1070,570); Fill(panel,Ink);
        Fill(new Rect(panel.x,panel.y,panel.width,3),Cyan);
        GUI.Label(new Rect(140,103,620,20),"NEON DISTRICT  /  RENNSTRECKE",eyebrow);
        GUI.Label(new Rect(140,128,700,44),TrackName(trackId),title);
        GUI.Label(new Rect(140,172,600,23),TrackInfo(trackId),label);
        GUI.Label(new Rect(140,201,570,23),TrackDescription(trackId),description);
        GUI.Label(new Rect(140,245,500,20),"STRECKENVERLAUF",eyebrow);
        DrawPreview(new Rect(140,273,510,260),trackId);
        GUI.Label(new Rect(140,542,510,24),"Gelb: Start / Ziel   ·   Streckenverlauf maßstabsgetreu",hint);
        GUI.Label(new Rect(690,245,410,20),"WAS MÖCHTEST DU TUN?",eyebrow);
        for (int i = 0; i < choices.Length; i++)
        {
            var action = choices[i];
            int laps = TimedRaceLaps(action);
            (string headline, string subline) = action switch
            {
                Choice.TimeTrial => ("Zeitfahren", "Fahre um deine beste gültige Runde."),
                Choice.FreeDrive => ("Freie Fahrt", "Erkunde die Strecke ohne Zeitdruck."),
                Choice.Continue => ("Weiterfahren", "Menü schließen und ohne Rennstart weiterfahren."),
                _ => TimedRaceLabels(laps)
            };
            if (Action(new Rect(690, 273 + i * (ridge ? 51 : 81), 440, ridge ? 46 : 70), i, headline, subline))
                choice = action;
        }
        if(!string.IsNullOrEmpty(notice))GUI.Label(new Rect(690,ridge ? 581 : 516,440,28),notice,description);
        GUI.Label(new Rect(690,ridge ? 609 : 563,440,25),"↑ / ↓ AUSWÄHLEN    ·    ENTER BESTÄTIGEN    ·    ESC SCHLIESSEN",hint);
        GUI.matrix=old; GUI.color=oldColor;
        return choice;
    }

    private static (string headline, string subline) TimedRaceLabels(int laps)
    {
        var credits = NeonRaceLeaderboard.TimedRaceCredits(laps);
        bool local = NeonSaveSystem.LocalGarage != null;
        int finish = local ? NeonPlayerPropertyCatalog.AddEventBonus(credits.finish) : credits.finish;
        int best = local ? NeonPlayerPropertyCatalog.AddEventBonus(credits.best) : credits.best;
        return ($"Zeitrennen · {laps} {(laps == 1 ? "Runde" : "Runden")}",
            $"{finish:N0} Cr im Ziel · +{best:N0} Cr bei Bestzeit");
    }

    internal static bool DrawClubStarts(string track, PrototypeCarController car)
    {
        if (!NeonLateShift.Available || NeonLateShift.IsRunning || NeonThursdayRuns.IsRunning) return false;
        var runs = NeonThursdayData.Current?.runs;
        var run = runs == null ? null : System.Array.Find(runs, entry => entry.type == track);
        if (NeonThursdayRuns.CanStart(run, car, inRaceMenu: true))
        {
            NeonGarageMenuTheme.Initialize();
            if (NeonGarageMenuTheme.Button(new Rect(18f, 61f, 310f, 38f), "Donnerstag · " + run.title) &&
                NeonThursdayRuns.TryStart(run, car, inRaceMenu: true)) return true;
        }
        var rival = NeonLateShift.Tracked;
        if (rival?.showdown.typ != track || !NeonLateShift.Ready(rival, car))
            rival = System.Array.Find(NeonLateShiftData.Current.rivalen,
                candidate => candidate.showdown.typ == track && NeonLateShift.Ready(candidate, car));
        if (rival == null) return false;
        NeonGarageMenuTheme.Initialize();
        return NeonGarageMenuTheme.Button(new Rect(18f, 18f, 285f, 38f), "Showdown · " + rival.name) &&
            NeonLateShift.TryStart(rival, car, inRaceMenu: true);
    }
}

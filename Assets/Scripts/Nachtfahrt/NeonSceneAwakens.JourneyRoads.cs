using System.Collections.Generic;
using UnityEngine;

internal sealed partial class NeonSceneAwakens
{
    static bool HistoryPublic => SideCEntry?.choice == ArchiveNames;
    static bool PersonalInvites => NeonMissionJournal.Find("night-invites")?.choice == 1;
    // Places are existing physical aprons. Cars at the meeting occupy the
    // continuous south departure aisle, clear of the public through lane.
    static Vector3 Anchor(Place place) => place switch {
        Place.Osttor => SideCParking,
        Place.Gleis => RoadPoint(1644,-1979),
        Place.Aushang => PaperBay,
        Place.Westbogen => NeonNightRun.EndBay(2),
        Place.Ridge => NeonNightRun.LeylaBay,
        Place.Fontanelles => NeonNightRun.EndBay(1),
        Place.Terrasse => NeonFontanellesLookout.ReturnBay,
        _ => NeonFirstDrive.GarageDoor
    };
    static Vector3 Waypoint(Place place) => place switch {
        Place.Osttor => SideCDestination, Place.Gleis or Place.Aushang => NeonFirstDrive.Meeting,
        Place.Westbogen => NeonNightRun.EndAccess(2), Place.Ridge => NeonNightRun.RidgeIn,
        Place.Fontanelles => NeonFirstDrive.Home, Place.Garage => NeonFirstDrive.GarageDoor, _ => Anchor(place)
    };
    void GuideJourney(Place place)
    {
        if (place==Place.Garage) map.GuideJourneyGarage();
        else map.GuideMission(Waypoint(place));
    }
    static string PlaceName(Place place) => place switch {
        Place.Gleis => "Südplatz · Midnight Yard", Place.Ridge => "Neon Ridge · Fahrerlager",
        Place.Aushang => "Midnight Yard · Spätschicht-Aushang", Place.Terrasse => NeonFontanellesLookout.PlaceName,
        Place.Westbogen => "Westbogen Automobile", Place.Fontanelles => "Einfahrt Fontanelles",
        Place.Osttor => "Osttor · Schichtablage", _ => "Deine Garage"
    };
    static Place Destination(Road road) => road switch {
        Road.Archive => Place.Gleis, Road.Fox => Place.Fontanelles, Road.Help => Place.Westbogen, _ => Place.Terrasse
    };
    static Vector3[] DealerExit(NeonDestinations.Site lot, bool east)
    {
        // South of the parked row, never through the salesroom or its footpath.
        float x = east ? 19.5f : 15.5f;
        float z = east ? 46 : 42;
        return new[] { lot.At(x,z,.03f),lot.At(x-3,z,.03f),lot.At(2,z-1,.03f),
            lot.At(-1.8f,z-3,.03f),lot.At(-2.5f,z-6,.03f),lot.At(-2.5f,29,.03f) };
    }
    static Vector3[] TerraceParking(int slot)
    {
        var bay=NeonFontanellesLookout.Bay(slot);
        var entrance=NeonFontanellesLookout.ReturnEntrance;
        return new[]{entrance,new Vector3(entrance.x,entrance.y,bay.z-1.35f),
            new Vector3(-953.1f,.08f,bay.z-.25f),new Vector3(-955.2f,bay.y,bay.z),bay};
    }
    static Vector3[] HomeParking(int slot)
    {
        // GPS arrives on the northbound half of the access lane. Inserting the
        // centre-line marker at the same longitudinal station produces a sideways
        // turn of the whole chassis before it reaches the actual driveway.
        var points=new List<Vector3>();
        float finalX=slot==0?-18.4f:-22.5f;
        float finalZ=slot==0?-21:-28;
        for(int i=1;i<=8;i++)
        {
            float t=i/8f;
            float x=Mathf.Lerp(-18.5f,finalX,Mathf.SmoothStep(0,1,t));
            points.Add(NeonFontanellesHouse.Point(new Vector3(x,Mathf.Lerp(.03f,.05f,t),Mathf.Lerp(-39,finalZ,t))));
        }
        return points.ToArray();
    }
    static Vector3 ParadeVia(bool ridgeSide) => ridgeSide ? RoadPoint(2010.0002f,647.2501f) : RoadPoint(-1549.2302f,31.180777f);
    static NeonStoryConvoy JourneyPath(NeonWorldMap nav, Road road, bool ridgeSide, int metres)
    {
        RoutePoints(road,ridgeSide,out var exit,out var streets,out var park);
        return nav.PlanConvoy(exit,streets,park,metres);
    }
    static void RoutePoints(Road road,bool ridgeSide,out Vector3[] exit,out Vector3[] streets,out Vector3[] park)
    {
        switch (road)
        {
            case Road.Archive:
                exit = DealerExit(NeonDestinations.EastGate,true);
                streets = new[] { exit[exit.Length-1], RoadPoint(1678,-1953) };
                park = Points((1672,-1953.5f),(1666,-1954),(1658,-1954.5f),(1640,-1955),
                    (1634,-1955.5f),(1630.5f,-1957),(1628,-1959.5f),(1626.5f,-1963),(1626,-1969.5f));
                break;
            case Road.Fox:
                exit = DealerExit(NeonFirstDrive.Dealer,false);
                streets = new[] {exit[exit.Length-1],NeonFirstDrive.Home};
                park = HomeParking(0);
                break;
            case Road.Help:
                exit = new[] {NeonNightRun.LeylaBay,NeonNightRun.RidgeOut};
                streets = new[] {NeonNightRun.RidgeOut,NeonNightRun.EndAccess(2)};
                park = new[] {NeonFirstDrive.Dealer.At(3,39,.03f),NeonFirstDrive.Dealer.At(5,41,.03f),NeonNightRun.EndBay(2)};
                break;
            case Road.Parade:
                exit = ClubSouthExit();
                streets = new[] {exit[exit.Length-1],ParadeVia(ridgeSide),NeonFontanellesLookout.ReturnEntrance};
                park = TerraceParking(0);
                break;
            default: throw new System.ArgumentOutOfRangeException(nameof(road));
        }
    }
    static Vector3[] ReturnStreets(Road road,bool ridgeSide)
    {
        Vector3 clubIn=RoadPoint(1678,-1953);
        return road switch {
            Road.Archive => new[]{RoadPoint(1677.5f,-1986),SideCDestination},
            Road.Fox => new[]{NeonFirstDrive.Home,NeonNightRun.EndAccess(2)},
            Road.Help => new[]{NeonFirstDrive.Dealer.At(-2.5f,29,.03f),NeonNightRun.RidgeIn},
            Road.Parade => new[]{NeonFontanellesLookout.Street,ParadeVia(ridgeSide),clubIn},
            _ => throw new System.ArgumentOutOfRangeException(nameof(road))
        };
    }
    bool CheckRouteCard()
    {
        bool via = LeylaInvited == PersonalInvites;
        var outbound = JourneyPath(map,Road.Parade,via,0);
        var back = map.PlanConvoy(new[] {NeonFontanellesLookout.Street},ReturnStreets(Road.Parade,via),new[] {NeonFirstDrive.Meeting},0);
        return outbound != null && back != null && outbound.Length > 100 && back.Length > 100;
    }
    static readonly string[] SmallParade = {"Niko","Mira","Leyla","Martin"};
    static readonly string[] OpenParade = {"Niko","Mira","Leyla","Jona","Martin"};
    static readonly string[] PersonalYard = {"Niko","Mira","Leyla","Martin","Jona"};
    static string[] ParadeRoster => PersonalInvites ? SmallParade : OpenParade;
    GameObject routeExhibit;
    void StageRouteExhibit(Place site)
    {
        if (routeExhibit!=null || site!=Place.Gleis && site!=Place.Terrasse && site!=Place.Ridge) return;
        bool terrace=site==Place.Terrasse, track=site==Place.Ridge;
        Vector3 basePoint=terrace?NeonFontanellesLookout.Bay(3)+new Vector3(-6.2f,0,0):track?
            NeonRidgeEntrance.Center+new Vector3(2.3f,.025f,13.1f):RoadPoint(1621.8f,-1966.7f);
        string heading=terrace?"FONTANELLES   /   PANORAMA":track?"NEON RIDGE   /   TEMPS DE RÉFÉRENCE":"MIDNIGHT YARD   /   STRECKENKARTE";
        routeExhibit=new GameObject(heading);
        routeExhibit.transform.SetParent(NeonSaveSystem.Instance.transform,false);
        routeExhibit.transform.SetPositionAndRotation(basePoint,Quaternion.Euler(0,terrace?176:track?85:42,0));
        var root=routeExhibit.transform;
        var metal=new NeonPilotBatch(root,"Messingfassung und Stahlfüße",NeonCity40.Material("MetalDark"));
        var panel=new NeonPilotBatch(root,"Geschliffener Sockel",NeonCity40.Material("StoneCool"));
        var gold=new NeonPilotBatch(root,"Eingelegte Streckenlinie",NeonRoadSurface.YellowPaint);
        var cream=new NeonPilotBatch(root,"Höhenlinien und Emailmarken",NeonRoadSurface.WhitePaint);
        Vector3 P(float x,float y,float z)=>root.TransformPoint(new Vector3(x,y,z));
        void Plate(NeonPilotBatch batch,float x0,float y0,float x1,float y1,float z)
            =>batch.Quad(P(x0,y0,z),P(x0,y1,z),P(x1,y1,z),P(x1,y0,z));
        foreach(float x in new[]{-.73f,.73f})
        {
            metal.Cylinder(P(x,.04f,.12f),P(x,1.54f,.12f),.051f,.042f,10);
            panel.Cylinder(P(x,0,.12f),P(x,.08f,.12f),.18f,.14f,12);
        }
        Plate(metal,-1.12f,.82f,1.12f,1.78f,.09f);
        Plate(panel,-1.06f,.87f,1.06f,1.72f,.081f);
        // Original low-relief silhouette. The terrace plate frames the skyline;
        // the route plates share the stops' visual vocabulary.
        for(int i=0;i<19;++i)
        {
            float x=-.96f+i*.103f;
            float roof=1.1f+.06f*Mathf.Sin(i*.83f)+.135f*Mathf.Abs(Mathf.Sin(i*2.3f));
            Plate(metal,x,1.02f,x+.079f,roof,.07f);
            if(i%3==0)Plate(cream,x+.024f,1.057f,x+.038f,roof-.02f,.063f);
        }
        Vector3 previous=P(-.96f,1.14f,.048f);
        for(int i=1;i<=9;++i)
        {
            Vector3 next=P(-.96f+i*.211f,1.19f+.065f*Mathf.Sin(i*.83f),.048f);
            gold.Cylinder(previous,next,.009f,.009f,6);
            if(i%3==0)gold.Cylinder(next,next-root.forward*.013f,.029f,.029f,12);
            previous=next;
        }
        void Engraving(string words,float y,float size)
        {
            var go=new GameObject(words);go.transform.SetParent(root,false);go.transform.localPosition=new Vector3(0,y,.055f);
            var label=go.AddComponent<TextMesh>();label.text=words;label.anchor=TextAnchor.MiddleCenter;label.alignment=TextAlignment.Center;
            label.fontSize=64;label.characterSize=size;label.color=new Color(.20f,.20f,.17f);
            go.AddComponent<NeonAutobahnDepthText>().Configure(label);
        }
        Engraving(heading,1.55f,.0105f);
        Engraving(terrace?"STADTTERRASSE     ·     7,2 m":track?"LEYLA     ·     03:00,00     ·     1 RUNDE":"RIDGE      /      WESTBOGEN      /      FONTANELLES",.95f,.0078f);
        // The same two pooled street lights already serve courtyard fittings. Each
        // anchor marks a real downlight, with its arm extending over the walkway.
        if (!track)
        {
            var stones=NeonCity40.Material("StoneWarm");
            var glass=new NeonPilotBatch(root,"Opalglas der Wegleuchten",stones);
            void Downlight(Vector3 foot, Vector3 arm)
            {
                Vector3 cap=foot+Vector3.up*3.58f;
                Vector3 shade=cap+arm;
                metal.Cylinder(foot,foot+Vector3.up*.14f,.19f,.14f,12);
                metal.Cylinder(foot,cap,.082f,.06f,10);
                metal.Cylinder(cap,shade,.045f,.045f,8);
                metal.Cylinder(shade-Vector3.up*.09f,shade+Vector3.up*.03f,.22f,.14f,12);
                glass.Cylinder(shade-Vector3.up*.14f,shade-Vector3.up*.088f,.182f,.208f,12);
                var anchor=new GameObject("Weglicht").transform;
                anchor.SetParent(root,true);anchor.position=foot+arm;
                NeonCityLighting.RegisterCourtyardLamp(anchor);
            }
            if (terrace) Downlight(NeonFontanellesLookout.RecordingCorner+Vector3.forward*2,Vector3.back*.8f);
            else
            {
                Downlight(RoadPoint(1621.2f,-1968.1f),Vector3.right*1.15f);
                Downlight(RoadPoint(1642,-1983.6f),Vector3.forward*1.15f);
            }
            var lenses=glass.Finish(false);
            if (lenses!=null) NeonCityLighting.RegisterEmissive(lenses,new Color(.77f,.75f,.66f),new Color(2.1f,1.67f,1.18f));
        }
        metal.Finish();panel.Finish();gold.Finish(false);cream.Finish(false);
    }
    void PrepareLastTape(Vector3 at)
    {
        tapeTable=NeonSceneMeeting.BuildTapeTable(NeonSaveSystem.Instance.transform,at,out tapeLid);
        var table=tapeTable.transform;
        var label=tapeTable.GetComponentInChildren<TextMesh>();
        if(label!=null){label.text="DONNERSTAG   /   LETZTE AUFNAHME";label.characterSize*=.46f;}
        var brass=new NeonPilotBatch(table,"Lautsprecherring und Laufwerkstasten",NeonCity40.Material("Bronze"));
        var grill=new NeonPilotBatch(table,"Lautsprechergitter",NeonCity40.Material("MetalDark"));
        Vector3 P(float x,float y,float z)=>table.TransformPoint(new Vector3(x,y,z));
        brass.Cylinder(P(-.118f,1.231f,.013f),P(-.118f,1.234f,.013f),.056f,.054f,24);
        grill.Cylinder(P(-.118f,1.234f,.013f),P(-.118f,1.235f,.013f),.05f,.05f,24);
        for(int i=-4;i<=4;++i)
        {
            float z=i*.009f;
            float half=Mathf.Sqrt(.047f*.047f-z*z);
            brass.Cylinder(P(-.118f-half,1.236f,z+.013f),P(-.118f+half,1.236f,z+.013f),.0009f,.0009f,5);
        }
        for(int i=0;i<5;++i)
        {
            float x=.035f+i*.025f;
            brass.Quad(P(x,1.235f,-.107f),P(x,1.24f,-.086f),P(x+.019f,1.24f,-.086f),P(x+.019f,1.235f,-.107f));
        }
        brass.Finish(false);grill.Finish(false);
        var spools=new NeonPilotBatch(tapeLid,"Sichtfenster und Bandwickel",NeonCity40.Material("Bronze"));
        foreach(float x in new[]{-.039f,.039f})
        {
            Vector3 centre=tapeLid.TransformPoint(new Vector3(x,.011f,-.056f));
            spools.Cylinder(centre,centre+tapeLid.up*.002f,.019f,.018f,16);
        }
        spools.Finish(false);
    }
    static float Grid(int n, int i) => (n-1-i)*7.6f;
    static Vector3 ClubGrid(int index) => ClubGridPoint(ClubSouthExit(),Grid(ParadeRoster.Length,index));
    static Vector3 ClubGridPoint(Vector3[] line, float remaining)
    {
        if (remaining < 0)
        {
            // Continue back along the verified archive arrival aisle for the tail car.
            var arrival = RoadPoint(1626.5f,-1963);
            return Vector3.MoveTowards(line[0],arrival,-remaining);
        }
        for (int i=1; i<line.Length; ++i)
        {
            float length = Vector3.Distance(line[i-1],line[i]);
            if (remaining <= length) return Vector3.Lerp(line[i-1],line[i],remaining/length);
            remaining -= length;
        }
        return line[line.Length-1];
    }
}

public sealed partial class NeonWorldMap
{
    internal void GuideJourneyGarage()
    {
        GuideFirstDrive(NeonFirstDrive.GarageDoor);
        MissionWaypoint = true;
    }
}

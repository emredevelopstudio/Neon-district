#if UNITY_EDITOR || NEON_CAREER_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using A = NeonInputBindings.Action;

// Windows uses a copy of a named fixture and normal menu, save, input and physics.
// A route audit plans routes but earns no driving credit.
internal sealed partial class NeonSceneAwakens
{
    internal static IEnumerator CheckNightCareer(NeonPauseMenu menu)
    {
        var args=Environment.GetCommandLineArgs();
        int at=Array.IndexOf(args,"-night-story-fixture");
        if(!NeonCareerTestFiles.Isolated || at<0 || at+1>=args.Length || !Path.IsPathFullyQualified(args[at+1]) ||
            NeonSaveSystem.Instance.HasValidSave) throw new InvalidOperationException("Isolierte Karriere erforderlich.");
        if(menu==null) yield return NeonStarterHomeWalkProbe.Wait(()=> (menu=FindFirstObjectByType<NeonPauseMenu>())!=null && menu.MainMenuOpen && NeonStartupFlow.MenuCanStart,420,"Hauptmenü");
        string file=NeonCareerTestFiles.SavePath;
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.Copy(args[at+1],file,false);
        if (!NeonSaveSystem.Instance.HasValidSave) throw new InvalidDataException("Ungültiger Anschlussstand");
        menu.SendMessage("RefreshSavePreview");menu.SendMessage("LoadGarageSave");
        int oldLeg=Array.IndexOf(args,"-night-legacy-drive");
        if (oldLeg>=0)
        {
            yield return NeonStarterHomeWalkProbe.Wait(()=>active!=null && active.Gameplay,420,"Alten Spielstand öffnen");
            yield return active.CheckOriginalLeg(int.Parse(args[oldLeg+1]),file);
            yield break;
        }
        yield return NeonStarterHomeWalkProbe.Wait(()=>active!=null && active.Gameplay && LegacyJourneyUnlocked,420,"Karriere laden");
        var story=active;
        story.SyncJourney();
        if (Array.IndexOf(args,"-night-free-world")>=0)
        {
            yield return story.CheckFreeCity(menu,file);yield break;
        }
        bool audit=Array.IndexOf(args,"-night-route-audit")>=0;
        if(audit)
        {
            AuditJourneyBook();
            story.SyncJourney();
            foreach(Road road in new[]{Road.Archive,Road.Fox,Road.Help,Road.Parade})
                foreach(bool route in new[]{false,true})
                {
                    var path=JourneyPath(story.map,road,route,0);
                    if(path==null || !float.IsFinite(path.Length) || path.Length<80) throw new InvalidOperationException("GPS "+road+" "+route);
                    float gap=0;
                    for(float m=1;m<path.Length;m+=2) gap=Mathf.Max(gap,Vector3.Distance(path.Sample(m),path.Sample(m-1)));
                    Debug.Log("NACHTFAHRT GPS "+road+" "+route+" "+path.Length.ToString("F1")+" m · "+path.Position.ToString("F2")+" bis "+path.Sample(path.Length).ToString("F2"));
                    if(gap>1.05f || !story.CheckRouteCard()) throw new InvalidOperationException("Route oder Rückweg ungültig");
                    if(road!=Road.Parade) break;
                    yield return null;
                }
            Debug.Log("NACHTFAHRT ROUTENPLAN PASS · technische GPS-Prüfung"); yield break;
        }
        int stages=Array.IndexOf(args,"-night-actions");
        int remaining=stages>=0?int.Parse(args[stages+1]):1;
        bool foot=false;
        var garage=NeonSaveSystem.LocalGarage;
        int owned=garage.OwnedVehicleIds.Count;
        NeonInputBindings.BeginValidationInput();
        try
        {
            using var driver=new NeonChapterThreeRoadDriver(story.car);
            while(remaining-->0)
            {
                story.SyncJourney();
                bool replay=story.InEpilogue;
                var moment=replay?Ride(Place.Gleis,Road.Parade,"Niko","Donnerstag"):story.NowMoment;
                string id=replay?RepeatJourneyId:story.EpisodeNow.id;
                int previous=story.journeyStep;
                Debug.Log("NACHTFAHRT PRÜFWEG "+id+"/"+previous+" · "+moment.kind+" · "+story.Player.ToString("F2"));
                if(moment.kind==ActionKind.Ride || IsLegacyRehearsalDrive(NeonMissionJournal.Find(id)))
                {
                    if(!story.Seated)yield return story.WalkBackToCar();
                    if(!story.rideLive)yield return Push(A.Story);
                    yield return NeonStarterHomeWalkProbe.Wait(()=>story.rideLive,12,"Abfahrt mit normalen Bedienelementen");
                    if(Array.IndexOf(args,"-night-traffic-insertion-check")>=0)
                    {
                        story.CheckCivilianInsertion();
                        yield break;
                    }
                    float length=story.ObservedDrivePath.Length,start=story.ObservedDrivePath.Distance;
                    var old=new Vector3[story.convoySize];var travel=new double[story.convoySize];
                    var expected=new float[old.Length];
                    for(int i=0;i<old.Length;i++)
                    {
                        old[i]=story.friends[i].Car.position;
                        expected[i]=story.paths[i].Length-story.paths[i].Distance;
                    }
                    bool gateCheck=Array.IndexOf(args,"-night-gate-check")>=0;
                    var gate=gateCheck?FindFirstObjectByType<NeonRidgeEntrance>():null;
                    bool opened=false;
                    bool gateCheckpoint=start>=3200 && start<=3900 || start>=4450 && start<=4700;
                    if(gateCheck && (gate==null || !story.Near(NeonRidgeEntrance.Center,100) || !gateCheckpoint))
                        throw new InvalidOperationException("Unpassender Zwischenstand für die Durchfahrt am Ridge");
                    if(gateCheck)
                    {
                        var traffic=FindFirstObjectByType<NeonDistrict.LivingCity.CityWorldTraffic>();
                        if(!traffic)throw new InvalidOperationException("Straßenverkehr am Ridge fehlt");
                        for(int x=2007;x<=2021;x++)
                        {
                            if(!traffic.RoadAt(new Vector3(x,.025f,647.25f)) ||
                                !traffic.RoadAt(new Vector3(x,.025f,652.75f)) ||
                                traffic.RoadAt(new Vector3(x,.025f,636.5f)))
                                throw new InvalidOperationException("Ridge-Fahrbahn oder privater Randstreifen bei "+x);
                        }
                        Debug.Log("NACHTFAHRT RIDGEBELAG PASS · beide Richtungen und privater Randstreifen · 45 Bodenproben");
                    }
                    float maxDelta=0;var following=driver.Follow(story,0,gateCheck?start+260:float.PositiveInfinity);
                    float moved=story.ObservedDrivePath.Distance;
                    double reportAfter=Time.realtimeSinceStartupAsDouble+12;
                    var times=new List<float>(36000);
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    double sampleAt=0;
                    int focused=0;
                    while(following.MoveNext())
                    {
                        for(int i=0;i<old.Length;i++)
                        {
                            var actor=story.friends[i]?.Car;
                            if(actor==null) throw new InvalidOperationException("Konvoi-Fahrzeug verschwunden");
                            float delta=Vector3.Distance(old[i],actor.position);
                            maxDelta=Mathf.Max(maxDelta,delta);
                            if(delta>Mathf.Max(2,26*Time.deltaTime+.5f))throw new InvalidOperationException("Sprung im Konvoi "+i+" / "+delta);
                            travel[i]+=delta;old[i]=actor.position;
                        }
                        opened|=gate!=null && gate.BarrierFullyOpen;
                        if(story.ObservedDrivePath.Distance>moved+1)
                        {
                            moved=story.ObservedDrivePath.Distance;
                            reportAfter=Time.realtimeSinceStartupAsDouble+12;
                        }
                        else if(Time.realtimeSinceStartupAsDouble>=reportAfter)
                        {
                            for(int i=0;i<story.convoySize;i++)
                            {
                                var route=story.paths[i];var forward=route.Heading*Vector3.forward;
                                var hits=Physics.SphereCastAll(route.Position+Vector3.up*.8f+forward*2.25f,.48f,forward,4,~0,QueryTriggerInteraction.Ignore);
                                var blockers=new List<string>();
                                foreach(var hit in hits)if(hit.normal.y<.65f && !hit.transform.IsChildOf(story.friends[i].Car))blockers.Add(hit.collider.name);
                                if(route.NearParking(4))
                                {
                                    var body=story.friends[i].Car.GetComponent<BoxCollider>();
                                    if(body!=null)for(float step=0;step<=3.5f;step+=.5f)
                                    {
                                        float s=Mathf.Min(route.Length,route.Distance+step);
                                        Quaternion orientation=route.HeadingAt(s);
                                        Vector3 center=route.Sample(s)+Vector3.up*.67f+orientation*body.center;
                                        foreach(var hit in Physics.OverlapBox(center,body.size*.5f+new Vector3(.13f,0,.31f),orientation,~0,QueryTriggerInteraction.Ignore))
                                        {
                                            if(hit.transform.IsChildOf(story.friends[i].Car))continue;
                                            string name=hit.name+" ["+hit.bounds.min.y.ToString("F2")+"…"+hit.bounds.max.y.ToString("F2")+"]";
                                            if(!blockers.Contains(name))blockers.Add(name);
                                        }
                                    }
                                }
                                Debug.Log($"NACHTFAHRT VERKEHR · {story.friendNames[i]} · {route.Distance:F1} m · {route.Position:F2} · {string.Join(", ",blockers)}");
                            }
                            reportAfter=Time.realtimeSinceStartupAsDouble+18;
                        }
                        yield return following.Current;
                        double sampleNow=clock.Elapsed.TotalSeconds;
                        times.Add((float)((sampleNow-sampleAt)*1000));
                        sampleAt=sampleNow;
                        if(Application.isFocused)focused++;
                    }
                    Debug.Log($"NACHTFAHRT MESSFENSTER {id} · {focused}/{times.Count} Bilder im Fokus · {sampleAt:F3} s");
                    yield return driver.Stop();
                    if(gateCheck)
                    {
                        foreach(double distance in travel)if(distance<248)throw new InvalidOperationException("Ein Fahrzeug fehlt hinter der Durchfahrt");
                        if(!opened || !gate.BarrierClosed || NeonInputBindings.Get(A.DriveForward) || driver.PlayerMetres(0)<245)
                            throw new InvalidOperationException("Durchfahrt, erneutes Schließen oder selbst gefahrene Strecke fehlen");
                        if(!NeonSaveSystem.Instance.TrySave(out _) || !NeonSaveSystem.Instance.TryLoad(out _))
                            throw new InvalidOperationException("Gespeicherte Durchfahrt konnte nicht geladen werden");
                        File.Copy(file,Path.Combine(NeonCareerTestFiles.DirectoryPath,"Anschluss.json"),true);
                        Debug.Log($"NACHTFAHRT SCHRANKE PASS · ursprünglicher Fahrtstand · {driver.PlayerMetres(0):F1} m mit BMW und {travel.Length} Fahrern · geöffnet und wieder geschlossen");
                        yield break;
                    }
                    for(int i=0;i<travel.Length;i++)
                        if(travel[i]+.35<expected[i]*.92f)
                            throw new InvalidOperationException($"Weg von {story.friendNames[i]} unvollständig: {travel[i]:F1} von {expected[i]:F1} m");
                    Debug.Log("NACHTFAHRT FAHRT "+id+" "+length.ToString("F1")+" m · Wagen "+string.Join(", ",travel)+" · maximaler Bildschritt "+maxDelta);
                    File.WriteAllLines(Path.Combine(NeonCareerTestFiles.DirectoryPath,id+"-Frametimes-ms.txt"),times.ConvertAll(x=>x.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)));
                }
                else if(moment.kind==ActionKind.Race)
                {
                    if(!story.Seated)yield return story.WalkBackToCar();
                    yield return Push(A.Story);
                    yield return NeonStarterHomeWalkProbe.Wait(()=>story.ridge.SessionActive,12,"Ridge-Strecke regulär geöffnet");
                    yield return story.RunMeasuredLap();
                    yield return NeonStarterHomeWalkProbe.Wait(()=>story.Gameplay && !story.Racing,60,"Rückkehr vom Kurs");
                }
                else if(moment.kind==ActionKind.Car || moment.kind==ActionKind.Signal)
                {
                    if(!story.Seated && moment.place!=Place.Garage)yield return story.WalkBackToCar();
                    if(moment.kind==ActionKind.Signal && story.Chapter==ChapterMission.Signal)
                    {yield return Push(A.Horn); yield return new WaitForSeconds(.36f);yield return Push(A.Horn);}
                    else yield return Push(A.Story);
                }
                else
                {
                    if(story.Seated)
                    {
                        yield return driver.Stop();
                        if(!story.walker.TryExitAtDestination())throw new InvalidOperationException("Kein sicherer Ausstieg am echten Ort "+story.Player);
                        yield return null;
                    }
                    yield return NeonStarterHomeWalkProbe.Wait(()=>story.staged && story.friends[0]?.Standing==true,25,"Figuren am Ort geladen");
                    if (moment.place==Place.Terrasse) yield return new WaitForSeconds(2);
                    if ((story.Chapter==ChapterMission.Evening || story.Chapter==ChapterMission.Recording) && previous==0)
                    {
                        yield return NeonStarterHomeWalkProbe.Wait(()=>story.lighting.IsNight && !story.lighting.IsTransitioning,45,"Dunkelheit an der Begegnung");
                        yield return MeasureGathering(id);
                        yield return story.GatheringPortrait(id,moment.place);
                    }
                    else if (story.Chapter==ChapterMission.Map && previous==0)
                    {
                        yield return story.GatheringPortrait(id,moment.place);
                    }
                    int slot=moment.kind==ActionKind.Decide?(Array.IndexOf(args,"-night-open-invites")>=0?1:0):Array.IndexOf(story.friendNames,story.Who(moment));
                    if(moment.kind!=ActionKind.Tape && slot<0)throw new InvalidOperationException("Gesprächspartner fehlt");
                    Vector3 target=moment.kind==ActionKind.Tape?RecorderPosition:story.friends[slot].Person.position;
                    yield return story.WalkNear(target,2.25f);
                    if(!foot || moment.kind==ActionKind.Tape || moment.kind==ActionKind.Toast)
                    {
                        yield return new WaitForEndOfFrame();
                        NeonCareerTestFiles.Capture(id+"-Begegnung.png");foot=true;
                    }
                    yield return Push(A.Story);
                }
                var entry=NeonMissionJournal.Find(id);
                if(entry==null || entry.step!=(replay?2:previous+1))throw new InvalidOperationException("Offener Schritt "+id+"/"+previous+" · "+story.prompt+" · "+story.Player);
                Debug.Log("NACHTFAHRT INTERAKTION PASS "+id+" "+entry.step+" Wahl "+entry.choice);
                File.Copy(file,Path.Combine(NeonCareerTestFiles.DirectoryPath,"Anschluss.json"),true);
                yield return new WaitForSeconds(.4f);
            }
            if(garage.OwnedVehicleIds.Count!=owned || !NeonSaveSystem.Instance.TryLoad(out _))throw new InvalidOperationException("Besitz oder Laden");
            Debug.Log("NACHTFAHRT SPIELPROBE PASS · Abschlussstand erneut geladen");
        }finally {NeonInputBindings.EndValidationInput();}
    }
    void CheckCivilianInsertion()
    {
        var traffic=FindFirstObjectByType<NeonDistrict.LivingCity.CityWorldTraffic>();
        var front=Convoy;
        if(!traffic || front.Distance<7940 || front.Distance>8050 || convoySize<4)
            throw new InvalidOperationException("Echter Zwischenstand der Donnerstagsrunde erforderlich");

        var rear=front.WithParking(TerraceParking(1),front.Distance-38f);
        Vector3 heading=rear.Heading*Vector3.forward;
        Vector3 civicStart=rear.Sample(rear.Distance+6.9f);
        if(CivilianBetween(friends[1],rear,front))
            throw new InvalidOperationException("Prüfabschnitt ist bereits durch Zivilverkehr belegt");

        if(!traffic.RoadAt(civicStart))
            throw new InvalidOperationException("Der Prüfpunkt liegt nicht auf der freigegebenen öffentlichen Spur: "+civicStart);

        var proxy=new GameObject("Prüfkörper in der Kolonnenlücke");
        try
        {
            proxy.transform.SetPositionAndRotation(civicStart+Vector3.up*.75f,Quaternion.LookRotation(heading));
            proxy.AddComponent<BoxCollider>().size=new Vector3(1.8f,1.45f,4.25f);
            Physics.SyncTransforms();
            if(CivilianBetween(friends[1],rear,front))
                throw new InvalidOperationException("Fremde Box fälschlich als Zivilverkehr gewertet");
            proxy.AddComponent<NeonDistrict.LivingCity.CityWorldTrafficDriver>();
            if(!CivilianBetween(friends[1],rear,front) || CivilianBetween(friends[1],rear,rear))
                throw new InvalidOperationException("Gleichgerichteter Zivilverkehr in der Lücke falsch erkannt");
            proxy.transform.rotation=Quaternion.LookRotation(-heading);
            Physics.SyncTransforms();
            if(CivilianBetween(friends[1],rear,front))
                throw new InvalidOperationException("Entgegenkommender Prüfkörper fälschlich als einscherender Verkehr gewertet");
        }
        finally { Destroy(proxy); }
        Debug.Log("NACHTFAHRT VERKEHRSABSTAND PASS · Kollisionsprüfkörper auf der öffentlichen Spur · drei Richtungsfälle");
    }

    IEnumerator CheckFreeCity(NeonPauseMenu menu,string file)
    {
        if(!InEpilogue || Tracking)throw new InvalidOperationException("Kein frei geladener Epilog");
        int count=NeonMissionJournal.Current.missions.Count;
        string model=selection.ActiveVehicleId;
        NeonInputBindings.BeginValidationInput();
        try
        {
            using var driver=new NeonChapterThreeRoadDriver(car);
            if(Seated && !walker.TryExitAtDestination())throw new InvalidOperationException("Kein freier Ausstieg auf der Terrasse");
            yield return NeonStarterHomeWalkProbe.Wait(()=>staged && Array.IndexOf(friendNames,"Mira")>=0 &&
                friends[Array.IndexOf(friendNames,"Mira")]?.Standing==true,25,"Mira beim späteren Besuch");
            yield return new WaitForSeconds(2);
            var mira=friends[Array.IndexOf(friendNames,"Mira")];
            yield return WalkNear(mira.Person.position,1.25f);
            yield return Push(A.Story);
            if(line==null || !line.Contains("Abend kannst du aussuchen"))throw new InvalidOperationException("Miras Epilog-Gespräch fehlt: "+line);
            yield return WalkBackToCar();
            var body=car.GetComponent<Rigidbody>();
            Vector3 first=body.position,last=first;
            double deadline=Time.realtimeSinceStartupAsDouble+22;
            while(Vector3.Distance(body.position,first)<4)
            {
                if(Time.realtimeSinceStartupAsDouble>deadline || !Mathf.Approximately(Time.timeScale,1) ||
                    Vector3.Distance(body.position,last)>Mathf.Max(1,(car.SpeedKmh/3.6f+3)*Time.deltaTime+1))
                    throw new InvalidOperationException("Freie physische Abfahrt von der Terrasse blockiert");
                last=body.position;
                NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(A.DriveReverse));
                yield return null;
            }
            yield return driver.Stop();
            var exit=NeonFirstDrive.Home;map.SetWaypoint(new Vector2(exit.x,exit.z));
            if(!map.HasWaypoint || map.MissionWaypoint || !NeonSaveSystem.Instance.TrySave(out string reason))
                throw new InvalidOperationException("Eigenes GPS-Ziel oder freier Speicherstand");
            // Loading a career replaces the launch scene, including its original menu.
            // Exercise the current scene's ordinary pause-menu action and wait for the next scene.
            menu=FindFirstObjectByType<NeonPauseMenu>();
            menu.SendMessage("Pause");
            if(!NeonPauseMenu.IsPaused)throw new InvalidOperationException("Pausenmenü auf der Terrasse");
            menu.SendMessage("Activate",5);
            yield return NeonStarterHomeWalkProbe.Wait(()=> (menu=FindFirstObjectByType<NeonPauseMenu>())!=null &&
                menu.MainMenuOpen && NeonStartupFlow.MenuCanStart,420,"Hauptmenü nach Speichern und Verlassen");
            menu.SendMessage("LoadGarageSave");
            yield return NeonStarterHomeWalkProbe.Wait(()=>active!=null && active.Gameplay && active.InEpilogue,180,"Epilog aus dem Menü wiederhergestellt");
            if(active.selection.ActiveVehicleId!=model || NeonMissionJournal.Current.missions.Count!=count || !active.map.HasWaypoint)
                throw new InvalidOperationException("Fahrzeug, Abschluss oder eigenes Ziel nach dem Laden");
            File.Copy(file,Path.Combine(NeonCareerTestFiles.DirectoryPath,"Anschluss.json"),true);
            Debug.Log("NACHTFAHRT EPILOG PASS · Mira zu Fuß getroffen, eigene Richtung gefahren, persönliches Ziel und Besitz aus dem Hauptmenü geladen");
        }
        finally {NeonInputBindings.EndValidationInput();}
    }
    IEnumerator CheckOriginalLeg(int choice,string file)
    {
        var original=FindFirstObjectByType<NeonNightRun>();
        int Step()=>NeonMissionJournal.Find(NeonNightRun.MissionId)?.step??0;
        if(original==null || choice<0 || choice>2 || !(choice==0 && Step()<=1 || choice>0 && Step()==2))
            throw new InvalidOperationException("Falscher Anschlussstand für die reguläre Kapitel-2-Fahrt");
        int owned=NeonSaveSystem.LocalGarage.OwnedVehicleIds.Count;
        NeonInputBindings.BeginValidationInput();
        try
        {
            using var driver=new NeonChapterThreeRoadDriver(car);
            if(choice>0)
            {
                if(Seated && !walker.TryExitAtDestination()) throw new InvalidOperationException("Ausstieg im Fahrerlager");
                yield return null;
                var stop=(choice==1?NeonNightRun.LeylaBay:NeonNightRun.RidgeBay)+Vector3.left*3.5f;
                yield return WalkNear(stop,1.8f);
                if(!original.Tracking)yield return Push(A.Story);
                if(Step()==2)yield return Push(A.Story);
                if(Step()!=3 || NeonMissionJournal.Find(NeonNightRun.MissionId).choice!=choice)
                    throw new InvalidOperationException("Wahl am Fahrzeug "+choice+" bei "+Player);
                yield return WalkBackToCar();
            }
            if(!original.Tracking || Step()==0)yield return Push(A.Story);
            yield return NeonStarterHomeWalkProbe.Wait(()=>original.Convoy!=null && original.NikoVisible,22,"R34 zur regulären Ausfahrt bereit");
            float distance=original.Convoy.Length, start=original.Convoy.Distance;
            if(start>8)throw new InvalidOperationException("Alte Ausfahrt beginnt nach dem Streckenanfang");
            yield return driver.Follow(null,0,float.PositiveInfinity,original);
            yield return driver.Stop();
            if(Step()!=(choice==0?2:4)) throw new InvalidOperationException("Fehlende persönliche Ankunft am Ziel");
            if(choice>0)
            {
                yield return Push(A.Horn);yield return new WaitForSeconds(.38f);yield return Push(A.Horn);
                if(Step()!=5)throw new InvalidOperationException("Antwort auf das Hupzeichen");
            }
            if(NeonSaveSystem.LocalGarage.OwnedVehicleIds.Count!=owned || !NeonSaveSystem.Instance.TryLoad(out _))
                throw new InvalidOperationException("Fahrtenbuch oder Besitz nach dem Neuladen");
            File.Copy(file,Path.Combine(NeonCareerTestFiles.DirectoryPath,"Anschluss.json"),true);
            Debug.Log($"NACHTFAHRT KAPITEL 2 FAHRT PASS · {distance:F1} m · Entscheidung {choice} · Zeitmaßstab 1");
        }
        finally { NeonInputBindings.EndValidationInput(); }
    }
    IEnumerator GatheringPortrait(string id,Place place)
    {
        var view=Camera.main;
        if(view==null)throw new InvalidOperationException("Spielkamera für Ortsaufnahme fehlt");
        bool terrace=place==Place.Terrasse;
        Vector3 eye=terrace?NeonFontanellesLookout.ReturnBay+new Vector3(-7.5f,3.7f,4.4f):new Vector3(1656.2f,3.22f,-1984.9f);
        Vector3 look=terrace?NeonFontanellesLookout.Bay(2)+Vector3.up*.9f:new Vector3(1634.9f,1.05f,-1975.2f);
        var original=new Pose(view.transform.position,view.transform.rotation);
        var frame=view.gameObject.AddComponent<NeonStarterHomePhoto>();
        frame.Pose=new Pose(eye,Quaternion.LookRotation(look-eye,Vector3.up));
        try
        {
            yield return new WaitForSecondsRealtime(.65f);
            yield return new WaitForEndOfFrame();
            NeonCareerTestFiles.Capture(id+"-Gruppe-"+(lighting.IsNight?"Nacht":"Tag")+".png");
            yield return new WaitForSecondsRealtime(.3f);
        }
        finally
        {
            frame.enabled=false;
            view.transform.SetPositionAndRotation(original.position,original.rotation);
            Destroy(frame);
        }
    }
    static IEnumerator MeasureGathering(string id)
    {
        var frames = new List<float>(1800);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        double last = watch.Elapsed.TotalSeconds;
        int focused=0;
        while (last < 15)
        {
            yield return null;
            double now = watch.Elapsed.TotalSeconds;
            frames.Add((float)((now-last)*1000));
            if(Application.isFocused)focused++;
            last = now;
        }
        File.WriteAllLines(Path.Combine(NeonCareerTestFiles.DirectoryPath,id+"-Treffen-Frametimes-ms.txt"),
            frames.ConvertAll(x=>x.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)));
        Debug.Log($"NACHTFAHRT TREFFEN {id} · {Screen.width} x {Screen.height} · {QualitySettings.names[QualitySettings.GetQualityLevel()]} · {SystemInfo.graphicsDeviceType} · {frames.Count} Bilder / {last:F3} s · {focused}/{frames.Count} im Fokus");
    }
#if UNITY_EDITOR
    internal static void CheckStoryPacing(NeonEuropeanRoadNetwork.Network network)
    {
        void Require(bool condition, string step)
        {
            if (!condition) throw new InvalidOperationException(step);
            Debug.Log("STORY REVIEW PASS · " + step);
        }
        var rehearsal = book[(int)ChapterMission.Rehearsal];
        var briefing = book[(int)ChapterMission.Lookout];
        Require(rehearsal.moments.Length == 2 && rehearsal.moments[1].kind == ActionKind.Signal &&
            rehearsal.moments[1].words == NeonJourneyData.Current.soundcheck &&
            Array.TrueForAll(rehearsal.moments, m => m.place == Place.Gleis && m.road == Road.None) &&
            Array.TrueForAll(briefing.moments, m => m.place == Place.Gleis && m.road == Road.None),
            "Kapitel 7 · Aufstellung, Funkprobe und Schlussbesprechung bleiben am Midnight Yard");

        var original = NeonMissionJournal.Current;
        var owner = new GameObject("Story review");
        try
        {
            var story = owner.AddComponent<NeonSceneAwakens>();
            var journal = new NeonMissionJournal.State();
            SeedFinaleQaStory(journal);
            var invite = NeonMissionJournal.Find(journal, "night-invites");
            var evening = NeonMissionJournal.Find(journal, "night-evening");
            evening.step = 1;
            foreach (int choice in new[] { 1, 2 })
            {
                invite.choice = choice;
                var reloaded = JsonUtility.FromJson<NeonMissionJournal.State>(JsonUtility.ToJson(journal));
                NeonMissionJournal.Restore(reloaded);
                story.SyncJourney();
                var cast = story.NamesHere(story.NowMoment);
                Require(Array.IndexOf(cast, "Jona") >= 0 && cast[cast.Length - 1] == (choice == 1 ? "Jona" : "Martin") &&
                    story.Who(story.NowMoment) == (choice == 1 ? "Jona" : "Martin") &&
                    (Array.IndexOf(ParadeRoster, "Jona") >= 0) == (choice == 2) &&
                    ParadeRoster[ParadeRoster.Length - 1] == "Martin", "Jonas Yard-Rolle und Konvoi nach Save/Load · Wahl " + choice);
            }

            var gps = new NeonGpsRoute(network);
            CheckOfflineRoutes(gps);
            foreach (bool ridge in new[] { false, true })
            {
                RoutePoints(Road.Parade, ridge, out var exit, out var streets, out var park);
                var route = NeonStoryConvoy.Plan(gps, exit, streets, park, 0);
                float via = ParadeViaStation(route, ridge);
                float fork = FindForkStation(route, network, via);
                Require(fork > 75f && fork < route.ParkingStart - 100f,
                    $"Kapitel 8 · Gabelung auf der gespeicherten Route · Ridge {ridge} · {fork:F0} m");
                story.Convoy = route;
                story.activeRoad = Road.Parade;
                story.forkStation = fork;
                story.waitingAtFork = true;
                Require(story.CurrentJourneyRoadGoal() == story.ForkStop,
                    "GPS zeigt während der Sperre zum Haltepunkt");
                if (ridge)
                {
                    Vector3 toRaceEntrance = story.ForkStop - NeonRidgeEntrance.Center;
                    Require(toRaceEntrance.x * toRaceEntrance.x + toRaceEntrance.z * toRaceEntrance.z > 18f * 18f,
                        "Ein gespeicherter Halt am Ridge liegt außerhalb des automatischen Rennzugangs");
                }

                // Advance a physical-length Fox path under the same station limits as the lead car.
                var fox = route.WithParking(TerraceParking(3), fork - Grid(4, 0));
                Vector3 player = story.ForkStop;
                float held = 0;
                for (int i = 0; i < 90; i++)
                {
                    fox.Advance(.1f, player, false, fork + 14f);
                    if (i == 87)
                        Require(!ForkReady(held, fox.Distance, fork), "Auch mit durchgefahrenem Fox keine Freigabe vor neun Sekunden");
                    held = AdvanceForkHold(held, true, .1f);
                }
                held = AdvanceForkHold(held, true, .01f);
                Require(ForkReady(held, fox.Distance, fork) && !ForkReady(held, fork + 1f, fork) &&
                    AdvanceForkHold(held, false, .1f) == 0f,
                    "Martins Rückmeldung wartet auf Stillstand und den letzten Wagen");
                story.waitingAtFork = false;
                story.viaPassed = true;
                Require(story.CurrentJourneyRoadGoal() == Waypoint(Place.Terrasse) &&
                    route.Sample(route.Length) == NeonFontanellesLookout.Bay(0),
                    "GPS führt nach Martins Freigabe zur Terrasse und der Konvoi hat seine Parkbuchten");
            }
        }
        finally
        {
            NeonMissionJournal.Restore(original);
            DestroyImmediate(owner);
        }
    }
#endif

    internal static void CheckOfflineRoutes(NeonGpsRoute gps)
    {
        foreach(Road road in new[]{Road.Archive,Road.Fox,Road.Help,Road.Parade})
        foreach(bool ridgeSide in new[]{false,true})
        {
            RoutePoints(road,ridgeSide,out var exit,out var streets,out var park);
            var path=NeonStoryConvoy.Plan(gps,exit,streets,park,0);
            if(path==null || path.Length<80)throw new InvalidOperationException("Fehlende Hinfahrt "+road);
            if(road==Road.Parade)
            {
                for(int slot=0;slot<OpenParade.Length;slot++)
                {
                    var end=TerraceParking(slot);
                    var member=path.WithParking(end,0);
                    if((member.Sample(member.Length)-NeonFontanellesLookout.Bay(slot)).sqrMagnitude>.01f ||
                        Array.Exists(end,p=>p.y>.25f) || Vector3.Distance(end[end.Length-1],NeonFontanellesLookout.ReturnBay)<3)
                        throw new InvalidOperationException("Ungültige Boulevard-Parkbucht für "+OpenParade[slot]);
                }
            }
            float outbound=path.Length;
            var back=ReturnStreets(road,ridgeSide);
            for(int i=1;i<back.Length;++i)
            {
                var to=back[i];if(!gps.Calculate(back[i-1],new Vector2(to.x,to.z),NeonGpsRoute.TargetLevel.Ground))
                    throw new InvalidOperationException("Fehlender Rückweg "+road+" "+i);
            }
            Debug.Log($"NACHTFAHRT GPS OFFLINE PASS · {road} · Ridge {ridgeSide} · {outbound:F1} m · Richtungsgraph hin/zurück");
            if(road!=Road.Parade)break;
        }
    }
    internal static void AuditJourneyBook()
    {
        // Pure save-schema regression on copies. Never commits synthetic progress.
        var genuine=NeonMissionJournal.Current;
        try
        {
            int cases=0;
            foreach(bool open in new[]{false,true})
            foreach(int result in new[]{1,2})
            foreach(string model in new[]{"bmw","nissan_skyline_rb26"})
            {
                var trialState=JsonUtility.FromJson<NeonMissionJournal.State>(JsonUtility.ToJson(genuine));
                trialState.missions.RemoveAll(item=>item.id.StartsWith("night-",StringComparison.Ordinal));
                NeonMissionJournal.Restore(trialState);
                for(int i=0;i<book.Length;++i)
                {
                    if(JourneyIndex()!=i)throw new InvalidOperationException("Reihenfolge vor "+book[i].id);
                    var e=new NeonMissionJournal.Entry {id=book[i].id,routeVersion=1};
                    trialState.missions.Add(e);
                    for(int s=1;s<=book[i].moments.Length;++s)
                    {
                        e.step=s;
                        if(i==(int)ChapterMission.Invite)e.choice=open?2:1;
                        if(i==(int)ChapterMission.Race && s>=2)e.choice=result;
                        if(i==(int)ChapterMission.Home || i==(int)ChapterMission.Selection || i==(int)ChapterMission.Night)e.vehicle=model;
                        if(!NeonMissionJournal.Valid(trialState))throw new InvalidOperationException("Schema "+e.id+"/"+s);
                        ++cases;
                    }
                }
                var restored=JsonUtility.FromJson<NeonMissionJournal.State>(JsonUtility.ToJson(trialState));
                NeonMissionJournal.Restore(restored);
                if(JourneyIndex()!=book.Length || !NeonMissionJournal.Valid(restored) ||
                    NeonMissionJournal.Find("night-drive").vehicle!=model)
                    throw new InvalidOperationException("Epilog-Rundreise im Journal");
                restored.missions.Add(restored.missions[restored.missions.Count-1]);
                if(NeonMissionJournal.Valid(restored))throw new InvalidOperationException("Doppelter Eintrag akzeptiert");
            }
            Debug.Log("NACHTFAHRT JOURNALSCHEMA PASS "+cases+" Einzelschritte · 8 Kombinationen · reine Datenprüfung");
        }
        finally {NeonMissionJournal.Restore(genuine);}
    }
    IEnumerator RunMeasuredLap()
    {
        NeonRidgeCircuit track=null;
        var body=car.GetComponent<Rigidbody>();
        yield return NeonStarterHomeWalkProbe.Wait(()=> (track=FindFirstObjectByType<NeonRidgeCircuit>())!=null &&
            !NeonWorldLoading.IsLoading && body.constraints!=RigidbodyConstraints.FreezeAll,160,"Freigabe am Start");
        bool sport=Array.IndexOf(Environment.GetCommandLineArgs(),"-night-fast-lap")>=0;
        int station=0;
        var keys = new List<KeyCode>(2);
        double travelled=0, logAfter=0;
        Vector3 previous=body.position;
        double deadline=Time.realtimeSinceStartupAsDouble+520;
        while(NeonMissionJournal.Find("night-ridge")?.step==1)
        {
            if(Time.realtimeSinceStartupAsDouble>deadline || !ridge.SessionActive || !Mathf.Approximately(Time.timeScale,1))
                throw new TimeoutException("Keine vollständige gewertete Runde · Station "+station+" · "+body.position);
            Vector3 here=body.position;
            float delta=Vector3.Distance(here,previous);
            if(delta>Mathf.Max(2,(car.SpeedKmh/3.6f+5)*Time.unscaledDeltaTime+1))throw new InvalidOperationException("Positionssprung auf dem Kurs");
            travelled+=delta;previous=here;
            float best=float.PositiveInfinity;int closest=station;
            for(int i=station-2;i<=station+8;++i)
            {
                float d=(track.Point(i)-here).sqrMagnitude;
                if(d<best){best=d;closest=i;}
            }
            station=Mathf.Max(station,closest);
            float speed = car.SpeedKmh;
            Vector3 tangent = Vector3.ProjectOnPlane(track.Forward(station), Vector3.up).normalized;
            float side = Vector3.Dot(here - track.Point(station), Vector3.Cross(Vector3.up, tangent));
            float lookAhead = Mathf.Clamp(7 + speed * .12f, 8, 25);
            float ahead = 0;
            float desired = sport ? 147 : 88;
            Vector3 target = track.Point(station);
            for (int j = station; ahead < 100; ++j)
            {
                Vector3 a = track.Point(j), b = track.Point(j + 1);
                float segment = Vector3.Distance(a, b);
                if (ahead < lookAhead) target = Vector3.Lerp(a, b, Mathf.Clamp01((lookAhead - ahead) / segment));
                float curvature = Vector3.Angle(track.Forward(j), track.Forward(j + 1)) * Mathf.Deg2Rad / segment;
                if (curvature > .001f)
                    desired = Mathf.Min(desired, 3.6f * Mathf.Sqrt((sport ? 6.7f : 3.7f) / curvature + 7 * ahead));
                ahead += segment;
            }
            Vector3 relative = car.transform.InverseTransformDirection(Vector3.ProjectOnPlane(target - here, Vector3.up));
            float wheel = Mathf.Atan2(5.4f * relative.x, Mathf.Max(1, relative.sqrMagnitude)) * Mathf.Rad2Deg;
            if (Mathf.Abs(side) > 3) desired = Mathf.Min(desired, sport ? 67 : 42);
            if (Mathf.Abs(side) > 4.6f) desired = Mathf.Min(desired, 28);
            keys.Clear();
            if (speed < desired - 1) keys.Add(NeonInputBindings.Key(A.DriveForward));
            else if (speed > desired + 2) keys.Add(NeonInputBindings.Key(A.DriveReverse));
            // A released keyboard rack centres much faster than a held key turns it.
            // Read the physical wheel angle to hold the key until it reaches the target.
            if (Mathf.Abs(wheel) > .12f && car.SteeringAngle * Mathf.Sign(wheel) < Mathf.Abs(wheel) + .25f)
                keys.Add(NeonInputBindings.Key(wheel < 0 ? A.SteerLeft : A.SteerRight));
            if (Time.realtimeSinceStartupAsDouble >= logAfter)
            {
                Debug.Log($"NACHTFAHRT RENNFAHRT · Station {station} · {travelled:F1} m · {speed:F1}/{desired:F1} km/h · Randabstand {5.5f - Mathf.Abs(side):F1} m · Lenkwinkel {car.SteeringAngle:F1}/{wheel:F1}°");
                logAfter = Time.realtimeSinceStartupAsDouble + 3;
            }
            NeonInputBindings.SetValidationKeys(keys.ToArray());
            yield return null;
        }
        if(travelled<4000 || !ridge.Leave())throw new InvalidOperationException("Rennstrecke nicht vollständig gefahren");
        if(sport && NeonMissionJournal.Find("night-ridge").choice!=1)throw new InvalidOperationException("Gewertete Runde über Leylas sportlicher Richtzeit");
        Debug.Log("NACHTFAHRT RENNRUNDE PASS "+travelled.ToString("F1")+" m · 120 Sektortore · gespeicherte Wertung "+NeonMissionJournal.Find("night-ridge").choice);
    }
    static IEnumerator Push(A key)
    {
        NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(A.Handbrake));yield return null;yield return null;
        NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(A.Handbrake),NeonInputBindings.Key(key));yield return null;yield return null;
        NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(A.Handbrake));yield return null;yield return null;
    }
    IEnumerator WalkBackToCar()
    {
        yield return WalkNear(car.transform.position,2.35f);
        if(!walker.TryEnterNearbyVehicle(false))throw new InvalidOperationException("Wiedereinstieg blockiert "+Player);
        yield return null;
    }
    IEnumerator WalkNear(Vector3 target,float radius)
    {
        // A* searches the pedestrian apron, including the longer path to the shift
        // noticeboard. Each edge must clear a physical capsule. Actual walking uses
        // the same first-person inputs as the player.
        Vector3 start=Player;
        var order = Comparer<(float priority, int serial, Vector2Int cell)>.Create((a, b) =>
        {
            int byCost = a.priority.CompareTo(b.priority);
            return byCost != 0 ? byCost : a.serial.CompareTo(b.serial);
        });
        var open = new SortedSet<(float priority, int serial, Vector2Int cell)>(order);
        var parent=new Dictionary<Vector2Int,Vector2Int>();
        var cost=new Dictionary<Vector2Int,float>();
        var zero=Vector2Int.zero;int serial=0;
        open.Add((0,serial++,zero));parent.Add(zero,zero);cost.Add(zero,0);
        Vector2Int found=zero;bool reached=false;
        Vector3 Sample(Vector2Int p)=>start+new Vector3(p.x,0,p.y)*.85f;
        var angles=new[]{Vector2Int.up,Vector2Int.down,Vector2Int.right,Vector2Int.left,new Vector2Int(1,1),new Vector2Int(-1,1),new Vector2Int(1,-1),new Vector2Int(-1,-1)};
        while(open.Count>0&&parent.Count<12000)
        {
            var item=open.Min;open.Remove(item);var p=item.cell;var here=Sample(p);
            if(NeonStarterHomeWalkProbe.Flat(here,target)<=radius){found=p;reached=true;break;}
            foreach(var angle in angles)
            {
                var next=p+angle;var delta=Sample(next)-here;
                float nextCost=cost[p]+delta.magnitude;
                if(cost.TryGetValue(next,out float earlier) && nextCost>=earlier-.001f)continue;
                bool blocked=false;
                foreach(var hit in Physics.SphereCastAll(here+Vector3.up*.85f,.34f,delta.normalized,delta.magnitude+.07f,~0,QueryTriggerInteraction.Ignore))
                    if(hit.normal.y<.65f&&!hit.transform.IsChildOf(walker.PlayerTransform)){blocked=true;break;}
                if(blocked)continue;
                parent[next]=p;cost[next]=nextCost;
                open.Add((nextCost+NeonStarterHomeWalkProbe.Flat(Sample(next),target),serial++,next));
            }
        }
        if(!reached)throw new InvalidOperationException("Kein lokaler Fußweg zur Begegnung "+target);
        var route=new List<Vector2Int>();for(var p=found;p!=zero;p=parent[p])route.Add(p);
        route.Reverse();
        for(int i=0;i<route.Count;i++)
        {
            if(i+1<route.Count && i>0 && route[i]-route[i-1]==route[i+1]-route[i])continue;
            Vector3 dest=Sample(route[i]);
            if(Physics.Raycast(dest+Vector3.up*1.25f,Vector3.down,out var ground,3,~0,QueryTriggerInteraction.Ignore))dest.y=ground.point.y;
            yield return NeonStarterHomeWalkProbe.Walk(walker,dest,"Begegnung zu Fuß");
        }
    }
}
#endif

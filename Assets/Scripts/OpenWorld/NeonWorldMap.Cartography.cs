using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed partial class NeonWorldMap
{
    NeonCartographyAtlas cartography;
    Material cartographyMaterial;
    Rect cartographyUvBounds = new Rect(-5000,-5000,10000,10000);
    Rect cartographyViewport;
    Vector2 cartographyCenter;
    float cartographySpan;
    bool cartographyLarge;

    void InitializeCartography()
    {
        var shader=Resources.Load<Shader>("NeonMap/Cartography");
        if(shader==null || !shader.isSupported) { Debug.LogWarning("Cartography shader missing; legacy map retained");return; }
        cartographyMaterial=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
        cartography=new NeonCartographyAtlas(DrawCartographyTexture);
        if(cartography.Ready && terrainTexture!=null){Resources.UnloadAsset(terrainTexture);terrainTexture=null;}
    }
    bool DrawCartography(Rect viewport,Vector2 mapCenter,float span,bool large)
    {
        if(cartography==null||!cartography.Ready)return false;
        cartographyViewport=viewport;cartographyCenter=mapCenter;cartographySpan=span;cartographyLarge=large;
        cartography.Prepare(mapCenter,span,viewport.height/viewport.width,large,miniHeading);
        cartography.Draw();return true;
    }
    void DrawCartographyTexture(Texture2D texture,Rect world,float alpha)
    {
        cartographyUvBounds=world;
        cartographyMaterial.SetTexture("_MainTex",texture);
        cartographyMaterial.SetVector("_MapWorldRect",new Vector4(world.xMin,world.yMin,world.width,world.height));
        bool previousSrgbWrite=GL.sRGBWrite;GL.sRGBWrite=false;
        try
        {
            if(!cartographyMaterial.SetPass(0))throw new InvalidOperationException("Cartography shader pass unavailable");
            GL.Begin(GL.TRIANGLES);GL.Color(new Color(1,1,1,alpha));
            Vector2 a=world.min,b=new Vector2(world.xMin,world.yMax),c=world.max,d=new Vector2(world.xMax,world.yMin);
            DrawSurfaceTriangle(a,b,c,cartographyViewport,cartographyCenter,cartographySpan,cartographyLarge,true);
            DrawSurfaceTriangle(a,c,d,cartographyViewport,cartographyCenter,cartographySpan,cartographyLarge,true);
            GL.End();
        }
        finally{GL.sRGBWrite=previousSrgbWrite;}
    }
    void DisposeCartography()
    {cartography?.Dispose();cartography=null;if(cartographyMaterial!=null)Destroy(cartographyMaterial);}
    void TrimHiddenCartography()
    {if(!IsOpen&&(!IsOutsideDriving||!MinimapVisibleFor(car)))cartography?.ReleaseHiddenDetails();}

    // Generalise only at overview scale: the actual authored centre lines and
    // surface rectangles remain readable when smaller than a screen pixel.
    void DrawCartographicRoads(Rect viewport,Vector2 mapCenter,float span,bool large,Rect visibleWorld)
    {
        bool overview=large && span>5200f;
        float minimum=span/viewport.width*(overview ? .65f : 1.1f);
        foreach(Rect road in geometry.Rectangles)
        {
            // The 1 km lines are physical roads, not a debug grid. At world
            // scale generalise the repeated long minor roads; all physical
            // surfaces reappear at district scale and navigation is untouched.
            bool vertical=road.height>road.width;
            float axis=vertical?road.center.x:road.center.y;
            bool kilometreRoad=Mathf.Abs(axis-Mathf.Round(axis/1000f)*1000f)<.1f &&
                Mathf.Abs(Mathf.Min(road.width,road.height)-NeonOpenWorldRoads.RoadWidth)<.1f &&
                Mathf.Max(road.width,road.height)>500f;
            if(overview&&kilometreRoad)continue;
            GL.Color(new Color(.63f,.69f,.71f));
            float half=Mathf.Max(Mathf.Min(road.width,road.height),minimum)*.5f;
            var rect=vertical?Rect.MinMaxRect(road.center.x-half,road.yMin,road.center.x+half,road.yMax):Rect.MinMaxRect(road.xMin,road.center.y-half,road.xMax,road.center.y+half);
            DrawWorldRect(rect,viewport,mapCenter,span,large,visibleWorld);
        }
        GL.Color(new Color(.63f,.69f,.71f));
        // These are the world's actual connector and junction surfaces. They
        // fill gaps between the authored rectangular road segments.
        for(int i=0;i+2<geometry.Triangles.Count;i+=3)
        {
            Vector2 a=geometry.Triangles[i],b=geometry.Triangles[i+1],c=geometry.Triangles[i+2];
            if(Mathf.Max(a.x,Mathf.Max(b.x,c.x))<visibleWorld.xMin || Mathf.Min(a.x,Mathf.Min(b.x,c.x))>visibleWorld.xMax ||
               Mathf.Max(a.y,Mathf.Max(b.y,c.y))<visibleWorld.yMin || Mathf.Min(a.y,Mathf.Min(b.y,c.y))>visibleWorld.yMax)continue;
            DrawSurfaceTriangle(a,b,c,viewport,mapCenter,span,large);
        }
        foreach(var road in NeonPhase5AIntegration.PilotNetwork.Roads)DrawRoadLine(road.Centerline,Mathf.Max(road.Width,minimum),viewport,mapCenter,span,large,visibleWorld);
        foreach(var road in NeonPhase5A3ResidentialRoads.Network.Roads)DrawRoadLine(road.Centerline,Mathf.Max(road.Width,minimum),viewport,mapCenter,span,large,visibleWorld);
        GL.Color(new Color(.77f,.82f,.83f));
        foreach(var road in NeonPhase5A2RegionalRoads.Roads)DrawRoadLine(road.Centerline,Mathf.Max(NeonPhase5A2RegionalRoads.Width,minimum*1.3f),viewport,mapCenter,span,large,visibleWorld);
        DrawRoadLine(NeonPhase5A3MountainRoad.Centerline,Mathf.Max(NeonPhase5A3MountainRoad.Width,minimum*1.3f),viewport,mapCenter,span,large,visibleWorld);
        foreach(var leg in NeonEastLink.Straights)
        {corridorDrawLine[0]=leg.Point(leg.Start);corridorDrawLine[1]=leg.Point(leg.End);DrawRoadLine(corridorDrawLine,Mathf.Max(NeonOpenWorldRoads.RoadWidth,minimum*1.3f),viewport,mapCenter,span,large,visibleWorld);}
        DrawRoadLine(NeonRingCircuit.AccessLine,Mathf.Max(10,minimum),viewport,mapCenter,span,large,visibleWorld);
        DrawRoadLine(NeonSuzukaCircuit.AccessLine,Mathf.Max(10,minimum),viewport,mapCenter,span,large,visibleWorld);
        GL.Color(new Color(.91f,.94f,.95f));
        DrawHighway(viewport,mapCenter,span,large,visibleWorld);
        GL.Color(new Color(.77f,.83f,.83f));
        DrawRoadLine(NeonRingCircuit.Centerline,Mathf.Max(13,minimum*1.4f),viewport,mapCenter,span,large,visibleWorld);
        DrawRoadLine(NeonSuzukaCircuit.Centerline,Mathf.Max(13,minimum*1.4f),viewport,mapCenter,span,large,visibleWorld);
    }

    internal IEnumerator RunCartographyQa(string output,List<string> report)
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-cartography-qa")<0)yield break;
        void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);report.Add("PASS "+message);Debug.Log("CARTOGRAPHY "+message);}
        IEnumerator Settle()
        {
            float until=Time.realtimeSinceStartup+60;yield return null;yield return null;
            while(!cartography.Settled&&Time.realtimeSinceStartup<until)yield return null;
            for(int i=0;i<15;i++)yield return null;
            Check(cartography.Settled&&cartography.Missing==0,"Visible atlas tiles loaded: "+cartography.Statistics);
            Check(cartography.ResidentBytes<=NeonCartographyAtlas.Budget,"Atlas texture cache stays within 128 MiB");
        }
        IEnumerator Shot(string name)
        {yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));yield return null;yield return null;}
        IEnumerator Measure(string name)
        {
            float deadline=Time.realtimeSinceStartup+30;
            while(!Application.isFocused&&Time.realtimeSinceStartup<deadline)yield return null;
            Check(Application.isFocused,"Foreground landscape FPS sample: "+name);
            var frames=new List<float>(600);float until=Time.realtimeSinceStartup+5;bool focused=true;
            while(Time.realtimeSinceStartup<until){focused&=Application.isFocused;frames.Add(Time.unscaledDeltaTime);yield return null;}
            Check(focused,"Focus retained during landscape FPS sample: "+name);
            frames.Sort();float total=0;foreach(float dt in frames)total+=dt;
            report.Add("LandscapeFPS "+name+" samples="+frames.Count+" mean="+(frames.Count/total).ToString("F1")+" p95ms="+(frames[Mathf.Min(frames.Count-1,Mathf.FloorToInt(frames.Count*.95f))]*1000).ToString("F2")+" "+cartography.Statistics);
        }
        Check(cartography!=null&&cartography.Ready,"Real scene atlas available in normal Windows player");
        Check(cartography.manifest.worldCells==100&&cartography.manifest.tiles.Length==130,"All 100 kilometre chunks plus actual circuit extension captured");
        Check(cartography.manifest.minX==-5000&&cartography.manifest.minZ==-5000,"Original world coordinates retained");
        Check(cartography.ResidentBytes>1024*1024,"Nonzero texture-memory accounting in the normal player");
        Check(cartography.overview.format==TextureFormat.BC7,"Windows atlas uses hardware-compressed BC7 textures");
        report.Add("CartographySourceDigest="+cartography.manifest.sourceDigest+" CaptureUtc="+cartography.manifest.capturedUtc);
        report.Add("AtlasOverview="+cartography.overview.width+"x"+cartography.overview.height+" format="+cartography.overview.graphicsFormat+" mipCount="+cartography.overview.mipmapCount);
        report.Add("GPU="+SystemInfo.graphicsDeviceName+" API="+SystemInfo.graphicsDeviceType+" Quality="+QualitySettings.names[QualitySettings.GetQualityLevel()]);
        Rect viewport=LargeMapViewport(LargeMapPanel(),out _);FitWorld(viewport);selectedPlace=-1;
        int cameras=Camera.allCamerasCount;
        yield return Settle();yield return Shot("Landschaft-01-Gesamtkarte-1920x1080");yield return Measure("overview");
        center=Vector2.zero;worldSpan=2400;zoomAnimating=false;
        yield return Settle();yield return Shot("Landschaft-02-Innenstadt-1920x1080");yield return Measure("downtown");
        center=geometry.Garage;worldSpan=300;zoomAnimating=false;selectedPlace=-1;
        yield return Settle();yield return Shot("Landschaft-03-Detail-1920x1080");yield return Measure("close");
        // Stress actual cache reuse while panning across city, forest and circuits.
        foreach(var focus in new[]{new Vector2(-3500,3500),new Vector2(3500,3500),Position(NeonRingCircuit.Entrance),Position(NeonSuzukaCircuit.Entrance),geometry.Garage})
        {center=focus;worldSpan=700;yield return Settle();}
        int loads=cartography.LoadCount;
        for(int i=0;i<30;i++)yield return null;
        Check(cartography.LoadCount==loads,"Stationary map performs no repeated texture loads");
        Check(Camera.allCamerasCount==cameras,"No additional real-time cartography camera; active cameras="+cameras);
        report.Add("CartographyFinal="+cartography.Statistics);
        var harbor=mapPlaces.Find(place=>place.kind==NeonMapCategory.Harbor);
        if(harbor!=null)
        {
            center=harbor.position;worldSpan=2200;zoomAnimating=false;
            yield return Settle();yield return Shot("Karte-04-Hafen");
        }
        center=NeonSuzukaSite.Bounds.center;worldSpan=4300;zoomAnimating=false;
        yield return Settle();yield return Shot("Karte-05-Suzuka");
        File.WriteAllLines(Path.Combine(output,"Cartography-QA.txt"),report);
        FitWorld(viewport);
    }

    internal IEnumerator RunCartographyMiniQa(string output,List<string> report)
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-cartography-qa")<0)yield break;
        if(!MinimapVisibleFor(car))throw new InvalidOperationException("Minimap must be visible for the cartography rotation acceptance");
        var body=car.GetComponent<Rigidbody>();var rotation=body.rotation;var constraints=body.constraints;
        int cameras=Camera.allCamerasCount;body.constraints=RigidbodyConstraints.FreezeAll;
        try
        {
            foreach(float turn in new[]{0f,90f})
            {
                body.rotation=Quaternion.Euler(0,rotation.eulerAngles.y+turn,0);car.transform.rotation=body.rotation;Physics.SyncTransforms();
                float until=Time.realtimeSinceStartup+30;
                do{yield return null;}while((Mathf.Abs(Mathf.DeltaAngle(miniHeading,car.transform.eulerAngles.y))>1||!cartography.Settled)&&Time.realtimeSinceStartup<until);
                if(Mathf.Abs(Mathf.DeltaAngle(miniHeading,car.transform.eulerAngles.y))>1||!cartography.Settled||cartography.Missing>0)throw new InvalidOperationException("Minimap rotation/cache failed");
                for(int i=0;i<12;i++)yield return null;
                yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(output,"Landschaft-Minimap-"+turn+".png"));yield return null;yield return null;
                report.Add("PASS Minimap real atlas rotation="+turn+" heading error="+Mathf.Abs(Mathf.DeltaAngle(miniHeading,car.transform.eulerAngles.y)).ToString("F3")+" "+cartography.Statistics);
            }
            if(Camera.allCamerasCount!=cameras)throw new InvalidOperationException("Unexpected minimap camera");
            float deadline=Time.realtimeSinceStartup+30;
            while(!Application.isFocused&&Time.realtimeSinceStartup<deadline)yield return null;
            var frames=new List<float>(600);float untilSample=Time.realtimeSinceStartup+5;bool focused=Application.isFocused;
            while(Time.realtimeSinceStartup<untilSample){focused&=Application.isFocused;frames.Add(Time.unscaledDeltaTime);yield return null;}
            if(!focused)throw new InvalidOperationException("Minimap FPS sample lost foreground focus");
            frames.Sort();float total=0;foreach(float dt in frames)total+=dt;
            report.Add("LandscapeFPS minimap-live-world-stationary samples="+frames.Count+" mean="+(frames.Count/total).ToString("F1")+" p95ms="+(frames[Mathf.Min(frames.Count-1,Mathf.FloorToInt(frames.Count*.95f))]*1000).ToString("F2")+" "+cartography.Statistics);
        }
        finally{body.rotation=rotation;car.transform.rotation=rotation;body.constraints=constraints;Physics.SyncTransforms();}
        for(int i=0;i<10;i++)yield return null;
    }
}

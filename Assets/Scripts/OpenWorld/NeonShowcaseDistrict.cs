using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// A single chunk-local showcase in the four blocks north-east of the workshop.
// The existing collidable shells and road meshes remain untouched. All details
// here are visual, batched and belong to the same streamed chunk.
public static class NeonShowcaseDistrict
{
    private static bool InShowcase(NeonCityBuildings.BuildingSite s) =>
        NeonCityBuildings.StyleCenter(s).x >= 0f && NeonCityBuildings.StyleCenter(s).x < 500f && NeonCityBuildings.StyleCenter(s).y >= 0f && NeonCityBuildings.StyleCenter(s).y < 500f;

    public static void BuildDistrictCourts(Transform parent, List<NeonCityBuildings.BuildingSite> sites)
    {
        var roads = NeonOpenWorldRoads.GetMapRoadSurfaces();
        var lampPrefab = Resources.Load<GameObject>("Phase4StreetLamp/street_lamp_01_1k");
        int courts = 0, parkingCourts = 0, trees = 0;
        foreach (var site in sites)
        {
            bool centralAvenue = NeonCity40Architecture.FacesCentralAvenue(site);
            if ((!site.districtFrontage && !centralAvenue) || InShowcase(site)) continue;
            bool frontOnX = Mathf.Abs(site.front.x) > .5f;
            float halfDepth = (frontOnX ? site.width : site.depth) * .5f;
            Vector2 front = site.center + site.front * (halfDepth + 5.6f);
            Vector2 right = new Vector2(-site.front.y, site.front.x);
            Vector2 size = frontOnX ? new Vector2(8f, 15f) : new Vector2(15f, 8f);
            var court = new Rect(front - size * .5f, size);
            if (!NeonCityBuildings.ClearDistrictPlot(court, roads, 3f) || OverlapsBuilding(court, sites)) continue;

            var group = new GameObject("District forecourt " + site.center.ToString("F0")).transform;
            group.SetParent(parent, false);
            group.position = OnGround(front);
            var paving = new NeonPilotBatch(group, "Terraced stone paving", NeonCity40.Material("Paving"));
            PaveGround(paving, court);
            float axis = Mathf.Round((frontOnX ? front.x : front.y) / 250f) * 250f;
            float kerb = Mathf.Abs(axis) == 500f ? 12.25f : centralAvenue ? 10.75f : axis == 0f ? 9.25f : 7.25f;
            var pathStart = front + site.front * 4f;
            var pathEnd = frontOnX ? new Vector2(axis - site.front.x * kerb, front.y)
                                   : new Vector2(front.x, axis - site.front.y * kerb);
            Vector2 low = Vector2.Min(pathStart, pathEnd) - new Vector2(Mathf.Abs(right.x), Mathf.Abs(right.y)) * 1.65f;
            Vector2 high = Vector2.Max(pathStart, pathEnd) + new Vector2(Mathf.Abs(right.x), Mathf.Abs(right.y)) * 1.65f;
            var walkway = Rect.MinMaxRect(low.x, low.y, high.x, high.y);
            if (Vector2.Dot(pathEnd - pathStart, site.front) > 1f && walkway.size.magnitude < 46f &&
                NeonCityBuildings.ClearDistrictPlot(walkway, roads, 1.3f) && !OverlapsBuilding(walkway, sites))
                PaveGround(paving, walkway, centralAvenue ? site.front : Vector2.zero);
            if (site.kind == NeonCityBuildings.BuildingKind.Workshop || site.kind == NeonCityBuildings.BuildingKind.Warehouse)
            {
                Vector2 rear = -site.front;
                Vector2 serviceCenter = site.center + rear * (halfDepth + 2.25f) + right * 3f;
                Vector2 serviceSize = frontOnX ? new Vector2(4.25f, 6.25f) : new Vector2(6.25f, 4.25f);
                var serviceCourt = new Rect(serviceCenter - serviceSize * .5f, serviceSize);
                if (NeonCityBuildings.ClearDistrictPlot(serviceCourt, roads, 3f) &&
                    !OverlapsBuilding(serviceCourt, sites, site.center) &&
                    NeonCityStreetAssets.Place("GatedFence", group, OnGround(serviceCenter) + Vector3.up * .027f,
                        Quaternion.LookRotation(new Vector3(rear.x, 0f, rear.y)), .10f))
                    PaveGround(paving, serviceCourt);
            }
            var pavement = paving.Finish(false);
            if (pavement != null)
                pavement.gameObject.AddComponent<MeshCollider>().sharedMesh = pavement.GetComponent<MeshFilter>().sharedMesh;

            if (site.kind == NeonCityBuildings.BuildingKind.ParkingGarage ||
                site.kind == NeonCityBuildings.BuildingKind.Office ||
                site.kind == NeonCityBuildings.BuildingKind.Commercial)
            {
                var paint = new NeonPilotBatch(group, "Three off-street bays", NeonRoadSurface.WhitePaint);
                for (int line = 0; line <= 3; line++)
                {
                    Vector2 p = front + right * (-3.9f + line * 2.6f);
                    Vector2 half = frontOnX ? new Vector2(2.45f, .055f) : new Vector2(.055f, 2.45f);
                    SurfacePatch(paint, p.x - half.x, p.y - half.y, p.x + half.x, p.y + half.y, .035f);
                }
                paint.Finish(false);
                parkingCourts++;
            }

            var wood = new NeonPilotBatch(group, "Street seating timber", NeonCity40.Material("Wood"));
            var metal = new NeonPilotBatch(group, "Street seating and waste bin", NeonCity40.Material("MetalDark"));
            var dark = new NeonPilotBatch(group, "Waste bin recess", NeonCity40.Material("Roof"));
            var stone = new NeonPilotBatch(group, "Planting beds", NeonCity40.Material("Granite"));
            var soil = new NeonPilotBatch(group, "Planting soil", NeonCity40.Material("Soil"));
            float yaw = Mathf.Atan2(site.front.x, site.front.y) * Mathf.Rad2Deg;
            Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
            Vector3 seat = OnGround(front - right * 5.55f) + Vector3.up * .027f;
            if (!NeonCityStreetAssets.Place("StreetBench", group, seat, facing, .044f))
                NeonCity40Landscape.AddUrbanBench(wood, metal, seat, yaw);
            Vector3 bin = OnGround(front - right * 6.95f + site.front * 1.8f) + Vector3.up * .027f;
            if (!NeonCityStreetAssets.Place("MetalBin", group, bin, facing, .026f))
                NeonCity40Landscape.AddUrbanBin(metal, dark, bin);
            if (lampPrefab != null)
            {
                Vector3 foot = OnGround(front + right * 6.1f + site.front * 2.7f) + Vector3.up * .027f;
                var lamp = UnityEngine.Object.Instantiate(lampPrefab, foot, Quaternion.Euler(0f, yaw, 0f), group);
                lamp.name = "Courtyard street lamp";
                foreach (var collider in lamp.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                var lod = lamp.GetComponent<LODGroup>();
                if (lod == null)
                {
                    lod = lamp.AddComponent<LODGroup>();
                    lod.SetLODs(new[] { new LOD(.030f, lamp.GetComponentsInChildren<Renderer>()) });
                    lod.RecalculateBounds();
                }
                NeonCityLighting.RegisterCourtyardLamp(lamp.transform);
            }
            var canopy = new List<Matrix4x4>(2);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 foot = OnGround(front + right * (side * 6.5f) - site.front * 2.8f);
                NeonCity40Landscape.AddUrbanPlanter(stone, soil, foot + Vector3.up * .027f);
                if (side > 0 && NeonCityStreetAssets.PlaceMaple(group, foot + Vector3.up * .4f, facing, .61f))
                {
                    trees++;
                    continue;
                }
                float scale = side < 0 ? .73f : .86f;
                canopy.Add(Matrix4x4.TRS(foot + Vector3.up * .4f, Quaternion.Euler(0, foot.x + foot.z, 0), Vector3.one * scale));
            }
            NeonNaturePresentation.RegisterCityTreeInstances(group, canopy);
            trees += canopy.Count;
            var furnishings = new List<Renderer>(5);
            foreach (var batch in new[] { wood, metal, dark, stone, soil })
            {
                var renderer = batch.Finish(false);
                if (renderer != null) furnishings.Add(renderer);
            }
            if (furnishings.Count > 0)
            {
                var lod = group.gameObject.AddComponent<LODGroup>();
                lod.SetLODs(new[] { new LOD(.045f, furnishings.ToArray()) });
                lod.RecalculateBounds();
                lod.size = 4.8f;
            }
            courts++;
        }
        Debug.Log($"CITY DISTRICT COURTS: {parent.name}; forecourts={courts}; parking={parkingCourts}; tree placements={trees}");
    }

    private static bool OverlapsBuilding(Rect court, List<NeonCityBuildings.BuildingSite> sites, Vector2? attachedSite = null)
    {
        foreach (var other in sites)
        {
            if (attachedSite.HasValue && other.center == attachedSite.Value) continue;
            var size = new Vector2(other.width + 2f, other.depth + 2f);
            if (court.Overlaps(new Rect(other.center - size * .5f, size))) return true;
        }
        return false;
    }

    private static Vector3 OnGround(Vector2 point) =>
        new Vector3(point.x, OpenWorldLandscape.GroundSurfaceHeight(point.x, point.y), point.y);

    private static void PaveGround(NeonPilotBatch paving, Rect area, Vector2 avenueFacing = default)
    {
        for (float x = area.xMin; x < area.xMax; x += 2f)
        for (float z = area.yMin; z < area.yMax; z += 2f)
        {
            float right = Mathf.Min(x + 2f, area.xMax), top = Mathf.Min(z + 2f, area.yMax);
            if (avenueFacing == Vector2.zero) SurfacePatch(paving, x, z, right, top, .026f);
            else paving.UpQuad(WalkPoint(x, z), WalkPoint(x, top), WalkPoint(right, top), WalkPoint(right, z));
        }

        Vector3 WalkPoint(float x, float z)
        {
            Vector3 point = OnGround(new Vector2(x, z));
            float setback = Mathf.Abs(x * avenueFacing.x + z * avenueFacing.y);
            point.y = Mathf.Lerp(.133f, point.y + .026f, Mathf.InverseLerp(10.75f, 15f, setback));
            return point;
        }
    }

    private static void SurfacePatch(NeonPilotBatch batch, float x0, float z0, float x1, float z1, float offset)
    {
        Vector3 raise = Vector3.up * offset;
        batch.UpQuad(OnGround(new Vector2(x0, z0)) + raise, OnGround(new Vector2(x0, z1)) + raise,
            OnGround(new Vector2(x1, z1)) + raise, OnGround(new Vector2(x1, z0)) + raise);
    }

    public static void Build(Transform parent, List<NeonCityBuildings.BuildingSite> sites, Material concrete, Material dark, Material accent)
    {
        if (parent == null || concrete == null || dark == null || accent == null) return;
        var root = new GameObject("Showcase district details (0..500 m)");
        root.transform.SetParent(parent, false);
        var paving = new Builder(); var trim = new Builder(); var signs = new Builder();
        var hedge = new Builder(); var emissive = new Builder(); var parking = new Builder();
        var streetTrees = new List<Matrix4x4>();
        int serial = 0;
        var textRenderers = new List<Renderer>();
        int textCount = 0;
        foreach (var s in sites)
        {
            if (!InShowcase(s)) continue;
            float x=s.center.x, z=s.center.y, ground=OpenWorldLandscape.GroundHeight(x,z);
            float faceX=x+s.front.x*(s.width*.5f), faceZ=z+s.front.y*(s.depth*.5f);
            bool faceXPlane=Mathf.Abs(s.front.x)>.5f;
            Vector2 detailOrigin=NeonCityBuildings.StyleCenter(s);
            bool detailed=detailOrigin.x<=350f && detailOrigin.y<=350f;
            // Courtyards sit on the existing terrain. The showcase lot bounds are
            // at least 20 m from the grid streets; the 4 m paving margin remains
            // outside traffic and the separate T-street corridors.
            paving.Ground(x-s.width*.5f-4f,z-s.depth*.5f-4f,x+s.width*.5f+4f,z+s.depth*.5f+4f);
            if (NeonCity40.Enabled && NeonCity40.ArchitectureReady && NeonCity40Architecture.IsPilot(s))
            {
                // Retain the original court/approach, omit obsolete facade props.
                AddApproach(paving,s,faceX,faceZ);
                serial++;
                continue;
            }
            float span=faceXPlane?s.depth:s.width;
            float floor=Mathf.Max(3.1f, Mathf.Min(4.3f,s.height/Mathf.Max(1,Mathf.FloorToInt(s.height/4f))));
            int levels=Mathf.Clamp(Mathf.FloorToInt((s.height-2f)/floor),1,10);
            // Horizontal lintels and vertical piers articulate the facade without
            // creating a separate renderer or collider per window.
            for(int level=1;level<=levels && !detailed;level++)
            {
                float y=ground+level*floor;
                if(y>ground+s.height-1f) break;
                FaceBox(trim,faceX,faceZ,s.front,0f,y,span*.92f,.14f,.10f);
                if((serial&1)==0 && level>1 && s.kind==NeonCityBuildings.BuildingKind.Apartments)
                {
                    for(int side=-1;side<=1;side+=2)
                    {
                        float lateral=side*span*.22f;
                        FaceBox(trim,faceX,faceZ,s.front,lateral,y-.6f,Mathf.Min(7f,span*.25f),.18f,1.8f);
                        FaceBox(trim,faceX,faceZ,s.front,lateral,y+.35f,Mathf.Min(7f,span*.25f),.10f,1.8f);
                    }
                }
            }
            int piers=Mathf.Clamp(Mathf.RoundToInt(span/(serial%3==0?10f:7f)),2,8);
            for(int k=0;k<=piers && !detailed;k++)
            {
                float lateral=-span*.47f+span*.94f*k/piers;
                FaceBox(trim,faceX,faceZ,s.front,lateral,ground+s.height*.5f,.13f,s.height*.94f,.10f);
            }
            // Reuse the original facade's window layout, lighting a deliberately
            // sparse, deterministic subset of upper windows in the evening.
            int originalFloors=Mathf.Clamp(Mathf.FloorToInt((s.height-2f)/4f),1,12);
            if(s.kind==NeonCityBuildings.BuildingKind.Warehouse || s.kind==NeonCityBuildings.BuildingKind.FuelStation) originalFloors=1;
            Vector2 styleOrigin=NeonCityBuildings.StyleCenter(s);
            int style=(Mathf.RoundToInt(styleOrigin.x/5f)+Mathf.RoundToInt(styleOrigin.y/5f))&3;
            int nx=Mathf.Clamp(Mathf.FloorToInt(s.width/7f),2,7);
            int nz=Mathf.Clamp(Mathf.FloorToInt(s.depth/7f),2,5);
            nx=Mathf.Clamp(nx+(style==0?-2:style==1?1:0),2,8);
            nz=Mathf.Clamp(nz+(style==2?-1:style==3?1:0),2,6);
            int cols=faceXPlane?nz:nx;
            float step=span/(cols+1f), floorStep=s.height/(originalFloors+1f);
            float windowWidth=Mathf.Min(3.2f,step*.62f), windowHeight=Mathf.Min(2.6f,floorStep*.5f);
            if (detailed)
            {
                // Window frames follow the apertures in the structural facade;
                // these are combined into one mesh for the whole district.
                for(int row=1;row<=originalFloors;row++)
                    for(int col=1;col<=cols;col++)
                    {
                        int sourceCol=(s.front.x<0f || s.front.y>0f)?cols+1-col:col;
                        if(style==2 && row>1 && (sourceCol+row)%5==0) continue;
                        float along=-span*.5f+col*step;
                        float y=ground-.08f+row*floorStep;
                        FaceBox(trim,faceX,faceZ,s.front,along,y-windowHeight*.5f,windowWidth+.20f,.12f,.12f);
                        FaceBox(trim,faceX,faceZ,s.front,along,y+windowHeight*.5f,windowWidth+.20f,.12f,.12f);
                        FaceBox(trim,faceX,faceZ,s.front,along-windowWidth*.5f,y,.12f,windowHeight,.12f);
                        FaceBox(trim,faceX,faceZ,s.front,along+windowWidth*.5f,y,.12f,windowHeight,.12f);
                    }
                // A recessed entrance reads as an actual doorway with jambs,
                // a threshold and a modest canopy rather than a painted stripe.
                FaceBox(trim,faceX,faceZ,s.front,-1.35f,ground+1.55f,.16f,3.1f,.24f);
                FaceBox(trim,faceX,faceZ,s.front,1.35f,ground+1.55f,.16f,3.1f,.24f);
                FaceBox(trim,faceX,faceZ,s.front,0f,ground+3.1f,2.85f,.16f,.24f);
                FaceBox(trim,faceX,faceZ,s.front,0f,ground+3.45f,4.2f,.18f,1.35f);
                var tree=FacePoint(faceX,faceZ,s.front,span*.30f,3.1f);
                AddStreetTree(streetTrees, new Vector3(tree.x, ground, tree.y), .68f);
                var bench=FacePoint(faceX,faceZ,s.front,-span*.28f,2.8f);
                trim.Box(new Vector3(bench.x,ground+.48f,bench.y),faceXPlane?new Vector3(.65f,.16f,2.6f):new Vector3(2.6f,.16f,.65f));
            }
            for(int row=2;row<=Mathf.Min(originalFloors,8);row++)
                for(int col=1;col<=cols;col++)
                {
                    if((row+col+serial)%4!=0 || (style==2 && (col+row)%5==0)) continue;
                    float along=-span*.5f+col*step;
                    float inset=detailed ? .20f : 0f;
                    FaceBox(emissive,faceX-s.front.x*inset,faceZ-s.front.y*inset,s.front,along,ground-.08f+row*floorStep,windowWidth,windowHeight,.02f);
                }
            // Roof parapet and modest HVAC plant differentiate silhouettes.
            trim.Box(new Vector3(x,ground+s.height+1.05f,z),new Vector3(s.width*.22f,1.8f,s.depth*.20f));
            trim.Box(new Vector3(x+s.width*.25f,ground+s.height+.60f,z+s.depth*.18f),new Vector3(2.8f,1.1f,2.2f));
            bool retail=s.kind==NeonCityBuildings.BuildingKind.Shop || s.kind==NeonCityBuildings.BuildingKind.Commercial ||
                        s.kind==NeonCityBuildings.BuildingKind.FuelStation || s.kind==NeonCityBuildings.BuildingKind.Workshop;
            if(retail)
            {
                // Framed signage, awning, and a warm glass band are batched.
                FaceBox(trim,faceX,faceZ,s.front,0f,ground+4.7f,Mathf.Min(span*.66f,20f),.65f,.18f);
                FaceBox(signs,faceX,faceZ,s.front,0f,ground+4.7f,Mathf.Min(span*.60f,18f),.36f,.22f);
                FaceBox(emissive,faceX,faceZ,s.front,0f,ground+2.25f,Mathf.Min(span*.53f,15f),2.5f,.20f);
                if(detailed && textCount<5)
                {
                    string label=s.kind==NeonCityBuildings.BuildingKind.Workshop?"SERVICE":
                        s.kind==NeonCityBuildings.BuildingKind.FuelStation?"FUEL":
                        (serial%2==0?"MARKET":"CAFE");
                    AddSignText(root.transform,textRenderers,s,label,faceX,faceZ,ground+4.7f);
                    textCount++;
                }
                // A short row of marked private parking spaces, outside the road.
                for(int i=-1;i<=1;i++)
                {
                    float lateral=i*2.8f, off=6f;
                    FaceBox(parking,faceX+s.front.x*off,faceZ+s.front.y*off,s.front,lateral,ground+.075f,.08f,.025f,5f);
                }
            }
            // Low planters, hedges and a utility box belong to the private lot;
            // they are non-colliding details and cannot block the road.
            float planterAlong=span*.38f;
            var pp=FacePoint(faceX,faceZ,s.front,planterAlong,2.1f);
            trim.Box(new Vector3(pp.x,ground+.28f,pp.y),faceXPlane?new Vector3(.9f,.55f,3f):new Vector3(3f,.55f,.9f));
            hedge.Box(new Vector3(pp.x,ground+.68f,pp.y),faceXPlane?new Vector3(.65f,.55f,2.7f):new Vector3(2.7f,.55f,.65f));
            var bin=FacePoint(faceX,faceZ,s.front,-span*.38f,1.4f);
            trim.Box(new Vector3(bin.x,ground+.7f,bin.y),new Vector3(.7f,1.4f,.7f));
            // Connect the entrance toward the existing sidewalk but stop at
            // least 15 m from every through-road axis (including 20 m avenues).
            AddApproach(paving,s,faceX,faceZ);
            serial++;
        }
        // Four intentionally placed courtyards fill selected block interiors.
        // The workshop block is untouched; the split court leaves a 30 m gap
        // around the short T street at x=375.
        AddCourtyard(paving,parking,trim,hedge,70f,325f,180f,425f);
        AddCourtyard(paving,parking,trim,hedge,320f,75f,430f,175f);
        AddCourtyard(paving,parking,trim,hedge,320f,325f,360f,425f);
        AddCourtyard(paving,parking,trim,hedge,390f,325f,430f,425f);
        // Streetscape additions are confined to the garage-side showcase. All
        // remain visual-only and leave the actual roads and colliders intact.
        AddFocusedStreetscape(trim,hedge,sites,streetTrees);
        NeonNaturePresentation.RegisterCityTreeInstances(root.transform, streetTrees);
        var renderers=new List<Renderer>();
        renderers.AddRange(textRenderers);
        var originalSidewalk=GameObject.Find("Right sidewalk")?.GetComponent<Renderer>();
        // Runtime chunks are children of their streamer, which already owns
        // the same shared foliage material used by the workshop-side planting.
        // Editor validation/baking can construct an unparented chunk, so look
        // for the scene streamer or an authored shrub as a secondary source.
        var streamer=parent.GetComponentInParent<NeonWorldStreamer>();
        if(streamer==null) streamer=UnityEngine.Object.FindFirstObjectByType<NeonWorldStreamer>();
        var shrub=GameObject.Find("Planter shrub")?.GetComponent<Renderer>();
        Material foliage=streamer!=null?streamer.treeFoliageMaterial:null;
        if(foliage==null && shrub!=null) foliage=shrub.sharedMaterial;
        if(foliage==null) Debug.LogWarning("Showcase foliage material is missing; planting renderer omitted.");
        var white=GameObject.Find("Center line")?.GetComponent<Renderer>();
        // The large ground surface must remain visible at every distance. Only
        // optional details belong to the cullable LOD group.
        var courtyard=Add(root.transform,"Showcase courtyards",paving,originalSidewalk?originalSidewalk.sharedMaterial:concrete,renderers);
        if(courtyard!=null)
        {
            renderers.Remove(courtyard);
            courtyard.gameObject.AddComponent<MeshCollider>().sharedMesh = courtyard.GetComponent<MeshFilter>().sharedMesh;
        }
        Add(root.transform,"Showcase facade frames and roof detail",trim,dark,renderers);
        Add(root.transform,"Showcase storefront signs",signs,accent,renderers);
        Add(root.transform,"Showcase hedges",hedge,foliage,renderers);
        Add(root.transform,"Showcase private parking marks",parking,white?white.sharedMaterial:accent,renderers);
        var light=Add(root.transform,"Showcase illuminated storefronts",emissive,dark,renderers);
        if(light!=null) NeonCityLighting.RegisterEmissive(light,new Color(.12f,.15f,.16f),new Color(.75f,.42f,.16f));
        // Cull only optional visual detail at distance. Existing shell renderers
        // and all building/road colliders remain enabled in every LOD.
        if(renderers.Count>0)
        {
            var lod=root.AddComponent<LODGroup>();
            lod.SetLODs(new[]{new LOD(.16f,renderers.ToArray())}); lod.RecalculateBounds();
        }
    }

    private static void AddSignText(Transform parent,List<Renderer> renderers,NeonCityBuildings.BuildingSite site,
        string label,float fx,float fz,float y)
    {
        var p=FacePoint(fx,fz,site.front,0f,.32f);
        var go=new GameObject("Shop sign " + label); go.transform.SetParent(parent,false);
        go.transform.localPosition=new Vector3(p.x,y,p.y);
        go.transform.localRotation=Quaternion.LookRotation(new Vector3(-site.front.x,0f,-site.front.y));
        var text=go.AddComponent<TextMesh>(); text.text=label; text.anchor=TextAnchor.MiddleCenter;
        text.alignment=TextAlignment.Center; text.fontSize=64; text.characterSize=.009f;
        text.color=new Color(.94f,.91f,.80f,1f);
        var renderer=go.GetComponent<Renderer>(); if(renderer!=null) renderers.Add(renderer);
    }

    private static Vector2 FacePoint(float x,float z,Vector2 normal,float along,float outward)
    { return new Vector2(x+normal.x*outward-normal.y*along,z+normal.y*outward+normal.x*along); }

    private static void FaceBox(Builder mesh,float x,float z,Vector2 normal,float lateral,float y,float width,float height,float depth)
    {
        var p=FacePoint(x,z,normal,lateral,depth*.5f+.06f);
        bool faceX=Mathf.Abs(normal.x)>.5f;
        mesh.Box(new Vector3(p.x,y,p.y),faceX?new Vector3(depth,height,width):new Vector3(width,height,depth));
    }

    private static void AddApproach(Builder paving,NeonCityBuildings.BuildingSite s,float fx,float fz)
    {
        bool xp=Mathf.Abs(s.front.x)>.5f;
        float center=xp?s.center.x:s.center.y;
        float road=Mathf.Round(center/250f)*250f;
        float dir=xp?s.front.x:s.front.y;
        bool central = road == 0f && NeonCity40Architecture.FacesCentralAvenue(s);
        float edge=road-dir*(central ? 10.75f : 15f);
        float face=(xp?fx:fz)+dir*4f;
        float distance=Mathf.Abs(edge-face);
        // Ignore overly long routes or routes that would go away from the road.
        if(distance<1f || distance>40f || (edge-face)*dir<=0f) return;
        float lower = Mathf.Min(face, edge), upper = Mathf.Max(face, edge);
        if(xp) paving.Ground(lower,s.center.y-1.5f,upper,s.center.y+1.5f,central ? 1 : 0);
        else paving.Ground(s.center.x-1.5f,lower,s.center.x+1.5f,upper,central ? 2 : 0);
    }

    private static void AddStreetTree(List<Matrix4x4> trees, Vector3 foot, float scale)
    {
        if(NeonExactBuildingLayout.Enabled&&!NeonExactRoadLayout.Shared.CorridorClear(new Vector2(foot.x,foot.z),Vector2.one*(5f*scale),0,.25f,out _))return;
        if (NeonCity50.Enabled && NeonCity50UrbanLots.ReplacesOldPlant(foot)) return;
        var proportions = new Vector3(1.05f, 1f, .88f) * scale;
        trees.Add(Matrix4x4.TRS(foot, Quaternion.Euler(0, foot.x * 5f + foot.z * 13f, 0), proportions));
    }

    private static void AddFocusedStreetscape(Builder trim,Builder greenery,List<NeonCityBuildings.BuildingSite> sites,
        List<Matrix4x4> trees)
    {
        // Narrow planted verge segments: the closest point is more than 16 m
        // from a road centre, clear of the 20 m avenue and its curb. Breaks
        // near junctions and front doors leave approaches and driveways open.
        for(int axisIndex=0;axisIndex<2;axisIndex++)
        {
            float axis=axisIndex*250f;
            for(int side=-1;side<=1;side+=2)
            {
                float across=axis+side*17.6f;
                if(across<0f || across>350f) continue;
                for(int along=36;along<=330;along+=18)
                {
                    if(Mathf.Abs(along-250f)<28f) continue;
                    for(int orientation=0;orientation<2;orientation++)
                    {
                        float x=orientation==0?across:along, z=orientation==0?along:across;
                        if(x<150f && z<150f) continue; // workshop protection area
                        if(BlocksEntrance(sites,x,z,orientation==0)) continue;
                        float y=OpenWorldLandscape.GroundHeight(x,z);
                        Vector3 bed=orientation==0?new Vector3(2.0f,.08f,8f):new Vector3(8f,.08f,2.0f);
                        greenery.Box(new Vector3(x,y+.055f,z),bed);
                        // A low edge frames the soil bed without a physical obstacle.
                        Vector3 lip=orientation==0?new Vector3(.12f,.13f,8f):new Vector3(8f,.13f,.12f);
                        for(int edge=-1;edge<=1;edge+=2)
                        {
                            float bx=x+(orientation==0?edge*1.04f:0f);
                            float bz=z+(orientation==0?0f:edge*1.04f);
                            trim.Box(new Vector3(bx,y+.065f,bz),lip);
                        }
                        if((along/18+axisIndex+side+orientation)%3==0)
                        {
                            AddStreetTree(trees, new Vector3(x, y + .08f, z), .63f);
                        }
                    }
                }
            }
        }
        // Small planted islands punctuate otherwise empty forecourts. Each one
        // is rejected if it would touch a building, road, garage reserve or an
        // existing parking courtyard; no arbitrary props are put on access ways.
        int islands=0;
        for(int ix=0;ix<7 && islands<12;ix++) for(int iz=0;iz<7 && islands<12;iz++)
        {
            float x=52f+ix*48f, z=52f+iz*48f;
            if(!ClearIsland(sites,x,z)) continue;
            float y=OpenWorldLandscape.GroundHeight(x,z);
            greenery.Box(new Vector3(x,y+.055f,z),new Vector3(8f,.08f,5f));
            trim.Box(new Vector3(x,y+.10f,z-2.55f),new Vector3(8.2f,.2f,.12f));
            trim.Box(new Vector3(x,y+.10f,z+2.55f),new Vector3(8.2f,.2f,.12f));
            AddStreetTree(trees, new Vector3(x - 2.1f, y + .08f, z), .69f);
            trim.Box(new Vector3(x+2f,y+.5f,z),new Vector3(2.2f,.16f,.6f));
            islands++;
        }
    }

    private static bool BlocksEntrance(List<NeonCityBuildings.BuildingSite> sites,float x,float z,bool roadAlongZ)
    {
        foreach(var s in sites)
        {
            // Consider only fronts parallel to this road, and within the same
            // street setback. Shops reserve a wider entrance for parking bays.
            if(roadAlongZ != (Mathf.Abs(s.front.x)>.5f)) continue;
            float facade=roadAlongZ?s.center.x+s.front.x*s.width*.5f:s.center.y+s.front.y*s.depth*.5f;
            float across=roadAlongZ?x:z;
            float along=roadAlongZ?z:x, entrance=roadAlongZ?s.center.y:s.center.x;
            float center=roadAlongZ?s.center.x:s.center.y;
            float direction=roadAlongZ?s.front.x:s.front.y;
            float road=Mathf.Round(center/250f)*250f;
            float edge=road-direction*15f;
            float distance=Mathf.Abs(edge-facade);
            // Match AddApproach's exact range and direction checks, then test
            // the whole 8 m bed against its 3 m wide access corridor. Include
            // the bed edge and tree crown in the cross-road extent.
            bool hasApproach=distance>=1f && distance<=40f && (edge-facade)*direction>0f;
            bool acrossOverlap=across+1.25f>=Mathf.Min(edge,facade) && across-1.25f<=Mathf.Max(edge,facade);
            if(hasApproach && acrossOverlap && Mathf.Abs(along-entrance)<=5.6f) return true;
            // Preserve wider clearance for the private parking bays at shops.
            bool retail=s.kind==NeonCityBuildings.BuildingKind.Shop || s.kind==NeonCityBuildings.BuildingKind.Commercial ||
                s.kind==NeonCityBuildings.BuildingKind.FuelStation || s.kind==NeonCityBuildings.BuildingKind.Workshop;
            if(retail && Mathf.Abs(facade-across)<=4f && Mathf.Abs(along-entrance)<9f) return true;
        }
        return false;
    }

    private static bool ClearIsland(List<NeonCityBuildings.BuildingSite> sites,float x,float z)
    {
        if(x<150f && z<150f) return false;
        if(x<5f || z<5f || x>345f || z>345f) return false;
        float nearX=Mathf.Abs(x-Mathf.Round(x/250f)*250f);
        float nearZ=Mathf.Abs(z-Mathf.Round(z/250f)*250f);
        if(nearX<26f || nearZ<26f) return false;
        if((x>=65f && x<=185f && z>=320f) || (x>=315f && z>=70f && z<=180f)) return false;
        foreach(var s in sites)
            if(Mathf.Abs(x-s.center.x)<s.width*.5f+5f && Mathf.Abs(z-s.center.y)<s.depth*.5f+4f) return false;
        return true;
    }

    private static void AddCourtyard(Builder paving,Builder parking,Builder trim,Builder hedge,
        float x0,float z0,float x1,float z1)
    {
        float x=(x0+x1)*.5f, z=(z0+z1)*.5f;
        float ground=OpenWorldLandscape.GroundHeight(x,z);
        paving.Ground(x0,z0,x1,z1);
        // A small row of short-stay parking bays near the court edge.
        int spaces=Mathf.Min(8,Mathf.FloorToInt((x1-x0-12f)/2.8f));
        float start=x-spaces*1.4f;
        for(int i=0;i<=spaces;i++)
            parking.Box(new Vector3(start+i*2.8f,ground+.075f,z0+6f),new Vector3(.09f,.015f,5f));
        // Low planted islands and a bench make the center legible without
        // placing large scenery on a driveable roadway or covering facades.
        trim.Box(new Vector3(x,ground+.22f,z),new Vector3(10f,.42f,3.5f));
        hedge.Box(new Vector3(x,ground+.57f,z),new Vector3(9.5f,.40f,3f));
        trim.Box(new Vector3(x,ground+.48f,z+5f),new Vector3(3.2f,.18f,.7f));
        trim.Box(new Vector3(x-1.2f,ground+.24f,z+5f),new Vector3(.12f,.48f,.55f));
        trim.Box(new Vector3(x+1.2f,ground+.24f,z+5f),new Vector3(.12f,.48f,.55f));
    }

    private static MeshRenderer Add(Transform parent,string name,Builder builder,Material material,List<Renderer> list)
    {
        if(builder.Count==0 || material==null) return null;
        var go=new GameObject(name); go.transform.SetParent(parent,false);
        var mesh=builder.Build(name); go.AddComponent<MeshFilter>().sharedMesh=mesh;
        var r=go.AddComponent<MeshRenderer>(); r.sharedMaterial=material; r.shadowCastingMode=ShadowCastingMode.Off;
        go.AddComponent<OpenWorldGeneratedMesh>().mesh=mesh; list.Add(r); return r;
    }

    private sealed class Builder
    {
        private readonly List<Vector3> v=new List<Vector3>(); private readonly List<Vector2> uv=new List<Vector2>(); private readonly List<int> t=new List<int>();
        public int Count=>v.Count;
        public void Ground(float x0,float z0,float x1,float z1,int avenueAxis=0)
        {
            for (float x=x0;x<x1;x+=4f)
            for (float z=z0;z<z1;z+=4f)
            {
                float right=Mathf.Min(x+4f,x1),top=Mathf.Min(z+4f,z1);
                if(NeonExactBuildingLayout.Enabled)
                {
                    Vector3 a=GroundPoint(x,z),b=GroundPoint(x,top),c=GroundPoint(right,top),d=GroundPoint(right,z);
                    foreach(var input in new[]{new[]{a,b,c},new[]{a,c,d}})foreach(var part in NeonExactBuildingLayout.ClipPrivateGround(input))
                    {
                        int start=v.Count;foreach(var p in part){v.Add(p);uv.Add(new Vector2(p.x,p.z)*.5f);}
                        for(int i=1;i+1<part.Length;i++){t.Add(start);t.Add(start+i);t.Add(start+i+1);}
                    }
                    continue;
                }
                int first=v.Count;
                Point(x,z);Point(x,top);Point(right,top);Point(right,z);
                t.Add(first);t.Add(first+1);t.Add(first+2);
                t.Add(first);t.Add(first+2);t.Add(first+3);
            }

            void Point(float x,float z)
            {Vector3 p=GroundPoint(x,z);v.Add(p);uv.Add(new Vector2(x,z)*.5f);}
            Vector3 GroundPoint(float x,float z)
            {
                float y=OpenWorldLandscape.GroundSurfaceHeight(x,z)+.055f;
                if(avenueAxis!=0)
                {
                    float setback=Mathf.Abs(avenueAxis==1?x:z);
                    y=Mathf.Lerp(.133f,y,Mathf.InverseLerp(10.75f,15f,setback));
                }
                return new Vector3(x,y,z);
            }
        }
        public void Box(Vector3 center,Vector3 size)
        {
            if(!NeonExactBuildingLayout.TrimPrivateDetail(ref center,ref size))return;
            Vector3 h=size*.5f;
            Vector3[] p={new Vector3(-h.x,-h.y,-h.z),new Vector3(h.x,-h.y,-h.z),new Vector3(h.x,-h.y,h.z),new Vector3(-h.x,-h.y,h.z),new Vector3(-h.x,h.y,-h.z),new Vector3(h.x,h.y,-h.z),new Vector3(h.x,h.y,h.z),new Vector3(-h.x,h.y,h.z)};
            int[,] f={{0,3,2,1},{4,5,6,7},{0,1,5,4},{1,2,6,5},{2,3,7,6},{3,0,4,7}};
            for(int j=0;j<6;j++)
            {
                Vector3 a=p[f[j,0]], b=p[f[j,1]], c=p[f[j,2]]; Vector3 n=Vector3.Cross(c-a,b-a).normalized;
                Vector3 u=Mathf.Abs(n.y)>.5f||Mathf.Abs(n.z)>.5f?Vector3.right:Vector3.forward;
                Vector3 w=Mathf.Abs(n.y)>.5f?Vector3.forward:Vector3.up;
                int start=v.Count;
                for(int k=0;k<4;k++){Vector3 q=center+p[f[j,k]];v.Add(q);uv.Add(new Vector2(Vector3.Dot(q,u)/2f,Vector3.Dot(q,w)/2f));}
                t.Add(start);t.Add(start+2);t.Add(start+1);t.Add(start);t.Add(start+3);t.Add(start+2);
            }
        }
        public Mesh Build(string name)
        {
            var mesh=new Mesh{name=name,indexFormat=v.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(t,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();return mesh;
        }
    }
}

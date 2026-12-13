using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// City Environment 4.0: interchangeable, dimensional building envelopes.
// Every coordinate below is in world space. NeonPilotBatch converts the final
// mesh into its parent's space. The existing city generator owns all collision.
public static partial class NeonCity40Architecture
{
    private enum Style { BrickArcade, BrickLoft, Townhouse, CurtainWall, ParkingGarage, IndustrialHall }
    private const string RowMarker = "City 4.0 northern architecture";
    private const string StreetMarker = "City 4.0 crossing architecture";

    // The original workshop frontages and selected lots in the adjoining districts.
    public static bool IsPilot(NeonCityBuildings.BuildingSite site) =>
        site.kind != NeonCityBuildings.BuildingKind.FuelStation &&
        (IsLegacyPilot(site) || IsVillaNeighbourhood(site) || IsDowntownExpansion(site));

    internal static bool IsLegacyPilot(NeonCityBuildings.BuildingSite site) =>
        site.districtFrontage || FacesCentralAvenue(site) || (NeonCityBuildings.StyleCenter(site).x >= 0f && NeonCityBuildings.StyleCenter(site).x <= 350f &&
                                  NeonCityBuildings.StyleCenter(site).y >= 0f && NeonCityBuildings.StyleCenter(site).y <= 350f);

    internal static bool IsVillaNeighbourhood(NeonCityBuildings.BuildingSite site) =>
        NeonNeighbourhoodDetail.Enabled && Mathf.Abs(NeonCityBuildings.StyleCenter(site).x) <= 500f && Mathf.Abs(NeonCityBuildings.StyleCenter(site).y) <= 500f;

    // Regional plots use the same window apertures, lintels, doors and material
    // library as the centre. Their original plot owns the physical envelope.
    internal static void BuildRegionalReference(Transform parent, NeonCityBuildings.BuildingSite site, float ground, int seed)
    {
        Style style = (Mathf.Abs(seed) % 4) switch {
            0 => Style.BrickLoft, 1 => Style.BrickArcade, _ => Style.Townhouse };
        Build(parent, site, style, seed, ground, null, true);
    }

    internal static bool FacesCentralAvenue(NeonCityBuildings.BuildingSite site)
    {
        Vector2 origin=NeonCityBuildings.StyleCenter(site),front=NeonCityBuildings.StyleFront(site);
        float along = Mathf.Abs(front.x) > .5f ? origin.y : origin.x;
        float across = Mathf.Abs(front.x) > .5f ? origin.x : origin.y;
        float side = Mathf.Abs(front.x) > .5f ? front.x : front.y;
        return Mathf.Abs(across) <= 46f && across * side < 0f && Mathf.Abs(along) >= 260f && Mathf.Abs(along) <= 750f;
    }

    // Reuse existing PBR envelopes in a caller-owned local frame. This entry
    // creates no old street, showcase court or neighbourhood road.
    public static void BuildMapSite(Transform parent,NeonCityBuildings.BuildingSite site,float ground,int seed)
    {
        if(parent==null)throw new System.ArgumentNullException(nameof(parent));
        if(!NeonCity40.ArchitectureReady)throw new System.InvalidOperationException("Existing City40/50 architecture materials are incomplete");
        Style style;
        switch(site.kind)
        {
            case NeonCityBuildings.BuildingKind.Tower:
            case NeonCityBuildings.BuildingKind.Office:style=Style.CurtainWall;break;
            case NeonCityBuildings.BuildingKind.ParkingGarage:style=Style.ParkingGarage;break;
            case NeonCityBuildings.BuildingKind.Apartments:
                style=(unchecked((uint)seed)%3)==0?Style.BrickLoft:(unchecked((uint)seed)%3)==1?Style.BrickArcade:Style.Townhouse;break;
            case NeonCityBuildings.BuildingKind.Workshop:
            case NeonCityBuildings.BuildingKind.Warehouse:style=Style.IndustrialHall;break;
            default:style=(seed&1)==0?Style.BrickArcade:Style.Townhouse;break;
        }
        Build(parent,site,style,seed,ground,null,true,true);
    }
    public static void BuildSite(Transform parent, NeonCityBuildings.BuildingSite site)
    {
        if (!NeonCity40.Enabled || !NeonCity40.ArchitectureReady || parent == null || !IsPilot(site)) return;
        Vector2 styleOrigin=NeonCityBuildings.StyleCenter(site);
        int seed = Mathf.RoundToInt(styleOrigin.x)*17 + Mathf.RoundToInt(styleOrigin.y)*31;
        Style style;
        switch (site.kind)
        {
            case NeonCityBuildings.BuildingKind.Tower:
            case NeonCityBuildings.BuildingKind.Office:
            case NeonCityBuildings.BuildingKind.ParkingGarage: style=Style.CurtainWall; break;
            case NeonCityBuildings.BuildingKind.Apartments: style=Style.Townhouse; break;
            case NeonCityBuildings.BuildingKind.Workshop:
            case NeonCityBuildings.BuildingKind.Warehouse: style=Style.BrickLoft; break;
            default: style=(seed&1)==0?Style.BrickArcade:Style.Townhouse; break;
        }
        string shop = null;
        if (site.districtFrontage || FacesCentralAvenue(site))
        {
            switch (site.kind)
            {
                case NeonCityBuildings.BuildingKind.Shop: shop = (seed & 1) == 0 ? "MARKTHALLE" : "KIOSK"; break;
                case NeonCityBuildings.BuildingKind.Commercial: shop = (seed & 1) == 0 ? "BUCH & CAFE" : "STADTPASSAGE"; break;
                case NeonCityBuildings.BuildingKind.Workshop: shop = "WERK & RAD"; break;
            }
        }
        if (IsDowntownExpansion(site))
        {
            style = DowntownStyle(site, seed);
            shop = DowntownBusinessName(site, seed);
        }
        Build(parent,site,style,seed,OpenWorldLandscape.GroundHeight(site.center.x,site.center.y)-.08f,shop);
        if(IsVillaNeighbourhood(site) && !IsLegacyPilot(site))
            NeonNeighbourhoodLots.Build(parent,site);
    }

    public static void UpgradeNorthernRow(Transform existingRow)
    {
        if (!NeonCity40.Enabled || !NeonCity40.ArchitectureReady || existingRow == null || existingRow.Find(RowMarker) != null) return;
        // Preserve the authored court/paving and every existing collider.
        // Only the three old combined facade/body batches are replaced.
        foreach (var renderer in existingRow.GetComponentsInChildren<MeshRenderer>(true))
            if (renderer.name.StartsWith("Phase43 frontage batch ",System.StringComparison.Ordinal))
                renderer.enabled=false;
        Transform holder=Child(existingRow,RowMarker);
        float[] centers={30.4f,45.4f,60.7f},widths={14.4f,15.6f,15f},heights={9f,12f,9f};
        Style[] styles={Style.BrickArcade,Style.Townhouse,Style.BrickLoft};
        string[] shops={"LINDEN CAFE","ATELIER 45","KIOSK"};
        for(int i=0;i<centers.Length;i++)
        {
            var site=new NeonCityBuildings.BuildingSite {
                center=new Vector2(centers[i],125f),width=widths[i],depth=11.8f,height=heights[i],
                front=Vector2.down,kind=NeonCityBuildings.BuildingKind.Commercial };
            Build(holder,site,styles[i],101+i,0f,shops[i]);
        }
    }

    public static void UpgradeWorkshopStreet(Transform existingStreetRoot)
    {
        if (!NeonCity40.Enabled || !NeonCity40.ArchitectureReady || existingStreetRoot == null || existingStreetRoot.Find(StreetMarker)!=null) return;
        Transform holder=Child(existingStreetRoot,StreetMarker);
        // The first two original workshop houses are outside this pilot.
        Transform baked=existingStreetRoot.Find("Baked modular buildings");
        Transform lastHouse=baked==null?null:baked.Find("Modular house 3");
        if(lastHouse!=null)
        {
            HideVisuals(lastHouse);
            Build(holder,new NeonCityBuildings.BuildingSite {
                center=new Vector2(17.1f,61f),width=11.8f,depth=15f,height=9f,
                front=Vector2.left,kind=NeonCityBuildings.BuildingKind.Shop },Style.BrickLoft,114,0f,"DISTRICT STORES");
        }
        foreach(int side in new[]{-1,1})
        {
            Transform source=existingStreetRoot.Find(side<0?"Northern west frontage":"Northern east frontage");
            if(source==null) continue;
            HideVisuals(source);
            Build(holder,new NeonCityBuildings.BuildingSite {
                center=new Vector2(side*17.1f,130f),width=11.8f,depth=15f,height=12f,
                front=side<0?Vector2.right:Vector2.left,kind=NeonCityBuildings.BuildingKind.Apartments },
                side<0?Style.Townhouse:Style.BrickArcade,side<0?119:124,0f,side<0?"LINDEN HAUS":"CORNER & CO");
        }
    }

    private static void HideVisuals(Transform source)
    {
        foreach(var renderer in source.GetComponentsInChildren<Renderer>(true)) renderer.enabled=false;
    }
    private static Transform Child(Transform parent,string name)
    {
        var child=new GameObject(name);child.transform.SetParent(parent,false);return child.transform;
    }
    private static void Build(Transform parent,NeonCityBuildings.BuildingSite site,Style style,int seed,float ground,string shop,bool regional=false,bool nativeMap=false)
    {
        string name=$"City 4.0 {style} {site.center.x:F1},{site.center.y:F1}";
        if(parent.Find(name)!=null) return;
        Transform root=Child(parent,name);
        root.SetPositionAndRotation(new Vector3(site.center.x,ground,site.center.y),Quaternion.identity);
        bool downtown = !regional && IsDowntownExpansion(site);
        var permanent=new Batches(root,"Envelope",downtown ? site : (NeonCityBuildings.BuildingSite?)null,nativeMap?(int?)seed:null);
        Transform detailRoot=Child(root,"Small facade details LOD");
        var details=new Batches(detailRoot,"Detail",downtown ? site : (NeonCityBuildings.BuildingSite?)null,nativeMap?(int?)seed:null);
        if(style==Style.ParkingGarage) DowntownParkingGarage(site,ground,permanent,details);
        else if(style==Style.IndustrialHall) NativeIndustrialHall(site,ground,seed,permanent,details);
        else if(style==Style.CurtainWall) CurtainBuilding(site,ground,seed,permanent,details,nativeMap);
        else MasonryBuilding(site,ground,style,seed,shop,permanent,details);
        if (site.districtFrontage && site.height >= 10f && style != Style.CurtainWall)
        {
            Vector2 rear = -site.front;
            float halfDepth = Mathf.Abs(rear.x) > .5f ? site.width * .5f : site.depth * .5f;
            Vector2 offset = site.center + rear * (halfDepth + .61f);
            NeonCityStreetAssets.Place("FireEscape", root, new Vector3(offset.x, ground + 1.2f, offset.y),
                Quaternion.LookRotation(new Vector3(rear.x, 0f, rear.y)), .091f);
        }
        if(NeonCity50.Enabled && style!=Style.ParkingGarage && style!=Style.IndustrialHall) City50Complete(site,ground,style,seed,permanent,details);
        if(downtown) DowntownFacadeDetails(site,ground,style,seed,permanent,details);
        var envelope = permanent.Finish();
        var detailRenderers=details.Finish();
        if (regional || downtown || IsVillaNeighbourhood(site) || FacesCentralAvenue(site) && !site.districtFrontage)
        {
            AddAvenueLod(root, site, style, seed, ground, envelope, detailRenderers, regional || downtown || IsVillaNeighbourhood(site), downtown,nativeMap);
            return;
        }
        if(detailRenderers.Count>0)
        {
            // The envelope, recessed panes and main silhouette never disappear.
            // Only fine mullions, handles, balcony rails and lettering are culled.
            var lod=detailRoot.gameObject.AddComponent<LODGroup>();
            float cutoff = site.districtFrontage ? .10f : site.height > 40f ? .07f : .045f;
            lod.SetLODs(new[]{new LOD(cutoff,detailRenderers.ToArray())});
            lod.fadeMode=LODFadeMode.None;lod.RecalculateBounds();
            if (site.districtFrontage)
            {
                // A long row of windows should cull by its height, not by the
                // total width of the facade. The envelope still casts shadows.
                lod.size = Mathf.Min(lod.size, site.height);
                foreach (var renderer in detailRenderers)
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }
    }

    private static void AddAvenueLod(Transform root, NeonCityBuildings.BuildingSite site, Style style,
        int seed, float ground, List<Renderer> envelope, List<Renderer> details, bool neighbourhood=false, bool downtown=false,bool nativeMap=false)
    {
        var far = new List<Renderer>(3);
        bool tower = style == Style.CurtainWall;
        string wall = style switch
        {
            Style.CurtainWall => "MetalDark",
            Style.ParkingGarage => "StoneCool",
            Style.IndustrialHall => "MetalDark",
            Style.BrickLoft => "BrickPale",
            Style.BrickArcade => "BrickRed",
            _ => (seed & 1) == 0 ? "PlasterCream" : "PlasterSage"
        };
        if(downtown)wall=DowntownMaterialKey(site,wall);
        if(nativeMap)wall=NativeMapMaterialKey(wall,seed);
        float mainHeight = tower ? nativeMap ? site.height-(NeonCity50.Enabled?(site.height>50?7.2f:3.4f):(site.height>50?5.4f:3.4f)) : site.height*.85f : site.height;
        var solid = new NeonPilotBatch(root, "Distant avenue envelope", NeonCity40.Material(wall));
        solid.Box(new Vector3(site.center.x, ground + mainHeight * .5f, site.center.y),
            new Vector3(site.width, mainHeight, site.depth));
        var cap = new NeonPilotBatch(root, "Distant avenue roof", NeonCity40.Material("Roof"));
        cap.Box(new Vector3(site.center.x, ground + mainHeight + .15f, site.center.y),
            new Vector3(site.width + .24f, .28f, site.depth + .24f));
        Material plainGlass = Resources.Load<Material>("NeonCity40/GlassSlate");
        var glazing = new NeonPilotBatch(root, "Distant avenue glazing", nativeMap?NativeCompactWindowMaterial():tower && !downtown ? plainGlass : NeonFacadeWindows.Get(plainGlass));
        var gridParameters=new List<Vector4>();var gridMetrics=new List<Vector4>();
        AddRows(site, ground, mainHeight);
        if (tower)
        {
            var crown = site;
            var crownRatio=nativeMap?NativeCrownRatio(seed):new Vector2(.72f,.76f);
            crown.width *= crownRatio.x;
            crown.depth *= crownRatio.y;
            float crownHeight = site.height - mainHeight;
            solid.Box(new Vector3(site.center.x, ground + mainHeight + crownHeight * .5f, site.center.y),
                new Vector3(crown.width, crownHeight, crown.depth));
            AddRows(crown, ground + mainHeight, crownHeight);
        }
        var farGlass = glazing.Finish(false);
        if(farGlass!=null&&nativeMap)
        {
            var mesh=farGlass.GetComponent<MeshFilter>().sharedMesh;
            mesh.SetUVs(1,gridParameters);mesh.SetUVs(2,gridMetrics);
        }
        if (farGlass != null && !nativeMap && (!tower || downtown))
        {
            Mesh mesh = farGlass.GetComponent<MeshFilter>().sharedMesh;
            NeonFacadeWindows.ApplyCoordinates(mesh, new List<Vector3>(mesh.vertices), root.position);
        }
        foreach (var renderer in new[] { solid.Finish(), cap.Finish(false), farGlass })
            if (renderer != null) far.Add(renderer);
        if (far.Count == 0) return;
        foreach (var renderer in details)
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        var lod = root.gameObject.AddComponent<LODGroup>();
        if(neighbourhood)
        {
            var close=new List<Renderer>(envelope);close.AddRange(details);
            lod.SetLODs(new[] { new LOD(.20f, close.ToArray()), new LOD(.085f, envelope.ToArray()), new LOD(0f, far.ToArray()) });
        }
        else
        {
            envelope.AddRange(details);
            lod.SetLODs(new[] { new LOD(.60f, envelope.ToArray()), new LOD(0f, far.ToArray()) });
        }
        lod.RecalculateBounds();
        lod.size = Mathf.Min(18f, lod.size);
        lod.localReferencePoint = new Vector3(site.front.x * site.width * .34f, Mathf.Min(site.height * .32f, 7f),
            site.front.y * site.depth * .34f);

        void AddRows(NeonCityBuildings.BuildingSite section, float y, float height)
        {
            if(nativeMap){NativeCompactRows(section,y,height,tower,style,glazing,gridParameters,gridMetrics);return;}
            int floors = Mathf.Clamp(Mathf.RoundToInt(height / (tower ? 4.4f : 3.6f)), 1, 16);
            float step = height / floors;
            foreach (Vector2 normal in Cardinal)
            {
                var face = new Facade(section, normal, y);
                int columns = Mathf.Clamp(Mathf.RoundToInt(face.span / (tower ? 2.1f : 3.65f)), 3, 25);
                float bay = face.span / columns;
                for (int floor = 0; floor < floors; floor++)
                for (int column = 0; column < columns; column++)
                    Rect(glazing, face, -face.span * .5f + (column + .5f) * bay,
                        (floor + .53f) * step, bay * (tower ? .86f : .57f), step * (tower ? .75f : .57f), .032f);
            }
        }
    }

    private static void MasonryBuilding(NeonCityBuildings.BuildingSite s,float ground,Style style,int seed,
        string shop,Batches permanent,Batches details)
    {
        string wall=style==Style.BrickArcade?"BrickRed":style==Style.BrickLoft?"BrickPale":
                    (seed&1)==0?"PlasterCream":"PlasterSage";
        if (s.districtFrontage && (style == Style.BrickArcade || style == Style.BrickLoft))
            wall = "Bricks029";
        string stone=style==Style.BrickLoft?"StoneCool":"StoneWarm";
        float groundFloor=Mathf.Min(3.65f,s.height*.38f);
        int upperFloors=Mathf.Max(1,Mathf.RoundToInt((s.height-groundFloor)/3.15f));
        float floorStep=(s.height-groundFloor)/upperFloors;
        foreach(Vector2 normal in Cardinal)
        {
            var face=new Facade(s,normal,ground);
            bool front=Vector2.Dot(s.front,normal)>.5f;
            bool corner=s.width<20f && normal==Vector2.down;
            float module=permanent.IsDowntown?(style==Style.BrickLoft?4.4f:4f):(style==Style.BrickLoft?3.8f:3.45f);
            int columns=Mathf.Clamp(Mathf.RoundToInt(face.span/module),2,permanent.IsDowntown?14:18);
            float bay=face.span/columns;
            bool shopFace=front||corner;
            if(style==Style.BrickArcade && shopFace)
                ArcadeFloor(face,columns,groundFloor,wall,stone,seed,permanent,details);
            else
                Storey(face,columns,0f,groundFloor,shopFace? .79f:.55f,shopFace? .20f:.64f,
                       shopFace? .52f:.65f,shopFace,
                       NeonCity50.Enabled && style == Style.Townhouse ? stone : wall,
                       stone,seed,0,permanent,details);
            for(int floor=0;floor<upperFloors;floor++)
            {
                float bottom=groundFloor+floor*floorStep;
                Storey(face,columns,bottom,floorStep,
                        NeonCity50.Enabled?City50OpeningRatio(style,floor,upperFloors):(style==Style.BrickLoft? .71f:.55f),
                        NeonCity50.Enabled?(floor==0? .46f:floor==upperFloors-1? .68f:.58f):.58f,.48f,
                        false,wall,stone,seed,floor+1,permanent,details);
                if(style==Style.Townhouse)
                {
                    FaceBox(permanent[stone],face,0f,bottom+.035f,face.span,.12f,.22f,.045f);
                    if(front && floor<4)
                        for(int col=0;col<columns;col++)
                            if((col+seed)%3==1)
                                Balcony(face,-face.span*.5f+(col+.5f)*bay,bottom+.48f,
                                        Mathf.Min(2.15f,bay*.74f),permanent,details,stone);
                }
            }
            // Deep corners and a restrained rhythm of brick/stone piers give
            // a solid structural reading between the actual window openings.
            for(int col=0;col<=columns;col++)
            {
                float x=-face.span*.5f+col*bay;
                if(col==0 || col==columns || (style==Style.BrickLoft && col%3==0))
                    FaceBox(permanent[style==Style.Townhouse?stone:wall],face,x,s.height*.5f,
                            col==0||col==columns? .25f:.22f,s.height,NeonCity50.Enabled? .38f:.20f,NeonCity50.Enabled? .07f:.035f);
            }
            if(NeonCity50.Enabled) City50MasonryPlinth(face,columns,shopFace,style,stone,permanent,details);
            else FaceBox(permanent[stone],face,0f,.22f,face.span,.44f,.28f,-.02f);
            FaceBox(permanent[stone],face,0f,groundFloor+.02f,face.span,.20f,.32f,.02f);
            FaceBox(permanent[stone],face,0f,s.height-.12f,face.span+.25f,.20f,.36f,.04f);
            FaceBox(permanent["Roof"],face,0f,s.height+.03f,face.span+.36f,.10f,.44f,.04f);
            if(style!=Style.BrickLoft)
                FaceBox(permanent[stone],face,0f,s.height-.38f,face.span+.12f,.13f,.23f,.015f);
            if(front)
            {
                if(NeonCity50.Enabled) City50ShopFront(face,style,seed,shop,columns,groundFloor,permanent,details);
                else
                {
                    float signWidth=Mathf.Min(face.span*.74f,shop==null?5.5f:7.5f);
                    FaceBox(permanent["SignDark"],face,0f,groundFloor+.27f,signWidth,.46f,.10f,.14f);
                    if(shop!=null) Sign(details,face,shop,0f,groundFloor+.26f,signWidth-.3f,.28f,.202f);
                    // One short canopy shades the entrance, without columns or
                    // objects on the existing footpath or carriageway.
                    float canopyWidth=Mathf.Min(4.2f,bay*1.1f);
                    FaceBox(permanent["MetalDark"],face,0f,groundFloor-.48f,canopyWidth,.12f,.95f,.43f);
                    FaceBox(details["Bronze"],face,0f,groundFloor-.57f,canopyWidth,.09f,.08f,.91f);
                }
            }
            // Rainwater fittings are intentionally small, behind the corner line.
            FaceBox(details["MetalDark"],face,face.span*.5f-.34f,s.height*.48f,.075f,s.height*.94f,.08f,.12f);
            for(float y=.6f;y<s.height-.5f;y+=2.8f)
                FaceBox(details["MetalDark"],face,face.span*.5f-.34f,y,.15f,.045f,.15f,.10f);
        }
        Roof(s,ground,permanent,stone,style==Style.BrickLoft);
        // Floor plates sit inside the envelope; they close the sill recesses
        // without placing a full opaque cube behind every facade aperture.
        permanent["Roof"].Box(new Vector3(s.center.x,ground+groundFloor-.08f,s.center.y),new Vector3(s.width-.65f,.15f,s.depth-.65f));
        for(int f=1;f<upperFloors;f++)
            permanent["Roof"].Box(new Vector3(s.center.x,ground+groundFloor+f*floorStep-.08f,s.center.y),new Vector3(s.width-.65f,.15f,s.depth-.65f));
    }

    private static void Storey(Facade face,int columns,float bottom,float height,float openingRatio,
        float sill,float lintel,bool shop,string wall,string stone,int seed,int floor,Batches permanent,Batches details)
    {
        float bay=face.span/columns,w=bay*openingRatio;
        float lower=bottom+sill,upper=bottom+height-lintel;
        FaceBox(permanent[wall],face,0f,bottom+sill*.5f,face.span,sill,.34f,-.17f);
        FaceBox(permanent[wall],face,0f,bottom+height-lintel*.5f,face.span,lintel,.34f,-.17f);
        for(int col=0;col<=columns;col++)
        {
            float pier=bay-w;
            float along=-face.span*.5f+col*bay;
            if(col==0) { along+=pier*.25f;pier*=.5f; }
            else if(col==columns) {along-=pier*.25f;pier*=.5f;}
            FaceBox(permanent[wall],face,along,(lower+upper)*.5f,pier,upper-lower,.34f,-.17f);
        }
        for(int col=0;col<columns;col++)
        {
            float along=-face.span*.5f+(col+.5f)*bay;
            bool entrance=shop && col==columns/2;
            float paneBottom=entrance?bottom+.10f:lower;
            // Below an entrance, the sill's wall remains a 10 cm threshold.
            // The visual door sits against it; no navigable opening is implied.
            Window(face,along,(paneBottom+upper)*.5f,w,upper-paneBottom,
                   shop?"ShopGlass":Pane(seed,floor,col),stone,permanent,details,shop,entrance);
            if(NeonCity50.Enabled && !shop) City50WindowHead(face,along,(paneBottom+upper)*.5f,w,upper-paneBottom,wall,stone,floor,permanent,details);
            if(shop)
            {
                // Dark interior back plane and shelves reveal real depth under
                // changing sun angles, without transparent multi-layer windows.
                Rect(permanent["Roof"],face,along,(lower+upper)*.5f,w*.95f,upper-lower-.06f,-.85f);
                if(!entrance)
                {
                    FaceBox(permanent["Wood"],face,along,lower+.48f,w*.86f,.075f,.34f,-.58f);
                    FaceBox(details["StoneWarm"],face,along-w*.22f,lower+.66f,.20f,.30f,.18f,-.61f);
                }
            }
            else if(!NeonCity50.Enabled && (col+floor+seed)%7==0)
                Rect(details["GlassWarm"],face,along,upper-.22f,w-.12f,.30f,-.245f);
        }
    }

    private static void ArcadeFloor(Facade face,int columns,float height,string wall,string stone,int seed,
        Batches permanent,Batches details)
    {
        float bay=face.span/columns,w=bay*.76f,r=w*.5f;
        float spring=Mathf.Max(1.4f,height-.30f-r);
        float arcadeInset=NeonCity50.Enabled?-.62f:-.43f;
        for(int col=0;col<=columns;col++)
        {
            float pier=bay-w,x=-face.span*.5f+col*bay;
            if(col==0){x+=pier*.25f;pier*=.5f;}else if(col==columns){x-=pier*.25f;pier*=.5f;}
            FaceBox(permanent[wall],face,x,height*.5f,pier,height,.46f,-.23f);
            FaceBox(permanent[stone],face,x,.18f,pier+.09f,.36f,.50f,-.20f);
            FaceBox(permanent[stone],face,x,spring-.08f,pier+.12f,.15f,.49f,-.18f);
        }
        for(int col=0;col<columns;col++)
        {
            float center=-face.span*.5f+(col+.5f)*bay;
            const int segments=12;
            for(int segment=0;segment<segments;segment++)
            {
                float a=segment*Mathf.PI/segments,b=(segment+1)*Mathf.PI/segments;
                float ax=center+Mathf.Cos(a)*r,bx=center+Mathf.Cos(b)*r;
                float ay=spring+Mathf.Sin(a)*r,by=spring+Mathf.Sin(b)*r;
                FaceSurface(permanent[wall],face.P(ax,ay,0),face.P(bx,by,0),
                            face.P(bx,height,0),face.P(ax,height,0),face.normal);
                // Segmental dressed-stone arch with a genuinely deep soffit.
                float gap=.012f;
                Vector3 a0=face.P(center+Mathf.Cos(a+gap)*r,spring+Mathf.Sin(a+gap)*r,.025f);
                Vector3 b0=face.P(center+Mathf.Cos(b-gap)*r,spring+Mathf.Sin(b-gap)*r,.025f);
                Vector3 a1=face.P(center+Mathf.Cos(a+gap)*(r+.15f),spring+Mathf.Sin(a+gap)*(r+.15f),.025f);
                Vector3 b1=face.P(center+Mathf.Cos(b-gap)*(r+.15f),spring+Mathf.Sin(b-gap)*(r+.15f),.025f);
                FaceSurface(permanent[stone],a0,b0,b1,a1,face.normal);
                Vector3 radial=-(face.right*Mathf.Cos((a+b)*.5f)+Vector3.up*Mathf.Sin((a+b)*.5f));
                FaceSurface(permanent[stone],face.P(ax,ay,.02f),face.P(bx,by,.02f),
                            face.P(bx,by,NeonCity50.Enabled?arcadeInset+.01f:-.42f),
                            face.P(ax,ay,NeonCity50.Enabled?arcadeInset+.01f:-.42f),radial);
            }
            Rect(permanent["ShopGlass"],face,center,(height+.12f)*.5f,w-.035f,height-.12f,arcadeInset);
            Rect(permanent["Roof"],face,center,height*.5f,w,height-.12f,-1.0f);
            FaceBox(permanent["MetalDark"],face,center,height*.5f,.065f,height-.15f,.06f,NeonCity50.Enabled?arcadeInset+.05f:-.38f);
            FaceBox(permanent["MetalDark"],face,center,2.12f,w,.07f,.06f,NeonCity50.Enabled?arcadeInset+.05f:-.38f);
            FaceBox(permanent[stone],face,center,.10f,w,.20f,.46f,-.20f);
            if(col==columns/2)
            {
                FaceBox(details["Bronze"],face,center+.24f,1.1f,.045f,.48f,.10f,NeonCity50.Enabled?arcadeInset+.13f:-.30f);
                FaceBox(details["Bronze"],face,center-.24f,1.1f,.045f,.48f,.10f,NeonCity50.Enabled?arcadeInset+.13f:-.30f);
            }
            else
            {
                FaceBox(permanent["Wood"],face,center,.68f,w*.88f,.10f,.30f,-.72f);
                FaceBox(details["StoneWarm"],face,center-.30f,.93f,.22f,.40f,.22f,-.71f);
            }
        }
    }

    private static void Window(Facade face,float x,float y,float width,float height,string glass,string stone,
        Batches permanent,Batches details,bool shop,bool entrance)
    {
        float hw=width*.5f,hh=height*.5f;
        float inset=NeonCity50.Enabled?City50WindowInset(face,x,y,shop,entrance):-.28f;
        // Four reveal surfaces connect wall face to the recessed pane. This is
        // an actual opening, not a glass rectangle painted on an opaque cube.
        FaceSurface(permanent[stone],face.P(x-hw,y-hh,0),face.P(x-hw,y+hh,0),
                    face.P(x-hw,y+hh,inset),face.P(x-hw,y-hh,inset),face.right);
        FaceSurface(permanent[stone],face.P(x+hw,y-hh,inset),face.P(x+hw,y+hh,inset),
                    face.P(x+hw,y+hh,0),face.P(x+hw,y-hh,0),-face.right);
        FaceSurface(permanent[stone],face.P(x-hw,y-hh,0),face.P(x+hw,y-hh,0),
                    face.P(x+hw,y-hh,inset),face.P(x-hw,y-hh,inset),Vector3.up);
        FaceSurface(permanent[stone],face.P(x-hw,y+hh,inset),face.P(x+hw,y+hh,inset),
                    face.P(x+hw,y+hh,0),face.P(x-hw,y+hh,0),Vector3.down);
        Rect(permanent[glass],face,x,y,width-.035f,height-.035f,inset+.005f);
        float frame=shop? .055f:.07f;
        Rect(permanent["MetalDark"],face,x-hw+frame*.5f,y,frame,height,inset+.02f);
        Rect(permanent["MetalDark"],face,x+hw-frame*.5f,y,frame,height,inset+.02f);
        Rect(permanent["MetalDark"],face,x,y-hh+frame*.5f,width,frame,inset+.02f);
        Rect(permanent["MetalDark"],face,x,y+hh-frame*.5f,width,frame,inset+.02f);
        if(!shop)
        {
            FaceBox(permanent[stone],face,x,y-hh-.065f,width+.18f,.12f,.42f,-.055f);
            Rect(details["MetalDark"],face,x,y,.045f,height-.06f,inset+.028f);
            if(width>1.6f) Rect(details["MetalDark"],face,x,y+.24f,width-.06f,.04f,inset+.028f);
        }
        else
        {
            FaceBox(permanent["MetalDark"],face,x,y,.06f,height,.065f,inset+.035f);
            FaceBox(permanent["MetalDark"],face,x,y+height*.22f,width,.06f,.065f,inset+.035f);
            if(entrance)
            {
                FaceBox(details["Bronze"],face,x+.20f,y-.15f,.04f,.40f,.08f,inset+.10f);
                FaceBox(details["Bronze"],face,x-.20f,y-.15f,.04f,.40f,.08f,inset+.10f);
            }
        }
    }

    private static void Balcony(Facade face,float x,float y,float width,Batches permanent,Batches details,string stone)
    {
        FaceBox(permanent[stone],face,x,y,width+.18f,.13f,.84f,.32f);
        FaceBox(permanent["MetalDark"],face,x,y+1.02f,width,.055f,.055f,.73f);
        FaceBox(permanent["MetalDark"],face,x,y+.12f,width,.045f,.045f,.73f);
        foreach(int side in new[]{-1,1})
        {
            FaceBox(permanent["MetalDark"],face,x+side*width*.5f,y+.56f,.055f,.95f,.055f,.73f);
            FaceBox(permanent["MetalDark"],face,x+side*width*.5f,y+1.02f,.055f,.055f,.75f,.36f);
        }
        int rails=Mathf.CeilToInt(width/.21f);
        for(int i=1;i<rails;i++)
            FaceBox(details["MetalDark"],face,x-width*.5f+i*width/rails,y+.56f,.025f,.86f,.03f,.73f);
    }

    private static void CurtainBuilding(NeonCityBuildings.BuildingSite s,float ground,int seed,Batches permanent,Batches details,bool nativeMap=false)
    {
        float podium=NeonCity50.Enabled?Mathf.Min(6.4f,s.height*.27f):Mathf.Min(5.0f,s.height*.23f);
        float crown=NeonCity50.Enabled?(s.height>50f?7.2f:3.4f):(s.height>50f?5.4f:3.4f);
        float mainTop=s.height-crown;
        int floors=Mathf.Max(2,Mathf.RoundToInt((mainTop-podium)/(permanent.IsDowntown?4.1f:3.65f)));
        float step=(mainTop-podium)/floors;
        foreach(Vector2 normal in Cardinal)
        {
            var face=new Facade(s,normal,ground);
            int bays=Mathf.Clamp(Mathf.RoundToInt(face.span/(permanent.IsDowntown?2.15f:1.65f)),6,permanent.IsDowntown?28:38);
            float bay=face.span/bays;
            float spandrel=NeonCity50.Enabled? .46f:.68f;
            // A continuous, closely spaced curtain wall replaces the old sparse
            // little windows. Broad glazing, shadowed slab edges and narrow
            // bronze fins have different depth and specular response.
            for(int floor=0;floor<floors;floor++)
            {
                float y0=podium+floor*step;
                if(NeonCity50.Enabled) FaceBox(permanent["MetalDark"],face,0f,y0+spandrel*.5f,face.span,spandrel,.22f,-.11f);
                else FaceBox(permanent["MetalDark"],face,0f,y0+.34f,face.span,.68f,.22f,-.11f);
                for(int col=0;col<bays;col++)
                {
                    float x=-face.span*.5f+(col+.5f)*bay;
                    string pane=((col/3+seed)%7==0)?"GlassSlate":"GlassBlue";
                    if((floor*11+col*7+seed)%59==0)pane="GlassWarm";
                    if(NeonCity50.Enabled) pane="GlassBlue";
                    if(NeonCity50.Enabled)
                        Rect(permanent[pane],face,x,y0+spandrel+(step-spandrel)*.5f,bay-.075f,step-spandrel-.06f,City50CurtainInset(col,bays));
                    else Rect(permanent[pane],face,x,y0+.68f+(step-.68f)*.5f,bay-.075f,step-.74f,-.16f);
                    if(!NeonCity50.Enabled && (col+floor)%8==0)
                        Rect(details["GlassSlate"],face,x,y0+step-.28f,bay-.11f,.42f,-.145f);
                }
                FaceBox(permanent["MetalDark"],face,0f,y0+step-.035f,face.span,.07f,.16f,-.065f);
            }
            for(int col=0;col<=bays;col++)
            {
                float x=-face.span*.5f+col*bay;
                FaceBox(permanent[col%4==0?"Bronze":"MetalDark"],face,x,(podium+mainTop)*.5f,
                        col%4==0? .11f:.065f,mainTop-podium,.25f,
                        NeonCity50.Enabled?City50MullionInset(col,bays):(col%4==0? .025f:-.065f));
            }
            if(NeonCity50.Enabled) City50CurtainStructure(face,bays,podium,mainTop,permanent,details);
            // Solid stone podium piers and tall recessed lobby panes anchor
            // the glazed upper floors to the street at a human scale.
            int lobbyBays=Mathf.Clamp(Mathf.RoundToInt(face.span/3.3f),3,19);
            float lobbyStep=face.span/lobbyBays;
            for(int col=0;col<=lobbyBays;col++)
                FaceBox(permanent["StoneCool"],face,-face.span*.5f+col*lobbyStep,podium*.5f,.32f,podium,.42f,-.16f);
            for(int col=0;col<lobbyBays;col++)
            {
                float x=-face.span*.5f+(col+.5f)*lobbyStep;
                Window(face,x,podium*.5f,lobbyStep-.37f,podium-.36f,"ShopGlass","StoneCool",permanent,details,true,col==lobbyBays/2);
                Rect(permanent["Roof"],face,x,podium*.5f,lobbyStep-.32f,podium-.2f,-1.25f);
            }
            FaceBox(permanent["StoneCool"],face,0f,.12f,face.span,.24f,.40f,-.13f);
            FaceBox(permanent["StoneCool"],face,0f,podium-.08f,face.span+.12f,.30f,.46f,-.05f);
            FaceBox(permanent["MetalDark"],face,0f,mainTop-.05f,face.span+.16f,.22f,.48f,-.02f);
            if(NeonCity50.Enabled && (Vector2.Dot(s.front,normal)>.5f || (s.height>50f && normal==Vector2.down)))
                City50TowerEntrance(face,s,podium,lobbyBays,permanent,details);
            if(!NeonCity50.Enabled && Vector2.Dot(s.front,normal)>.5f)
            {
                FaceBox(permanent["MetalDark"],face,0f,3.65f,7.2f,.18f,2f,.85f);
                FaceBox(permanent["Bronze"],face,0f,3.54f,7.2f,.08f,.10f,1.78f);
            }
        }
        // A visible terrace surrounds the smaller roof volume. The crown is
        // contained within the original site's overall building height.
        permanent["Roof"].Box(new Vector3(s.center.x,ground+mainTop-.06f,s.center.y),new Vector3(s.width,.16f,s.depth));
        var ratio=nativeMap?NativeCrownRatio(seed):new Vector2(.72f,.76f);
        var top=s;top.width*=ratio.x;top.depth*=ratio.y;top.height=crown;
        foreach(Vector2 normal in Cardinal)
        {
            var face=new Facade(top,normal,ground+mainTop);
            FaceBox(permanent["MetalDark"],face,0f,crown*.5f,face.span,crown,.18f,-.09f);
            int count=Mathf.Max(3,Mathf.RoundToInt(face.span/1.4f));float bay=face.span/count;
            for(int i=0;i<count;i++)
            {
                float x=-face.span*.5f+(i+.5f)*bay;
                Rect(permanent[NeonCity50.Enabled?"GlassBlue":"GlassSlate"],face,x,crown*.47f,bay-.12f,crown*.68f,.015f);
                FaceBox(permanent["Bronze"],face,x+bay*.5f,crown*.5f,.08f,crown,.18f,.05f);
            }
            FaceBox(permanent["MetalDark"],face,0f,crown-.08f,face.span+.18f,.16f,.32f,.02f);
        }
        permanent["Roof"].Box(new Vector3(s.center.x,ground+s.height-.04f,s.center.y),new Vector3(top.width,.12f,top.depth));
        permanent["Roof"].Box(new Vector3(s.center.x,ground+.04f,s.center.y),new Vector3(s.width-.5f,.15f,s.depth-.5f));
    }

    private static void Roof(NeonCityBuildings.BuildingSite s,float ground,Batches permanent,string stone,bool loft)
    {
        float y=ground+s.height;
        permanent["Roof"].Box(new Vector3(s.center.x,y-.08f,s.center.y),new Vector3(s.width,.16f,s.depth));
        foreach(Vector2 normal in Cardinal)
        {
            var face=new Facade(s,normal,ground);
            FaceBox(permanent[stone],face,0f,s.height+.16f,face.span,.32f,.22f,-.14f);
            FaceBox(permanent["Roof"],face,0f,s.height+.35f,face.span+.05f,.07f,.34f,-.13f);
        }
        // Modest mechanical plant is set back, avoiding roof-edge repetition.
        permanent["MetalDark"].Box(new Vector3(s.center.x+s.width*.17f,y+.38f,s.center.y+s.depth*.18f),
                                  new Vector3(Mathf.Min(2.4f,s.width*.16f),.66f,1.6f));
        if(loft)
        {
            permanent["BrickPale"].Box(new Vector3(s.center.x-s.width*.32f,y+.7f,s.center.y+s.depth*.25f),new Vector3(.6f,1.4f,.7f));
            permanent[stone].Box(new Vector3(s.center.x-s.width*.32f,y+1.43f,s.center.y+s.depth*.25f),new Vector3(.76f,.12f,.86f));
        }
    }

    private static string Pane(int seed,int floor,int column)
    {
        int n=Mathf.Abs(seed+floor*13+column*7)%19;
        if(NeonCity50.Enabled)return n<4?"GlassWarm":"GlassSlate";
        return n==0?"GlassWarm":n<5?"GlassBlue":"GlassSlate";
    }
    private static void Sign(Batches details,Facade face,string words,float x,float y,float width,float height,float depth)
    {
        if(details.IsDowntown && words=="NEON HOUSE")
        {
            var site=details.DowntownSite.Value;
            if(Vector3.Dot(face.normal,new Vector3(site.front.x,0,site.front.y))<.5f)return;
            words=DowntownTowerName(site);
            if(words==null)return;
        }
        var go=new GameObject("Street sign "+words);go.transform.SetParent(details.parent,false);
        go.transform.SetPositionAndRotation(face.P(x,y,depth),Quaternion.LookRotation(-face.normal,Vector3.up));
        var text=go.AddComponent<TextMesh>();text.text=words;text.fontSize=64;text.characterSize=.10f;
        text.anchor=TextAnchor.MiddleCenter;text.alignment=TextAlignment.Center;
        text.color=new Color(.84f,.80f,.67f,1f);
        text.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var renderer=text.GetComponent<MeshRenderer>();renderer.sharedMaterial=text.font.material;
        // Text is sized to its real mesh bounds, independent of font metrics.
        Bounds bounds=renderer.bounds;
        if(bounds.size.y>.0001f)
        {
            float along=Mathf.Abs(face.normal.x)>.5f?bounds.size.z:bounds.size.x;
            float factor=Mathf.Min(width/Mathf.Max(.001f,along),height/bounds.size.y);
            go.transform.localScale*=factor;
        }
        details.extra.Add(renderer);
    }

    private static readonly Vector2[] Cardinal={Vector2.down,Vector2.right,Vector2.up,Vector2.left};
    private struct Facade
    {
        public Vector3 origin,normal,right,styleOrigin;
        public float span;
        public Facade(NeonCityBuildings.BuildingSite site,Vector2 facing,float ground)
        {
            normal=new Vector3(facing.x,0,facing.y);right=Vector3.Cross(Vector3.up,normal);
            origin=new Vector3(site.center.x+facing.x*site.width*.5f,ground,site.center.y+facing.y*site.depth*.5f);
            Vector2 original=NeonCityBuildings.StyleCenter(site),size=NeonCityBuildings.StyleSize(site);
            styleOrigin=new Vector3(original.x+facing.x*size.x*.5f,ground,original.y+facing.y*size.y*.5f);
            span=Mathf.Abs(facing.x)>.5f?site.depth:site.width;
        }
        public Vector3 P(float x,float y,float outward)=>origin+right*x+Vector3.up*y+normal*outward;
    }
    private static void FaceBox(NeonPilotBatch batch,Facade face,float x,float y,float width,float height,float depth,float outward)
    {
        if(width<=0f||height<=0f||depth<=0f)return;
        batch.Box(face.P(x,y,outward),Mathf.Abs(face.normal.x)>.5f?new Vector3(depth,height,width):new Vector3(width,height,depth));
    }
    private static void Rect(NeonPilotBatch batch,Facade face,float x,float y,float width,float height,float outward)
    {
        float hw=width*.5f,hh=height*.5f;
        // Rect is used for panes and their thin frames; UV0..1 keeps the glass
        // reflection/curtain atlas aligned, rather than stretched in metres.
        batch.QuadUV01(face.P(x+hw,y-hh,outward),face.P(x+hw,y+hh,outward),
                       face.P(x-hw,y+hh,outward),face.P(x-hw,y-hh,outward));
    }
    private static void FaceSurface(NeonPilotBatch batch,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 normal)
    {
        if(Vector3.Dot(Vector3.Cross(b-a,c-a),normal)<0f){Vector3 swap=b;b=d;d=swap;}
        batch.Quad(a,b,c,d);
    }
    private sealed class Batches
    {
        public readonly Transform parent;
        public readonly List<Renderer> extra=new List<Renderer>();
        private readonly string label;
        private readonly int? mapSeed;
        private readonly NeonCityBuildings.BuildingSite? downtownSite;
        public bool IsDowntown=>downtownSite.HasValue;
        public NeonCityBuildings.BuildingSite? DowntownSite=>downtownSite;
        private readonly Dictionary<string,NeonPilotBatch> values=new Dictionary<string,NeonPilotBatch>();
        public Batches(Transform parent,string label,NeonCityBuildings.BuildingSite? downtownSite=null,int? mapSeed=null)
        {this.parent=parent;this.label=label;this.downtownSite=downtownSite;this.mapSeed=mapSeed;}
        public NeonPilotBatch this[string key]
        {
            get
            {
                if(downtownSite.HasValue)key=DowntownMaterialKey(downtownSite.Value,key);
                if(mapSeed.HasValue)key=NativeMapMaterialKey(key,mapSeed.Value);
                if(!values.TryGetValue(key,out var batch))
                {batch=new NeonPilotBatch(parent,"City40 "+label+" "+key,NeonCity40.Material(key));values.Add(key,batch);}
                return batch;
            }
        }
        public List<Renderer> Finish()
        {
            var renderers=new List<Renderer>(extra);
            foreach(var pair in values)
            {
                bool casts=!pair.Key.StartsWith("Glass",System.StringComparison.Ordinal)&&pair.Key!="ShopGlass";
                var renderer=pair.Value.Finish(casts);if(renderer!=null)renderers.Add(renderer);
            }
            return renderers;
        }
    }
}

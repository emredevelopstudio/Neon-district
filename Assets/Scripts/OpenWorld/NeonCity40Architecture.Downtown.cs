using UnityEngine;

// Extends the existing facade library to the existing outer city parcels.
// No parcel, building height, road, collision volume or legacy facade is moved.
public static partial class NeonCity40Architecture
{
    public enum DowntownDistrict { Downtown, Shopping, Residential, OldTown, Entertainment, Business }

    public static DowntownDistrict DowntownDistrictAt(Vector2 position)
    {
        if (position.y >= 250f)
            return position.x < 0f ? DowntownDistrict.Downtown : DowntownDistrict.Business;
        if (position.y < -250f)
            return position.x < 0f ? DowntownDistrict.Residential : DowntownDistrict.OldTown;
        return position.x < 0f ? DowntownDistrict.Shopping : DowntownDistrict.Entertainment;
    }

    public static bool IsDowntownExpansion(NeonCityBuildings.BuildingSite site) =>
        NeonDowntownPlan.Enabled &&
        site.kind != NeonCityBuildings.BuildingKind.FuelStation &&
        Mathf.Abs(site.center.x) < 1000f && Mathf.Abs(site.center.y) < 1000f &&
        !IsLegacyPilot(site) && !IsVillaNeighbourhood(site);

    private static Style DowntownStyle(NeonCityBuildings.BuildingSite site, int seed)
    {
        switch (site.kind)
        {
            case NeonCityBuildings.BuildingKind.Tower:
            case NeonCityBuildings.BuildingKind.Office:
                return Style.CurtainWall;
            case NeonCityBuildings.BuildingKind.ParkingGarage:
                return Style.ParkingGarage;
            case NeonCityBuildings.BuildingKind.Workshop:
            case NeonCityBuildings.BuildingKind.Warehouse:
                return Style.BrickLoft;
            case NeonCityBuildings.BuildingKind.Apartments:
                return Style.Townhouse;
        }
        switch (DowntownDistrictAt(site.center))
        {
            case DowntownDistrict.Shopping: return (seed & 3) == 0 ? Style.Townhouse : Style.BrickArcade;
            case DowntownDistrict.OldTown: return (seed & 1) == 0 ? Style.BrickArcade : Style.Townhouse;
            case DowntownDistrict.Entertainment: return (seed & 1) == 0 ? Style.BrickLoft : Style.BrickArcade;
            case DowntownDistrict.Residential: return Style.Townhouse;
            default: return (seed & 1) == 0 ? Style.Townhouse : Style.BrickLoft;
        }
    }

    // Shared scanned finishes are reused. Per-parcel clones would prevent
    // material batching and increase residency on the integrated GPU.
    private static string DowntownMaterialKey(NeonCityBuildings.BuildingSite site, string key)
    {
        int variant = Mathf.RoundToInt(site.center.x / 25f) ^ Mathf.RoundToInt(site.center.y / 25f);
        switch (DowntownDistrictAt(site.center))
        {
            case DowntownDistrict.Downtown:
                if (key == "BrickRed") return "BrickPale";
                if (key == "StoneWarm") return "StoneCool";
                if (key == "PlasterSage") return "PlasterCream";
                break;
            case DowntownDistrict.Business:
                if (key == "StoneWarm") return "StoneCool";
                if (key == "Bronze") return "MetalDark";
                if (key == "GlassBlue" && (variant & 1) == 0) return "GlassSlate";
                break;
            case DowntownDistrict.Shopping:
                if (key == "PlasterSage") return "PlasterCream";
                if (key == "StoneCool") return "StoneWarm";
                break;
            case DowntownDistrict.Residential:
                if (key == "BrickRed") return "BrickPale";
                if (key == "PlasterCream" && (variant & 1) == 0) return "PlasterSage";
                break;
            case DowntownDistrict.OldTown:
                if (key == "StoneCool") return "StoneWarm";
                if (key == "GlassBlue") return "GlassSlate";
                break;
            case DowntownDistrict.Entertainment:
                if (key == "StoneWarm") return "StoneCool";
                if (key == "BrickPale" && (variant & 1) == 0) return "BrickRed";
                break;
        }
        return key;
    }

    private static string DowntownBusinessName(NeonCityBuildings.BuildingSite site, int seed)
    {
        // Sparse lettering stays in the close LOD; a separate TextMesh for
        // every storefront would be costly in the full four-chunk district.
        if ((seed & 3) != 0 || (site.kind != NeonCityBuildings.BuildingKind.Shop &&
            site.kind != NeonCityBuildings.BuildingKind.Commercial &&
            site.kind != NeonCityBuildings.BuildingKind.Workshop)) return null;
        int variant = (int)((uint)seed >> 3) % 3;
        switch (DowntownDistrictAt(site.center))
        {
            case DowntownDistrict.Shopping: return variant == 0 ? "MARKTHALLE" : variant == 1 ? "BUCH & CAFE" : "STADTPASSAGE";
            case DowntownDistrict.Entertainment: return variant == 0 ? "NACHTWERK" : variant == 1 ? "DISTRICT BAR" : "KINO NEON";
            case DowntownDistrict.OldTown: return variant == 0 ? "ALTSTADT CAFE" : variant == 1 ? "BACKSTUBE" : "ATELIER";
            case DowntownDistrict.Residential: return variant == 0 ? "NAH & GUT" : variant == 1 ? "KIOSK" : "WERK & RAD";
            case DowntownDistrict.Business: return variant == 0 ? "OFFICE FORUM" : variant == 1 ? "CAFE CENTRAL" : "STADTBISTRO";
            default: return variant == 0 ? "CITY GALERIE" : variant == 1 ? "HOTEL DISTRICT" : "CAFE FORUM";
        }
    }

    private static string DowntownTowerName(NeonCityBuildings.BuildingSite site)
    {
        int seed=unchecked(Mathf.RoundToInt(site.center.x)*17+Mathf.RoundToInt(site.center.y)*31);
        if((seed&3)!=0)return null;
        int variant=(int)((uint)seed>>3)%3;
        return variant==0?"FORUM TOWER":variant==1?"CITY OFFICES":"DISTRICT HOUSE";
    }

    // Called only for the plan's single accepted cafe per outer Shopping or
    // Entertainment block. The existing facade remains the physical owner.
    public static void BuildForecourtSign(Transform parent,NeonCityBuildings.BuildingSite site,string label)
    {
        if(parent==null||string.IsNullOrWhiteSpace(label)||!IsDowntownExpansion(site))return;
        var district=DowntownDistrictAt(site.center);
        if(district!=DowntownDistrict.Shopping&&district!=DowntownDistrict.Entertainment)return;
        if(site.kind!=NeonCityBuildings.BuildingKind.Apartments&&site.kind!=NeonCityBuildings.BuildingKind.Shop&&
           site.kind!=NeonCityBuildings.BuildingKind.Commercial)return;
        string name="Downtown frontage sign "+label;
        if(parent.Find(name)!=null)return;
        float ground=OpenWorldLandscape.GroundHeight(site.center.x,site.center.y)-.08f;
        Transform root=Child(parent,name);
        root.SetPositionAndRotation(new Vector3(site.center.x,ground,site.center.y),Quaternion.identity);
        var face=new Facade(site,site.front,ground);
        float width=Mathf.Min(6f,face.span*.48f);
        var details=new Batches(root,"Frontage sign",site);
        // A shallow board is fixed directly to the facade face, rather than
        // standing on posts in the newly cleared pedestrian court.
        FaceBox(details["SignDark"],face,0f,3.08f,width,.48f,.10f,.10f);
        FaceBox(details["Bronze"],face,0f,2.835f,width+.08f,.035f,.08f,.105f);
        Sign(details,face,label,0f,3.08f,width-.30f,.30f,.158f);
        var renderers=details.Finish();
        if(renderers.Count==0)return;
        foreach(var renderer in renderers)renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        var lod=root.gameObject.AddComponent<LODGroup>();
        lod.SetLODs(new[]{new LOD(.065f,renderers.ToArray())});
        lod.RecalculateBounds();lod.size=Mathf.Min(6f,lod.size);
    }

    private static void DowntownFacadeDetails(NeonCityBuildings.BuildingSite site, float ground,
        Style style, int seed, Batches permanent, Batches details)
    {
        var face = new Facade(site, site.front, ground);
        var district = DowntownDistrictAt(site.center);
        if (district == DowntownDistrict.Entertainment && style != Style.CurtainWall && style != Style.ParkingGarage)
        {
            // Existing opaque emissive shop glass follows the shared day/night
            // shader globals. These bands add no light sources or colliders.
            float width = Mathf.Min(face.span * .64f, 12f);
            float height = Mathf.Min(3.65f, site.height * .38f);
            FaceBox(permanent["MetalDark"], face, 0f, height + .55f, width + .18f, .30f, .12f, .08f);
            Rect(details[(seed & 1) == 0 ? "GlassWarm" : "ShopGlass"], face, 0f, height + .55f, width, .12f, .147f);
        }
        else if (district == DowntownDistrict.OldTown && style != Style.CurtainWall && style != Style.ParkingGarage)
        {
            // Paired upper cornices distinguish older blocks without changing
            // their existing roofline or extending into adjacent sidewalks.
            FaceBox(permanent["StoneWarm"], face, 0f, site.height - .65f, face.span, .12f, .35f, .045f);
            FaceBox(permanent["StoneWarm"], face, 0f, site.height - .86f, face.span, .09f, .24f, .025f);
        }
        else if (district == DowntownDistrict.Business && style == Style.CurtainWall)
        {
            // Slender stone fins sit on the parcel's own facade line.
            foreach (int side in new[] { -1, 1 })
                FaceBox(permanent["StoneCool"], face, side * face.span * .34f,
                    site.height * .52f, .19f, site.height * .82f, .42f, .07f);
        }
    }

    private static void DowntownParkingGarage(NeonCityBuildings.BuildingSite site, float ground,
        Batches permanent, Batches details)
    {
        int levels = Mathf.Max(2, Mathf.RoundToInt(site.height / 3.2f));
        float step = site.height / levels;
        // Closed boxes supply upward floor faces and downward ceiling faces.
        // Upper ventilation slots previously looked through an empty envelope
        // into the sky. Slabs now meet the original 40cm facade floor bands;
        // their 2cm edge inset lies inside the existing 38cm-thick fascia,
        // keeping the whole interior covered without coplanar outside faces.
        const float slabThickness = .24f;
        for (int floor = 0; floor < levels; floor++)
            permanent["StoneCool"].Box(new Vector3(site.center.x,
                ground + floor * step + slabThickness * .5f, site.center.y),
                new Vector3(site.width - .04f, slabThickness, site.depth - .04f));
        // Six internal concrete supports use the same already present batch.
        // Their full height connects the floors and existing roof; all parts
        // remain inside the original solid collider and facade footprint.
        for (int side = -1; side <= 1; side += 2)
        for (int row = -1; row <= 1; row++)
            permanent["StoneCool"].Box(new Vector3(site.center.x + side * site.width * .26f,
                ground + site.height * .5f, site.center.y + row * site.depth * .28f),
                new Vector3(.42f, site.height, .42f));
        foreach (Vector2 normal in Cardinal)
        {
            var face = new Facade(site, normal, ground);
            int bays = Mathf.Clamp(Mathf.RoundToInt(face.span / 4.5f), 3, 14);
            float bay = face.span / bays;
            for (int floor = 0; floor < levels; floor++)
            {
                float y = floor * step;
                FaceBox(permanent["StoneCool"], face, 0f, y + .20f, face.span, .40f, .38f, -.19f);
                // The recessed, dark ventilation opening retains the original
                // solid collision envelope: this is not a drivable new ramp.
                Rect(permanent["Roof"], face, 0f, y + step * .54f, face.span - .26f, step - .62f, -.42f);
                FaceBox(permanent["MetalDark"], face, 0f, y + .83f, face.span - .16f, .08f, .08f, -.04f);
                for (int blade = 0; blade < 3; blade++)
                    FaceBox(details["MetalDark"], face, 0f, y + 1.06f + blade * .19f,
                        face.span - .18f, .065f, .11f, -.02f);
            }
            for (int column = 0; column <= bays; column++)
                FaceBox(permanent["StoneCool"], face, -face.span * .5f + column * bay,
                    site.height * .5f, .34f, site.height, .48f, -.10f);
            FaceBox(permanent["StoneCool"], face, 0f, site.height - .08f, face.span + .16f, .20f, .50f, -.05f);
        }
        permanent["Roof"].Box(new Vector3(site.center.x, ground + site.height - .10f, site.center.y),
            new Vector3(site.width, .20f, site.depth));
        var front = new Facade(site, site.front, ground);
        FaceBox(permanent["SignDark"], front, 0f, 2.5f, 2.6f, .8f, .10f, .14f);
        // One mesh-built P symbol replaces another font renderer.
        FaceBox(details["StoneWarm"], front, -.22f, 2.5f, .10f, .54f, .025f, .205f);
        FaceBox(details["StoneWarm"], front, .04f, 2.72f, .48f, .10f, .025f, .205f);
        FaceBox(details["StoneWarm"], front, .04f, 2.50f, .48f, .10f, .025f, .205f);
        FaceBox(details["StoneWarm"], front, .23f, 2.61f, .10f, .30f, .025f, .205f);
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Geometry in plot-local metres. Vehicle spawn poses and interaction stay in the lot.
internal sealed class NeonUsedCarArchitecture : MonoBehaviour
{
    private const float Front = NeonUsedCarLot.HallFront, Rear = NeonUsedCarLot.HallRear, RoofHeight = 6.02f;
    private const float East = NeonUsedCarLot.HallHalfWidth, West = -East, Door = 0f;
    private readonly Dictionary<Material, NeonPilotBatch> batches = new();
    private readonly List<Material> materials = new();
    private readonly List<Light> courtLights = new(), roomLights = new(), daylight = new();
    private readonly List<(GameObject Stand, TextMesh Model, TextMesh Rating, TextMesh Price)> placards = new();
    private Material placardPaper;
    private Transform solids;
    private Material plaster, brick, concrete, fascia, ink, enamel, zinc, oak, fabric, soil, leaves, glass, lamp, paint, opal;
    private Material roofLining, roofGlazing;
    private Font typeface;
    private Material lettering;
    private bool lit;

    internal static NeonUsedCarArchitecture Install(Transform parent)
    {
        var root = new GameObject("Gebrauchtwagenmarkt · Gebäude und Hof");
        var site = NeonUsedCarMarket.Lot;
        var model = root.AddComponent<NeonUsedCarArchitecture>();
        model.Build();
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(site.origin, site.Rotation);
        return model;
    }

    private void Build()
    {
        solids = Child("Markt · Kollisionskörper");
        plaster = Wall("Alter Sichtbeton · warme Ausbesserungen", "concrete_wall_007", 0xcfc5b0, .48f, .32f);
        brick = Wall("Ziegel von Fontanelles", "brick_wall_005", 0xc1a597, .70f, .52f);
        concrete = Lit("Gestrahlter Beton", 0xa6a59d, .10f);
        fascia = Lit("Dunkles Walzblech", 0x3b4546, .23f, .12f);
        ink = Lit("Schwarzgrau", 0x202a2e, .23f);
        enamel = Lit("Bordeaux · Händlerfarbe", 0x97382e, .38f, .12f);
        zinc = Lit("Aluminium und verzinkter Stahl", 0x778487, .33f, .32f);
        oak = Lit("Räuchereiche", 0x89644b, .22f);
        fabric = Lit("Wollstoff", 0x535f59, .12f);
        soil = Lit("Pflanzsubstrat", 0x393328, .08f);
        leaves = Lit("Olivenlaub", 0x62764a, .15f);
        paint = Lit("Buchtenmarkierung", 0xe4ddc8, .15f);
        placardPaper = Lit("Preistafel · gebrochenes Weiß", 0xd5d5c9, .17f);
        lamp = Lit("Warmweiß · Diffusor", 0xffe2ac, .25f);
        lamp.EnableKeyword("_EMISSION");
        opal = Lit("Milchglas · Hallenlicht", 0xf2f5eb, .2f);
        opal.EnableKeyword("_EMISSION");
        opal.SetColor("_EmissionColor", Colour(0xe6f0fc) * 1.15f);
        roofLining = Wall("Halle · geripptes Dachblech", "factory_wall", 0xcad5ce, .35f, .28f);
        roofLining.EnableKeyword("_EMISSION");
        roofLining.SetColor("_EmissionColor", Colour(0x849392) * .09f);
        roofGlazing = Lit("Halle · mattes Oberlicht", 0x8aa9b1, .26f);
        roofGlazing.EnableKeyword("_EMISSION");
        glass = Glazing();
        typeface = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        lettering = new Material(Resources.Load<Shader>("NeonAutobahnWorldText")) { name = "Beschilderung · World UI" };
        materials.Add(lettering);
        Font.textureRebuilt += RefreshLetters;

        Forecourt();
        var shell = Resources.Load<GameObject>(NeonUsedCarLot.ShowroomResource);
        if (shell != null)
        {
            var imported = Instantiate(shell, transform);
            imported.transform.localPosition = new Vector3(0f, 0f, Front);
            imported.transform.localRotation = Quaternion.identity;
        }
        else
        {
            Building();
            Interior();
        }
        for (int slot = 0; slot < NeonUsedCarLot.BayCount; slot++) PriceStand(slot);
        MastAndFlags();
        foreach (var item in batches) item.Value.Finish(item.Key != lamp && item.Key != opal && item.Key != roofGlazing);
        batches.Clear();
        RefreshLetters(typeface);
        SetLighting(false, false);
    }

    private void Forecourt()
    {
        var site = NeonUsedCarMarket.Lot;
        Box("Asphalt", NeonRoadSurface.Shared, 0, -.18f, site.depth * .5f, site.width, .36f, site.depth, true);
        float apron = Vector3.Distance(site.origin, site.road) - 2.6f;
        Box("Zufahrt", NeonRoadSurface.Shared, 0, -.17f, (.24f - apron) * .5f, site.drivewayWidth, .33f, apron + .24f, true);
        float side = site.width * .5f - .18f;
        foreach (int direction in new[] { -1, 1 })
        {
            float x = direction * side;
            Box("Längsbordstein", concrete, x, .03f, 19f, .26f, .15f, 38f, true);
            Rail(x, 1f, x, 37.6f, 9);
            Rail(direction * 5.5f, .64f, x, .64f, 3);
            Box("Vorderer Bordstein", concrete, direction * 10.04f, .03f, .37f, 9.48f, .15f, .24f, true);
            Box("Torpfosten · Fundament", concrete, direction * 4.85f, .15f, .62f, 1.28f, .50f, 1.1f, true);
            Box("Torpfosten · Betonschaft", plaster, direction * 4.85f, 1f, .62f, .98f, 1.85f, .81f, true);
            Box("Torpfosten · Attika", fascia, direction * 4.85f, 1.98f, .62f, 1.07f, .15f, .93f);
            Box("Torpfosten · Leuchte", lamp, direction * 4.85f, 1.74f, .19f, .49f, .07f, .035f);
            // Each fixed open gate leaf is parked against the boundary.
            Rail(direction * 5.65f, 1.02f, direction * 8.4f, 1.02f, 2);
        }
        Box("Rückwärtiger Bordstein", concrete, 0, .03f, 37.85f, 29.7f, .15f, .24f, true);
        Rail(-side, 37.85f, side, 37.85f, 6);

    }

    private void PriceStand(int slot)
    {
        var point = NeonUsedCarLot.PricePoint(slot);
        var stand = Child("Preispult");
        var baseMesh = new NeonPilotBatch(stand, "Preispult · Fuß und Ständer", zinc);
        baseMesh.Box(new Vector3(0f, .058f, 0f), new Vector3(.34f, .026f, .29f));
        baseMesh.Box(new Vector3(0f, .438f, 0f), new Vector3(.058f, .75f, .06f));
        baseMesh.Finish();
        var panel = Child("Preispult · Kartenhalter", stand);
        var frame = new NeonPilotBatch(panel, "Einsteckrahmen", ink);
        frame.Box(Vector3.zero, new Vector3(.80f, .47f, .055f));
        frame.Finish();
        var paper = new NeonPilotBatch(panel, "Preistafel · Einleger", placardPaper);
        paper.Box(new Vector3(0f, 0f, -.029f), new Vector3(.736f, .408f, .007f));
        paper.Finish();
        var rule = new NeonPilotBatch(panel, "Preistafel · Trennlinie", enamel);
        rule.Box(new Vector3(0f, .057f, -.033f), new Vector3(.667f, .008f, .003f));
        rule.Finish();
        var model = PriceLine(panel, "Modell");
        var rating = PriceLine(panel, "Klasse und PI");
        var price = PriceLine(panel, "Preis");
        price.color = Colour(0x6b211c);
        panel.SetLocalPositionAndRotation(new Vector3(0f, .94f, -.027f), Quaternion.Euler(23f, 0f, 0f));
        stand.SetLocalPositionAndRotation(new Vector3(point.x, 0f, point.y), Quaternion.Euler(0f, Mathf.Sign(point.x) * 34f, 0f));
        placards.Add((stand.gameObject, model, rating, price));
        stand.gameObject.SetActive(false);
    }

    private TextMesh PriceLine(Transform panel, string name)
    {
        var line = Child(name, panel).gameObject.AddComponent<TextMesh>();
        line.font = typeface;
        line.fontSize = 64;
        line.characterSize = .020f;
        line.anchor = TextAnchor.MiddleCenter;
        line.alignment = TextAlignment.Center;
        line.color = Colour(0x263437);
        line.GetComponent<MeshRenderer>().sharedMaterial = lettering;
        return line;
    }

    internal void ShowPriceStand(int slot, NeonUsedCarMarket.Offer offer)
    {
        if (slot < 0 || slot >= placards.Count || offer == null) return;
        var placard = placards[slot];
        placard.Stand.SetActive(true);
        FitPriceLine(placard.Model, VillaVehicleSelection.DisplayName(offer.model), .125f, .080f);
        FitPriceLine(placard.Rating, $"{offer.Rating.Label} · {offer.kilometres:N0} km", .006f, .067f);
        FitPriceLine(placard.Price, $"{offer.price:N0} Cr", -.115f, .112f);
    }

    internal void HidePriceStands()
    {
        foreach (var placard in placards) placard.Stand.SetActive(false);
    }

    private void FitPriceLine(TextMesh line, string content, float y, float height)
    {
        typeface.RequestCharactersInTexture(content, line.fontSize, FontStyle.Normal);
        line.text = content;
        var bounds = line.GetComponent<MeshRenderer>().localBounds;
        float scale = Mathf.Min(.665f / Mathf.Max(.001f, bounds.size.x), height / Mathf.Max(.001f, bounds.size.y));
        line.transform.localScale = Vector3.one * scale;
        line.transform.localPosition = new Vector3(0f, y, -.038f) - bounds.center * scale;
    }

    private void Rail(float ax, float az, float bx, float bz, int posts)
    {
        var a = new Vector3(ax, 0, az);
        var b = new Vector3(bx, 0, bz);
        for (int n = 0; n <= posts; n++)
        {
            Vector3 p = Vector3.Lerp(a, b, (float)n / posts);
            Box("Zaunpfosten", fascia, p.x, .46f, p.z, .11f, .96f, .11f, true);
        }
        Beam("Zaun · oberer Riegel", zinc, a + Vector3.up * .86f, b + Vector3.up * .86f, .09f, true);
        Beam("Zaun · unterer Riegel", fascia, a + Vector3.up * .25f, b + Vector3.up * .25f, .075f, false);
        for (int n = 1, count = Mathf.CeilToInt(Vector3.Distance(a, b) / .46f); n < count; n++)
        {
            var p = Vector3.Lerp(a, b, (float)n / count);
            Box("Zaunstab", fascia, p.x, .58f, p.z, .035f, .60f, .035f);
        }
    }

    private void Building()
    {
        float depth = Rear - Front, centre = (Rear + Front) * .5f, width = East - West;
        var floor = Wall("Abgezogener Hallenbeton", "concrete_floor_worn_001", 0xe3e3dc, .333f, .37f);
        var limewash = Wall("Verkauf · Kalkputz über Mauerwerk", "concrete_wall_007", 0xe7e9db, .42f, .23f);
        limewash.EnableKeyword("_EMISSION");
        limewash.SetColor("_EmissionColor", Colour(0xacb5a8) * .045f);
        var dado = Wall("Verkauf · salbeigrüner Stoßanstrich", "concrete_wall_007", 0x7d9183, .43f, .19f);
        floor.SetFloat("_Smoothness", .23f);
        Box("Verkaufshalle · Betonboden", floor, 0, NeonUsedCarLot.BayHeight - .114f, centre, width, .228f, depth, true);
        ExhibitionFloor();
        Box("Rückwand", brick, 0, RoofHeight * .5f, Rear - .11f, width, RoofHeight, .23f, true);
        foreach (int side in new[] { -1, 1 })
        {
            float x = side * (East - .13f);
            Box("Halle · seitliche Ziegelwand", brick, x, RoofHeight * .5f, centre, .28f, RoofHeight, depth, true);
            Box("Halle · Kalkputz", limewash, x - side * .16f, 2.695f, centre, .09f, 3.07f, depth - .23f);
            Box("Halle · mineralischer Sockel", dado, x - side * .16f, .623f, centre, .09f, 1.10f, depth - .23f);
            Box("Putzkante", zinc, x - side * .217f, 1.175f, centre, .032f, .040f, depth);
            Box("Kalkputz · Abschlussprofil", fascia, x - side * .199f, 4.23f, centre, .039f, .06f, depth);
            Box("Halle · dunkler Stoßschutz", fascia, x - side * .235f, .27f, centre, .058f, .26f, depth);
            WallServices(x - side * .27f, side);
            WallFurniture(side);
            for (float z = 17.9f; z <= 24.6f; z += 6.4f)
                SteelPost(side * 3.85f, z);
            for (float z = Front + 2f; z < Rear - 1f; z += 6f)
                Box("Betonstütze", limewash, x - side * .25f, 2.95f, z, .36f, 5.9f, .43f, true);
            Box("Ziegelpfeiler", brick, side * 11.8f, 1.74f, Front, 2.6f, 3.5f, .30f, true);
            Box("Türpfeiler", brick, side * 2.34f, 1.74f, Front, 2f, 3.5f, .30f, true);
            if (side < 0) Window(-10.5f, -3.34f);
            else Window(3.34f, 10.5f);
            DoorLeaf(side);
            Planter(side * 2.20f, Front - .55f);
        }
        WorkshopRoof();
        Box("Gemauerter Sturz", brick, 0, 4.71f, Front + .01f, width, 2.59f, .31f, true);
        Box("Eingang · Querrahmen", fascia, Door, 3.36f, Front - .046f, 2.68f, .23f, .19f, true);
        Pane(0f, 2.61f, Front, 2.98f, 3.24f, "Tür-Oberlicht");
        Box("Vordach", fascia, Door, 3.52f, Front - .70f, 3.48f, .20f, 1.44f, true);
        Box("Vordach · Lichtlinie", lamp, Door, 3.40f, Front - 1.25f, 3.26f, .04f, .08f);
        Box("Dachschild · emaillierte Kassette", ink, 0, 4.68f, Front - .23f, 13.9f, 1.30f, .18f);
        Box("Dachschild · rote Unterkante", enamel, 0, 4.05f, Front - .332f, 13.9f, .052f, .045f);
        Label("GEBRAUCHTWAGEN", 0, 4.87f, Front - .334f, .120f, 0xfff1d6);
        Label("AN- & VERKAUF  ·  PROBEFAHRT", 0, 4.29f, Front - .332f, .051f, 0xffd6ae);
        Spot("Vorplatz · Eingang", new Vector3(0f, 3.33f, Front - 1.26f), new Vector3(0f, .02f, Front - 3.6f), 9f, 98f, 18f);
        ServiceBay();
        HallLighting();
    }

    private void WallFurniture(int side)
    {
        float x = side * 12.17f;
        float z = side < 0 ? 18.66f : 25.08f;
        Box("Hallenbank · Sitzbrett", oak, x, .515f, z, .50f, .085f, 1.61f, true);
        Box("Hallenbank · Lehne", oak, x + side * .21f, .84f, z, .079f, .24f, 1.61f);
        foreach (float end in new[] { -.65f, .65f })
        {
            Box("Hallenbank · Fuß", fascia, x, .27f, z + end, .42f, .46f, .076f, true);
            Box("Hallenbank · Lehnenstütze", fascia, x + side * .20f, .72f, z + end, .063f, .44f, .062f);
        }

        float noticeX = side * 12.69f;
        Box("Halle · Aushangrahmen", fascia, noticeX, 1.64f, z, .105f, .87f, 1.34f);
        Box("Halle · Aushangfläche", oak, noticeX - side * .061f, 1.64f, z, .018f, .76f, 1.22f);
        for (int i = 0; i < 3; i++)
        {
            float pageZ = z + (i - 1) * .36f;
            Box("Halle · Papieraushang", placardPaper, noticeX - side * .075f, 1.60f + .07f * (i % 2), pageZ, .012f, .42f, .25f);
            Box("Halle · Aushangkopf", i == 1 ? enamel : zinc, noticeX - side * .083f, 1.75f + .07f * (i % 2), pageZ, .008f, .049f, .19f);
        }

        float safeZ = side < 0 ? 28.98f : 15.6f;
        var bottom = new Vector3(noticeX - side * .11f, .63f, safeZ);
        var top = bottom + Vector3.up * .46f;
        Batch(enamel).Cylinder(bottom, top, .083f, .077f, 12);
        Batch(ink).Cylinder(top, top + Vector3.up * .052f, .046f, .043f, 8);
        Rod(ink, top + Vector3.up * .06f, top + new Vector3(0f, .06f, -.19f), .016f);
        Rod(ink, top + new Vector3(0f, .06f, -.19f), bottom + new Vector3(0f, .17f, -.21f), .012f);
        Box("Wandhalter · Feuerlöscher", fascia, noticeX, .83f, safeZ, .12f, .054f, .22f);
        Box("Erkennungsfeld · Feuerlöscher", enamel, noticeX, 1.40f, safeZ, .065f, .25f, .23f);
    }

    private void SteelPost(float x, float z)
    {
        Collider("Halle · Stahlsäule", new Vector3(x, 2.89f, z), new Vector3(.22f, 5.69f, .29f));
        Box("Stütze · Steg", fascia, x, 3.05f, z, .066f, 5.31f, .25f);
        foreach (float end in new[] { -.12f, .12f })
            Box("Stütze · Flansch", zinc, x, 3.05f, z + end, .23f, 5.31f, .047f);
        Box("Stütze · Kopfplatte", zinc, x, 5.65f, z, .55f, .105f, .47f);
        Box("Stütze · Fußplatte", fascia, x, .42f, z, .35f, .058f, .39f);
        Box("Halle · Betonschuh", concrete, x, .23f, z, .40f, .38f, .47f, true);
        foreach (float side in new[] { -.14f, .14f })
        foreach (float row in new[] { -.156f, .156f })
            Batch(zinc).Cylinder(new Vector3(x + side, .443f, z + row), new Vector3(x + side, .495f, z + row), .019f, .019f, 6);
    }

    private void WallServices(float x, int side)
    {
        const float height = 2.93f;
        Rod(ink, new Vector3(x, height, Front + .65f), new Vector3(x, height, Rear - .45f), .028f);
        Rod(zinc, new Vector3(x, height + .14f, Front + .65f), new Vector3(x, height + .14f, Rear - .45f), .022f);
        foreach (float z in new[] { 14.5f, 22.8f, 31.4f })
        {
            Rod(fascia, new Vector3(x, 1.50f, z), new Vector3(x, height, z), .017f);
            Box("Elektro · Anschlusskasten", zinc, x, 1.50f, z, .21f, .34f, .29f);
            Box("Elektro · Abdeckung", ink, x - side * .114f, 1.50f, z, .026f, .26f, .215f);
            Box("Elektro · Kontrollleuchte", lamp, x - side * .131f, 1.57f, z + .06f, .010f, .037f, .032f);
        }
    }

    private void ExhibitionFloor()
    {
        var lanePaint = Lit("Boden · mattes Elfenbein", 0xb1aea0, .12f);
        var joints = Lit("Beton · Dehnfugen", 0x535953, .10f);
        float y = NeonUsedCarLot.BayHeight + .002f;
        foreach (float z in new[] { 13.0f, 18.7f, 24.4f, 30.1f, 35.8f })
            Batch(joints).Horizontal(West + .25f, z - .009f, East - .25f, z + .009f, y);
        foreach (float x in new[] { -8f, -4f, 4f, 8f })
            Batch(joints).Horizontal(x - .010f, Front + .13f, x + .010f, Rear - .25f, y);
        foreach (float side in new[] { -1f, 1f })
            Box("Mittelgang · Bodenlinie", lanePaint, side * 2.52f, y, 20.85f, .055f, .004f, 17.45f);
        Box("Eingang · Gummimatte", ink, 0f, y + .003f, 11.65f, 2.44f, .010f, 1.22f);
    }

    private void WorkshopRoof()
    {
        const float rise = 7.65f, eaves = RoofHeight + .03f;
        float width = East - West;
        for (int section = 0; section < 2; section++)
        {
            float front = section == 0 ? Front - .24f : 24.5f;
            float end = section == 0 ? 24.5f : Rear + .22f;
            float ridge = front + 4.55f;
            RoofSlope(front, eaves, ridge, eaves);
            RoofSlope(ridge, rise, end, eaves, true);
            Box("Oberlicht · unteres Stahlprofil", fascia, 0, eaves + .06f, ridge, width, .13f, .16f, true);
            Box("Oberlicht · oberes Stahlprofil", fascia, 0, rise - .08f, ridge, width, .16f, .17f, true);
            for (int i = 0; i <= 20; i++)
                Box("Sheddach · Stahlsprosse", fascia, West + i * width / 20f, (eaves + rise) * .5f, ridge, .066f, rise - eaves, .12f);
            var highGlass = new NeonPilotBatch(transform, "Sheddach · Oberlicht", glass);
            highGlass.Quad(new Vector3(West, eaves + .08f, ridge), new Vector3(West, rise - .09f, ridge),
                new Vector3(East, rise - .09f, ridge), new Vector3(East, eaves + .08f, ridge));
            highGlass.Finish(false);
            Collider("Oberlicht", new Vector3(0, (eaves + rise) * .5f, ridge), new Vector3(width, rise - eaves, .075f));
            foreach (float wall in new[] { West, East })
                BothSides(Batch(brick), new Vector3(wall, eaves, ridge), new Vector3(wall, rise, ridge), new Vector3(wall, eaves, end));
        }
        foreach (float z in new[] { 14.8f, 20.8f, 26.8f, 32.8f })
        {
            Box("Fachwerkträger · Untergurt", fascia, 0, 5.64f, z, width - .42f, .135f, .16f, true);
            Box("Fachwerkträger · Obergurt", fascia, 0, 5.92f, z, width - .42f, .13f, .16f);
            for (float x = West + .25f; x < East - 1.65f; x += 2.60f)
            {
                Rod(zinc, new Vector3(x, 5.69f, z), new Vector3(x + 1.28f, 5.91f, z), .035f);
                Rod(zinc, new Vector3(x + 1.28f, 5.91f, z), new Vector3(x + 2.55f, 5.69f, z), .035f);
            }
        }
    }

    private void RoofSlope(float z0, float y0, float z1, float y1, bool skylight = false)
    {
        var start = new Vector3(West - .29f, y0, z0);
        var end = new Vector3(West - .29f, y1, z1);
        float width = East - West + .58f;
        void Cover(float left, float right, Material cover)
        {
            Vector3 a = Vector3.right * left, b = Vector3.right * right;
            var finish = Batch(cover);
            finish.Quad(start + a, end + a, end + b, start + b);
            var below = Vector3.down * .15f;
            finish.Quad(start + b + below, end + b + below, end + a + below, start + a + below);
        }
        float stripLeft = width * .5f - 3.04f, stripRight = width * .5f + 3.04f;
        if (skylight)
        {
            Cover(0, stripLeft, roofLining);
            Cover(stripLeft, stripRight, roofGlazing);
            Cover(stripRight, width, roofLining);
            for (int i = 0; i <= 4; i++)
            {
                float frame = Mathf.Lerp(stripLeft, stripRight, i / 4f);
                Rod(zinc, start + new Vector3(frame, -.19f, 0), end + new Vector3(frame, -.19f, 0), i is 0 or 4 ? .076f : .047f);
            }
            for (int i = 1; i <= 3; i++)
            {
                var crossbar = Vector3.Lerp(start, end, i * .25f) - Vector3.up * .19f;
                Rod(zinc, crossbar + Vector3.right * stripLeft, crossbar + Vector3.right * stripRight, .042f);
            }
            float middle = (z0 + z1) * .5f;
            var bounce = Spot("Oberlicht · Tageslicht auf der Ausstellung", new Vector3(0, 6.65f, middle),
                new Vector3(0, .2f, middle + 2f), 15f, 135f, 93f, true, true);
            roomLights.Remove(bounce);
            daylight.Add(bounce);
        }
        else Cover(0f, width, roofLining);
        for (float rib = .2f; rib < width; rib += .54f)
        {
            if (skylight && rib > stripLeft && rib < stripRight) continue;
            Rod(zinc, start + Vector3.right * rib, end + Vector3.right * rib, .025f);
        }
        var roof = Child("Sheddach · Stahlblech", solids);
        roof.localPosition = new Vector3(0f, (y0 + y1) * .5f - .07f, (z0 + z1) * .5f);
        roof.localRotation = Quaternion.LookRotation(end - start);
        roof.gameObject.AddComponent<BoxCollider>().size = new Vector3(width, .15f, Vector3.Distance(start, end));
    }

    private void HallLighting()
    {
        foreach (float z in new[] { 14.0f, 21.8f, 29.0f })
        {
            const float y = 4.89f;
            Rod(ink, new Vector3(0f, y + .15f, z), new Vector3(0f, 5.97f, z), .021f);
            Batch(fascia).Cylinder(new Vector3(0f, y, z), new Vector3(0f, y + .19f, z), .36f, .15f, 16);
            Batch(opal).Cylinder(new Vector3(0f, y - .035f, z), new Vector3(0f, y, z), .30f, .30f, 16);
            Spot("Halle · Ganglicht", new Vector3(0f, y - .05f, z), new Vector3(0f, .55f, z),
                10f, 132f, 29f, true, true);

            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * 8.25f;
                Box("Ausstellung · Leuchtstoffprofil", zinc, x, 5.21f, z, .34f, .10f, 2.3f);
                Box("Ausstellung · Diffusor", opal, x, 5.147f, z, .21f, .034f, 2.10f);
                Spot("Ausstellung · neutrales Seitenlicht", new Vector3(x, 5.12f, z), new Vector3(side * 7.4f, .80f, z),
                    10.6f, 107f, 50f, true, true);
            }
        }
        foreach (float side in new[] { -1f, 1f })
            Spot("Halle · weiches Licht an der Seitenwand", new Vector3(side * 10.75f, 4.14f, 20.6f),
                new Vector3(side * 12.9f, 1.65f, 23.8f), 10.2f, 94f, 33f, true, true);
    }

    private void Window(float left, float right)
    {
        float w = right - left, x = (left + right) * .5f;
        Box("Gemauerte Fensterbrüstung", plaster, x, .39f, Front, w, .52f, .25f, true);
        Box("Fensterbank · Beton", concrete, x, .66f, Front - .09f, w + .10f, .125f, .40f);
        for (int i = 0; i <= 4; i++)
            Box("Aluminium-Sprosse", fascia, left + i * w / 4f, 2.06f, Front - .03f, .070f, 2.82f, .15f, true);
        Box("Oberlicht-Sprosse", fascia, x, 2.85f, Front - .029f, w, .09f, .15f);
        for (int i = 0; i < 2; i++)
            Pane(left + (i + .5f) * w / 2f, w * .5f - .06f, Front, .70f, 3.45f);
    }

    private void DoorLeaf(int side)
    {
        var pivot = Child("Glastür · geöffneter Flügel");
        var frame = new NeonPilotBatch(pivot, "Eingang · Aluminiumrahmen", fascia);
        float inner = -side * 1.29f;
        frame.Box(new Vector3(0, 1.76f, 0), new Vector3(.07f, 2.88f, .09f));
        frame.Box(new Vector3(inner, 1.76f, 0), new Vector3(.07f, 2.88f, .09f));
        foreach (float y in new[] { .35f, 3.19f })
            frame.Box(new Vector3(inner * .5f, y, 0), new Vector3(1.27f, .075f, .09f));
        frame.Finish();
        var handle = new NeonPilotBatch(pivot, "Eingang · Griff", zinc);
        handle.Box(new Vector3(inner * .85f, 1.43f, -.09f), new Vector3(.05f, .42f, .07f));
        handle.Finish();
        var pane = new NeonPilotBatch(pivot, "Eingang · Türglas", glass);
        float a = Mathf.Min(inner, 0), b = Mathf.Max(inner, 0);
        pane.Quad(new Vector3(a, .39f, 0), new Vector3(a, 3.15f, 0), new Vector3(b, 3.15f, 0), new Vector3(b, .39f, 0));
        pane.Finish(false);
        var collider = pivot.gameObject.AddComponent<BoxCollider>();
        collider.center = new Vector3(inner * .5f, 1.76f, 0);
        collider.size = new Vector3(1.34f, 2.9f, .10f);
        pivot.localPosition = new Vector3(Door + side * 1.34f, -.27f, Front - .03f);
        pivot.localRotation = Quaternion.Euler(0, side * 72f, 0);
    }

    private void ServiceBay()
    {
        const float x = 9.12f, face = 30.35f, z = (face + Rear) * .5f;
        Box("Aufbereitung · Sockel", concrete, x, .02f, z, 8.2f, .50f, Rear - face, true);
        Box("Aufbereitung · Rückwand", brick, x, 1.94f, Rear - .13f, 8.2f, 3.52f, .26f, true);
        Box("Aufbereitung · geschlossene Seitenwand", brick, East - .14f, 1.94f, z, .28f, 3.52f, Rear - face, true);
        Box("Aufbereitung · Dach", fascia, x, 3.74f, z, 8.56f, .34f, Rear - face + .5f, true);
        Box("Aufbereitung · linker Pfeiler", plaster, 5.9f, 1.86f, face, 1.52f, 3.45f, .26f, true);
        Box("Aufbereitung · rechter Pfeiler", plaster, 12.41f, 1.86f, face, 1.52f, 3.45f, .26f, true);
        Box("Aufbereitung · Sturz", fascia, x, 3.31f, face - .03f, 5.15f, .6f, .31f, true);
        Collider("Sektionaltor", new Vector3(x, 1.52f, face + .02f), new Vector3(5.12f, 2.78f, .16f));
        // The shop opening remains opaque even if an imported shutter has an open-backed mesh.
        Box("Sektionaltor · Torblatt", zinc, x, 1.52f, face + .091f, 5.12f, 2.78f, .14f);
        for (int slat = 0; slat < 18; slat++)
            Box("Sektionaltor · horizontale Lamelle", fascia, x, .21f + slat * .15f, face + .007f, 5.10f, .025f, .029f);
        var shutter = Prop("rollershutter_door", new Vector3(x, .14f, face - .06f), new Vector3(4.65f, 1.16f, .45f), Quaternion.Euler(0, 180, 0));
        if (shutter != null)
        {
            foreach (var mesh in shutter.GetComponentsInChildren<Renderer>())
                if (mesh.name.Contains("graffiti")) mesh.enabled = false;
        }
        foreach (float a in new[] { 6.55f, 11.68f })
            Box("Sektionaltor · Führungsprofil", ink, a, 1.55f, face - .093f, .135f, 2.86f, .15f);
        Box("Aufbereitung · Rahmen", enamel, x, 3.33f, face - .198f, 4.98f, .47f, .13f);
        Label("AUFBEREITUNG", x, 3.35f, face - .27f, .062f, 0xfff2de);
        Box("Aufbereitung · Torleuchte", lamp, x, 3.62f, face - .287f, 5.05f, .062f, .14f);
        Spot("Torleuchte", new Vector3(x, 3.54f, face - .47f), new Vector3(x, 1.3f, face), 6f, 95f, 17f);
        for (int i = 0; i < 3; i++)
            Box("Schutzstreifen", enamel, 12.84f, .23f + i * .15f, face - .18f, .24f, .055f, .037f);
        for (int i = 0; i < 3; i++)
            Prop("old_tyre", new Vector3(12.82f, .085f + .162f * i, face - .75f), Vector3.one,
                Quaternion.Euler(90, i * 40f, 0));
    }

    private void Interior()
    {
        Box("Beratung · Stufe", concrete, -4.1f, .07f, 30.25f, 17.6f, .16f, 1.18f, true);
        Box("Beratung · Podest", plaster, -4.1f, .06f, 34.3f, 17.6f, .51f, 6.95f, true);
        ReceptionPartition();
        Box("Empfang · Korpus", oak, -9.54f, .78f, 33.01f, 4.15f, .96f, .86f, true);
        Box("Empfang · Thekenplatte", ink, -9.54f, 1.26f, 33.01f, 4.35f, .115f, 1.04f);
        Box("Empfang · eingelassenes Panel", fascia, -9.54f, 1.04f, 32.562f, 2.72f, .26f, .047f);
        Label("VERKAUF", -9.54f, 1.045f, 32.534f, .047f, 0xffedce);
        Box("Monitor · Sockel", ink, -10.16f, 1.35f, 33.19f, .34f, .057f, .29f);
        Box("Monitor · Stütze", zinc, -10.16f, 1.51f, 33.19f, .065f, .30f, .063f);
        Box("Kassenmonitor", ink, -10.16f, 1.68f, 33.19f, .75f, .45f, .085f);
        Box("Monitor · Statusleiste", lamp, -10.16f, 1.55f, 33.141f, .64f, .038f, .011f);
        Box("Tastatur", zinc, -10.16f, 1.35f, 33.48f, .48f, .025f, .18f);
        Rod(fascia, new Vector3(-8.1f, 1.32f, 33.28f), new Vector3(-8.1f, 1.78f, 33.28f), .032f);
        Box("Schreibtischlampe · Schirm", enamel, -8.1f, 1.79f, 33.25f, .4f, .16f, .36f);
        Box("Schreibtischlampe · Diffusor", lamp, -8.1f, 1.7f, 33.25f, .30f, .026f, .27f);
        Chair(-8.74f, 34.23f);
        Chair(-10.67f, 34.36f);
        Chair(-6.5f, 31.5f);

        if (Prop("sofa_02", new Vector3(.53f, .315f, 35.89f), new Vector3(1.42f, 1.23f, 1.15f), Quaternion.Euler(0, 180, 0)) == null)
        {
            Box("Sofa · Untergestell", oak, .53f, .50f, 35.90f, 2.6f, .37f, .97f);
            Box("Sofa · Rückenpolster", fabric, .53f, 1.02f, 36.18f, 2.6f, .78f, .25f);
            Box("Sofa · Sitzpolster", fabric, .53f, .74f, 35.81f, 2.5f, .22f, .73f);
        }
        Collider("Sofa", new Vector3(.53f, .61f, 35.96f), new Vector3(2.60f, .57f, .94f));
        Box("Couchtisch · Platte", oak, .53f, .78f, 34.08f, 2.02f, .11f, .80f, true);
        foreach (float x in new[] { -.25f, 1.31f })
            Box("Couchtisch · Gestell", ink, x, .54f, 34.08f, .083f, .41f, .68f);
        Box("Magazin", enamel, 1f, .853f, 34.1f, .43f, .035f, .28f);
        Box("Aktenschrank", fascia, 3.49f, 1.38f, 37.19f, 1.42f, 2.13f, .61f, true);
        for (int i = 0; i < 4; i++)
        {
            float y = .57f + .51f * i;
            Box("Aktenschrank · Schublade", zinc, 3.49f, y, 36.87f, 1.31f, .46f, .08f);
            Box("Aktenschrank · Schubladengriff", ink, 3.49f, y + .07f, 36.80f, .29f, .062f, .09f);
        }
        Box("Aktenregal · Rückwand", oak, -12.1f, 1.51f, 37.28f, 1.18f, 2.33f, .35f);
        for (int i = 0; i < 4; i++)
        {
            float y = .54f + .58f * i;
            Box("Aktenregal · Fachboden", ink, -12.1f, y, 37.03f, 1.29f, .072f, .59f);
            for (int n = 0; n < 5; n++)
                Box("Aktenordner", n % 2 == 0 ? fabric : enamel, -12.52f + n * .16f, y + .23f, 37.05f, .13f, .39f, .37f);
        }
        Poster(-8.8f, "R34", 0xd5b89d, zinc);
        Poster(-5.7f, "A80", 0xdacaae, enamel);
        Poster(-2.6f, "E46", 0xd8c0a3, ink);
        Box("Ehemalige Werkbank", oak, 3.2f, 1.18f, 31.66f, 1.92f, .13f, .56f, true);
        foreach (float x in new[] { 2.42f, 3.98f })
            Box("Werkbank · Rahmen", fascia, x, .75f, 31.66f, .08f, .86f, .51f, true);
        Prop("metal_tool_chest", new Vector3(3.34f, 1.25f, 31.65f), Vector3.one, Quaternion.Euler(0, 180, 0));
        foreach (var x in new[] { -9.5f, -4f, 1.6f })
        {
            const float z = 33.96f;
            foreach (float offset in new[] { -.61f, .61f })
                Rod(zinc, new Vector3(x + offset, 3.86f, z), new Vector3(x + offset, 4.2f, z), .013f);
            var unit = Prop("mounted_fluorescent_lights", new Vector3(x, 3.86f, z), new Vector3(1.48f, 2.1f, 1.8f), Quaternion.identity);
            if (unit != null)
            {
                foreach (var mesh in unit.GetComponentsInChildren<Renderer>())
                    if (!(mesh.name.EndsWith("_d") || mesh.name.EndsWith("_c"))) mesh.enabled = false;
            }
            else Box("Deckenleuchte · warmes Streuglas", lamp, x, 3.84f, z, 1.33f, .035f, .38f);
            Spot("Warmweiß · Verkaufsraum", new Vector3(x, 3.78f, 33.95f), new Vector3(x, .88f, 34.4f), 8.7f, 126f, 25f, true);
            Spot("Warmweiß · Rückwand", new Vector3(x, 3.75f, 34.07f), new Vector3(x, 2.2f, 37.65f), 7.2f, 79f, 14f, true);
        }
    }

    private void ReceptionPartition()
    {
        const float left = -12.76f, right = -7.0f, z = 31.96f, baseY = .315f;
        float width = right - left;
        float centre = (left + right) * .5f;
        Box("Verkauf · Holzsockel", oak, centre, baseY + .345f, z, width, .69f, .15f, true);
        Box("Verkauf · Tresenprofil", fascia, centre, 1.04f, z, width + .09f, .085f, .21f);
        Box("Verkauf · Oberrahmen", fascia, centre, 2.71f, z, width, .13f, .16f, true);
        for (int i = 0; i <= 4; i++)
            Box("Verkauf · Fensterpfosten", zinc, left + width * i / 4f, 1.87f, z, .060f, 1.67f, .11f, true);
        for (int i = 0; i < 4; i++)
            Pane(left + width * (i + .5f) / 4f, width / 4f - .048f, z, 1.087f, 2.64f, "Beratungsglas");
        Box("Verkauf · emailliertes Hinweisschild", ink, centre, 2.86f, z + .012f, 3.07f, .30f, .09f);
        Label("AN- & VERKAUF", centre, 2.86f, z - .047f, .040f, 0xffebcb);
        Box("Verkauf · Eingangsmatte", ink, -5.85f, baseY + .005f, 32.09f, 1.52f, .010f, .95f);
    }

    private void Chair(float x, float z)
    {
        Rod(ink, new Vector3(x, .38f, z), new Vector3(x, .83f, z), .061f);
        for (int i = 0; i < 5; i++)
        {
            var foot = new Vector3(x, .38f, z) + Quaternion.Euler(0, i * 72f, 0) * new Vector3(0f, 0f, .32f);
            Rod(fascia, new Vector3(x, .43f, z), foot, .028f);
            Box("Drehstuhl · Rolle", ink, foot.x, .352f, foot.z, .11f, .081f, .11f);
        }
        Box("Drehstuhl · Sitzpolster", fabric, x, .85f, z, .54f, .13f, .51f);
        Box("Drehstuhl · Lehne", fabric, x, 1.20f, z + .235f, .55f, .57f, .11f);
        foreach (float a in new[] { x - .29f, x + .29f })
            Box("Drehstuhl · Armlehne", ink, a, 1.04f, z, .071f, .07f, .34f);
    }

    private void Poster(float x, string model, int background, Material body)
    {
        const float tz = 37.49f;
        Box("Fahrzeugposter · Rahmen", ink, x, 2.48f, tz, 1.78f, 1.32f, .085f);
        Box("Fahrzeugposter · Druck", Lit("Posterpapier " + model, background, .08f), x, 2.48f, tz - .051f, 1.65f, 1.17f, .023f);
        var profile = new NeonPilotBatch(transform, "Fahrzeugposter · Silhouette " + model, body);
        float z = tz - .067f;
        profile.Quad(new Vector3(x - .66f, 2.40f, z), new Vector3(x - .55f, 2.53f, z), new Vector3(x + .49f, 2.54f, z), new Vector3(x + .66f, 2.40f, z));
        profile.Quad(new Vector3(x - .33f, 2.50f, z), new Vector3(x - .13f, 2.70f, z), new Vector3(x + .22f, 2.70f, z), new Vector3(x + .45f, 2.51f, z));
        profile.Finish(false);
        foreach (float a in new[] { x - .37f, x + .39f })
            Rod(ink, new Vector3(a, 2.405f, z - .012f), new Vector3(a, 2.405f, z - .024f), .102f);
        Label(model, x, 2.12f, z - .029f, .057f, 0x2a3538);
    }

    private void Pane(float x, float width, float z, float bottom, float top, string colliderName = "Sicherheitsglas")
    {
        // Single surface, double-sided. The collider keeps both sides solid.
        var pane = new NeonPilotBatch(transform, "Klares Sicherheitsglas", glass);
        float left = x - width * .5f, right = x + width * .5f;
        pane.Quad(new Vector3(left, bottom, z), new Vector3(left, top, z),
            new Vector3(right, top, z), new Vector3(right, bottom, z));
        pane.Finish(false);
        Collider(colliderName, new Vector3(x, (bottom + top) * .5f, z), new Vector3(width, top - bottom, .045f));
    }

    private void Planter(float x, float z)
    {
        Box("Pflanzkübel · Beton", concrete, x, .295f, z, .82f, .62f, .76f, true);
        Box("Pflanzkübel · Putzkante", plaster, x, .60f, z, .87f, .085f, .81f);
        Box("Pflanzkübel · Erde", soil, x, .651f, z, .70f, .035f, .65f);
        for (int i = 0; i < 7; i++)
        {
            float angle = i * Mathf.PI * 2f / 7;
            var tip = new Vector3(x + Mathf.Cos(angle) * .35f, 1.18f + i % 3 * .13f, z + Mathf.Sin(angle) * .33f);
            Rod(oak, new Vector3(x, .66f, z), tip, .013f);
            Batch(leaves).Cylinder(tip - Vector3.up * .15f, tip, .10f, .025f, 6);
        }
    }

    private void MastAndFlags()
    {
        foreach (int side in new[] { -1, 1 })
        foreach (float z in new[] { 9.85f, 26.1f })
        {
            float x = side * 14.60f;
            Box("Lichtmast · Fundament", concrete, x, .23f, z, .52f, .51f, .52f, true);
            Rod(zinc, new Vector3(x, .37f, z), new Vector3(x, 6f, z), .102f);
            Collider("Hof-Lichtmast", new Vector3(x, 3.14f, z), new Vector3(.21f, 5.7f, .21f));
            Box("Hof-Lichtmast · Ausleger", fascia, x - side * .37f, 5.96f, z, .86f, .105f, .10f);
            Box("Hof-Lichtmast · Strahler", ink, x - side * .85f, 5.88f, z, .63f, .20f, .45f);
            Box("Hof-Lichtmast · Diffusor", lamp, x - side * .85f, 5.76f, z, .52f, .03f, .37f);
            Spot("Hoflicht", new Vector3(x - side * .85f, 5.72f, z), new Vector3(x - side * 7.1f, 0, z + (z < 20f ? 4f : -4f)), 22f, 110f, 55f);
        }
        Festoon(new Vector3(-14.57f, 5.67f, 9.85f), new Vector3(14.57f, 5.67f, 9.85f), .66f);
        Festoon(new Vector3(-14.57f, 5.54f, 9.85f), new Vector3(-4.9f, 2.05f, .62f), .32f);
        Festoon(new Vector3(14.57f, 5.54f, 9.85f), new Vector3(4.9f, 2.05f, .62f), .32f);
        foreach (float flag in new[] { -13.3f, -8.05f, 8.0f, 13.55f })
            BeachFlag(flag, 1.51f);

        const float xSign = 10.5f, zSign = 2.72f;
        Box("Pylon · Fundament", concrete, xSign, .16f, zSign, 1.46f, .38f, 1.1f, true);
        Box("Pylon · Stahlschaft", fascia, xSign, 2.00f, zSign + .05f, .48f, 3.80f, .32f, true);
        Box("Pylon · Werbekörper", ink, xSign, 4.91f, zSign, 2.35f, 2.1f, .34f, true);
        Box("Pylon · Bordeaux-Kopf", enamel, xSign, 5.51f, zSign - .178f, 2.36f, .63f, .035f);
        Box("Pylon · Unterlicht", lamp, xSign, 4.08f, zSign - .18f, 2.29f, .054f, .038f);
        Label("GEBRAUCHT", xSign, 5.05f, zSign - .194f, .039f, 0xffefd4);
        Label("WAGEN", xSign, 4.67f, zSign - .194f, .061f, 0xffefd4);
        Label("PROBEFAHRT", xSign, 4.30f, zSign - .194f, .033f, 0xffd6ab);
        Label("◆", xSign, 5.53f, zSign - .205f, .126f, 0xffe0bd);
    }

    private void Festoon(Vector3 start, Vector3 end, float sag)
    {
        const int count = 28;
        Vector3 Point(int i) => Vector3.Lerp(start, end, i / (float)count) -
            Vector3.up * (Mathf.Sin(i * Mathf.PI / count) * sag);
        var colours = new[] { enamel, paint, fascia };
        var along = (end - start).normalized;
        for (int i = 0; i < count; i++)
        {
            var a = Point(i);
            var b = Point(i + 1);
            Rod(ink, a, b, .013f);
            var flag = Vector3.Lerp(a, b, .59f);
            BothSides(Batch(colours[i % colours.Length]), flag - along * .23f,
                flag + along * .23f, flag + new Vector3(.08f, -.43f, .15f));
        }
    }

    private void BeachFlag(float x, float z)
    {
        Box("Händlerfahne · Fuß", concrete, x, .088f, z, .48f, .21f, .42f);
        Rod(ink, new Vector3(x, .12f, z), new Vector3(x, 4.18f, z), .027f);
        const int rows = 15;
        for (int i = 0; i < rows; i++)
        {
            float u = i / (float)rows, v = (i + 1f) / rows;
            Vector3 Edge(float t, float offset) => new Vector3(x + offset, 1.51f + 2.69f * t,
                z + Mathf.Sin(t * 6.3f + x) * .075f * offset);
            float Width(float t) => .17f + .77f * Mathf.Sin(Mathf.PI * t * .99f);
            var a = Edge(u, 0); var b = Edge(v, 0); var c = Edge(v, Width(v)); var d = Edge(u, Width(u));
            var finish = Batch(i is 3 or 9 ? paint : i < 3 ? fascia : enamel);
            BothSides(finish, a, b, c);
            BothSides(finish, a, c, d);
        }
    }

    private void Label(string text, float x, float y, float z, float scale, int colour)
    {
        var canvas = Child(text);
        canvas.localPosition = new Vector3(x, y, z);
        var label = canvas.gameObject.AddComponent<TextMesh>();
        label.font = typeface;
        label.text = text;
        label.fontSize = 96;
        label.characterSize = scale;
        label.anchor = TextAnchor.MiddleCenter;
        label.alignment = TextAlignment.Center;
        label.color = Colour(colour);
        typeface.RequestCharactersInTexture(text, label.fontSize, FontStyle.Normal);
        var renderer = canvas.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = lettering;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private void RefreshLetters(Font font)
    {
        if (font == typeface && lettering != null) lettering.mainTexture = font.material.mainTexture;
    }

    private Light Spot(string name, Vector3 p, Vector3 aim, float range, float angle, float power, bool inside = false, bool neutral = false)
    {
        var socket = Child(name);
        socket.localPosition = p;
        socket.localRotation = Quaternion.LookRotation(aim - p);
        var light = socket.gameObject.AddComponent<Light>();
        light.type = LightType.Spot;
        light.spotAngle = angle;
        light.innerSpotAngle = angle * .66f;
        light.intensity = power;
        light.range = range;
        light.color = neutral ? new Color(.92f, .96f, 1f) : inside ? new Color(1f, .87f, .70f) : new Color(1f, .88f, .70f);
        light.shadows = LightShadows.None;
        light.enabled = false;
        (inside ? roomLights : courtLights).Add(light);
        return light;
    }

    internal void SetLighting(bool visible, bool night)
    {
        bool on = visible && night;
        if (lit != on)
        {
            lit = on;
            foreach (var light in courtLights) light.enabled = on;
        }
        foreach (var light in roomLights) light.enabled = visible;
        foreach (var light in daylight) light.enabled = visible && !night;
        roofGlazing.SetColor("_EmissionColor", Colour(0xc4e3f1) * (night ? .085f : .76f));
        lamp.SetColor("_EmissionColor", Colour(0xffdfae) * (on ? 2.45f : .15f));
    }

    private Material Lit(string name, int rgb, float smoothness, float metallic = 0f)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name, color = Colour(rgb) };
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);
        materials.Add(material);
        return material;
    }

    private Material Wall(string name, string texture, int rgb, float tilesPerMetre, float relief)
    {
        var material = Lit(name, rgb, .15f);
        var albedo = Resources.Load<Texture2D>("UsedCarDealer/" + texture + "_diff_1k");
        var bump = Resources.Load<Texture2D>("UsedCarDealer/" + texture + "_nor_gl_1k");
        material.SetTexture("_BaseMap", albedo);
        material.SetTextureScale("_BaseMap", Vector2.one * tilesPerMetre);
        if (bump != null)
        {
            material.SetTexture("_BumpMap", bump);
            material.SetFloat("_BumpScale", relief);
            material.EnableKeyword("_NORMALMAP");
        }
        return material;
    }

    private GameObject Prop(string resource, Vector3 p, Vector3 scale, Quaternion rotation)
    {
        var asset = Resources.Load<GameObject>("UsedCarDealer/" + resource);
        if (asset == null) return null;
        var instance = Instantiate(asset, transform, false);
        instance.name = resource;
        instance.transform.SetLocalPositionAndRotation(p, rotation);
        instance.transform.localScale = scale;
        return instance;
    }

    private Material Glazing()
    {
        var material = new Material(Resources.Load<Shader>("UsedCarDealer/ShowroomGlass")) { name = "Durchsichtiges Showroomglas" };
        materials.Add(material);
        return material;
    }

    private static Color Colour(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

    private NeonPilotBatch Batch(Material material)
    {
        if (!batches.TryGetValue(material, out var batch))
            batches.Add(material, batch = new NeonPilotBatch(transform, material.name, material));
        return batch;
    }

    private static void BothSides(NeonPilotBatch batch, Vector3 a, Vector3 b, Vector3 c)
    {
        batch.Triangle(a, b, c);
        batch.Triangle(c, b, a);
    }

    private void Box(string name, Material material, float x, float y, float z, float w, float h, float d, bool solid = false)
    {
        var center = new Vector3(x, y, z);
        var size = new Vector3(w, h, d);
        Batch(material).Box(center, size);
        if (solid) Collider(name, center, size);
    }

    private void Rod(Material material, Vector3 a, Vector3 b, float radius) => Batch(material).Cylinder(a, b, radius, radius, 8);

    private void Beam(string name, Material material, Vector3 a, Vector3 b, float width, bool solid)
    {
        Rod(material, a, b, width * .5f);
        if (solid)
            Collider(name, (a + b) * .5f, new Vector3(Mathf.Abs(a.x - b.x) + width, width, Mathf.Abs(a.z - b.z) + width));
    }

    private void Collider(string name, Vector3 centre, Vector3 size)
    {
        var box = Child(name, solids).gameObject.AddComponent<BoxCollider>();
        box.center = centre;
        box.size = size;
    }

    private Transform Child(string name, Transform parent = null)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent != null ? parent : transform, false);
        return go.transform;
    }

    private void OnDestroy()
    {
        Font.textureRebuilt -= RefreshLetters;
        foreach (var material in materials)
            if (Application.isPlaying) Destroy(material);
            else DestroyImmediate(material);
    }
}

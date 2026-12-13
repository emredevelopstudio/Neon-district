using UnityEngine;

public sealed partial class NeonFontanellesHouse
{
    Material plaster, band, roof, glass, facadeGlass, frame, concrete, red, paving, wood, apartmentFloor, green, linen, diffuser, white, steel, soil, foliage, bark;
    Material epoxy, galvanised, signalRed, exitGreen, leaf, joint;
    Material SurfaceOr(string name, Material fallback) { var m = Surface(name); return m != null ? m : fallback; }
    Material Surface(string name) => Resources.Load<Material>("FontanellesHouse/Materials/" + name);
    GameObject Box(string name, Vector3 p, Vector3 size, Material m, bool solid = true, Transform owner = null)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = name;
        g.transform.SetParent(owner != null ? owner : transform, false);
        g.transform.localPosition = p; g.transform.localScale = size;
        g.GetComponent<Renderer>().sharedMaterial = m;
        if (m == apartmentFloor && m != null)
        {
            var mesh = Instantiate(g.GetComponent<MeshFilter>().sharedMesh); mesh.name = "Fontanelles continuous timber floor";
            var vertices = mesh.vertices; var uv = new Vector2[vertices.Length];
            for (int i = 0; i < vertices.Length; i++) uv[i] = new Vector2((p.x + vertices[i].x * size.x) / 1.6f, (p.z + vertices[i].z * size.z) / 1.6f);
            mesh.uv = uv; g.GetComponent<MeshFilter>().sharedMesh = mesh;
        }
        if (m == glass) g.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (!solid) Remove(g.GetComponent<Collider>());
        g.isStatic = solid && owner == null;
        return g;
    }
    static void Remove(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
    GameObject Round(string name, Vector3 p, Vector3 scale, Material m, PrimitiveType type = PrimitiveType.Cylinder, bool solid = true)
    {
        var g = GameObject.CreatePrimitive(type); g.name = name; g.transform.SetParent(transform, false);
        g.transform.localPosition = p; g.transform.localScale = scale; g.GetComponent<Renderer>().sharedMaterial = m;
        if (!solid) Remove(g.GetComponent<Collider>());
        return g;
    }
    void Pipe(string name, Vector3 a, Vector3 b, float radius, Material m)
    {
        var g = Round(name, (a + b) * .5f, new Vector3(radius * 2, Vector3.Distance(a, b) * .5f, radius * 2), m, solid: false);
        g.transform.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
    }
    public void BuildArchitecture()
    {
        plaster = Surface("Cream plaster"); band = Surface("Terracotta bands"); roof = Surface("Weathered flat roof"); glass = Surface("Window glass");
        facadeGlass = Surface("Facade glazing");
        frame = Surface("Dark frames"); concrete = Surface("Concrete"); red = Surface("Garage red");
        wood = Surface("Wood"); green = Surface("Olive upholstery"); linen = Surface("Warm linen"); diffuser = Surface("Lamp diffuser"); white = Surface("Warm white");
        apartmentFloor = Surface("Pale timber floor");
        steel = Surface("Steel"); soil = Surface("Soil"); foliage = Surface("Foliage"); bark = Surface("Palm bark"); paving = Surface("Reddish paving");
        epoxy = SurfaceOr("Garage epoxy floor", concrete); galvanised = SurfaceOr("Galvanised duct", steel);
        signalRed = SurfaceOr("Signal red", red); exitGreen = SurfaceOr("Exit sign green", diffuser);
        leaf = SurfaceOr("Indoor leaf", foliage); joint = SurfaceOr("Ceiling joint", white);
        transform.SetPositionAndRotation(Origin, Rotation);
        var anchors = new GameObject("Parking anchors").transform; anchors.SetParent(transform, false);
        parkingAnchors = new Transform[Capacity];
        for (int i = 0; i < Capacity; i++)
        {
            var anchor = new GameObject("Stellplatz " + (i + 1).ToString("00")).transform;
            anchor.SetParent(anchors, false); anchor.localPosition = new Vector3(5.5f + i * 4.2f, .04f, 3.5f);
            anchor.localRotation = Quaternion.Euler(0, 180, 0); parkingAnchors[i] = anchor;
        }
        var support = Box("Fontanelles garage floor", new Vector3(0, -.14f, 0), new Vector3(26.4f, .36f, 16.4f), concrete);
        Remove(support.GetComponent<MeshRenderer>()); Remove(support.GetComponent<MeshFilter>());
        // Sealed, lightly glossy floor as in the TDU2 garage capture.
        foreach (float x in new[] { -6.6f,6.6f }) foreach (float z in new[] { -4.1f,4.1f })
            Box("Garage slab quadrant", new Vector3(x,-.14f,z),new Vector3(13.2f,.36f,8.2f),epoxy,false);
        // Four original rows. The top apartment is fully open behind real glass.
        for (int level = 0; level < 4; level++)
        {
            float y = level * 3.25f;
            Box("Orange horizontal facade band " + level, new Vector3(0, y + 3.09f, -8), new Vector3(26.4f, .38f, .4f), band);
            Box("Rear facade band " + level, new Vector3(0, y + 3.09f, 8), new Vector3(26.4f, .38f, .4f), band);
            foreach (float x in new[] { -13f, 13f })
            {
                Box("Side orange ribbon", new Vector3(x, y + 3.09f, 0), new Vector3(.4f, .38f, 16), band);
                for (int bay = 0; bay < 3; bay++)
                    WindowSide(x, -16f / 3 + bay * 16f / 3, y, 4.69f);
                for (int bay = 0; bay < 4; bay++)
                {
                    if (x < 0 && level == 0 && bay == 1) continue;
                    Box("Side cream pier", new Vector3(x, y + 1.5f, -8 + bay * 5.33f), new Vector3(.26f, 3, .65f), plaster);
                }
            }
            // Front matches the wide panes / cream panels / narrow vertical axis.
            WindowFront(-9.15f, y, 7.7f, -8);
            WindowFront(10.55f, y, 4.9f, -8);
            CreamWithSlit(-3.55f, 3.5f, y, -8, -4.1f);
            CreamWithSlit(6.45f, 3.3f, y, -8, 6f);
            WindowFront(-1, y, 1.6f, -8);
            if (level == 0)
            {
                WindowFront(.8f, y, 1.6f, -7.72f);
                Box("Entry cream left", new Vector3(-.1f, 1.5f, -8), new Vector3(.2f, 3, .24f), plaster);
                Box("Entry cream right", new Vector3(1.9f, 1.5f, -8), new Vector3(.6f, 3, .24f), plaster);
            }
            else Box("Central cream pier", new Vector3(1, y + 1.5f, -8), new Vector3(2.4f, 3, .24f), plaster);
            WindowFront(2.7f, y, 1f, -7.72f);
            WindowFront(4f, y, 1.6f, -8);
            Box("Central recessed reveal", new Vector3(2.2f, y + 1.5f, -7.85f), new Vector3(.1f, 3, .6f), band);
            Box("Central recessed right reveal", new Vector3(3.2f, y + 1.5f, -7.85f), new Vector3(.1f, 3, .6f), band);
            // Unseen rear uses the same material language, explicitly reconstructed.
            for (int bay = 0; bay < 4; bay++) WindowFront(-9.75f + 6.5f * bay, y, 5.65f, 8);
            for (int bay = 0; bay < 5; bay++) Box("Rear cream pier", new Vector3(-13 + bay * 6.5f, y + 1.5f, 8), new Vector3(.85f, 3, .24f), plaster);
            if (level > 0) BuildClosedFloor(y);
        }
        Box("Original flat roof slab", new Vector3(0, 13.12f, 0), new Vector3(26.4f, .22f, 16.4f), roof);
        Box("Apartment pale ceiling",new Vector3(0,12.99f,0),new Vector3(26,.04f,16),white);
        foreach (float z in new[] { -8.205f,8.205f }) Box("Orange roof coping",new Vector3(0,13.12f,z),new Vector3(26.45f,.22f,.06f),band);
        foreach (float x in new[] { -13.205f,13.205f }) Box("Orange roof side coping",new Vector3(x,13.12f,0),new Vector3(.06f,.22f,16.4f),band);
        // Roof coping, no invented pitched roof or extra storey.
        Box("Front stone plinth left", new Vector3(-6.6f, .36f, -8.18f), new Vector3(12.5f, .72f, .24f), plaster);
        Box("Front stone plinth right", new Vector3(7.7f, .36f, -8.18f), new Vector3(10.6f, .72f, .24f), plaster);
        BuildGarage(); BuildApartment(); BuildGrounds();
    }
    void WindowFront(float x, float y, float width, float z)
    {
        Box("Window base panel", new Vector3(x, y + .09f, z), new Vector3(width, .18f, .24f), plaster);
        Box("Window sill", new Vector3(x, y + .28f, z), new Vector3(width, .22f, .24f), plaster);
        Box("Window header", new Vector3(x, y + 2.84f, z), new Vector3(width, .2f, .24f), plaster);
        Box("Blue-grey broad glass", new Vector3(x, y + 1.56f, z), new Vector3(width, 2.36f, .045f), y < 9 || x > 2.5f ? facadeGlass : glass);
        foreach (float side in new[] { -1f, 1f }) Box("Window jamb", new Vector3(x + side * (width / 2 - .035f), y + 1.56f, z), new Vector3(.07f, 2.4f, .14f), frame);
    }
    void WindowSide(float x, float z, float y, float width)
    {
        // The left ground-floor bay is the garage opening, not a glass barrier.
        if (x < 0 && y < 1 && z < 2) return;
        Box("Side window base", new Vector3(x, y + .09f, z), new Vector3(.25f, .18f, width), plaster);
        Box("Side glass", new Vector3(x, y + 1.56f, z), new Vector3(.045f, 2.36f, width), y < 9 || x > 0 ? facadeGlass : glass);
        Box("Side sill", new Vector3(x, y + .28f, z), new Vector3(.25f, .22f, width), plaster);
        Box("Side header", new Vector3(x, y + 2.84f, z), new Vector3(.25f, .2f, width), plaster);
    }
    void CreamWithSlit(float x, float width, float y, float z, float slit)
    {
        float left = x - width / 2, right = x + width / 2, half = .12f;
        Box("Cream panel foot", new Vector3(x, y + .1f, z), new Vector3(width, .2f, .24f), plaster);
        Box("Cream panel left", new Vector3((left + slit - half) / 2, y + 1.55f, z), new Vector3(slit - half - left, 2.7f, .24f), plaster);
        Box("Cream panel right", new Vector3((right + slit + half) / 2, y + 1.55f, z), new Vector3(right - slit - half, 2.7f, .24f), plaster);
        Box("Cream below slit", new Vector3(slit, y + .57f, z), new Vector3(.24f, .8f, .24f), plaster);
        Box("Cream above slit", new Vector3(slit, y + 2.495f, z), new Vector3(.24f, .81f, .24f), plaster);
        Box("Narrow slit window", new Vector3(slit, y + 1.53f, z), new Vector3(.24f, 1.12f, .06f), glass);
    }
    void BuildClosedFloor(float y)
    {
        Material floor=y>9?apartmentFloor:concrete;
        foreach(float x in new[]{-6.6f,6.6f})foreach(float z in new[]{-4.1f,4.1f})
            Box("Closed storey slab",new Vector3(x,y-.12f,z),new Vector3(13.2f,.24f,8.2f),floor);
    }
    void BuildGarage()
    {
        // Interior lining leaves both the doorway and pedestrian entrance open.
        Box("Garage rear concrete", new Vector3(0, 1.5f, 7.72f), new Vector3(25.5f, 3, .22f), concrete);
        Box("Garage right concrete", new Vector3(12.72f, 1.5f, 0), new Vector3(.22f, 3, 15.5f), concrete);
        foreach (var segment in new[] { new Vector2(-6.44f, 12.72f), new Vector2(7.225f, 11.15f) })
        {
            Box("Garage front concrete", new Vector3(segment.x, 1.5f, -7.69f), new Vector3(segment.y, 3, .18f), concrete);
            Box("Garage front red base", new Vector3(segment.x, .52f, -7.58f), new Vector3(segment.y, 1.04f, .06f), red);
            Box("Garage front white stripe", new Vector3(segment.x, 1.08f, -7.53f), new Vector3(segment.y, .1f, .07f), white);
        }
        foreach (float z in new[] { -6.55f, 4.55f }) Box("Garage entrance pier", new Vector3(-12.72f, 1.5f, z), new Vector3(.24f, 3, z < 0 ? 2.5f : 6.5f), concrete);
        foreach (float z in new[] { -5.175f, 1.175f }) Box("Garage portal jamb", new Vector3(-13, 1.5f, z), new Vector3(.35f, 3, .25f), concrete);
        Box("Garage portal lintel", new Vector3(-13, 2.94f, -2), new Vector3(.35f, .25f, 6.6f), concrete);
        Box("Red rear wall base", new Vector3(0, .52f, 7.58f), new Vector3(25.2f, 1.04f, .06f), red);
        Box("White rear divider", new Vector3(0, 1.08f, 7.53f), new Vector3(25.2f, .1f, .07f), white);
        Box("Red right base", new Vector3(12.57f, .52f, 0), new Vector3(.07f, 1.04f, 15.2f), red);
        Box("White right divider", new Vector3(12.53f, 1.08f, 0), new Vector3(.07f, .1f, 15.2f), white);
        Box("Red aisle edge", new Vector3(2.85f, .043f, 1.1f), new Vector3(1.3f, .006f, 12.7f), red, false);
        for (int i = 0; i < Capacity; i++)
        {
            float x = 5.5f + i * 4.2f;
            foreach (float dx in new[] { -1.9f, 1.9f }) Box("Bay " + (i + 1) + " boundary", new Vector3(x + dx, .047f, 3.5f), new Vector3(.075f, .006f, 6.4f), white, false);
            Box("Bay " + (i + 1) + " rear stop line", new Vector3(x, .047f, 6.7f), new Vector3(3.8f, .006f, .075f), white, false);
        }
        foreach (float z in new[] { -.2f, 6.5f })
        {
            Box("Concrete pillar", new Vector3(2.7f, 1.5f, z), new Vector3(.55f, 3, .55f), concrete);
            Box("Red pillar base", new Vector3(2.7f, .5f, z), new Vector3(.57f, 1, .57f), red);
            Box("Pillar white stripe", new Vector3(2.7f, 1.1f, z), new Vector3(.58f, .1f, .58f), white);
        }
        foreach (float z in new[] { -5.8f, .9f, 7.05f }) Pipe("Ceiling service pipe", new Vector3(-12, 2.88f, z), new Vector3(12, 2.88f, z), .055f, steel);
        for (int i = 0; i < 4; i++) foreach (float z in new[] { -2f,4.5f })
        {
            float x = -9 + i * 6;
            Pipe("Lamp suspension", new Vector3(x, 3, z), new Vector3(x, 2.66f, z), .015f, frame);
            // Industrial cone shades with a lit opal disc, as in the reference garage.
            ConeShade(new Vector3(x, 2.66f, z));
            Round("Garage diffuser",new Vector3(x,2.392f,z),new Vector3(.5f,.008f,.5f),diffuser,solid:false);
            var light = Lamp("Garage light", new Vector3(x, 2.36f, z), new Color(.9f, .94f, 1), 10f, 10.5f);
            light.type = LightType.Spot; light.spotAngle = 130; light.innerSpotAngle = 85;
            light.transform.localRotation = Quaternion.Euler(90,0,0);
        }
        // Direct apartment access, with no hallway or staircase behind it.
        PassageDoor("Garage apartment portal",new Vector3(-5.65f,0,7.4f),1.3f,0,true,steel);
        Box("Apartment portal header",new Vector3(-5,2.38f,7.36f),new Vector3(1.45f,.16f,.08f),frame);
        var g = new GameObject("Garage shutter"); gate = g.transform; gate.SetParent(transform, false); gate.localPosition = new Vector3(0, 3.2f, 0);
        gate.localScale = new Vector3(1, .02f, 1);
        Box("Overhead door", new Vector3(-13, 1.4f, -2), new Vector3(.16f, 2.8f, 6.1f), steel, true, gate);
        for (int n = 1; n < 8; n++) Box("Shutter seam", new Vector3(-13.1f, n * .35f, -2), new Vector3(.025f, .018f, 6.1f), frame, false, gate);
        GarageFinish();
    }
    // Reference garage details (TDU2 garage capture): ventilation ducts,
    // concrete beams over the column line, formwork joints, safety fittings.
    // All ceiling and wall dressing is visual only; it never blocks a car.
    void GarageFinish()
    {
        foreach (float z in new[] { -4.6f, 5.45f })
        {
            Pipe("Garage ventilation duct", new Vector3(-12.5f, 2.72f, z), new Vector3(12.5f, 2.72f, z), .26f, galvanised);
            for (float x = -11; x <= 11.1f; x += 3.1f)
            {
                Box("Duct hanger cradle", new Vector3(x, 2.447f, z), new Vector3(.05f, .025f, .64f), frame, false);
                foreach (float dz in new[] { -.31f, .31f })
                    Box("Duct hanger rod", new Vector3(x, 2.73f, z + dz), new Vector3(.02f, .56f, .02f), frame, false);
            }
            for (float x = -12.4f; x <= 12.5f; x += 2.2f) Round("Duct seam ring", new Vector3(x, 2.72f, z), new Vector3(.535f, .02f, .535f), galvanised, solid: false).transform.localRotation = Quaternion.Euler(0, 0, 90);
            foreach (float x in new[] { -6.9f, 2f, 8.5f })
                Box("Duct outlet grille", new Vector3(x, 2.45f, z), new Vector3(.62f, .02f, .32f), frame, false);
        }
        foreach (float z in new[] { -.2f, 6.5f })
            Box("Garage ceiling beam", new Vector3(0, 2.81f, z), new Vector3(25.2f, .4f, .45f), concrete, false);
        // Formwork joints on the upper concrete walls (above the white stripe).
        for (float x = -11.25f; x < 12.6f; x += 2.5f)
            Box("Rear wall formwork joint", new Vector3(x, 2.07f, 7.6f), new Vector3(.025f, 1.86f, .02f), frame, false);
        for (float z = -5.75f; z < 7.6f; z += 2.5f)
            Box("Side wall formwork joint", new Vector3(12.6f, 2.07f, z), new Vector3(.02f, 1.86f, .025f), frame, false);
        Box("Rear wall formwork line", new Vector3(0, 2.25f, 7.6f), new Vector3(25.2f, .02f, .02f), frame, false);
        Box("Side wall formwork line", new Vector3(12.6f, 2.25f, 0), new Vector3(.02f, .02f, 15.2f), frame, false);
        // Wheel stops at the rear of both bays; decorative, cars are parked by anchor.
        for (int i = 0; i < Capacity; i++)
            foreach (float dx in new[] { -.75f, .75f })
                Box("Bay wheel stop", new Vector3(5.5f + i * 4.2f + dx, .07f, 6.35f), new Vector3(.75f, .1f, .16f), white, false);
        // Fire extinguishers and an emergency sign beside the apartment door.
        foreach (var p in new[] { new Vector3(-7.1f, 0, 7.42f), new Vector3(12.42f, 0, -6.6f) })
        {
            bool side = p.x > 12;
            Round("Fire extinguisher body", p + new Vector3(0, .55f, 0), new Vector3(.17f, .25f, .17f), signalRed, solid: false);
            Round("Fire extinguisher cap", p + new Vector3(0, .83f, 0), new Vector3(.09f, .04f, .09f), frame, solid: false);
            Box("Fire extinguisher bracket", p + new Vector3(side ? .1f : 0, .62f, side ? 0 : .1f), new Vector3(side ? .02f : .12f, .3f, side ? .12f : .02f), frame, false);
            Box("Fire point sign", p + new Vector3(side ? .13f : 0, 1.35f, side ? 0 : .13f), new Vector3(side ? .01f : .3f, .3f, side ? .3f : .01f), signalRed, false);
        }
        // Soft bounce from the pale floor: lifts the concrete ceiling and upper
        // walls the way the reference garage reads, without shadows.
        // Lower priority than the pendant spots under the per-object light limit.
        foreach (float x in new[] { -4.5f, 6.5f }) Lamp("Garage ceiling bounce", new Vector3(x, 1.4f, 1.5f), new Color(.86f, .9f, .96f), 2f, 10f).renderMode = LightRenderMode.Auto;
        Box("Emergency exit sign", new Vector3(-5, 2.62f, 7.53f), new Vector3(.42f, .16f, .03f), exitGreen, false);
        Box("Emergency exit sign housing", new Vector3(-5, 2.62f, 7.56f), new Vector3(.46f, .2f, .03f), white, false);
        var probe = new GameObject("Garage reflection probe").AddComponent<ReflectionProbe>();
        probe.transform.SetParent(transform, false); probe.transform.localPosition = new Vector3(0, 1.4f, 0);
        probe.size = new Vector3(25.4f, 3.1f, 15.4f); probe.center = new Vector3(0, .1f, 0); probe.boxProjection = true;
        probe.resolution = 256; probe.hdr = true; probe.importance = 2; probe.blendDistance = .3f;
        probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Baked;
    }
    void ConeShade(Vector3 top)
    {
        const int sides = 28;
        var vertices = new System.Collections.Generic.List<Vector3>(); var triangles = new System.Collections.Generic.List<int>();
        Vector2[] profile = { new Vector2(.06f, 0), new Vector2(.1f, -.04f), new Vector2(.24f, -.18f), new Vector2(.3f, -.27f) };
        // Outer and inner skin, so the lit underside is not back-face culled.
        for (int skin = 0; skin < 2; skin++)
        {
            int first = vertices.Count;
            for (int ring = 0; ring < profile.Length; ring++) for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2 / sides, r = profile[ring].x * (skin == 0 ? 1 : .97f);
                vertices.Add(new Vector3(Mathf.Cos(a) * r, profile[ring].y, Mathf.Sin(a) * r));
                if (ring < profile.Length - 1 && i < sides)
                {
                    int n = first + ring * (sides + 1) + i;
                    if (skin == 0) { triangles.Add(n); triangles.Add(n + 1); triangles.Add(n + sides + 1); triangles.Add(n + 1); triangles.Add(n + sides + 2); triangles.Add(n + sides + 1); }
                    else { triangles.Add(n); triangles.Add(n + sides + 1); triangles.Add(n + 1); triangles.Add(n + 1); triangles.Add(n + sides + 1); triangles.Add(n + sides + 2); }
                }
            }
        }
        var mesh = new Mesh { name = "Fontanelles industrial cone shade" }; mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
        MeshPart("Garage industrial pendant", top, mesh, steel, false);
    }
    Light Lamp(string name, Vector3 p, Color color, float intensity, float range)
    {
        var g = new GameObject(name); g.transform.SetParent(transform, false); g.transform.localPosition = p;
        var light = g.AddComponent<Light>(); light.type = LightType.Point; light.color = color; light.intensity = intensity; light.range = range;
        light.shadows = LightShadows.None; light.renderMode = LightRenderMode.ForcePixel;
        return light;
    }
    void BuildGrounds()
    {
        Box("Compact reddish forecourt", new Vector3(4.25f, -.12f, -15), new Vector3(40.5f, .3f, 14), paving);
        Box("Side access lane", new Vector3(-20, -.12f, -12), new Vector3(8, .3f, 36), concrete);
        Box("Road connection", new Vector3(-20, -.12f, -32.5f), new Vector3(8, .3f, 5), concrete);
        Box("Garage threshold apron", new Vector3(-14.5f, -.12f, -2), new Vector3(3, .3f, 6.6f), concrete);
        Box("Entrance stone walk", new Vector3(.7f, .025f, -15.1f), new Vector3(2.6f, .03f, 13.8f), plaster);
        foreach (float x in new[] { -26f, 26f }) Box("Low white boundary wall", new Vector3(x, .26f, -4), new Vector3(.25f, 1, 36), white);
        Box("Rear boundary wall", new Vector3(0, .26f, 14), new Vector3(52, 1, .25f), white);
        foreach (var segment in new[] { new Vector2(-25, 2), new Vector2(-8.3f, 15.4f), new Vector2(14, 24) })
            Box("Front boundary wall", new Vector3(segment.x, .26f, -22), new Vector3(segment.y, 1, .25f), white);
        foreach (float x in new[] { -9f, 11f })
        {
            Planter(new Vector3(x,0,-17));
            Palm(new Vector3(x, .26f, -17), 6.1f);
            foreach (float dx in new[] { -3f, 3f }) Agave(new Vector3(x+dx,.26f,-17));
            foreach(float dx in new[]{-3.2f,-1.8f,-.6f,.6f,1.8f,3.2f})foreach(float dz in new[]{-.8f,.8f})
                Shrub(new Vector3(x+dx,.26f,-17+dz));
        }
        Palm(new Vector3(20, -.2f, 8), 6.1f); Palm(new Vector3(-20, -.2f, 10), 5.8f);
        // The small entrance at the original central vertical glazing axis.
        Box("Entrance left orange jamb", new Vector3(-.35f, 1.15f, -8.3f), new Vector3(.27f, 2.3f, .45f), band);
        Box("Entrance right orange jamb", new Vector3(1.75f, 1.15f, -8.3f), new Vector3(.27f, 2.3f, .45f), band);
        // Front glazing is cut here so the player can actually walk through.
        foreach (var renderer in GetComponentsInChildren<Renderer>())
            if ((renderer.name == "Blue-grey broad glass" || renderer.name == "Window sill" || renderer.name == "Window base panel") && renderer.transform.localPosition.y < 2 && Mathf.Abs(renderer.transform.localPosition.x - .8f) < .01f)
                Remove(renderer.gameObject);
        PassageDoor("Main entrance door", new Vector3(.07f, 0, -7.72f), 1.46f);
        Box("Entrance transom frame", new Vector3(.8f, 2.315f, -7.72f), new Vector3(1.6f, .05f, .14f), frame);
        Box("Entrance transom glass", new Vector3(.8f, 2.54f, -7.72f), new Vector3(1.6f, .4f, .045f), facadeGlass);
        Lamp("Entrance warm light", new Vector3(.7f, 2.7f, -9), new Color(1, .78f, .55f), 1.4f, 6);
        GarageFrontage();
    }
    // Not visible in the TDU2 captures (supplementary design): the shutter is
    // framed in the facade's terracotta band language and lit from both sides.
    void GarageFrontage()
    {
        foreach (float z in new[] { -5.36f, 1.36f })
            Box("Garage portal terracotta frame", new Vector3(-13.2f, 1.47f, z), new Vector3(.08f, 2.94f, .2f), band, false);
        Box("Garage portal terracotta frame head", new Vector3(-13.2f, 3.0f, -2), new Vector3(.08f, .14f, 6.92f), band, false);
        foreach (float z in new[] { -5.36f, 1.36f })
        {
            Box("Garage portal wall lamp", new Vector3(-13.3f, 2.45f, z), new Vector3(.12f, .26f, .16f), frame, false);
            Box("Garage portal wall lamp glass", new Vector3(-13.37f, 2.42f, z), new Vector3(.02f, .16f, .1f), diffuser, false);
        }
        Lamp("Garage portal light", new Vector3(-14.2f, 2.6f, -2), new Color(1, .82f, .62f), 1.6f, 9);
        // Low warm uplights in the two front planters for the night view.
        foreach (float x in new[] { -9f, 11f })
        {
            Round("Palm uplight housing", new Vector3(x + .9f, .3f, -17.6f), new Vector3(.16f, .05f, .16f), frame, solid: false);
            Round("Palm uplight lens", new Vector3(x + .9f, .356f, -17.6f), new Vector3(.12f, .008f, .12f), diffuser, solid: false);
            var up = Lamp("Palm uplight", new Vector3(x + .9f, .5f, -17.6f), new Color(1, .84f, .62f), 6f, 9);
            up.type = LightType.Spot; up.spotAngle = 70; up.innerSpotAngle = 40;
            up.transform.localRotation = Quaternion.LookRotation(new Vector3(-.9f, 6.1f, .6f).normalized);
        }
    }
    void Planter(Vector3 p)
    {
        const int count=34; var outer=new Vector2[count]; var inner=new Vector2[count];
        for(int i=0;i<count;i++)
        {
            bool right=i<17;float a=(right?-90:90)+(i%17)*180f/16;
            var radial=new Vector2(Mathf.Cos(a*Mathf.Deg2Rad),Mathf.Sin(a*Mathf.Deg2Rad));
            var center=new Vector2(right?2.9f:-2.9f,0);outer[i]=center+radial*1.85f;inner[i]=center+radial*1.65f;
        }
        var vertices=new System.Collections.Generic.List<Vector3>();var triangles=new System.Collections.Generic.List<int>();
        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        { int n=vertices.Count;vertices.Add(a);vertices.Add(b);vertices.Add(c);vertices.Add(d);triangles.Add(n);triangles.Add(n+1);triangles.Add(n+2);triangles.Add(n);triangles.Add(n+2);triangles.Add(n+3); }
        Vector3 At(Vector2 q,float y)=>new Vector3(q.x,y,q.y);
        for(int i=0;i<count;i++)
        {
            int j=(i+1)%count;
            Quad(At(outer[i],.03f),At(outer[i],.28f),At(outer[j],.28f),At(outer[j],.03f));
            Quad(At(outer[i],.28f),At(inner[i],.28f),At(inner[j],.28f),At(outer[j],.28f));
            Quad(At(inner[i],.28f),At(inner[i],.03f),At(inner[j],.03f),At(inner[j],.28f));
            Quad(At(inner[i],.03f),At(outer[i],.03f),At(outer[j],.03f),At(inner[j],.03f));
        }
        var mesh=new Mesh{name="Fontanelles curved planter curb"};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
        MeshPart("Plant island curved curb",p,mesh,white,true);
        vertices.Clear();triangles.Clear();
        vertices.Add(new Vector3(0,.26f,0));
        foreach(var q in inner)vertices.Add(At(q,.26f));
        for(int i=0;i<count;i++){triangles.Add(0);triangles.Add((i+1)%count+1);triangles.Add(i+1);}
        mesh=new Mesh{name="Fontanelles planter soil"};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
        MeshPart("Plant island soil",p,mesh,soil,true);
    }
    void MeshPart(string name,Vector3 position,Mesh mesh,Material material,bool solid)
    {
        var g=new GameObject(name);g.transform.SetParent(transform,false);g.transform.localPosition=position;
        g.AddComponent<MeshFilter>().sharedMesh=mesh;g.AddComponent<MeshRenderer>().sharedMaterial=material;
        if(solid)g.AddComponent<MeshCollider>().sharedMesh=mesh;
    }
    void Agave(Vector3 p)
    {
        var vertices=new System.Collections.Generic.List<Vector3>();var triangles=new System.Collections.Generic.List<int>();
        for(int leaf=0;leaf<12;leaf++)
        {
            float a=leaf*2.4f;var forward=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));var side=Vector3.Cross(Vector3.up,forward);
            int first=vertices.Count;
            for(int n=0;n<=4;n++)
            {
                float t=n/4f,width=Mathf.Sin(t*Mathf.PI)*.13f;
                Vector3 c=forward*(t*.85f)+Vector3.up*(Mathf.Sin(t*Mathf.PI*.6f)*(.45f+(leaf%3)*.1f));
                vertices.Add(c-side*width);vertices.Add(c+side*width);
                if(n<4){int v=first+n*2;triangles.Add(v);triangles.Add(v+2);triangles.Add(v+1);triangles.Add(v+1);triangles.Add(v+2);triangles.Add(v+3);}
            }
        }
        var mesh=new Mesh{name="Fontanelles agave planting"};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
        MeshPart("Ground foliage agave",p,mesh,foliage,false);
    }
    void Palm(Vector3 p, float height)
    {
        // Canary date palm proportions: a stout, slightly tapering trunk with
        // stepped leaf-base scars and a dense crown knob below the fronds.
        Round("Palm trunk", p + Vector3.up * height / 2, new Vector3(.56f, height / 2, .56f), bark);
        for(float y=.25f;y<height-.2f;y+=.28f)
        {
            float r=Mathf.Lerp(.62f,.5f,y/height);
            Round("Palm bark ring",p+Vector3.up*y,new Vector3(r,.07f,r),bark,solid:false);
        }
        Round("Palm crown knob",p+Vector3.up*(height-.05f),new Vector3(.95f,.7f,.95f),bark,PrimitiveType.Sphere,false);
        for(int stub=0;stub<10;stub++)
        {
            float a=stub*Mathf.PI*2/10+.3f;var dir=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
            Pipe("Palm frond stub",p+Vector3.up*(height-.25f)+dir*.25f,p+Vector3.up*(height-.6f)+dir*.62f,.045f,bark);
        }
        // Individually curved fronds; original geometry, no extracted game asset.
        for (int leaf = 0; leaf < 45; leaf++)
        {
            int tier=leaf/15;
            float angle = (leaf%15) * Mathf.PI * 2 / 15 + tier*.21f;
            Vector3 forward = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            Vector3 sideways = Vector3.Cross(Vector3.up, forward);
            var vertices = new System.Collections.Generic.List<Vector3>();
            var triangles = new System.Collections.Generic.List<int>();
            float length=tier==0?4.6f:tier==1?3.9f:3.1f;
            float rise=tier==0?.7f:tier==1?1.8f:3.4f, drop=tier==0?2.4f:tier==1?1.2f:.3f;
            Vector3 Center(float t) => p + Vector3.up * (height + Mathf.Sin(t * Mathf.PI*.75f) * rise - t * drop) + forward * (t * length);
            for (int n = 0; n < 9; n++)
            {
                float t = n / 8f, width = .018f * (1 - t) + .003f;
                Vector3 center = Center(t);
                vertices.Add(center - sideways * width); vertices.Add(center + sideways * width);
                if (n < 8) { int v = n * 2; triangles.Add(v); triangles.Add(v+2); triangles.Add(v+1); triangles.Add(v+1); triangles.Add(v+2); triangles.Add(v+3); }
            }
            // Feathered date-palm leaflets match the reference crowns. Broad
            // solid blades would produce the silhouette of a different plant.
            for (int rib = 0; rib < 30; rib++) foreach (float side in new[] { -1f,1f })
            {
                float t = .04f + rib * .0318f, width = Mathf.Sin(t * Mathf.PI) * 1.0f + .08f;
                Vector3 center = Center(t);
                Vector3 tip = center + sideways * (side * width) + forward * .35f - Vector3.up * .15f;
                int v = vertices.Count;
                vertices.Add(center-forward*.1f);vertices.Add(center+forward*.1f);
                vertices.Add(tip+forward*.045f);vertices.Add(tip-forward*.045f);
                triangles.Add(v);triangles.Add(v+1);triangles.Add(v+2);triangles.Add(v);triangles.Add(v+2);triangles.Add(v+3);
            }
            var mesh = new Mesh { name = "Fontanelles palm frond" }; mesh.SetVertices(vertices); mesh.SetTriangles(triangles,0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var g = new GameObject("Palm frond"); g.transform.SetParent(transform, false); g.AddComponent<MeshFilter>().sharedMesh = mesh; g.AddComponent<MeshRenderer>().sharedMaterial = foliage;
        }
    }
    void Shrub(Vector3 p)
    {
        var vertices=new System.Collections.Generic.List<Vector3>();var triangles=new System.Collections.Generic.List<int>();
        for(int i=0;i<96;i++)
        {
            float a=i*2.399963f,r=.62f*Mathf.Sqrt((i+.5f)/96);
            Vector3 center=new Vector3(Mathf.Cos(a)*r,.12f+.3f*(1-r/.7f)+.08f*Mathf.Sin(i*1.7f),Mathf.Sin(a)*r);
            Vector3 along=new Vector3(Mathf.Cos(a+.5f),.3f,Mathf.Sin(a+.5f))*.15f;
            Vector3 across=Vector3.Cross(along,Vector3.up).normalized*.065f;
            int n=vertices.Count;vertices.Add(center-along);vertices.Add(center+across);vertices.Add(center+along);vertices.Add(center-across);
            triangles.Add(n);triangles.Add(n+1);triangles.Add(n+2);triangles.Add(n);triangles.Add(n+2);triangles.Add(n+3);
        }
        var mesh=new Mesh{name="Fontanelles low shrub leaves"};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
        MeshPart("Ground foliage low shrub",p,mesh,foliage,false);
    }
}

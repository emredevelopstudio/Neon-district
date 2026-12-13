using UnityEngine;

// Three small roadside objects use project materials. Only objects within walking
// distance of a player who has unlocked the chapter have a live GameObject.
internal sealed class NeonSceneMeeting
{
    readonly Transform owner;
    readonly GameObject[] places = new GameObject[3];
    GameObject yard;
    Transform lid;
    internal Transform Handle { get; private set; }
    internal bool CoverOpened => lid != null && Quaternion.Angle(lid.localRotation, Quaternion.identity) >= 95;
    internal static Vector3 CluePosition => NeonSceneAwakens.RelayBay + East * 6;

    internal NeonSceneMeeting(Transform owner) { this.owner = owner; }

    static readonly Vector3 RelayMouth = new Vector3(2060, .025f, -3400);
    internal static readonly Vector3 East = new Vector3(.9925f, 0, .1225f).normalized;
    internal static readonly Vector3 North = new Vector3(-East.z, 0, East.x);
    internal static Vector3 Yard(float east, float north) => RelayMouth + East * east + North * north;
    internal static Vector3 GateIn => new Vector3(2059.835f, .025f, -3398.257f);
    internal static Vector3 GateOut => new Vector3(2060.2642f, .025f, -3401.7307f);
    // Cross sections of the small works yard measured against the real blind end.
    // Coordinates are kept clear of the existing trunks on both sides.
    static readonly Vector3[] YardSections = {
        new Vector3(0,-3.49f,3.49f),new Vector3(4,-4.49f,12.5f),new Vector3(7,-8,16.4f),
        new Vector3(11,-10.5f,17f),new Vector3(16,-10.5f,16f),new Vector3(18,-8.6f,11.8f)};
    static Vector3 YardPoint(float station, float side) => Yard(-station, side);

    internal static bool OnRelayYard(Vector3 world)
    {
        Vector3 offset = world - RelayMouth;
        float along = Vector3.Dot(offset, -East);
        float side = Vector3.Dot(offset, North);
        if (along < 0 || along > YardSections[YardSections.Length - 1].x) return false;
        for (int i = 1; i < YardSections.Length; ++i)
        {
            var a = YardSections[i - 1]; var b = YardSections[i];
            if (along > b.x) continue;
            float t = Mathf.InverseLerp(a.x, b.x, along);
            return side >= Mathf.Lerp(a.y, b.y, t) && side <= Mathf.Lerp(a.z, b.z, t);
        }
        return false;
    }

    internal void StreamYard(Vector3 player)
    {
        bool near = (player - RelayMouth).sqrMagnitude < 175 * 175;
        if (!near)
        {
            if (yard != null) Object.Destroy(yard);
            yard = null;
            return;
        }
        if (yard != null) return;
        yard = new GameObject("Meldeposten 7 · befestigter Betriebshof");
        yard.transform.SetParent(owner, false);
        yard.transform.position = RelayMouth;
        var road = new NeonPilotBatch(yard.transform, "Asphaltanschluss Werkhof", NeonRoadSurface.Shared);
        var edge = new NeonPilotBatch(yard.transform, "Betonsockel Werkhof", NeonCity40.Material("MetalDark"));
        for (int i = 1; i < YardSections.Length; ++i)
        {
            var a = YardSections[i - 1]; var b = YardSections[i];
            Vector3 left = YardPoint(a.x, a.y), right = YardPoint(a.x, a.z);
            Vector3 nextLeft = YardPoint(b.x, b.y), nextRight = YardPoint(b.x, b.z);
            if (i == 1)
            {
                // Use the existing private-driveway clipper so the two collision surfaces
                // share the actual asphalt edge, including sub-metre endcap offsets.
                var mouth = new[] {left + East*.35f,right + East*.35f,nextRight,nextLeft};
                foreach (var polygon in NeonExactRoadWorld.ClipPrivateAccess(mouth))
                    for (int k = 1; k + 1 < polygon.Length; ++k)
                    {
                        var a0 = polygon[0]; var b0 = polygon[k]; var c0 = polygon[k+1];
                        if (Vector3.Cross(b0-a0,c0-a0).y < 0) { var swap=b0; b0=c0; c0=swap; }
                        road.Triangle(a0,b0,c0,.45f);
                    }
            }
            else road.UpQuad(left,right,nextRight,nextLeft,.45f);
            edge.Quad(left,nextLeft,nextLeft + Vector3.down * .31f,left + Vector3.down * .31f);
            edge.Quad(nextRight,right,right + Vector3.down * .31f,nextRight + Vector3.down * .31f);
            if (i == YardSections.Length - 1)
                edge.Quad(nextLeft,nextRight,nextRight + Vector3.down * .31f,nextLeft + Vector3.down * .31f);
        }
        var slab = road.Finish(false);
        slab.gameObject.AddComponent<MeshCollider>().sharedMesh = slab.GetComponent<MeshFilter>().sharedMesh;
        edge.Finish(false);
        var paint = new NeonPilotBatch(yard.transform, "Werkhof Stellflächen", NeonRoadSurface.WhitePaint);
        foreach (float z in new[] {2.2f,10.2f})
            foreach (float x in new[] {-15.25f,-12.15f})
            {
                Vector3 above = Vector3.up * .008f;
                paint.UpQuad(Yard(x-.045f,z-2.7f)+above,Yard(x-.045f,z+2.7f)+above,
                    Yard(x+.045f,z+2.7f)+above,Yard(x+.045f,z-2.7f)+above);
            }
        paint.Finish(false);
    }

    internal void UpdatePlaces(Vector3 player, int mission)
    {
        for (int i = 0; i < places.Length; ++i)
        {
            Vector3 point = Location(i);
            bool near = (player - point).sqrMagnitude < 95 * 95 && i < mission;
            if (near && places[i] == null) places[i] = Build(i, point);
            if (!near && places[i] != null)
            {
                Object.Destroy(places[i]);
                places[i] = null;
                if (i == 1) { lid = null; Handle = null; }
            }
        }
    }
    internal void MoveCover(bool open)
    {
        if (lid != null)
            lid.localRotation = Quaternion.RotateTowards(lid.localRotation,
                Quaternion.Euler(0, open ? 108 : 0, 0), 115 * Time.deltaTime);
    }
    internal void Dispose()
    {
        Clear();
        if (yard != null) Object.Destroy(yard);
        yard = null;
    }

    static Vector3 Location(int index)
    {
        if (index == 0) return NeonSceneAwakens.PaperBay + new Vector3(-4.1f, 0, 4.1f);
        if (index == 1) return CluePosition;
        return NeonSceneAwakens.FinishBay + new Vector3(-4.5f, 0, -4.5f);
    }

    GameObject Build(int index, Vector3 position)
    {
        position.y = NeonExactMapTerrain.RoadReferenceHeight(position.x, position.z);
        var root = new GameObject(index == 0 ? "Aushang der Spätschicht" :
            index == 1 ? "Schichtbuch · alter Meldekasten" : "Zeitkontrolle · Schichtrunde");
        root.transform.SetParent(owner, true);
        Quaternion orientation = index == 1 ? Quaternion.LookRotation(East,Vector3.up) :
            Quaternion.Euler(0,index == 0 ? -45 : -135,0);
        root.transform.SetPositionAndRotation(position, orientation);
        var steel = NeonCity40.Material("MetalDark");
        var porcelain = NeonRoadSurface.WhitePaint;
        var amber = NeonRoadSurface.YellowPaint;
        Part(root.transform, "Stahlfuß", new Vector3(0, .045f, 0), new Vector3(.48f, .09f, .35f), steel);
        Part(root.transform, "Pfosten", new Vector3(0, .76f, 0), new Vector3(.09f, 1.5f, .1f), steel);
        Part(root.transform, "Emailletafel", new Vector3(0, 1.58f, 0), new Vector3(1.15f, .83f, .14f), steel);
        Part(root.transform, "Kennstreifen", new Vector3(0, 1.94f, -.077f), new Vector3(1.04f, .046f, .015f), amber);
        Label(root.transform, index == 0 ? "SPÄTSCHICHT" : index == 1 ? "MELDEPOSTEN  7" : "SCHICHTRUNDE",
            new Vector3(0, 1.79f, -.079f), .071f);
        if (index == 1)
        {
            Part(root.transform, "Kartenfach", new Vector3(0, 1.48f, -.09f), new Vector3(.76f, .39f, .09f), porcelain);
            Label(root.transform, "SEITE B\nPFÖRTNER · TOR OST", new Vector3(0, 1.49f, -.145f), .046f, Color.black);
            lid = new GameObject("Klappe · linkes Scharnier").transform;
            lid.SetParent(root.transform, false);
            lid.localPosition = new Vector3(-.43f, 1.48f, -.17f);
            Part(lid, "Wetterdeckel", new Vector3(.43f, 0, 0), new Vector3(.86f, .47f, .045f), steel);
            Handle = Part(lid, "Griff", new Vector3(.73f, 0, -.044f), new Vector3(.07f, .11f, .06f), amber);
            Label(lid, "SCHICHTBUCH", new Vector3(.4f, .04f, -.027f), .046f);
        }
        else
        {
            Label(root.transform, index == 0 ? "TREFF NACH DIENSTSCHLUSS\nMIDNIGHT YARD  /  MITFAHRLISTE" : "ANKUNFT\nALLE WAGEN MELDEN",
                new Vector3(0, 1.47f, -.079f), .042f);
        }
        return root;
    }

    internal static GameObject BuildTapeTable(Transform owner, Vector3 point, out Transform lid)
    {
        var table = new GameObject("Seite B · Nikos Kassettenrekorder");
        table.transform.SetParent(owner, false);
        table.transform.SetPositionAndRotation(point, Quaternion.Euler(0, 180, 0));
        var dark = NeonCity40.Material("MetalDark");
        var pale = NeonRoadSurface.WhitePaint;
        var amber = NeonRoadSurface.YellowPaint;
        Part(table.transform, "Klappbock links", new Vector3(-.38f, .52f, 0), new Vector3(.07f, 1.04f, .42f), dark);
        Part(table.transform, "Klappbock rechts", new Vector3(.38f, .52f, 0), new Vector3(.07f, 1.04f, .42f), dark);
        Part(table.transform, "Ablage", new Vector3(0, 1.04f, 0), new Vector3(.93f, .07f, .5f), pale);
        Part(table.transform, "Rekordergehäuse", new Vector3(0, 1.15f, 0), new Vector3(.38f, .16f, .23f), dark);
        Part(table.transform, "Kassette", new Vector3(.035f, 1.237f, -.017f), new Vector3(.10f, .013f, .062f), pale);
        Part(table.transform, "Seite-B-Aufkleber", new Vector3(.035f, 1.246f, -.023f), new Vector3(.085f, .003f, .031f), amber);
        for (int i = 0; i < 4; i++)
            Part(table.transform, "Bedientaste", new Vector3(-.10f + .031f * i, 1.237f, -.088f), new Vector3(.023f, .013f, .02f), i == 0 ? amber : pale);
        lid = new GameObject("Kassettenfach · Scharnier").transform;
        lid.SetParent(table.transform, false);
        lid.localPosition = new Vector3(.035f, 1.254f, .039f);
        Part(lid, "Fachdeckel", new Vector3(0, 0, -.05f), new Vector3(.18f, .018f, .105f), dark);
        Label(table.transform, "SEITE B", new Vector3(0, .97f, -.253f), .071f);
        return table;
    }

    static Transform Part(Transform parent, string name, Vector3 local, Vector3 size, Material material)
    {
        var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obj.name = name;
        var collider = obj.GetComponent<Collider>();
        collider.enabled = false;
        Object.Destroy(collider);
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = local;
        obj.transform.localScale = size;
        obj.GetComponent<Renderer>().sharedMaterial = material;
        return obj.transform;
    }

    static void Label(Transform parent, string content, Vector3 position, float size, Color? color = null)
    {
        var go = new GameObject("Emailschrift");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        var label = go.AddComponent<TextMesh>();
        label.text = content;
        label.anchor = TextAnchor.MiddleCenter;
        label.alignment = TextAlignment.Center;
        label.fontSize = 64;
        label.characterSize = size * .12f;
        label.color = color ?? new Color(.93f, .92f, .84f);
        go.AddComponent<NeonAutobahnDepthText>().Configure(label);
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    internal void Clear()
    {
        for (int i = 0; i < places.Length; i++)
        {
            if (places[i] != null) Object.Destroy(places[i]);
            places[i] = null;
        }
        lid = null;
        Handle = null;
    }
}

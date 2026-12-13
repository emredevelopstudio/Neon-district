using UnityEngine;

public sealed partial class NeonFontanellesHouse
{
    const float A = ApartmentLevel;
    const float PartitionHeight = 3.27f;
    void Furnish(string name, Vector3 p, Vector3 size, Material m, bool solid = true)
    {
        var part = Box(name, p + Vector3.up * A, size, m, solid);
        if (name.Contains("cushion") || name.Contains("pillow") || name.Contains("upholstered") || name.Contains("rounded arm") || name.Contains("mattress") || name.Contains("bed cover"))
            SoftenBox(part, size, Mathf.Min(.08f, Mathf.Min(size.x, Mathf.Min(size.y, size.z)) * .3f));
    }
    void SoftenBox(GameObject part, Vector3 size, float radius)
    {
        const int subdivisions = 4;
        var vertices = new System.Collections.Generic.List<Vector3>(); var normals = new System.Collections.Generic.List<Vector3>();
        var uv = new System.Collections.Generic.List<Vector2>(); var triangles = new System.Collections.Generic.List<int>();
        Vector3 half = size * .5f, inner = half - Vector3.one * radius;
        Vector3[] faces = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        foreach (var normal in faces)
        {
            Vector3 u = Mathf.Abs(normal.y) > .5f ? Vector3.right : Vector3.up, v = Vector3.Cross(normal, u);
            int first = vertices.Count;
            for (int y = 0; y <= subdivisions; y++) for (int x = 0; x <= subdivisions; x++)
            {
                float a = x / (float)subdivisions, b = y / (float)subdivisions;
                Vector3 p = Vector3.Scale(normal * .5f + u * (a - .5f) + v * (b - .5f), size);
                Vector3 core = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                Vector3 n = (p - core).normalized, q = core + n * radius;
                vertices.Add(new Vector3(q.x / size.x, q.y / size.y, q.z / size.z)); normals.Add(Vector3.Scale(n, size).normalized); uv.Add(new Vector2(a, b));
                if (x < subdivisions && y < subdivisions)
                {
                    int i = first + y * (subdivisions + 1) + x;
                    triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + subdivisions + 1);
                    triangles.Add(i + 1); triangles.Add(i + subdivisions + 2); triangles.Add(i + subdivisions + 1);
                }
            }
        }
        var mesh = new Mesh { name = "Fontanelles soft furniture" }; mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        part.GetComponent<MeshFilter>().sharedMesh = mesh;
    }
    void BuildApartment()
    {
        // One corner apartment in the original four-storey block. The eastern
        // unit stays private; it is not a second oversized player living room.
        Furnish("Apartment entry wall front", new Vector3(-.55f,PartitionHeight/2,-3.95f),new Vector3(.18f,PartitionHeight,8.1f),plaster);
        Furnish("Apartment entry wall rear", new Vector3(-.55f,PartitionHeight/2,4.65f),new Vector3(.18f,PartitionHeight,6.7f),plaster);
        Furnish("Apartment entry lintel",new Vector3(-.55f,2.785f,.7f),new Vector3(.18f,.97f,1.2f),plaster);
        PassageDoor("Apartment entrance",new Vector3(-.55f,A,1.3f),1.2f,90,true);
        Furnish("Apartment door sealed backing",new Vector3(-.36f,PartitionHeight/2,.7f),new Vector3(.12f,PartitionHeight,1.6f),plaster);
        Furnish("Bedroom side partition",new Vector3(-7.5f,PartitionHeight/2,5.2f),new Vector3(.18f,PartitionHeight,5.6f),plaster);
        Furnish("Bedroom front left",new Vector3(-6.15f,PartitionHeight/2,2.4f),new Vector3(2.7f,PartitionHeight,.18f),plaster);
        Furnish("Bedroom front right",new Vector3(-2.125f,PartitionHeight/2,2.4f),new Vector3(3.15f,PartitionHeight,.18f),plaster);
        Furnish("Bedroom door lintel",new Vector3(-4.25f,2.785f,2.4f),new Vector3(1.1f,.97f,.18f),plaster);
        PassageDoor("Bedroom door",new Vector3(-4.8f,A,2.4f),1.1f);
        Furnish("Bathroom western partition",new Vector3(-3.9f,PartitionHeight/2,6.6f),new Vector3(.16f,PartitionHeight,2.8f),plaster);
        Furnish("Bathroom front left",new Vector3(-3.3f,PartitionHeight/2,5.2f),new Vector3(1.2f,PartitionHeight,.16f),plaster);
        Furnish("Bathroom front right",new Vector3(-1.075f,PartitionHeight/2,5.2f),new Vector3(1.05f,PartitionHeight,.16f),plaster);
        Furnish("Bathroom lintel",new Vector3(-2.15f,2.785f,5.2f),new Vector3(1.1f,.97f,.16f),plaster);
        PassageDoor("Bathroom door",new Vector3(-2.7f,A,5.2f),1.1f);
        // Reconstructed original dining group with six timber chairs.
        for(int i=0;i<3;i++)
        {
            float x=-5.45f+i*1.05f;
            Pipe("Green pendant cable",new Vector3(x,A+3.22f,-2.8f),new Vector3(x,A+2.34f,-2.8f),.008f,frame);
            PendantDome(new Vector3(x,A+2.06f,-2.8f));
            Round("Pendant diffuser",new Vector3(x,A+2.055f,-2.8f),new Vector3(.59f,.012f,.59f),diffuser,solid:false);
            Lamp("Dining warm light",new Vector3(x,A+2.02f,-2.8f),new Color(1,.86f,.68f),1.3f,5);
        }
        Furnish("Dining table top",new Vector3(-4.4f,.78f,-2.8f),new Vector3(3.2f,.12f,1.4f),apartmentFloor);
        foreach(float x in new[]{-5.72f,-3.08f})foreach(float z in new[]{-3.3f,-2.3f})
            Furnish("Table leg",new Vector3(x,.36f,z),new Vector3(.13f,.72f,.13f),wood);
        foreach(float x in new[]{-5.45f,-4.4f,-3.35f})foreach(float z in new[]{-3.95f,-1.65f})Chair(x,z,z>-2.8f?1:-1);
        Bowl(new Vector3(-4.6f,.9f,-2.8f));
        Vase(new Vector3(-3.95f,.84f,-2.8f));
        Plant(new Vector3(-6.2f,0,-6.5f),1.4f);
        // The reference shows a plain white round column, not a metal post.
        Round("Living room white column",new Vector3(-6.3f,A+1.615f,-1.5f),new Vector3(.32f,1.615f,.32f),white);
        ApartmentCeiling();
        int loungeStart = transform.childCount;
        Sofa(new Vector3(-5,0,-4.5f));
        foreach(float z in new[]{-5.25f,-3.7f})
        {
            Furnish("Green ottoman base",new Vector3(-8.2f,.15f,z),new Vector3(1.1f,.3f,1.1f),wood);
            Furnish("Green ottoman cushion",new Vector3(-8.2f,.36f,z),new Vector3(1.16f,.23f,1.16f),green);
        }
        // Shortened beside the L-shaped return of the sofa.
        Furnish("Low coffee table",new Vector3(-6.3f,.4f,-4.225f),new Vector3(.85f,.12f,1.95f),wood);
        Furnish("Coffee table support",new Vector3(-6.3f,.18f,-4.225f),new Vector3(.6f,.32f,1.5f),frame);
        Furnish("TV console",new Vector3(-10.5f,.33f,-4.4f),new Vector3(.8f,.66f,2.4f),wood);
        Furnish("Television frame",new Vector3(-10.5f,1.2f,-4.4f),new Vector3(.12f,1.1f,1.9f),frame);
        Furnish("Television dark screen",new Vector3(-10.42f,1.2f,-4.4f),new Vector3(.015f,.92f,1.72f),glass,false);
        Round("Arc lamp foot",new Vector3(-3.8f,A+.035f,-6.1f),new Vector3(.48f,.035f,.48f),steel);
        for(int i=0;i<12;i++)
        {
            Vector3 Pt(float f)=>new Vector3(-3.8f-2.6f*f*f,A+.08f+Mathf.Sin(f*1.7f)*2.4f,-6.1f);
            Pipe("Arc lamp curved stem",Pt(i/12f),Pt((i+1)/12f),.018f,steel);
        }
        Round("White arc lamp shade",new Vector3(-6.4f,A+2.35f,-6.1f),new Vector3(.55f,.28f,.55f),white,PrimitiveType.Sphere,false);
        Lamp("Living warm light",new Vector3(-6.4f,A+2.1f,-6.1f),new Color(1,.85f,.67f),1.5f,7);
        TransformPieces(loungeStart,new Vector3(-5,0,-4.5f),new Vector3(-9.1f,0,1.1f),-65);
        Furnish("Green sideboard",new Vector3(-3.55f,.52f,-7.55f),new Vector3(3.3f,1.04f,.55f),green);
        for(int i=0;i<4;i++)
        {
            float x=-4.78f+i*.82f;
            Furnish("Sideboard oak door",new Vector3(x,.49f,-7.255f),new Vector3(.75f,.88f,.035f),wood);
            Furnish("Sideboard handle",new Vector3(x+.25f,.82f,-7.225f),new Vector3(.025f,.12f,.04f),steel,false);
        }
        for(int i=0;i<5;i++)Round("Sideboard candle",new Vector3(-4.65f+i*.24f,A+1.14f,-7.55f),new Vector3(.1f,.1f,.1f),white,solid:false);
        Furnish("Kitchen mounting wall",new Vector3(-10.5f,PartitionHeight/2,7.84f),new Vector3(4.5f,PartitionHeight,.13f),plaster);
        for(int i=0;i<3;i++)
        {
            float x=-11.8f+i*1.15f;
            Furnish("Kitchen cabinet",new Vector3(x,.45f,7.2f),new Vector3(1.1f,.9f,1),wood);
            Furnish("Kitchen countertop",new Vector3(x,.94f,7.2f),new Vector3(1.15f,.08f,1.08f),plaster);
            Furnish("Kitchen handle",new Vector3(x,.75f,6.67f),new Vector3(.32f,.025f,.04f),steel,false);
            Furnish("Upper kitchen cupboard",new Vector3(x,2.12f,7.5f),new Vector3(1.1f,.7f,.55f),plaster);
        }
        Furnish("Refrigerator",new Vector3(-8.2f,1.02f,7.15f),new Vector3(.9f,2.04f,1.05f),white);
        Furnish("Kitchen sink",new Vector3(-10.65f,.992f,7.1f),new Vector3(.68f,.025f,.52f),steel,false);
        Pipe("Sink tap",new Vector3(-10.65f,A+1,7.47f),new Vector3(-10.65f,A+1.3f,7.47f),.025f,steel);
        foreach(float x in new[]{-9.7f,-9.35f})foreach(float z in new[]{7f,7.38f})
            Round("Cooktop ring",new Vector3(x,A+.995f,z),new Vector3(.25f,.009f,.25f),frame,solid:false);
        Lamp("Kitchen ceiling light",new Vector3(-10.5f,A+2.85f,5.8f),new Color(1,.88f,.72f),1.7f,5);
        Furnish("Bed timber frame",new Vector3(-6,.2f,5),new Vector3(2.1f,.4f,2.25f),wood);
        Furnish("Bed mattress",new Vector3(-6,.5f,5),new Vector3(2.04f,.28f,2.18f),white);
        Furnish("Warm beige bed cover",new Vector3(-6,.68f,4.8f),new Vector3(2.08f,.1f,1.65f),linen);
        Furnish("Wooden headboard",new Vector3(-6,.72f,6.17f),new Vector3(2.3f,1.3f,.1f),wood);
        foreach(float x in new[]{-6.55f,-5.45f})Furnish("Bed pillow",new Vector3(x,.72f,5.7f),new Vector3(.75f,.16f,.42f),white);
        foreach(float x in new[]{-7.25f,-4.6f})
        {
            Furnish("Bedside cabinet",new Vector3(x,.3f,5.7f),new Vector3(x < -7 ? .3f : .55f,.6f,.6f),wood);
            Round("Bedside lamp",new Vector3(x,A+.9f,5.7f),new Vector3(.25f,.33f,.25f),white,PrimitiveType.Sphere,false);
            Round("Bedside lamp foot",new Vector3(x,A+.615f,5.7f),new Vector3(.21f,.015f,.21f),steel,solid:false);
            Pipe("Bedside lamp stem",new Vector3(x,A+.63f,5.7f),new Vector3(x,A+.9f,5.7f),.015f,steel);
            Lamp("Bedroom table light",new Vector3(x,A+1.1f,5.7f),new Color(1,.8f,.56f),.6f,3.5f);
        }
        Furnish("Bedroom wardrobe",new Vector3(-5.8f,1.1f,7.35f),new Vector3(2.5f,2.2f,.75f),wood);
        for(int i=0;i<3;i++)
        {
            float x=-6.62f+i*.82f;
            Furnish("Wardrobe door panel",new Vector3(x,1.11f,6.957f),new Vector3(.79f,2.14f,.035f),apartmentFloor);
            Furnish("Wardrobe brushed handle",new Vector3(x+.24f,1.06f,6.92f),new Vector3(.025f,.2f,.035f),steel,false);
        }
        Furnish("Bedroom linen rug",new Vector3(-6,.008f,3.55f),new Vector3(2.6f,.012f,1.3f),linen,false);
        // Supplementary (not visible in the captures): one abstract canvas on
        // the living-room side of the bedroom wall, in the room's own palette.
        Furnish("Living art canvas frame",new Vector3(-2.7f,1.65f,2.29f),new Vector3(1.5f,1f,.035f),frame,false);
        Furnish("Living art canvas field",new Vector3(-2.7f,1.65f,2.268f),new Vector3(1.42f,.92f,.01f),linen,false);
        Furnish("Living art canvas olive block",new Vector3(-3.05f,1.72f,2.26f),new Vector3(.55f,.6f,.008f),green,false);
        Furnish("Living art canvas terracotta block",new Vector3(-2.4f,1.48f,2.26f),new Vector3(.45f,.38f,.008f),band,false);
        Furnish("Bathroom tiled floor",new Vector3(-2.225f,.015f,6.6f),new Vector3(3.15f,.025f,2.7f),plaster);
        Furnish("Bathroom mounting wall",new Vector3(-2.225f,PartitionHeight/2,7.88f),new Vector3(3.15f,PartitionHeight,.16f),plaster);
        Furnish("Shower tray",new Vector3(-1.5f,.07f,7),new Vector3(1.5f,.14f,1.6f),white);
        Furnish("Shower glass divider",new Vector3(-2.3f,1.1f,7.2f),new Vector3(.04f,2.1f,1.2f),glass);
        Pipe("Shower riser",new Vector3(-.75f,A+.8f,7.3f),new Vector3(-.75f,A+2.2f,7.3f),.025f,steel);
        Pipe("Shower overhead arm",new Vector3(-.75f,A+2.2f,7.3f),new Vector3(-1.08f,A+2.2f,7.3f),.025f,steel);
        Round("Shower rain head",new Vector3(-1.08f,A+2.18f,7.3f),new Vector3(.28f,.025f,.28f),steel,solid:false);
        Round("Shower drain",new Vector3(-1.5f,A+.145f,7),new Vector3(.1f,.003f,.1f),steel,solid:false);
        foreach(float z in new[]{7.2f,7.4f})Round("Shower mixer",new Vector3(-.78f,A+1.05f,z),new Vector3(.06f,.03f,.06f),steel,PrimitiveType.Sphere,false);
        Furnish("Bathroom vanity",new Vector3(-3.35f,.44f,5.85f),new Vector3(.8f,.88f,.6f),wood);
        CeramicBasin(new Vector3(-3.35f,A+.9f,5.85f));
        Pipe("Basin tap upright",new Vector3(-3.67f,A+.91f,5.85f),new Vector3(-3.67f,A+1.2f,5.85f),.022f,steel);
        Pipe("Basin tap spout",new Vector3(-3.67f,A+1.2f,5.85f),new Vector3(-3.44f,A+1.2f,5.85f),.022f,steel);
        Furnish("Bathroom mirror",new Vector3(-3.8f,1.7f,5.85f),new Vector3(.045f,1,.8f),glass);
        var mirrorMaterial = Resources.Load<Material>("VillaPrivateSuite/Suite mirror");
        if (mirrorMaterial != null)
        {
            var face = Box("Fontanelles live bathroom mirror", new Vector3(-3.771f, A + 1.7f, 5.85f),
                new Vector3(.8f, 1f, .01f), mirrorMaterial, false);
            face.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
            face.layer = 4; // Match the private-suite mirrors' reflection exclusion layer.
            face.AddComponent<NeonSuiteMirror>();
        }
        Round("Toilet pedestal",new Vector3(-3.2f,A+.22f,7.2f),new Vector3(.4f,.22f,.6f),white);
        ToiletSeat(new Vector3(-3.2f,A+.46f,7.2f));
        Round("Toilet water inset",new Vector3(-3.2f,A+.435f,7.2f),new Vector3(.35f,.008f,.5f),glass,PrimitiveType.Sphere,false);
        Furnish("Toilet cistern",new Vector3(-3.2f,.68f,7.7f),new Vector3(.55f,.8f,.22f),white);
        Pipe("Toilet rear connector",new Vector3(-3.2f,A+.34f,7.42f),new Vector3(-3.2f,A+.34f,7.65f),.07f,white);
        Round("Toilet flush button",new Vector3(-3.2f,A+1.09f,7.7f),new Vector3(.09f,.006f,.09f),steel,solid:false);
        Pipe("Towel rail",new Vector3(-3.72f,A+1.45f,6.2f),new Vector3(-3.72f,A+1.45f,6.65f),.018f,steel);
        Furnish("Hanging linen towel",new Vector3(-3.73f,1.16f,6.43f),new Vector3(.035f,.55f,.35f),linen,false);
        Lamp("Bathroom ceiling light",new Vector3(-2.2f,A+2.85f,6.4f),new Color(1,.92f,.82f),1.1f,4);
    }
    void CeramicBasin(Vector3 p)
    {
        var vertices=new System.Collections.Generic.List<Vector3>();var triangles=new System.Collections.Generic.List<int>();
        Vector2[] profile={new Vector2(.67f,0),new Vector2(.94f,.06f),new Vector2(1,.12f),new Vector2(.85f,.12f),new Vector2(.57f,.045f),new Vector2(.07f,.025f)};
        for(int ring=0;ring<profile.Length;ring++)for(int i=0;i<=32;i++)
        {
            float a=i*Mathf.PI*2/32;var q=profile[ring];vertices.Add(new Vector3(Mathf.Cos(a)*.29f*q.x,q.y,Mathf.Sin(a)*.23f*q.x));
            if(ring<profile.Length-1 && i<32){int n=ring*33+i;triangles.Add(n);triangles.Add(n+33);triangles.Add(n+1);triangles.Add(n+1);triangles.Add(n+33);triangles.Add(n+34);}
        }
        var mesh=new Mesh{name="Fontanelles ceramic basin"};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
        MeshPart("Bathroom sculpted ceramic basin",p,mesh,white,false);
        Round("Basin drain",p+Vector3.up*.027f,new Vector3(.06f,.003f,.06f),steel,solid:false);
    }
    void ToiletSeat(Vector3 p)
    {
        var vertices=new System.Collections.Generic.List<Vector3>();var triangles=new System.Collections.Generic.List<int>();
        Vector2[] profile={new Vector2(1,0),new Vector2(1,.035f),new Vector2(.73f,.035f),new Vector2(.73f,0),new Vector2(1,0)};
        for(int ring=0;ring<profile.Length;ring++)for(int i=0;i<=32;i++)
        {
            float a=i*Mathf.PI*2/32;var q=profile[ring];vertices.Add(new Vector3(Mathf.Cos(a)*.27f*q.x,q.y,Mathf.Sin(a)*.37f*q.x));
            if(ring<profile.Length-1 && i<32){int n=ring*33+i;triangles.Add(n);triangles.Add(n+33);triangles.Add(n+1);triangles.Add(n+1);triangles.Add(n+33);triangles.Add(n+34);}
        }
        var mesh=new Mesh{name="Fontanelles ceramic toilet seat"};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
        MeshPart("Toilet open ceramic seat",p,mesh,white,false);
    }
    void TransformPieces(int first,Vector3 oldCenter,Vector3 newCenter,float yaw)
    {
        Quaternion rotation=Quaternion.Euler(0,yaw,0);
        for(int i=first;i<transform.childCount;i++)
        {
            var piece=transform.GetChild(i);
            piece.localPosition=newCenter+rotation*(piece.localPosition-oldCenter);
            piece.localRotation=rotation*piece.localRotation;
        }
    }
    void PendantDome(Vector3 center)
    {
        const int rings=8,sides=24;
        var vertices=new System.Collections.Generic.List<Vector3>();
        var uv=new System.Collections.Generic.List<Vector2>();
        var triangles=new System.Collections.Generic.List<int>();
        for(int ring=0;ring<=rings;ring++) for(int side=0;side<=sides;side++)
        {
            float theta=ring/(float)rings*Mathf.PI*.5f,phi=side/(float)sides*Mathf.PI*2;
            vertices.Add(new Vector3(Mathf.Cos(phi)*Mathf.Sin(theta)*.32f,Mathf.Cos(theta)*.28f,Mathf.Sin(phi)*Mathf.Sin(theta)*.32f));
            uv.Add(new Vector2(side/(float)sides,ring/(float)rings));
            if(ring<rings && side<sides)
            {
                int n=ring*(sides+1)+side;
                triangles.Add(n);triangles.Add(n+1);triangles.Add(n+sides+1);
                triangles.Add(n+1);triangles.Add(n+sides+2);triangles.Add(n+sides+1);
            }
        }
        var mesh=new Mesh{name="Fontanelles pendant dome"};mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
        var shade=new GameObject("Original green pendant shade");shade.transform.SetParent(transform,false);shade.transform.localPosition=center;
        shade.AddComponent<MeshFilter>().sharedMesh=mesh;shade.AddComponent<MeshRenderer>().sharedMaterial=green;
    }
    void PassageDoor(string name, Vector3 hingePosition, float width, float yaw = 0, bool portal = false, Material leafMaterial = null)
    {
        Quaternion rotation = Quaternion.Euler(0, yaw, 0);
        var hinge = new GameObject(name); hinge.transform.SetParent(transform, false);
        hinge.transform.localPosition = hingePosition + rotation * Vector3.right * .055f + Vector3.up * (hingePosition.y < 1 ? .09f : .04f);
        hinge.transform.localRotation = rotation;
        float leafWidth = width - .11f;
        Box(name + " timber leaf", new Vector3(leafWidth / 2, 1.1f, 0), new Vector3(leafWidth - .02f, 2.2f, .055f), leafMaterial!=null?leafMaterial:wood, true, hinge.transform);
        Box(name + " handle", new Vector3(leafWidth - .16f, 1.05f, -.06f), new Vector3(.16f, .035f, .07f), steel, false, hinge.transform);
        if(!portal)hinge.AddComponent<NeonVillaDoor>();
    }
    void Chair(float x, float z, int sign)
    {
        Furnish("Dining chair seat", new Vector3(x, .45f, z), new Vector3(.65f, .1f, .65f), wood);
        Furnish("Green chair pad", new Vector3(x, .52f, z), new Vector3(.58f, .065f, .58f), green);
        Furnish("High wood chair back", new Vector3(x, .94f, z + sign * .29f), new Vector3(.61f, .98f, .09f), wood);
        foreach (float dx in new[] { -.25f, .25f }) foreach (float dz in new[] { -.25f, .25f }) Furnish("Chair leg", new Vector3(x + dx, .22f, z + dz), new Vector3(.065f, .44f, .065f), wood);
    }
    void Sofa(Vector3 p)
    {
        foreach (float x in new[] { -.4f, .4f }) foreach (float z in new[] { -1.6f, 1.6f })
            Furnish("Sofa foot", p + new Vector3(x, .055f, z), new Vector3(.11f, .11f, .11f), wood);
        Furnish("Sofa wooden plinth", p + new Vector3(0, .16f, 0), new Vector3(1.15f, .25f, 3.7f), wood);
        Furnish("Sofa upholstered base", p + new Vector3(0, .36f, 0), new Vector3(1.2f, .25f, 3.8f), green);
        for (int i = 0; i < 3; i++)
        {
            Furnish("Sofa cushion", p + new Vector3(-.12f, .55f, -1.16f + i * 1.16f), new Vector3(.95f, .18f, 1.1f), green);
            Furnish("Sofa back cushion", p + new Vector3(.5f, .835f, -1.16f + i * 1.16f), new Vector3(.26f, .7f, 1.1f), green);
        }
        foreach (float z in new[] { -1.83f, 1.83f }) Furnish("Sofa rounded arm", p + new Vector3(0, .66f, z), new Vector3(1.2f, .35f, .22f), green);
        // L-shaped return (chaise) of the long green reference sofa.
        Furnish("Sofa chaise plinth", p + new Vector3(-1.3f, .16f, -1.38f), new Vector3(1.4f, .25f, .9f), wood);
        Furnish("Sofa chaise upholstered base", p + new Vector3(-1.3f, .36f, -1.38f), new Vector3(1.5f, .25f, 1f), green);
        Furnish("Sofa chaise cushion", p + new Vector3(-1.32f, .55f, -1.36f), new Vector3(1.42f, .18f, .92f), green);
        Furnish("Sofa chaise rounded arm", p + new Vector3(-1.3f, .66f, -1.83f), new Vector3(1.5f, .35f, .22f), green);
        foreach (float z in new[] { -1.2f, 0f, 1.2f }) Furnish("Sofa scatter pillow", p + new Vector3(.3f, .78f, z * .9f), new Vector3(.16f, .4f, .42f), linen);
    }
    void Bowl(Vector3 p)
    {
        Round("Dining fruit bowl", p + Vector3.up * A, new Vector3(.4f, .12f, .4f), frame, PrimitiveType.Sphere, false);
        foreach (float x in new[] { -.13f, 0, .13f }) Round("Fruit", p + new Vector3(x, A + .1f, 0), Vector3.one * .13f, band, PrimitiveType.Sphere, false);
    }
    // Large split-leaf plant as in the reference living room: individual
    // stems and broad, drooping leaf blades instead of stacked spheres.
    void Plant(Vector3 p, float h)
    {
        Round("Terracotta plant pot", p + new Vector3(0, A + .23f, 0), new Vector3(.5f, .23f, .5f), band);
        Round("Terracotta pot rim", p + new Vector3(0, A + .47f, 0), new Vector3(.55f, .03f, .55f), band, solid: false);
        Round("Plant pot soil", p + new Vector3(0, A + .462f, 0), new Vector3(.46f, .01f, .46f), soil, solid: false);
        var vertices = new System.Collections.Generic.List<Vector3>(); var triangles = new System.Collections.Generic.List<int>();
        Vector3 origin = p + new Vector3(0, A + .46f, 0);
        for (int i = 0; i < 12; i++)
        {
            float a = i * 2.39996f + .4f, stem = h * (.5f + (i % 3) * .17f), lean = .16f + (i % 4) * .08f;
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            if (dir.z < -.2f) dir = new Vector3(dir.x, 0, -dir.z * .4f).normalized; // keep clear of the window
            Vector3 tip = origin + dir * (lean * stem) + Vector3.up * stem;
            Pipe("Monstera stem", origin + dir * .04f, tip, .011f, leaf);
            Vector3 forward = (dir * .82f + Vector3.down * (.25f + (i % 2) * .15f)).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, dir).normalized;
            float length = .42f + (i % 3) * .06f, width = length * .82f;
            Vector3 center = tip + forward * (length * .5f - .02f);
            const int outline = 16;
            // Two skins (front and back) with their own normals, so a leaf lit
            // from the window is not rendered black from the room side.
            for (int skin = 0; skin < 2; skin++)
            {
                int first = vertices.Count; vertices.Add(tip - origin + (skin == 0 ? Vector3.zero : Vector3.down * .002f));
                for (int k = 0; k <= outline; k++)
                {
                    float t = Mathf.Lerp(-Mathf.PI + .38f, Mathf.PI - .38f, k / (float)outline);
                    float droop = (Mathf.Cos(t) + 1) * .5f * .1f, cup = Mathf.Abs(Mathf.Sin(t)) * .04f;
                    vertices.Add(center + forward * (Mathf.Cos(t) * length * .5f) + side * (Mathf.Sin(t) * width * .5f) + Vector3.down * (droop + cup + skin * .002f) - origin);
                    if (k > 0)
                    {
                        if (skin == 0) { triangles.Add(first); triangles.Add(first + k); triangles.Add(first + k + 1); }
                        else { triangles.Add(first); triangles.Add(first + k + 1); triangles.Add(first + k); }
                    }
                }
            }
        }
        var mesh = new Mesh { name = "Fontanelles monstera leaves" }; mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
        MeshPart("Living room monstera leaves", origin, mesh, leaf, false);
    }
    void Vase(Vector3 p)
    {
        Round("Dining glass vase", p + Vector3.up * A, new Vector3(.12f, .1f, .12f), white, solid: false);
        for (int i = 0; i < 7; i++)
        {
            float a = i * 2.4f, r = .05f + (i % 2) * .04f;
            var stalk = p + new Vector3(Mathf.Cos(a) * r, A + .3f + (i % 3) * .05f, Mathf.Sin(a) * r);
            Pipe("Flower stalk", p + Vector3.up * (A + .08f), stalk, .005f, leaf);
            Round("Pink flower head", stalk, Vector3.one * .085f, signalRed, PrimitiveType.Sphere, false);
        }
    }
    // Lowered window soffit with downlights and a fine panel grid, as in the
    // TDU2 living room capture; purely visual, above head height.
    void ApartmentCeiling()
    {
        float soffitY = A + 3.06f;
        Furnish("Window soffit front", new Vector3(-6.45f, 3.06f, -7.53f), new Vector3(11.62f, .32f, .55f), white, false);
        Furnish("Window soffit west", new Vector3(-12.53f, 3.06f, .22f), new Vector3(.55f, .32f, 14.95f), white, false);
        for (float x = -11.4f; x <= -1.4f; x += 1.25f) Round("Soffit downlight", new Vector3(x, soffitY - .162f, -7.53f), new Vector3(.12f, .004f, .12f), diffuser, solid: false);
        for (float z = -6.2f; z <= 7.2f; z += 1.5f) Round("Soffit downlight", new Vector3(-12.53f, soffitY - .162f, z), new Vector3(.12f, .004f, .12f), diffuser, solid: false);
        for (float z = -6.06f; z < 2.3f; z += 1.2f) Furnish("Ceiling panel joint", new Vector3(-6.45f, 3.217f, z), new Vector3(11.62f, .006f, .025f), joint, false);
        for (float x = -11.65f; x < -.7f; x += 1.2f) Furnish("Ceiling panel joint", new Vector3(x, 3.217f, -2.48f), new Vector3(.025f, .006f, 9.54f), joint, false);
        foreach (float x in new[] { -11.05f, -7.45f, -2.65f }) foreach (float z in new[] { -5.46f, .54f })
            Round("Ceiling downlight", new Vector3(x, A + 3.2175f, z), new Vector3(.14f, .004f, .14f), diffuser, solid: false);
        foreach (float x in new[] { -10.2f, -2.6f }) Lamp("Ceiling downlight fill", new Vector3(x, A + 2.95f, -4.6f), new Color(1, .9f, .76f), 1.1f, 6.5f);
        var probe = new GameObject("Apartment reflection probe").AddComponent<ReflectionProbe>();
        probe.transform.SetParent(transform, false); probe.transform.localPosition = new Vector3(-6.5f, A + 1.6f, -3f);
        probe.size = new Vector3(12.5f, 3.35f, 16f); probe.center = new Vector3(-.25f, 0, 3f); probe.boxProjection = true;
        probe.resolution = 256; probe.hdr = true; probe.importance = 2; probe.blendDistance = .3f;
        probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Baked;
    }
}

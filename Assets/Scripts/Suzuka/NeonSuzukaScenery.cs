using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Track = NeonSuzukaCircuit;

/// <summary>Track-owned Suzuka architecture, safety furniture and the skyline wheel.</summary>
public sealed class NeonSuzukaScenery : MonoBehaviour
{
    public const string BarrierLayerName = "SuzukaBarrier";
    public const string BarrierCollisionName = "Suzuka solid safety walls";
    const float BarrierWidth = .55f, BarrierHeight = 1.12f, BarrierFooting = .65f;
    const float BarrierEndOverlap = .32f;
    readonly List<Mesh> meshes = new List<Mesh>();
    readonly List<Material> materials = new List<Material>();
    readonly List<Texture2D> textures = new List<Texture2D>();
    readonly Batch structure = new Batch(), steel = new Batch(), dark = new Batch();
    readonly Batch white = new Batch(), red = new Batch(), blue = new Batch(), glass = new Batch();
    readonly Batch wallWhite = new Batch(), wallRed = new Batch(), fence = new Batch();
    readonly Dictionary<TextMesh,Vector2> labelLimits = new Dictionary<TextMesh,Vector2>();
    Font signFont;
    Material signText;
    PhysicsMaterial barrierContact;
    Transform barrierCollisionRoot;
    public bool Built { get; private set; }
    public int PitBays { get; private set; }
    public int BarrierSections { get; private set; }
    public int Grandstands { get; private set; }
    public bool FerrisWheelBuilt { get; private set; }

    public void Build(NeonSuzukaCircuit circuit)
    {
        if (Built || circuit == null) return;
        BuildSafety();
        BuildPitComplex();
        BuildGrandstand(190f, 48f, 220f, 10);
        BuildGrandstand(610f, 52f, 86f, 7);
        BuildGrandstand(Track.CornerDistances[10], 48f, 75f, 6);
        BuildFerrisWheel();
        BuildBridge();
        BuildBoards();
        BuildApproachSign();
        Emit("Suzuka pit buildings, grandstands and bridge", structure, Resource("StoneCool", new Color(.68f,.69f,.66f)), true);
        Emit("Suzuka structural steel", steel, Resource("MetalDark", new Color(.42f,.46f,.47f)), false);
        Emit("Suzuka dark roof and window frames", dark, Solid("Suzuka charcoal", new Color(.075f,.095f,.11f)), false);
        Emit("Suzuka white architecture and wheel", white, Solid("Suzuka warm white", new Color(.88f,.88f,.82f)), false);
        Emit("Suzuka red architecture and wheel", red, Solid("Suzuka racing red", new Color(.76f,.035f,.025f)), false);
        Emit("Suzuka grandstand blue seats and cabins", blue, Solid("Suzuka blue", new Color(.035f,.27f,.52f)), false);
        Emit("Suzuka race control glazing", glass, Resource("GlassSlate", new Color(.14f,.30f,.36f)), false);
        Emit("Suzuka white safety barriers", wallWhite, Resource("StoneCool", new Color(.78f,.79f,.74f)), false);
        Emit("Suzuka red safety barriers", wallRed, Solid("Suzuka safety red", new Color(.70f,.04f,.025f)), false);
        Emit("Suzuka catch fencing", fence, FenceMaterial(), false);
        Built = true;
    }

    void BuildSafety()
    {
        int barrierLayer = LayerMask.NameToLayer(BarrierLayerName);
        if (barrierLayer < 0) throw new System.InvalidOperationException("Missing Suzuka safety wall collision layer");
        var collision = new GameObject(BarrierCollisionName) { layer = barrierLayer };
        barrierCollisionRoot = collision.transform;
        barrierCollisionRoot.SetParent(transform, false);
        barrierContact = new PhysicsMaterial("Suzuka wall sliding contact")
        {
            staticFriction = .08f,
            dynamicFriction = .08f,
            bounciness = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounceCombine = PhysicsMaterialCombine.Minimum
        };
        const float step = 12f;
        for (float d = 0; d < Track.Length; d += step)
        {
            float next = Mathf.Min(d + step, Track.Length);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                // The right pit entry and exit remain completely open.
                if (sign < 0 && InPitStraight(d, 45f)) continue;
                if (sign < 0 && Mathf.Abs(d-Track.AccessJoinStation)<32f) continue;
                float offset = sign * 17f;
                Vector3 a = Track.Surface(d, offset), b = Track.Surface(next, offset);
                if (!ClearRoad((a+b)*.5f, 1.4f)) continue;
                Barrier(a, b, Mathf.FloorToInt(d / 24f) % 2 == 0);
                CatchFence(a + Track.Side(d)*sign*.65f, b + Track.Side(next)*sign*.65f);
            }
        }
        // A low pit wall separates the straight from the lane; the two tapers have no wall.
        for (float d = Track.PitStart + 105f; d < Track.PitEnd - 135f; d += 12f)
        {
            Vector3 a = Track.Surface(d, -15f), b = Track.Surface(d+12f, -15f);
            Barrier(a,b,Mathf.FloorToInt((d-Track.PitStart)/24f)%2==0);
        }
        for (float d = Track.PitStart + 80f; d < Track.PitEnd - 85f; d += 12f)
        {
            // The working apron must connect the lane to all twenty garage
            // doors. Retain the outer wall only beyond its tapered ends.
            if(d+12f>Track.ServiceApronStart&&d<Track.ServiceApronEnd)continue;
            Vector3 a = Track.Surface(d, -35f), b = Track.Surface(d+12f, -35f);
            if (!ClearRoad((a+b)*.5f,1f)) continue;
            Barrier(a,b,true);
        }
    }

    static bool InPitStraight(float d, float margin)
    {
        d = Mathf.Repeat(d,Track.Length);
        return d < Track.PitEnd + margin || d > Track.Length + Track.PitStart - margin;
    }

    void Barrier(Vector3 a, Vector3 b, bool light)
    {
        Vector3 delta = b - a;
        if (delta.sqrMagnitude < .0001f) return;
        (light ? wallWhite : wallRed).Beam(a+Vector3.up*.52f,b+Vector3.up*.52f,BarrierWidth,1.04f);
        steel.Beam(a+Vector3.up*1.08f,b+Vector3.up*1.08f,.57f,.08f);

        // Overlap adjacent solids past the shared endpoint. The rendered beam
        // can end flush while the collision stays closed around a bend.
        var segment = new GameObject("Suzuka barrier segment") { layer = barrierCollisionRoot.gameObject.layer };
        segment.transform.SetParent(barrierCollisionRoot, false);
        segment.transform.SetPositionAndRotation((a + b) * .5f, Quaternion.LookRotation(delta, Vector3.up));
        var collider = segment.AddComponent<BoxCollider>();
        collider.center = Vector3.up * ((BarrierHeight - BarrierFooting) * .5f);
        collider.size = new Vector3(BarrierWidth, BarrierHeight + BarrierFooting, delta.magnitude + 2f * BarrierEndOverlap);
        collider.sharedMaterial = barrierContact;
        BarrierSections++;
    }

    void CatchFence(Vector3 a, Vector3 b)
    {
        steel.Beam(a+Vector3.up*.8f,a+Vector3.up*3.85f,.095f);
        steel.Beam(a+Vector3.up*3.85f,b+Vector3.up*3.85f,.065f);
        fence.Quad(a+Vector3.up*1.05f,b+Vector3.up*1.05f,b+Vector3.up*3.8f,a+Vector3.up*3.8f,Vector3.Distance(a,b),2.75f,true);
    }

    void BuildPitComplex()
    {
        // Twenty separate bays, shaded open apron and a continuous glazed race-control floor.
        for (int i = 0; i < 20; i++)
        {
            float d = -25f + i * 18f;
            Vector3 p = Track.Surface(d,-49f), side = Track.Side(d), forward = FlatForward(d);
            Quaternion q = Frame(d);
            if (!ClearRoad(p, 15f)) continue;
            Foundation(p,new Vector2(24f,17.9f),q);
            structure.Box(p+Vector3.up*4.25f,new Vector3(24f,8.5f,17.9f),q);
            Vector3 front = p+side*12.1f;
            dark.Box(front+Vector3.up*2.3f,new Vector3(.12f,4.1f,15.1f),q);
            for(int slat=0;slat<20;slat++)
                white.Box(front+side*.07f+Vector3.up*(.45f+slat*.18f),new Vector3(.05f,.115f,14.9f),q);
            for(int post=-1;post<=1;post+=2)
                steel.Box(front+forward*(post*7.75f)+Vector3.up*2.4f,new Vector3(.32f,4.7f,.28f),q);
            structure.Box(front+side*2.2f+Vector3.up*4.8f,new Vector3(4.8f,.22f,18f),q);
            red.Box(front+side*4.65f+Vector3.up*4.75f,new Vector3(.15f,.43f,18f),q);
            glass.Box(front+Vector3.up*6.5f,new Vector3(.10f,2.15f,16.8f),q);
            for(int mullion=-4;mullion<=4;mullion++)
                dark.Box(front+side*.08f+forward*(mullion*2f)+Vector3.up*6.5f,new Vector3(.16f,2.3f,.09f),q);
            white.Box(front+side*.1f+Vector3.up*7.7f,new Vector3(.18f,.19f,17.9f),q);
            dark.Box(p+Vector3.up*8.62f,new Vector3(25f,.25f,18f),q);
            steel.Box(p-side*8f+Vector3.up*9.2f,new Vector3(3.3f,.95f,4.2f),q);
            Label("Suzuka garage number "+(i+1),(i+1).ToString("00"),front+side*.18f+Vector3.up*4.28f,Quaternion.LookRotation(-side),new Vector2(2.6f,.46f),Color.white);
            PitBays++;
        }
        Vector3 sign = Track.Surface(160f,-48f)+Vector3.up*10f;
        Quaternion signFrame = Frame(160f);
        dark.Box(sign,new Vector3(1f,2.4f,105f),signFrame);
        Label("Suzuka pit building name","SUZUKA  INTERNATIONAL  RACING  COURSE",sign+Track.Side(160f)*.56f,Quaternion.LookRotation(-Track.Side(160f)),new Vector2(99f,1.65f),Color.white);

        // Main start gantry spans only the racing surface, with posts beyond the shoulder.
        Vector3 start=Track.Point(0f); Vector3 s=Track.Side(0f); Quaternion frame=Frame(0f);
        for(int signSide=-1;signSide<=1;signSide+=2)
            structure.Box(start+s*(signSide*12.6f)+Vector3.up*4.5f,new Vector3(.55f,9f,.65f),frame);
        dark.Box(start+Vector3.up*8.8f,new Vector3(26f,1.6f,.9f),frame);
        Label("Suzuka start gantry lettering","SUZUKA",start+Vector3.up*8.92f-FlatForward(0f)*.49f,frame,new Vector2(17f,1.05f),Color.white);
        // Hang the lights low enough to stay in view from the first grid row.
        float signalHeight = NeonSuzukaLapTimer.SignalHeight;
        float bracketTop = 8.04f;
        foreach (float side in new[] { -2.25f, 2.25f })
            structure.Box(start + s * side + Vector3.up * ((signalHeight + bracketTop) * .5f),
                new Vector3(.11f, bracketTop - signalHeight, .15f), frame);
        dark.Box(start + Vector3.up * signalHeight, new Vector3(5f, .65f, .32f), frame);
    }

    void BuildGrandstand(float d,float lateral,float width,int rows)
    {
        Vector3 p=Track.Surface(d,lateral),side=Track.Side(d),f=FlatForward(d),away=side*Mathf.Sign(lateral);
        Quaternion q=Frame(d);
        // Check the complete footprint against every other part of the figure-eight.
        for(float along=-width*.5f;along<=width*.5f;along+=10f)
            if(!ClearRoad(p+f*along+away*(rows*.65f),14f))return;
        Foundation(p+away*((rows-1)*.65f),new Vector2(rows*1.3f,width),q);
        for(int row=0;row<rows;row++)
        {
            float height=.65f+row*.64f;
            structure.Box(p+away*(row*1.3f)+Vector3.up*(height*.5f),new Vector3(1.32f,height,width),q);
            int columns=Mathf.FloorToInt(width/.7f);
            for(int col=0;col<columns;col++)
            {
                float along=(col-(columns-1)*.5f)*.7f;
                if(Mathf.Abs(along)<1.3f||Mathf.Abs(Mathf.Abs(along)-width*.32f)<.9f)continue;
                Vector3 seat=p+away*(row*1.3f)+f*along+Vector3.up*(height+.26f);
                Batch colour=((col/10+row)%9==0)?red:blue;
                colour.Box(seat,new Vector3(.52f,.10f,.52f),q);
                colour.Box(seat+away*.23f+Vector3.up*.24f,new Vector3(.08f,.49f,.52f),q);
            }
        }
        float roof=rows*.64f+3.4f;
        for(float along=-width*.5f;along<=width*.5f+.1f;along+=width/10f)
        {
            Vector3 back=p+f*along+away*(rows*1.3f+.6f);
            steel.Beam(back,back+Vector3.up*roof,.23f);
            steel.Beam(back+Vector3.up*roof,back-away*(rows*1.3f+3.5f)+Vector3.up*(roof-.9f),.22f);
        }
        dark.Box(p+away*((rows-1)*.65f)+Vector3.up*(roof-.5f),new Vector3(rows*1.3f+5f,.18f,width+3f),q);
        red.Box(p-away*2.6f+Vector3.up*(roof-.55f),new Vector3(.14f,.55f,width+3.2f),q);
        Label("Suzuka grandstand fascia "+Grandstands,"SUZUKA CIRCUIT",p-away*2.72f+Vector3.up*(roof-.55f),Quaternion.LookRotation(away),new Vector2(22f,.38f),Color.white);
        Grandstands++;
    }

    void BuildFerrisWheel()
    {
        float d=200f,lateral=143f; Vector3 ground=Track.Surface(d,lateral);
        if(!ClearRoad(ground,43f)) {d=110f;lateral=170f;ground=Track.Surface(d,lateral);}
        if(!ClearRoad(ground,43f))return;
        ground.y=Track.GroundHeight(ground.x,ground.z);
        Vector3 axis=Track.Side(d),horizontal=FlatForward(d),center=ground+Vector3.up*41f;
        const float radius=32f;
        for(int sign=-1;sign<=1;sign+=2)
        {
            Vector3 hub=center+axis*(sign*3.3f);
            for(int end=-1;end<=1;end+=2)
            {
                Vector3 foot=ground+axis*(sign*10f)+horizontal*(end*17f);
                foot.y=Track.GroundHeight(foot.x,foot.z)-.25f;
                Foundation(foot+Vector3.up*.7f,new Vector2(5f,5f),Frame(d));
                red.Beam(foot+Vector3.up*.5f,hub,1.4f);
            }
            for(int i=0;i<96;i++)
            {
                float a=i*Mathf.PI*2f/96f,b=(i+1)*Mathf.PI*2f/96f;
                Vector3 rimA=hub+(horizontal*Mathf.Cos(a)+Vector3.up*Mathf.Sin(a))*radius;
                Vector3 rimB=hub+(horizontal*Mathf.Cos(b)+Vector3.up*Mathf.Sin(b))*radius;
                white.Beam(rimA,rimB,.37f);
            }
            for(int i=0;i<24;i++)
            {
                float angle=i*Mathf.PI*2f/24f;
                Vector3 rim=hub+(horizontal*Mathf.Cos(angle)+Vector3.up*Mathf.Sin(angle))*radius;
                white.Beam(hub,rim,.09f);
            }
        }
        steel.Beam(center-axis*4.4f,center+axis*4.4f,1.4f);
        for(int i=0;i<24;i++)
        {
            float angle=i*Mathf.PI*2f/24f;
            Vector3 at=center+(horizontal*Mathf.Cos(angle)+Vector3.up*Mathf.Sin(angle))*radius;
            steel.Beam(at-Vector3.up*.1f,at-Vector3.up*2.4f,.12f);
            Batch cabin=i%3==0?red:(i%3==1?blue:white);
            cabin.Box(at-Vector3.up*3f,new Vector3(2.2f,2.3f,2.4f),Frame(d));
            glass.Box(at-Vector3.up*2.75f-axis*1.13f,new Vector3(.05f,1.2f,1.65f),Frame(d));
            glass.Box(at-Vector3.up*2.75f+axis*1.13f,new Vector3(.05f,1.2f,1.65f),Frame(d));
            dark.Box(at-Vector3.up*1.8f,new Vector3(2.35f,.13f,2.5f),Frame(d));
        }
        Vector3 entry=ground-horizontal*24f;
        entry.y=Track.GroundHeight(entry.x,entry.z)-.12f;
        Foundation(entry,new Vector2(9f,12f),Frame(d));
        structure.Box(entry+Vector3.up*1.7f,new Vector3(9f,3.4f,12f),Frame(d));
        red.Box(entry+Vector3.up*3.5f,new Vector3(10f,.25f,13f),Frame(d));
        FerrisWheelBuilt=true;
    }

    void BuildBridge()
    {
        float d=Track.BridgeStation;
        Vector3 upper=Track.Point(d),lower=Track.Point(Track.UnderpassStation),f=FlatForward(d),s=Track.Side(d);
        Quaternion q=Frame(d);
        // Follow the crest in short spans. A long horizontal box would emerge through
        // the road at the ends; each structural top remains below the lowest road sample.
        for(float station=d-NeonSuzukaEarthworks.BridgeHalfSpan;station<d+NeonSuzukaEarthworks.BridgeHalfSpan;station+=4f)
        {
            Vector3 a=Track.Point(station),b=Track.Point(station+4f),middle=Track.Point(station+2f);
            float top=Mathf.Min(a.y,b.y,middle.y)-.25f;
            Vector3 delta=Vector3.ProjectOnPlane(b-a,Vector3.up);
            Quaternion spanFrame=Quaternion.LookRotation(delta.normalized,Vector3.up);
            Vector3 center=(a+b)*.5f;center.y=top-.3f;
            structure.Box(center,new Vector3(38f,.6f,delta.magnitude+.02f),spanFrame);
            for(int sign=-1;sign<=1;sign+=2)
            {
                Vector3 girder=center+Track.Side(station+2f)*(sign*18.8f)-Vector3.up*.20f;
                dark.Box(girder,new Vector3(.5f,.7f,delta.magnitude+.02f),spanFrame);
            }
        }
        for(int sign=-1;sign<=1;sign+=2)
        {
            Vector3 a=upper+s*(sign*10.8f)-f*31f,b=upper+s*(sign*10.8f)+f*31f;
            steel.Beam(a+Vector3.up*.8f,b+Vector3.up*.8f,.12f);
            for(int end=-1;end<=1;end+=2)
            {
                Vector3 top=upper+f*(end*27f)+s*(sign*9.6f)-Vector3.up*.8f;
                Vector3 foot=top;foot.y=LowestTerrain(foot,new Vector2(2f,2f),q)-.5f;
                if(ClearRoad(foot,1.2f))structure.Beam(foot,top,1.5f);
            }
        }
        // There is no physical sign panel beneath the crossover; do not leave
        // unsupported lettering floating under the middle of its deck.
    }

    void BuildBoards()
    {
        string[] names={"FIRST CURVE","SECOND CURVE","S CURVES","S CURVES","S CURVES","S CURVES","DUNLOP","DEGNER 1","DEGNER 2","HAIRPIN","200R","SPOON","SPOON","BACK STRAIGHT","130R","CASIO TRIANGLE","CASIO TRIANGLE","FINAL CURVE"};
        for(int i=0;i<Track.CornerDistances.Count;i++)
        {
            float d=Track.CornerDistances[i];
            float turn=Vector3.Dot(FlatForward(d+18f)-FlatForward(d-18f),Track.Side(d));
            float side=turn>=0?-1f:1f;
            Vector3 p=Track.Surface(d-12f,side*20.5f);
            if(!ClearRoad(p,2f))continue;
            Quaternion q=Frame(d-12f);
            steel.Box(p+Vector3.up*1.15f,new Vector3(.13f,2.3f,.13f),q);
            white.Box(p+Vector3.up*2.5f,new Vector3(3.1f,1.1f,.15f),q);
            Label("Suzuka corner "+(i+1),"T"+(i+1)+"\n"+names[Mathf.Min(i,names.Length-1)],p+Vector3.up*2.5f-FlatForward(d-12f)*.09f,q,new Vector2(2.8f,.8f),new Color(.06f,.07f,.08f));
            if(i!=0&&i!=7&&i!=9&&i!=11&&i!=14&&i!=15)continue;
            for(int metres=50;metres<=150;metres+=50)
            {
                float station=d-metres;
                Vector3 board=Track.Surface(station,side*14f);
                if(!ClearRoad(board,1.3f))continue;
                Quaternion bq=Frame(station);
                steel.Box(board+Vector3.up*.85f,new Vector3(.1f,1.7f,.1f),bq);
                white.Box(board+Vector3.up*1.9f,new Vector3(1.6f,1f,.13f),bq);
                Label("Suzuka braking board "+i+" "+metres,metres.ToString(),board+Vector3.up*1.9f-FlatForward(station)*.075f,bq,new Vector2(1.3f,.72f),Color.black);
            }
        }
    }

    void BuildApproachSign()
    {
        Vector3 p=Track.Entrance+new Vector3(24f,0f,10.5f);
        Quaternion q=Quaternion.LookRotation(Vector3.right,Vector3.up);
        for(int sign=-1;sign<=1;sign+=2)
            steel.Box(p+Vector3.forward*(sign*1.55f)+Vector3.up*1.65f,new Vector3(.12f,3.3f,.12f),q);
        dark.Box(p+Vector3.up*3.15f,new Vector3(4.1f,1.7f,.18f),q);
        red.Box(p+Vector3.up*4.04f,new Vector3(4.2f,.12f,.2f),q);
        Label("Suzuka public approach direction sign","SUZUKA\n5.807 km  >",p+Vector3.up*3.15f-Vector3.right*.105f,q,new Vector2(3.7f,1.35f),Color.white);
    }

    static Vector3 FlatForward(float station)=>Vector3.ProjectOnPlane(Track.Forward(station),Vector3.up).normalized;
    static Quaternion Frame(float station)=>Quaternion.LookRotation(FlatForward(station),Vector3.up);

    void Foundation(Vector3 floor,Vector2 footprint,Quaternion rotation)
    {
        // Retain the authored floor while carrying its whole footprint into the meadow.
        float bottom=LowestTerrain(floor,footprint,rotation)-.5f;
        float height=floor.y+.025f-bottom;
        if(height<=0f)return;
        Vector3 center=floor;center.y=bottom+height*.5f;
        structure.Box(center,new Vector3(footprint.x,height,footprint.y),rotation);
    }

    static float LowestTerrain(Vector3 center,Vector2 footprint,Quaternion rotation)
    {
        float lowest=float.PositiveInfinity;
        int across=Mathf.Max(1,Mathf.CeilToInt(footprint.x/8f));
        int along=Mathf.Max(1,Mathf.CeilToInt(footprint.y/8f));
        for(int x=0;x<=across;x++)for(int z=0;z<=along;z++)
        {
            Vector3 point=center+rotation*new Vector3(footprint.x*(x/(float)across-.5f),0,footprint.y*(z/(float)along-.5f));
            lowest=Mathf.Min(lowest,Track.GroundHeight(point.x,point.z));
        }
        return lowest;
    }

    static bool ClearRoad(Vector3 p,float radius)
    {
        float distance=11.2f+radius;
        for(float d=0;d<Track.Length;d+=12f)
        {
            Vector3 a=Track.Point(d),b=Track.Point(d+12f);
            if(Mathf.Abs((a.y+b.y)*.5f-p.y)>5f)continue;
            if(SegmentDistance(p,a,b)<distance*distance)return false;
        }
        distance=4.9f+radius;
        for(float d=Track.PitStart;d<Track.PitEnd;d+=12f)
        {
            Vector3 a=Track.PitPoint(d),b=Track.PitPoint(Mathf.Min(d+12f,Track.PitEnd));
            if(Mathf.Abs((a.y+b.y)*.5f-p.y)>5f)continue;
            if(SegmentDistance(p,a,b)<distance*distance)return false;
        }
        // Keep the public approach and its merge clear of safety walls and scenery.
        distance=7f+radius;
        IReadOnlyList<Vector3> access=Track.AccessLine;
        for(int i=0;i+1<access.Count;i++)
        {
            Vector3 a=access[i],b=access[i+1];
            if(Mathf.Abs((a.y+b.y)*.5f-p.y)>5f)continue;
            if(SegmentDistance(p,a,b)<distance*distance)return false;
        }
        return true;
    }

    static float SegmentDistance(Vector3 p,Vector3 a,Vector3 b)
    {
        Vector2 ab=new Vector2(b.x-a.x,b.z-a.z),ap=new Vector2(p.x-a.x,p.z-a.z);
        float t=Mathf.Clamp01(Vector2.Dot(ap,ab)/Mathf.Max(ab.sqrMagnitude,.00001f));
        return (ap-ab*t).sqrMagnitude;
    }

    Material Resource(string key,Color fallback)
    {
        Material source=Resources.Load<Material>("NeonCity50/"+key)??Resources.Load<Material>("NeonCity40/"+key);
        if(source==null)return Solid("Suzuka "+key,fallback);
        Material m=new Material(source){name="Suzuka "+key};materials.Add(m);return m;
    }

    Material Solid(string name,Color color)
    {
        Shader shader=Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard");
        var m=new Material(shader){name=name,enableInstancing=true};materials.Add(m);
        if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",color);
        if(m.HasProperty("_Color"))m.SetColor("_Color",color);
        if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",.28f);
        return m;
    }

    Material FenceMaterial()
    {
        const int n=128;
        var texture=new Texture2D(n,n,TextureFormat.RGBA32,true,false){name="Suzuka catch fence diamond mask",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear,anisoLevel=4};
        var pixels=new Color32[n*n];
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {bool wire=(x+y)%32<2||(x-y+256)%32<2;pixels[y*n+x]=new Color32(169,177,179,(byte)(wire?255:0));}
        texture.SetPixels32(pixels);texture.Apply(true,true);textures.Add(texture);
        Material template=Resources.Load<Material>("NeonRing/FenceTemplate");
        Material m;
        if(template!=null){m=new Material(template){name="Suzuka catch fence"};materials.Add(m);}
        else m=Solid("Suzuka catch fence",Color.white);
        m.SetTexture("_BaseMap",texture);m.SetTextureScale("_BaseMap",new Vector2(2f,2f));
        if(m.HasProperty("_AlphaClip"))m.SetFloat("_AlphaClip",1f);
        if(m.HasProperty("_Cutoff"))m.SetFloat("_Cutoff",.4f);
        if(m.HasProperty("_Cull"))m.SetFloat("_Cull",0f);
        m.EnableKeyword("_ALPHATEST_ON");m.renderQueue=2450;return m;
    }

    void Label(string name,string content,Vector3 position,Quaternion rotation,Vector2 maximumSize,Color colour)
    {
        var go=new GameObject(name);go.transform.SetParent(transform,false);go.transform.SetPositionAndRotation(position,rotation);
        if(signFont==null)signFont=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var text=go.AddComponent<TextMesh>();text.font=signFont;text.text=content;text.anchor=TextAnchor.MiddleCenter;text.alignment=TextAlignment.Center;text.fontSize=64;text.characterSize=.1f;text.color=colour;
        signFont.RequestCharactersInTexture(content,text.fontSize,FontStyle.Normal);
        if(signText==null)
        {
            // Reuse the existing road-sign shader. Unlike GUI/Text Shader its
            // ZTest LEqual respects boards, grandstands, fences and terrain.
            signText=new Material(Resources.Load<Shader>("NeonAutobahnWorldText")){name="Suzuka depth-tested board lettering",mainTexture=signFont.material.mainTexture};
            materials.Add(signText);
        }
        var renderer=go.GetComponent<MeshRenderer>();renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
        renderer.sharedMaterial=signText;
        Bounds bounds=renderer.localBounds;
        float scale=Mathf.Min(maximumSize.x/Mathf.Max(bounds.size.x,.0001f),maximumSize.y/Mathf.Max(bounds.size.y,.0001f));
        go.transform.localScale=Vector3.one*scale;
        go.transform.position=position-rotation*(bounds.center*scale);
        labelLimits.Add(text,maximumSize);
    }

    public bool LabelsFitBoards(out string error)
    {
        foreach(var pair in labelLimits)
        {
            var renderer=pair.Key.GetComponent<MeshRenderer>();Vector3 size=Vector3.Scale(renderer.localBounds.size,pair.Key.transform.lossyScale);
            if(size.x>pair.Value.x+.002f||size.y>pair.Value.y+.002f||size.x<=0f||size.y<=0f||
               renderer.sharedMaterial!=signText||signText.shader.name!="Neon District/Autobahn World Text")
            {error=pair.Key.name+" has invalid board lettering: "+size+" limit="+pair.Value;return false;}
        }
        error=null;return labelLimits.Count>0;
    }
    void OnEnable(){Font.textureRebuilt-=AtlasChanged;Font.textureRebuilt+=AtlasChanged;}
    void OnDisable(){Font.textureRebuilt-=AtlasChanged;}
    void AtlasChanged(Font font){if(font==signFont&&signText!=null)signText.mainTexture=font.material.mainTexture;}

    void Emit(string name,Batch batch,Material material,bool collide)
    {
        if(batch.Vertices.Count==0)return;
        var root=new GameObject(name);
        root.transform.SetParent(transform,false);
        var cells=batch.RenderCells();
        if(cells.Count==1)
        {
            var mesh=AddRenderMesh(root,batch,material);
            if(collide)root.AddComponent<MeshCollider>().sharedMesh=mesh;
            return;
        }
        if(collide)
        {
            var original=batch.Build(name);
            meshes.Add(original);
            root.AddComponent<MeshCollider>().sharedMesh=original;
        }
        foreach(var cell in cells)
        {
            var part=new GameObject(name+" "+cell.Key.x+" "+cell.Key.y);
            part.transform.SetParent(root.transform,false);
            AddRenderMesh(part,cell.Value,material);
        }
    }

    Mesh AddRenderMesh(GameObject owner,Batch batch,Material material)
    {
        var mesh=batch.Build(owner.name);
        meshes.Add(mesh);
        owner.AddComponent<MeshFilter>().sharedMesh=mesh;
        owner.AddComponent<MeshRenderer>().sharedMaterial=material;
        return mesh;
    }

    void OnDestroy()
    {
        Font.textureRebuilt-=AtlasChanged;
        foreach(var mesh in meshes)Release(mesh);
        foreach(var material in materials)Release(material);
        foreach(var texture in textures)Release(texture);
        Release(barrierContact);
    }

    static void Release(Object item)
    {if(item==null)return;if(Application.isPlaying)Destroy(item);else DestroyImmediate(item);}

    sealed class Batch
    {
        internal readonly List<Vector3> Vertices=new List<Vector3>();
        readonly List<Vector2> uv=new List<Vector2>();
        readonly List<int> triangles=new List<int>();

        internal void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float width,float height,bool doubleSided=false)
        {
            int first=Vertices.Count;Vertices.Add(a);Vertices.Add(b);Vertices.Add(c);Vertices.Add(d);
            uv.Add(Vector2.zero);uv.Add(new Vector2(width,0));uv.Add(new Vector2(width,height));uv.Add(new Vector2(0,height));
            triangles.Add(first);triangles.Add(first+1);triangles.Add(first+2);triangles.Add(first);triangles.Add(first+2);triangles.Add(first+3);
            if(doubleSided)Quad(d,c,b,a,width,height);
        }

        internal void Box(Vector3 center,Vector3 size,Quaternion rotation)
        {
            Vector3 h=size*.5f;
            Vector3 a=center+rotation*new Vector3(-h.x,-h.y,-h.z),b=center+rotation*new Vector3(h.x,-h.y,-h.z);
            Vector3 c=center+rotation*new Vector3(h.x,-h.y,h.z),d=center+rotation*new Vector3(-h.x,-h.y,h.z);
            Vector3 e=a+rotation*Vector3.up*size.y,f=b+rotation*Vector3.up*size.y,g=c+rotation*Vector3.up*size.y,k=d+rotation*Vector3.up*size.y;
            Quad(a,e,f,b,size.x,size.y);Quad(b,f,g,c,size.z,size.y);Quad(c,g,k,d,size.x,size.y);
            Quad(d,k,e,a,size.z,size.y);Quad(e,k,g,f,size.z,size.x);Quad(a,b,c,d,size.x,size.z);
        }

        internal void Beam(Vector3 a,Vector3 b,float width,float height=-1f)
        {
            Vector3 delta=b-a;if(delta.sqrMagnitude<.0001f)return;
            Vector3 direction=delta.normalized;
            Box((a+b)*.5f,new Vector3(width,height<0?width:height,delta.magnitude),Quaternion.LookRotation(direction,Mathf.Abs(Vector3.Dot(direction,Vector3.up))>.99f?Vector3.forward:Vector3.up));
        }

        // Quad is the only vertex writer. Each face owns its four vertices,
        // UVs and winding, including the reverse faces of double-sided panels.
        internal Dictionary<Vector2Int,Batch> RenderCells()
        {
            const float cellSize=160f;
            var cells=new Dictionary<Vector2Int,Batch>();
            for(int i=0;i<Vertices.Count;i+=4)
            {
                var centre=(Vertices[i]+Vertices[i+1]+Vertices[i+2]+Vertices[i+3])*.25f;
                var cell=new Vector2Int(Mathf.FloorToInt(centre.x/cellSize),Mathf.FloorToInt(centre.z/cellSize));
                if(!cells.TryGetValue(cell,out var section))cells.Add(cell,section=new Batch());
                section.Quad(Vertices[i],Vertices[i+1],Vertices[i+2],Vertices[i+3],uv[i+2].x,uv[i+2].y);
            }
            return cells;
        }

        internal Mesh Build(string name)
        {
            var mesh=new Mesh{name=name,indexFormat=Vertices.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            mesh.SetVertices(Vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();return mesh;
        }
    }
}

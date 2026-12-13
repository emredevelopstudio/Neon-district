using UnityEngine;

// The City 4.0 generator remains the baseline. These methods are reached only
// through NeonCity50.Enabled, reuse its batches, and never touch collision.
public static partial class NeonCity40Architecture
{
    private static float City50OpeningRatio(Style style,int floor,int floors)
    {
        if(style==Style.BrickLoft)return floor==floors-1? .64f:.70f;
        if(style==Style.Townhouse)return floor==0? .61f:floor==floors-1? .49f:.55f;
        return floor==0? .59f:floor==floors-1? .51f:.55f;
    }
    private static float City50WindowInset(Facade face,float x,float y,bool shop,bool entrance)
    {
        if(shop)return entrance?-.58f:-.44f;
        Vector3 p=face.styleOrigin+face.right*x+Vector3.up*y;
        int variant=Mathf.Abs(Mathf.RoundToInt(p.x*3f+p.z*5f+y*7f))%3;
        return -.32f-variant*.075f;
    }
    private static bool City50Near(Facade face)=>
        face.styleOrigin.x>-42f&&face.styleOrigin.x<86f&&face.styleOrigin.z>48f&&face.styleOrigin.z<146f;

    private static void City50MasonryPlinth(Facade face,int columns,bool shops,Style style,string stone,
        Batches permanent,Batches details)
    {
        float bay=face.span/columns;
        if(!shops)
        {
            FaceBox(permanent[stone],face,0f,.29f,face.span,.58f,.33f,-.025f);
            FaceBox(permanent[stone],face,0f,.60f,face.span+.035f,.085f,.38f,-.02f);
            if(City50Near(face))
                for(float x=-face.span*.5f+.85f;x<face.span*.5f-.2f;x+=.85f)
                    FaceBox(details["MetalDark"],face,x,.28f,.008f,.51f,.014f,.148f);
            return;
        }
        // Stone bases wrap the solid piers, not the glazed entrance openings.
        // The former continuous 44 cm strip is absent on the 5.0 shop fronts.
        float opening=style==Style.BrickArcade? .76f:.79f;
        for(int col=0;col<=columns;col++)
        {
            float width=bay*(1f-opening),x=-face.span*.5f+col*bay;
            if(col==0){x+=width*.25f;width*=.5f;}
            else if(col==columns){x-=width*.25f;width*=.5f;}
            for(int course=0;course<3;course++)
                FaceBox(permanent[stone],face,x,.18f+course*.355f,width+.065f,.34f,.35f,-.015f);
            FaceBox(permanent[stone],face,x,1.09f,width+.14f,.09f,.42f,.01f);
        }
        for(int col=0;col<columns;col++)
        {
            float x=-face.span*.5f+(col+.5f)*bay;
            FaceBox(permanent[stone],face,x,.055f,bay*opening,.11f,.48f,-.15f);
        }
    }

    private static void City50WindowHead(Facade face,float x,float y,float width,float height,
        string wall,string stone,int floor,Batches permanent,Batches details)
    {
        if(!City50Near(face))return;
        float top=y+height*.5f;
        if(wall=="BrickRed"||wall=="BrickPale")
        {
            // A coarse soldier course gives masonry lintels real relief. Each
            // brick is part of the shared batch; there are no window objects.
            int blocks=Mathf.Clamp(Mathf.RoundToInt((width+.18f)/.22f),6,15);
            float pitch=(width+.18f)/blocks;
            for(int i=0;i<blocks;i++)
                FaceBox(details[wall],face,x-(width+.18f)*.5f+(i+.5f)*pitch,top+.15f,
                        pitch-.012f,.26f,.14f,.045f);
            FaceBox(permanent[stone],face,x,top+.30f,width+.30f,.075f,.24f,.05f);
        }
        else
        {
            FaceBox(permanent[stone],face,x,top+.115f,width+.27f,.15f,.24f,.035f);
            FaceBox(permanent[stone],face,x,top+.23f,width+.39f,.075f,.32f,.055f);
            if((floor&1)==1)
                FaceBox(details[stone],face,x,top+.105f,.20f,.21f,.28f,.075f);
        }
        // Thin metal drip flashing under the existing projecting stone sill.
        FaceBox(details["MetalDark"],face,x,y-height*.5f-.13f,width+.12f,.022f,.10f,.13f);
    }

    private static void City50ShopFront(Facade face,Style style,int seed,string shop,int columns,float groundFloor,
        Batches permanent,Batches details)
    {
        float bay=face.span/columns;
        float entrance=-face.span*.5f+(columns/2+.5f)*bay;
        float doorway=bay*(style==Style.BrickArcade? .76f:.79f);
        float entryTop=groundFloor-.48f;
        string surround=style==Style.Townhouse?"Wood":"MetalDark";
        foreach(int side in new[]{-1,1})
            FaceBox(permanent[surround],face,entrance+side*(doorway*.5f+.015f),entryTop*.5f,
                    .12f,entryTop,.26f,-.025f);
        FaceBox(permanent[surround],face,entrance,entryTop+.03f,doorway+.24f,.12f,.29f,-.02f);
        if(shop!=null)
        {
            float signWidth=Mathf.Min(face.span*.72f,7.2f);
            FaceBox(permanent["SignDark"],face,0f,groundFloor+.23f,signWidth,.40f,.13f,.18f);
            FaceBox(details["Bronze"],face,0f,groundFloor+.025f,signWidth+.08f,.035f,.06f,.25f);
            Sign(details,face,shop,0f,groundFloor+.23f,signWidth-.32f,.30f,.254f);
        }
        // Different business entrances retain the same sidewalk clearances.
        // The cafe has a short pitched awning; the atelier a framed timber
        // portal; the kiosk/loft a shallow metal canopy with a projecting sign.
        if(style==Style.BrickArcade)
        {
            float width=Mathf.Min(doorway+.45f,3.8f),half=width*.5f;
            float back=entryTop+.10f,front=entryTop-.10f;
            Vector3 a=face.P(entrance-half,back,.10f),b=face.P(entrance+half,back,.10f);
            Vector3 c=face.P(entrance+half,front,1.05f),d=face.P(entrance-half,front,1.05f);
            FaceSurface(permanent["SignDark"],a,b,c,d,Vector3.up);
            FaceSurface(permanent["SignDark"],d,c,b,a,Vector3.down);
            FaceBox(permanent["SignDark"],face,entrance,front-.075f,width,.15f,.055f,1.05f);
            foreach(int side in new[]{-1,1})
            {
                Vector3 wall=face.P(entrance+side*half,entryTop-.38f,.08f);
                Vector3 tip=face.P(entrance+side*half,front-.02f,.95f);
                details["MetalDark"].Cylinder(wall,tip,.025f,.025f,6);
            }
            if(shop!=null)
            {
                float menu=entrance-doorway*.5f-.42f;
                FaceBox(permanent["Wood"],face,menu,1.45f,.46f,.76f,.08f,.075f);
                FaceBox(permanent["SignDark"],face,menu,1.45f,.38f,.66f,.025f,.13f);
                for(int line=0;line<5;line++)
                    FaceBox(details["StoneWarm"],face,menu-.015f,1.66f-line*.095f,.22f-line%2*.07f,.012f,.008f,.147f);
            }
        }
        else if(style==Style.Townhouse)
        {
            foreach(int side in new[]{-1,1})
            {
                FaceBox(permanent["StoneWarm"],face,entrance+side*(doorway*.5f+.14f),entryTop*.5f,.20f,entryTop,.32f,.015f);
                FaceBox(details["Bronze"],face,entrance+side*(doorway*.5f+.15f),2.25f,.13f,.32f,.12f,.235f);
            }
            FaceBox(permanent["StoneWarm"],face,entrance,entryTop+.17f,doorway+.56f,.22f,.68f,.15f);
            FaceBox(permanent["MetalDark"],face,entrance,entryTop+.32f,doorway+.66f,.075f,.78f,.15f);
            float panel=entrance+doorway*.5f+.30f;
            FaceBox(details["Bronze"],face,panel,1.38f,.13f,.24f,.03f,.205f);
            for(int bell=0;bell<3;bell++)FaceBox(details["MetalDark"],face,panel,1.31f+bell*.065f,.07f,.025f,.01f,.225f);
        }
        else
        {
            float canopyWidth=Mathf.Min(doorway+.65f,4f);
            FaceBox(permanent["MetalDark"],face,entrance,entryTop+.13f,canopyWidth,.14f,.95f,.39f);
            FaceBox(permanent["Bronze"],face,entrance,entryTop+.02f,canopyWidth,.075f,.055f,.87f);
            if(shop!=null)
            {
                float blade=entrance+doorway*.5f+.30f;
                FaceBox(permanent["MetalDark"],face,blade,groundFloor-.36f,.055f,.58f,.80f,.48f);
                FaceBox(details["Bronze"],face,blade,groundFloor-.67f,.07f,.045f,.84f,.48f);
            }
        }
    }

    private static float City50CurtainInset(int column,int columns)
    {
        int begin=Mathf.RoundToInt(columns/3f),end=Mathf.RoundToInt(columns*2f/3f);
        return column>=begin&&column<end?-.46f:-.19f;
    }
    private static float City50MullionInset(int column,int columns)
    {
        int begin=Mathf.RoundToInt(columns/3f),end=Mathf.RoundToInt(columns*2f/3f);
        return column>begin&&column<end?-.32f:-.065f;
    }
    private static void City50CurtainStructure(Facade face,int columns,float bottom,float top,Batches permanent,Batches details)
    {
        float bay=face.span/columns;
        foreach(int boundary in new[]{Mathf.RoundToInt(columns/3f),Mathf.RoundToInt(columns*2f/3f)})
        {
            float x=-face.span*.5f+boundary*bay;
            FaceBox(permanent["MetalDark"],face,x,(bottom+top)*.5f,.30f,top-bottom,.72f,-.02f);
            FaceBox(permanent["StoneCool"],face,x,(bottom+top)*.5f,.23f,top-bottom,.065f,.365f);
            // The recessed middle plane is bounded by actual deep side fins.
            // Horizontal shadow reveals mark three major parts of the tower.
        }
        if(top-bottom>40f)
            foreach(float portion in new[]{.34f,.68f})
            {
                int storeys=Mathf.Max(2,Mathf.RoundToInt((top-bottom)/3.65f));
                float y=bottom+Mathf.Round(storeys*portion)*(top-bottom)/storeys+.23f;
                FaceBox(permanent["MetalDark"],face,0f,y,face.span,.20f,.46f,.025f);
                FaceBox(permanent["Bronze"],face,0f,y+.12f,face.span,.04f,.12f,.25f);
            }
        // Deep fascia and ventilation blades finish the main curtain wall.
        FaceBox(permanent["StoneCool"],face,0f,top-.14f,face.span+.24f,.32f,.60f,.045f);
        for(int i=0;i<3;i++)
            FaceBox(details["MetalDark"],face,0f,bottom+.11f+i*.10f,face.span,.035f,.10f,.17f);
    }

    private static void City50TowerEntrance(Facade face,NeonCityBuildings.BuildingSite s,float podium,int columns,
        Batches permanent,Batches details)
    {
        float bay=face.span/columns;
        float x=-face.span*.5f+(columns/2+.5f)*bay;
        float door=bay-.37f;
        float top=Mathf.Min(podium-.45f,4.65f);
        foreach(int side in new[]{-1,1})
        {
            FaceBox(permanent["StoneCool"],face,x+side*(door*.5f+.27f),top*.5f,.43f,top,.60f,.08f);
            FaceBox(permanent["MetalDark"],face,x+side*(door*.5f+.03f),top*.5f,.10f,top,.32f,-.30f);
        }
        FaceBox(permanent["StoneCool"],face,x,top+.16f,door+.96f,.32f,.72f,.06f);
        float canopy=Mathf.Min(8f,door+3.5f);
        FaceBox(permanent["MetalDark"],face,x,top+.42f,canopy,.24f,2.30f,.85f);
        FaceBox(permanent["Bronze"],face,x,top+.275f,canopy,.045f,.16f,1.97f);
        // A visible lobby mezzanine and stone fascia separate the human-scale
        // podium from the tall office floors, without adding a physical step.
        FaceBox(permanent["StoneCool"],face,0f,podium-.37f,face.span,.28f,.64f,.04f);
        FaceBox(permanent["MetalDark"],face,0f,3.0f,face.span,.10f,.23f,-.04f);
        if(s.height>50f)
        {
            FaceBox(permanent["SignDark"],face,x,top+.16f,door+.55f,.25f,.05f,.46f);
            Sign(details,face,"NEON HOUSE",x,top+.16f,door+.22f,.19f,.491f);
            // Flush exterior door mat: purely visual, below the original floor.
            Rect(permanent["MetalDark"],face,x,.07f,door,.10f,.01f);
        }
    }

    private static void City50Complete(NeonCityBuildings.BuildingSite s,float ground,Style style,int seed,
        Batches permanent,Batches details)
    {
        float roof=ground+s.height;
        float plantY=roof+.15f;
        if(style==Style.CurtainWall)
        {
            float crown=s.height>50f?7.2f:3.4f;
            plantY=roof-crown+.25f;
            float terraceX=s.center.x+s.width*.41f;
            var center=new Vector3(terraceX,plantY+.50f,s.center.y+s.depth*.20f);
            City50PlantUnit(center,new Vector3(1.8f,1.0f,2.4f),permanent,details);
            // Horizontal crown louvers stay within the original tower height.
            var upper=s;upper.width*=.72f;upper.depth*=.76f;
            foreach(Vector2 normal in Cardinal)
            {
                var face=new Facade(upper,normal,roof-crown);
                for(int blade=0;blade<5;blade++)
                    FaceBox(details["MetalDark"],face,0f,crown-.65f+blade*.10f,face.span,.045f,.18f,.10f);
            }
        }
        else
        {
            var center=new Vector3(s.center.x-s.width*.21f,plantY+.38f,s.center.y+s.depth*.13f);
            City50PlantUnit(center,new Vector3(Mathf.Min(2.3f,s.width*.18f),.76f,1.5f),permanent,details);
            // Small vents and flashing bring the roof into the same scale as
            // the facade. They share existing materials and belong to the LOD.
            for(int vent=0;vent<2;vent++)
            {
                Vector3 p=new Vector3(s.center.x+s.width*(.14f+vent*.13f),roof+.04f,s.center.y-s.depth*.19f);
                details["MetalDark"].Cylinder(p,p+Vector3.up*.55f,.09f,.09f,8);
                details["MetalDark"].Cylinder(p+Vector3.up*.55f,p+Vector3.up*.64f,.14f,.14f,8);
            }
            if(s.width<20f)
            {
                // A pair of parapet drainage outlets, placed over the rear lot.
                foreach(int side in new[]{-1,1})
                    details["MetalDark"].Box(new Vector3(s.center.x+side*s.width*.32f,roof+.10f,s.center.y+s.depth*.5f+.07f),new Vector3(.18f,.14f,.33f));
            }
        }
    }
    private static void City50PlantUnit(Vector3 center,Vector3 size,Batches permanent,Batches details)
    {
        permanent["MetalDark"].Box(center,size);
        permanent["Roof"].Box(center+Vector3.down*(size.y*.5f+.06f),new Vector3(size.x+.30f,.12f,size.z+.30f));
        foreach(int side in new[]{-1,1})
            for(int blade=0;blade<6;blade++)
                details["StoneCool"].Box(center+new Vector3(0f,-size.y*.34f+blade*size.y*.12f,side*(size.z*.5f+.018f)),
                                         new Vector3(size.x*.88f,.032f,.055f));
        Vector3 top=center+Vector3.up*(size.y*.5f+.014f);
        float radius=Mathf.Min(size.x,size.z)*.30f;
        details["MetalDark"].Ring(top,radius*.85f,radius,20);
        details["Roof"].Disc(top+Vector3.down*.006f,radius*.84f,20);
        for(int blade=0;blade<5;blade++)
        {
            float angle=blade*Mathf.PI*2f/5f;
            Vector3 radial=new Vector3(Mathf.Cos(angle),0f,Mathf.Sin(angle));
            Vector3 tangent=new Vector3(-radial.z,0f,radial.x);
            details["StoneCool"].UpQuad(top+radial*radius*.15f,top+radial*radius*.82f+tangent*radius*.14f,
                                       top+radial*radius*.77f-tangent*radius*.18f,top-radial*radius*.02f);
        }
    }
}

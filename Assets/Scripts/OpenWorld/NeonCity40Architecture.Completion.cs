using System.Collections.Generic;
using UnityEngine;

// Offline-source architecture for the existing native map slots only.
// No placement search, road generation, live lights or additional colliders.
public static partial class NeonCity40Architecture
{
    static Material compactWindowMaterial;
    static Material NativeCompactWindowMaterial()
    {
        if(compactWindowMaterial!=null)return compactWindowMaterial;
        compactWindowMaterial=Resources.Load<Material>("NeonMapFacade/CompactGridWindows");
        if(compactWindowMaterial==null)throw new System.InvalidOperationException("Offline compact-window material missing; run NeonMapCityCompletionAssetsBake first");
        return compactWindowMaterial;
    }
    static Vector2 NativeCrownRatio(int seed)
    {
        switch(unchecked((uint)seed)%3){case 0:return new Vector2(.72f,.76f);case 1:return new Vector2(.58f,.90f);default:return new Vector2(.88f,.58f);}
    }
    static string NativeMapMaterialKey(string key,int seed)
    {
        uint n=unchecked((uint)seed)%6;
        if(key=="BrickRed"||key=="BrickPale")
            return n==0?"BrickRed":n==1?"BrickPale":n==2?"StoneWarm":n==3?"PlasterCream":n==4?"BrickPale":"BrickRed";
        if(key=="PlasterCream"||key=="PlasterSage")
            return n==0?"PlasterCream":n==1?"PlasterSage":n==2?"BrickPale":n==3?"BrickRed":n==4?"StoneWarm":"StoneCool";
        if(key=="GlassBlue"||key=="GlassSlate")return n==0||n==3?"GlassSlate":"GlassBlue";
        return key;
    }
    static void NativeCompactRows(NeonCityBuildings.BuildingSite section,float ground,float height,bool tower,Style style,
        NeonPilotBatch batch,List<Vector4> parameters,List<Vector4> metrics)
    {
        bool industrial=style==Style.IndustrialHall,parking=style==Style.ParkingGarage;
        int floors=industrial?1:Mathf.Clamp(Mathf.RoundToInt(height/(parking?3.2f:tower?4.4f:3.6f)),1,16);
        foreach(var normal in Cardinal)
        {
            var face=new Facade(section,normal,ground);
            int columns=Mathf.Clamp(Mathf.RoundToInt(face.span/(industrial?4.8f:parking?4.5f:tower?2.1f:3.65f)),industrial?1:3,25);
            float wr=industrial?.76f:parking?.90f:tower?.86f:.57f;
            float hr=industrial?.18f:parking?.66f:tower?.75f:.57f;
            Rect(batch,face,0,height*.5f,face.span,height,.032f);
            for(int i=0;i<4;i++)
            {
                parameters.Add(new Vector4(columns,floors,wr,hr));
                metrics.Add(new Vector4(face.span/columns*wr,height/floors*hr,industrial?.78f:.53f,industrial||parking?1:0));
            }
        }
    }
    static void NativeIndustrialHall(NeonCityBuildings.BuildingSite site,float ground,int seed,Batches permanent,Batches details)
    {
        float body=Mathf.Max(3,site.height-.6f),plinth=Mathf.Min(1.1f,body*.15f);
        string cladding=(unchecked((uint)seed)&1)==0?"MetalDark":"StoneCool";
        permanent[cladding].Box(new Vector3(site.center.x,ground+body*.5f,site.center.y),new Vector3(site.width,body,site.depth));
        permanent["Roof"].Box(new Vector3(site.center.x,ground+body+.06f,site.center.y),new Vector3(site.width,.12f,site.depth));
        foreach(var normal in Cardinal)
        {
            var face=new Facade(site,normal,ground);
            FaceBox(permanent["BrickPale"],face,0,plinth*.5f,face.span,plinth,.16f,.01f);
            FaceBox(permanent["MetalDark"],face,0,body-.10f,face.span,.20f,.22f,.015f);
            int frames=Mathf.Clamp(Mathf.RoundToInt(face.span/5.5f),2,12);
            for(int i=0;i<=frames;i++)FaceBox(permanent["MetalDark"],face,-face.span*.5f+i*face.span/frames,body*.5f,.12f,body,.19f,.005f);
            for(int i=0;i<frames;i++)
            {
                float x=-face.span*.5f+(i+.5f)*face.span/frames;
                Rect(permanent["GlassSlate"],face,x,body*.78f,face.span/frames*.75f,Mathf.Min(1.2f,body*.18f),.10f);
            }
            if(Vector2.Dot(site.front,normal)<.5f)continue;
            int doors=Mathf.Clamp(Mathf.RoundToInt(face.span/11),1,4);
            float height=Mathf.Min(4.2f,body*.65f),width=Mathf.Min(4.5f,face.span/(doors+1)*.72f);
            for(int door=0;door<doors;door++)
            {
                float x=-face.span*.5f+(door+1)*face.span/(doors+1);
                Rect(permanent["Roof"],face,x,height*.5f,width,height,.11f);
                foreach(int side in new[]{-1,1})FaceBox(permanent["MetalDark"],face,x+side*(width*.5f+.07f),height*.5f,.14f,height+.18f,.24f,.12f);
                FaceBox(permanent["MetalDark"],face,x,height+.10f,width+.28f,.20f,.30f,.12f);
                for(float y=.28f;y<height;y+=.36f)FaceBox(details["StoneCool"],face,x,y,width-.10f,.035f,.025f,.14f);
                FaceBox(details["Bronze"],face,x+width*.32f,1.15f,.06f,.24f,.07f,.17f);
            }
            // A human-scale side entrance remains within the original footprint margin.
            float entry=-face.span*.5f+Mathf.Min(1.25f,face.span*.12f);
            Rect(permanent["MetalDark"],face,entry,1.1f,.9f,2.2f,.14f);
            FaceBox(details["Bronze"],face,entry+.26f,1.05f,.045f,.28f,.08f,.20f);
            FaceBox(permanent["MetalDark"],face,entry,2.36f,1.4f,.12f,.8f,.37f);
        }
        int plants=1+(int)(unchecked((uint)seed)%3);
        for(int i=0;i<plants;i++)
        {
            float x=site.center.x+(i-(plants-1)*.5f)*Mathf.Min(3,site.width*.18f);
            permanent["StoneCool"].Box(new Vector3(x,ground+body+.25f,site.center.y+site.depth*.12f),new Vector3(1.2f,.35f,1.7f));
            for(int l=0;l<4;l++)details["MetalDark"].Box(new Vector3(x,ground+body+.13f+l*.07f,site.center.y+site.depth*.12f),new Vector3(1.22f,.025f,1.72f));
        }
    }
}

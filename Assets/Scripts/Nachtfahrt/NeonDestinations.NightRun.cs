using UnityEngine;

internal static partial class NeonDestinations
{
    // Fitted to the built forecourts. All solid-looking additions are outside
    // the vehicle/foot circulation and share the streamed lot's material batches.
    static void NightRunFrontage(Lot lot)
    {
        if (lot.Site != Meeting && lot.Site != EastGate && lot.Site.Id != "westbogen") return;
        lot.ResetPose();
        bool club=lot.Site==Meeting, works=lot.Site==EastGate;
        float x=club?-68.7f:works?20.3f:-33.6f;
        float z=club?34.31f:works?53.01f:53.4f;
        var enamel=Finish("Nachtschicht · tiefgrünes Email",new Color(.067f,.145f,.14f),.36f,.62f);
        var brass=Finish("Gebürstetes Messing",new Color(.54f,.36f,.17f),.78f,.46f);
        var ink=Finish("Warmer Siebdruck",new Color(.79f,.71f,.49f),.12f,.53f);
        // Railway-style enamel panels with a schematic of the three stops.
        // Strip construction shares one mesh per finish; no additional real-time lights.
        lot.Box(lot.Metal,x,z,1.49f,3.28f,1.58f,.11f);
        lot.Box(enamel,x,z-.077f,1.49f,3.16f,1.46f,.065f);
        lot.Box(brass,x,z-.116f,2.13f,2.95f,.027f,.018f);
        lot.Box(ink,x,z-.116f,1.32f,2.48f,.021f,.02f);
        for(int i=-1;i<=1;++i)
        {
            lot.Box(brass,x+i*1.12f,z-.132f,1.32f,.08f,.08f,.025f);
            lot.Box(ink,x+i*1.12f,z-.126f,1.20f,.018f,.19f,.019f);
        }
        lot.Box(lot.Glow,x,z-.15f,2.24f,2.92f,.033f,.06f);
        Lot.FitSign(lot.Label(club?"ABFAHRT AM MIDNIGHT YARD":works?"ARCHIV DER SPÄTSCHICHT":"ANNAHME  /  ABENDDIENST",
            x,z-.14f,1.83f,.091f,new Color(.93f,.87f,.71f)),2.91f,.39f);
        Lot.FitSign(lot.Label("MIDNIGHT YARD       OSTTOR       FONTANELLES",x,z-.15f,.982f,.05f,Color.white),2.9f,.20f);
        if (club) BuildShiftDispatch(lot,enamel,brass);
        if (!club && !works)
        {
            // The original dealership has a free forecourt west of the glazed showroom.
            var stone=NeonCity40.Material("StoneCool");
            lot.Box(stone,x,z+.18f,1.34f,3.82f,2.68f,.31f);
            lot.Box(lot.Metal,x,z-.5f,2.92f,4.35f,.16f,2.3f);
            lot.Box(brass,x,z-1.66f,2.89f,4.35f,.105f,.065f);
            lot.Props("painted_wooden_bench",x,z-.35f,RoadY,180);
            lot.Props("planter_box_02",x-3,z-.8f,RoadY,90);
        }
    }

    // The departure row looks south from the original parking apron. The old
    // dispatch window and shelter frame that view on the inside of its boundary.
    static void BuildShiftDispatch(Lot lot,Material enamel,Material brass)
    {
        const float back=16.32f;
        var brick=NeonCity40.Material("BrickRed");
        var sill=NeonCity40.Material("StoneWarm");
        var glass=DisplayGlass();
        var opal=Finish("Schalterleuchte · Opalglas",new Color(.88f,.73f,.52f),.08f,.47f,true);
        lot.Box(brick,-41,back,1.48f,15.2f,2.92f,.42f,true);
        lot.Box(sill,-41,back+.23f,.18f,15.3f,.35f,.11f);
        lot.Box(lot.Roof,-41,back+.67f,3.12f,16.0f,.22f,1.78f);
        lot.Box(brass,-41,back+1.57f,3.10f,16.0f,.12f,.065f);
        lot.Box(lot.Metal,-41,back+1.61f,3.01f,16.0f,.12f,.095f);
        foreach(float x in new[]{-48.3f,-41.0f,-33.7f})
        {
            lot.Box(lot.Metal,x,back+1.32f,1.54f,.115f,3.07f,.115f,true);
            lot.Box(lot.Metal,x,back+.56f,2.92f,.12f,.20f,1.62f);
        }
        foreach (float x in new[]{-48.4f,-33.6f})
        {
            lot.Box(sill,x,back+.18f,1.46f,.34f,2.90f,.24f);
            lot.Box(lot.Metal,x+.23f,back+1.36f,1.55f,.066f,2.99f,.071f);
        }
        // Recessed panes with painted reveals and a continuous limestone sill.
        lot.Box(lot.Metal,-44.8f,back+.26f,1.67f,5.34f,1.27f,.12f);
        for(int pane=0;pane<4;pane++)
        {
            float x=-46.74f+pane*1.29f;
            lot.Box(enamel,x,back+.346f,1.65f,1.20f,1.09f,.046f);
            lot.Box(glass,x,back+.383f,1.65f,1.18f,1.065f,.014f);
            lot.Box(lot.Metal,x,back+.403f,1.65f,.026f,1.066f,.026f);
            lot.Box(lot.Metal,x,back+.403f,1.37f,1.18f,.024f,.022f);
            lot.Box(brass,x,back+.398f,1.94f,1.19f,.027f,.016f);
        }
        lot.Box(sill,-44.8f,back+.45f,1.00f,5.68f,.12f,.52f);
        Lot.FitSign(lot.Label("TOURENANNAHME", -44.8f,back+.27f,2.61f,.095f,new Color(.95f,.90f,.77f),180),4.9f,.35f);
        lot.Box(enamel,-37.4f,back+.28f,2.01f,4.6f,.70f,.09f);
        Lot.FitSign(lot.Label("MIDNIGHT YARD     /     ABENDDIENST",-37.4f,back+.35f,2.01f,.070f,Color.white,180),4.35f,.43f);
        lot.Props("painted_wooden_bench",-37.55f,back+.66f,RoadY,180);
        lot.Props("metal_trash_can",-35.5f,back+.56f,RoadY,0);
        foreach(float x in new[]{-45.0f,-36.3f})
        {
            lot.Box(lot.Metal,x,back+1.45f,3.0f,3.6f,.095f,.20f);
            lot.Box(opal,x,back+1.49f,2.94f,3.45f,.044f,.14f);
            lot.Fixture(x,back+1.49f,2.88f,11f,8f,new Color(1,.81f,.62f));
        }
    }
}

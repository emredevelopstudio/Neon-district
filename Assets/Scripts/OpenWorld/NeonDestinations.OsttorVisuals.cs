using UnityEngine;

internal static partial class NeonDestinations
{
    // Part of the existing streamed destination chunk. The batches are visual only.
    private static void AddNightShiftCourtyard(Lot b)
    {
        b.ResetPose();
        var paving = NeonCity40.Material("Paving");
        var brick = NeonCity40.Material("BrickRed");
        var warm = new Color(1.0f, .78f, .51f);
        if (b.Site == Meeting)
        {
            // West of the old parking and manoeuvring rows, inside the club lot.
            const float x = -66, z = 32;
            b.Batch(paving).Horizontal(b.P(x-6,z-5).x, b.P(x-6,z-5).z,
                b.P(x+5,z+5).x, b.P(x+5,z+5).z, RoadY + .019f, .65f);
            b.Box(brick,x-2.7f,z+2.6f,1.34f,6.5f,2.68f,.27f,true);
            b.Box(brick,x-5.9f,z+.9f,1.34f,.23f,2.68f,3.4f,true);
            b.Box(b.Metal,x-2.7f,z+.55f,2.86f,6.8f,.21f,4.6f);
            b.Box(b.Roof,x-2.7f,z+.55f,3.02f,7.15f,.12f,4.9f);
            b.Box(b.Metal,x+.45f,z-1.6f,1.43f,.15f,2.86f,.15f);
            b.Box(b.Glow,x-2.7f,z-.8f,2.72f,5.6f,.034f,.06f);
            b.Box(b.Metal,x-2.7f,z+2.42f,2.13f,5.0f,.54f,.08f);
            Lot.FitSign(b.Label("MIDNIGHT YARD   ·   SPÄTSCHICHT",x-2.7f,z+2.36f,2.14f,.105f,Color.white),4.7f,.41f);
            b.Props("painted_wooden_bench",x-2.5f,z+1.7f,RoadY,180);
            b.Props("metal_trash_can",x-.25f,z+1.7f,RoadY,0);
            b.Props("planter_box_02",x-5,z-2.3f,RoadY,90);
            b.Props("planter_box_02",x+2.9f,z+3.5f,RoadY,0);
            for (int i = 0; i < 5; ++i)
                b.Strip(b.White,new Vector2(x-2.2f+i*.65f,z-6.65f),new Vector2(x-2.2f+i*.65f,z-4.7f),.24f);
            b.Fixture(x-2.7f,z-.2f,2.67f,9,3.6f,warm);
            return;
        }

        // Frames the west approach to the showroom. Keep clear of the dealer's glass,
        // interactive entrance, marked bays and the existing public road corridor.
        const float booth = 20.3f, front = 52;
        // Planting and a low directory carry the showroom materials out to the
        // forecourt. Both verges are outside the drive aisle and crossing mouth.
        foreach (float curb in new[] { -13.8f, 13.8f })
        {
            b.Box(paving,curb,19.7f,.18f,2.0f,.36f,6.15f);
            b.Props("planter_box_02",curb,18.8f,.37f,90);
            b.Props("planter_box_02",curb,21.2f,.37f,90);
        }
        b.Box(b.Metal,12.1f,22.4f,1.04f,.23f,2.08f,.34f);
        b.Box(b.Accent,12.1f,22.4f,1.65f,3.0f,.64f,.13f);
        Lot.FitSign(b.Label("OSTTOR   /   VORPLATZ",12.1f,22.3f,1.65f,.10f,Color.white),2.75f,.51f);
        b.Batch(paving).Horizontal(b.P(10,49).x,b.P(10,49).z,b.P(23.9f,53.4f).x,b.P(23.9f,53.4f).z,
            RoadY + .020f,.65f);
        b.Box(brick,booth,53.25f,1.26f,4.6f,2.52f,.25f,true);
        b.Box(b.Metal,booth,52.20f,2.73f,4.9f,.21f,2.1f);
        b.Box(b.Roof,booth,52.20f,2.87f,5.15f,.16f,2.20f);
        b.Box(b.Metal,booth-2.1f,51.25f,1.31f,.10f,2.62f,.10f);
        b.Box(b.Metal,booth+2.1f,51.25f,1.31f,.10f,2.62f,.10f);
        b.Box(b.Metal,booth,front+.84f,.91f,1.36f,1.82f,.29f);
        b.Box(paving,booth,front+.48f,1.02f,1.45f,.08f,.84f);
        b.Box(b.White,booth,front+.24f,1.075f,.48f,.035f,.34f);
        b.Box(b.Accent,booth,front+.63f,2.08f,3.9f,.52f,.11f);
        Lot.FitSign(b.Label("OSTTOR   ·   SCHICHTBUCH",booth,front+.56f,2.08f,.105f,Color.white),3.6f,.42f);
        b.Box(b.Glow,booth,51.58f,2.59f,3.8f,.04f,.06f);
        b.Props("planter_box_02",13.35f,52.8f,RoadY,0);
        b.Props("painted_wooden_bench",15.5f,52.45f,RoadY,180);
        b.Props("metal_trash_can",17,52.65f,RoadY,0);
        b.Fixture(booth,51.9f,2.58f,9,2.7f,warm);
    }
}

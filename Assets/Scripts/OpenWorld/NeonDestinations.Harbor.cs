using System.Collections.Generic;
using UnityEngine;

internal static partial class NeonDestinations
{
    private static void BuildHarbor(Lot b)
    {
        Material wall = NeonCity40.Material("BrickRed");
        Material zinc = Finish("Harbor ribbed cladding", new Color(.37f, .43f, .44f), .28f);
        Material orange = Finish("Harbor safety orange", new Color(.91f, .42f, .09f), .17f);
        Material darkTyre = Finish("Drift tyre trace", new Color(.115f, .112f, .106f), 0, .24f);
        Material edge = Finish("Dock paint blue", new Color(.11f, .36f, .44f), .02f);
        Material[] container = {
            Finish("Freight oxide red", new Color(.44f, .18f, .135f), .20f),
            Finish("Freight marine blue", new Color(.135f, .32f, .39f), .20f),
            Finish("Freight old yellow", new Color(.65f, .50f, .25f), .20f),
            Finish("Freight ivory", new Color(.56f, .57f, .48f), .20f)
        };

        b.Slab("Driftkai continuous asphalt", b.Asphalt, -111, 18, 128, 324);
        b.Slab("Quay concrete apron", b.Concrete, 128, 18, 145, 324);
        b.Slab("Quay maintenance north apron", b.Concrete, 145, 300, 281, 324);
        b.Slab("Quay maintenance south apron", b.Concrete, 145, 18, 281, 60);
        b.Slab("Quay outer walkway", b.Concrete, 281, 18, 292, 324);
        b.Slab("Quay finger pier", b.Concrete, 145, 176, 224, 183);
        b.Box(b.Concrete, 144f, 180f, -2.5f, 2f, 5f, 240f, true);
        b.Box(b.Concrete, 282f, 180f, -2.5f, 2f, 5f, 240f);
        b.Box(b.Concrete, 212.5f, 60f, -2.5f, 138f, 5f, 2f);
        b.Box(b.Concrete, 212.5f, 300f, -2.5f, 138f, 5f, 2f);
        b.Box(b.Concrete, 184.5f, 179.5f, -2f, 79f, 4f, 7f);

        var water = Resources.Load<Shader>("NeonDestinations/HarborWater");
        if (water != null)
        {
            if (!Finishes.TryGetValue("Harbor water", out Material waterMaterial) || waterMaterial == null)
                Finishes["Harbor water"] = waterMaterial = new Material(water) { name = "Südhafen basin water" };
            var surface = new NeonPilotBatch(b.Root, "Tidal basins", waterMaterial);
            surface.Horizontal(b.Site.Origin.x + 143f, b.Site.Origin.z + 59f,
                b.Site.Origin.x + 282f, b.Site.Origin.z + 301f, -1.46f);
            surface.Finish(false);
        }
        b.Fence(140, 49, 140, 172);
        b.Fence(140, 186, 140, 305);
        b.Fence(140, 172, 220, 172);
        b.Fence(140, 186, 220, 186);
        b.Fence(220, 172, 220, 186);
        b.Fence(286, 22, 286, 319);
        b.Fence(-109, 19, -13, 19);
        b.Fence(13, 19, 278, 19);
        b.Fence(-109, 19, -109, 322);
        if(NeonExactRoadWorld.Enabled)
        {b.Fence(-109,322,93.5f,322);b.Fence(106.5f,322,280,322);}
        else b.Fence(-109, 322, 280, 322);

        for (int z = 58; z <= 299; z += 13)
        {
            b.Batch(b.Metal).Cylinder(b.P(142.7f, z, -.1f), b.P(142.7f, z, .62f), .24f, .24f, 10);
            b.Box(b.Metal, 142.7f, z, .64f, .65f, .15f, .35f);
            b.Box(NeonCity40.Material("Rubber"), 145.5f, z, -.8f, .38f, 1.34f, .61f);
        }

        Warehouse(-91, 142, 27f, 82f, "LAGERHALLE  04");
        Warehouse(-84, 285, 39f, 54f, "ZOLL  /  WERKSTATT");
        for (int i = 0; i < 8; i++)
        {
            float x = -60 + 15f * i;
            Freight(x, 313, 0, container[i % 4], 12.18f);
            if (i % 3 != 1) Freight(x, 313, 2.63f, container[(i + 1) % 4], 12.18f);
        }
        for (int i = 0; i < 5; i++)
        {
            float x = 67f + 14f * i;
            Freight(x, 28, 0, container[(i + 2) % 4], 12.18f);
            if (i % 2 == 0) Freight(x, 28, 2.63f, container[i % 4], 12.18f);
        }
        Crane(104, orange);
        Crane(247, zinc);
        Material hull = Finish("Workboat hull", new Color(.065f, .095f, .113f), .24f);
        Material deck = Finish("Workboat deck", new Color(.33f, .34f, .30f), .20f);
        Material marineWhite = Finish("Workboat cabin paint", new Color(.72f, .74f, .66f), .12f);
        BoatHull(164, 126, 8f, 27f, .68f, hull, deck);
        b.Box(marineWhite, 164f, 124f, 1.75f, 5.9f, 2.1f, 8.3f);
        b.Box(b.Metal, 164f, 124f, 2.89f, 6.3f, .19f, 8.7f);
        b.Box(NeonCity40.Material("GlassSlate"), 164f, 128.18f, 2.15f, 5.47f, .82f, .10f);
        b.Box(NeonCity40.Material("GlassSlate"), 160.98f, 124f, 2.12f, .10f, .83f, 7.4f);
        b.Box(NeonCity40.Material("GlassSlate"), 167.02f, 124f, 2.12f, .10f, .83f, 7.4f);
        b.Box(orange, 164f, 121f, 3.94f, 1.12f, 2.1f, 1.12f);
        b.Batch(b.Metal).Cylinder(b.P(164f, 126f, 2.91f), b.P(164f, 126f, 5.70f), .058f, .042f);
        b.Box(b.Glow, 164f, 126f, 5.62f, .18f, .18f, .18f);
        BoatHull(200, 247, 13f, 59f, .12f, hull, deck);
        Freight(200, 235, .14f, container[0], 10.2f);
        Freight(200, 241, .14f, container[1], 10.2f);
        Freight(200, 249, .14f, container[3], 10.2f);
        Freight(200, 255, .14f, container[2], 10.2f);
        b.Box(marineWhite, 200, 269, 1.1f, 6.4f, 2.0f, 5.7f);
        b.Box(NeonCity40.Material("GlassSlate"), 200, 266.11f, 1.48f, 5.8f, .65f, .12f);
        b.Props("wooden_crate_01", -73, 126, RoadY, 20);
        b.Props("hand_truck", -74, 129, RoadY, 90);
        b.Props("portable_generator", -74, 282, RoadY, 10);
        b.Props("painted_wooden_bench", 26, 26, RoadY, 0);
        b.Bays(-66, 24, 10);
        b.Pole(-102, 65, 12f, new Color(1f, .82f, .61f));
        b.Pole(-103, 226, 12f, new Color(1f, .82f, .61f));
        b.Pole(117, 52, 12f, new Color(.73f, .88f, 1f));
        b.Pole(117, 187, 12f, new Color(.73f, .88f, 1f));
        b.Pole(117, 292, 12f, new Color(1f, .79f, .55f));
        b.Pole(42, 297, 12f, new Color(.78f, .88f, 1f));
        b.Box(b.Metal, 28, 30, 2.0f, 13.5f, 2.15f, .25f);
        b.Label("DRIFTKAI  /  EINFAHRT", 28, 29.81f, 2.2f, .43f, b.Site.Accent);
        b.Label("FAHRTRICHTUNG  ·  AUSLAUF FREIHALTEN", 28, 29.80f, 1.55f, .19f, Color.white);

        List<Vector3> course = DriftLine();
        for (int i = 1; i < course.Count; i++)
        {
            Vector3 a = course[i - 1] - b.Site.Origin, c = course[i] - b.Site.Origin;
            Vector2 from = new Vector2(a.x, a.z), to = new Vector2(c.x, c.z);
            Vector2 tangent = (to - from).normalized, outward = new Vector2(tangent.y, -tangent.x);
            b.Strip(edge, from + outward * 8.9f, to + outward * 8.9f, .24f);
            b.Strip(b.White, from - outward * 8.9f, to - outward * 8.9f, .11f);
            if (i % 8 < 6 && Vector2.Distance(from, to) < 12f)
            {
                float shift = Mathf.Sin(i * .22f) * .95f;
                b.Strip(darkTyre, from + outward * (shift + 1.6f), to + outward * (shift + 1.6f), .16f, RoadY + .003f);
                b.Strip(darkTyre, from + outward * shift, to + outward * shift, .13f, RoadY + .003f);
            }
        }
        foreach (float z in new[] { 82f, 123f, 170f, 210f })
        {
            b.Strip(orange, new Vector2(-3.5f, z), new Vector2(0, z + 3f), .17f);
            b.Strip(orange, new Vector2(0, z + 3f), new Vector2(3.5f, z), .17f);
        }

        void Warehouse(float x, float z, float width, float length, string title)
        {
            b.Box(wall, x, z, 3.4f, width, 6.8f, length, true);
            b.Box(zinc, x, z, 6.02f, width + .12f, 1.65f, length + .12f);
            b.Box(b.Roof, x, z, 6.95f, width + .8f, .32f, length + .8f);
            b.Box(b.Roof, x, z, 7.15f, width * .48f, .30f, length * .82f);
            for (float along = z - length * .5f + 7f; along < z + length * .5f - 3f; along += 10f)
            {
                b.Box(b.Metal, x + width * .5f + .08f, along, 2.0f, .13f, 3.65f, 4.8f);
                b.Box(zinc, x + width * .5f + .17f, along, 2.0f, .13f, 3.21f, 4.37f);
                for (int i = 0; i < 8; i++)
                    b.Box(b.Metal, x + width * .5f + .25f, along, .52f + .40f * i, .025f, .04f, 4.35f);
                b.Box(NeonCity40.Material("GlassSlate"), x + width * .5f + .07f, along, 4.9f, .10f, .84f, 5.8f);
            }
            b.Label(title, x + width * .5f + .17f, z, 5.85f, .44f, Color.white, -90f);
        }

        void Freight(float x, float z, float floor, Material color, float length)
        {
            b.Box(color, x, z, floor + 1.33f, length, 2.59f, 2.44f, true);
            for (int i = 1; i < 23; i++)
            {
                float panel = x - length * .5f + i * length / 23f;
                b.Box(color, panel, z - 1.224f, floor + 1.33f, .095f, 2.37f, .075f);
                b.Box(color, panel, z + 1.224f, floor + 1.33f, .095f, 2.37f, .075f);
            }
            foreach (float side in new[] { -1f, 1f })
            {
                b.Box(b.Metal, x + side * (length * .5f - .06f), z - 1.225f, floor + 1.33f, .15f, 2.59f, .10f);
                b.Box(b.Metal, x + side * (length * .5f - .06f), z + 1.225f, floor + 1.33f, .15f, 2.59f, .10f);
                b.Box(b.Metal, x + length * .5f + .052f, z + .59f * side, floor + 1.33f, .10f, 2.42f, .067f);
            }
        }

        void Crane(float z, Material color)
        {
            var beam = b.Batch(color);
            for (int i = -1; i <= 1; i += 2)
            {
                float leg = z + i * 6.2f;
                b.Box(color, 132f, leg, 7.7f, 1.28f, 15.4f, 1.30f, true);
                b.Box(color, 141f, leg, 7.7f, 1.28f, 15.4f, 1.30f, true);
                b.Box(color, 136.5f, leg, 15.3f, 11f, 1.25f, 1.2f);
                beam.Cylinder(b.P(132f, leg, 11), b.P(140f, leg, 15.3f), .29f, .29f, 4);
            }
            b.Box(color, 136.5f, z, 16.3f, 6f, 2.6f, 14f);
            b.Box(b.Metal, 139.5f, z - 2f, 18.5f, 4.8f, 2.8f, 5f);
            b.Box(NeonCity40.Material("GlassBlue"), 142f, z - 2f, 18.7f, .14f, 1.45f, 4.2f);
            b.Box(color, 137.4f, z, 19.3f, 3.8f, 3.8f, 2.7f);
            b.Box(color, 162f, z, 21.0f, 61f, .75f, 1.25f);
            b.Box(color, 162f, z, 24.4f, 61f, .55f, .78f);
            for (int i = 0; i < 10; i++)
                beam.Cylinder(b.P(132f + i * 6f, z, 21), b.P(138f + i * 6f, z, 24.4f), .19f, .19f, 4);
            beam.Cylinder(b.P(182, z, 21), b.P(182, z, 8), .055f, .055f, 6);
            b.Box(b.Metal, 182f, z, 7.65f, 3.1f, .54f, 1.6f);
            b.Box(b.Glow, 135, z, 19.9f, .25f, .31f, .25f);
            b.Fixture(135, z, 15.1f, 38f, 4.8f, new Color(.80f, .90f, 1f));
        }

        void BoatHull(float x, float z, float width, float length, float top, Material sides, Material upper)
        {
            var outline = new[] {
                new Vector2(0f,.50f), new Vector2(.43f,.32f), new Vector2(.50f,.08f),
                new Vector2(.49f,-.39f), new Vector2(.34f,-.49f), new Vector2(-.34f,-.49f),
                new Vector2(-.49f,-.39f), new Vector2(-.50f,.08f), new Vector2(-.43f,.32f)
            };
            for (int i = 0; i < outline.Length; i++)
            {
                Vector2 a = outline[i], c = outline[(i + 1) % outline.Length];
                Vector3 upperA = b.P(x + a.x * width, z + a.y * length, top);
                Vector3 upperB = b.P(x + c.x * width, z + c.y * length, top);
                Vector3 baseA = b.P(x + a.x * width * .74f, z + a.y * length * .95f, -2.3f);
                Vector3 baseB = b.P(x + c.x * width * .74f, z + c.y * length * .95f, -2.3f);
                b.Batch(sides).Quad(baseA, baseB, upperB, upperA);
                b.Batch(upper).Triangle(b.P(x, z, top), upperA, upperB);
                b.Batch(b.Metal).Cylinder(upperA, upperB, .085f, .085f, 5);
            }
        }
    }
}

using UnityEngine;

public static partial class OpenWorldLandscape
{
    private static void RegionalDistrictGable(RegionalBatch tiles, RegionalBatch trim,
        float x, float z, float y, float width, float depth, bool hipped)
    {
        float halfX = width * .5f + .25f, halfZ = depth * .5f + .25f;
        float rise = Mathf.Min(width * .22f, 5.4f);
        float ridgeEnd = hipped ? halfZ * .63f : halfZ;
        var leftNear = new Vector3(x - halfX, y, z - halfZ);
        var rightNear = new Vector3(x + halfX, y, z - halfZ);
        var leftFar = new Vector3(x - halfX, y, z + halfZ);
        var rightFar = new Vector3(x + halfX, y, z + halfZ);
        var ridgeNear = new Vector3(x, y + rise, z - ridgeEnd);
        var ridgeFar = new Vector3(x, y + rise, z + ridgeEnd);
        tiles.Quad(leftNear, leftFar, ridgeFar, ridgeNear);
        tiles.Quad(ridgeNear, ridgeFar, rightFar, rightNear);
        if (hipped)
        {
            tiles.Triangle(leftNear, ridgeNear, rightNear);
            tiles.Triangle(leftFar, rightFar, ridgeFar);
        }
        else
        {
            trim.Triangle(leftNear, ridgeNear, rightNear);
            trim.Triangle(leftFar, rightFar, ridgeFar);
        }
        tiles.Box(new Vector3(x, y + rise, z), new Vector3(.23f, .16f, ridgeEnd * 2f));
    }
}

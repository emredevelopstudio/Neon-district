using UnityEngine;

namespace NeonDistrict.LivingCity
{
    /// <summary>
    /// Deliberately restricted pilot routes, not a general city navigation mesh.
    /// The workshop sidewalk is a 4-6 m annulus around each (±13, 113)
    /// corner. All non-crossing waypoints follow its centre or the 7-9 m walk.
    /// Crossing segments are explicitly marked and must be traffic-controlled.
    /// </summary>
    public static class CityPedestrianNavigation
    {
        public const int PilotCrossingSegment = 4;

        public static Vector3[] BuildPilotPath(bool reverse)
        {
            var path = new[]
            {
                new Vector3(-8f, .1f, 130f), new Vector3(-8f, .1f, 113f),
                new Vector3(-8.1f, .1f, 112f), new Vector3(-8.4f, .1f, 111.05f),
                new Vector3(-9f, .1f, 110f), new Vector3(9f, .1f, 110f),
                new Vector3(8.4f, .1f, 111.05f), new Vector3(8.1f, .1f, 112f),
                new Vector3(8f, .1f, 113f), new Vector3(8f, .1f, 130f)
            };
            if (reverse) System.Array.Reverse(path);
            return path;
        }
    }
}

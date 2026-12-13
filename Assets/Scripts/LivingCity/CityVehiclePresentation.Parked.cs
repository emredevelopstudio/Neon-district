using UnityEngine;

namespace NeonDistrict.LivingCity
{
    public sealed partial class CityVehiclePresentation
    {
        // The parking baker groups submeshes by the same finish rules as moving traffic.
        public static int ParkedFinish(string id, string node) => (int)Surface(id, node);

        public static Material ParkedMaterial(Material source, int finish, int colour)
        {
            var kind = (Finish)finish;
            if (kind == Finish.Original) return source;
            var variants = Finishes(source, kind);
            return variants[colour % variants.Length];
        }
    }
}
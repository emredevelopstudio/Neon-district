using System;
using UnityEngine;

// Circuit-only assets share the photographed aggregate/normal/roughness scan,
// but do not modify the public road material or global graphics settings.
public static class NeonCircuitSurface
{
    static Material asphalt,white,red;
    static Material Load(ref Material cached,string resource)
    {
        if(cached==null)cached=Resources.Load<Material>("NeonCircuitSurfaces/"+resource);
        if(cached==null)throw new InvalidOperationException("Circuit PBR material missing: "+resource);
        return cached;
    }
    public static Material Asphalt=>Load(ref asphalt,"Asphalt");
    public static Material White=>Load(ref white,"WhitePaint");
    public static Material Red=>Load(ref red,"RedPaint");
}

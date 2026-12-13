using UnityEngine;

/// <summary>Exact planted ground and visual-only paths in the authored downtown gardens.</summary>
public static class NeonCityGreenPlan
{
    public static readonly bool Enabled=System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-neon-city-green-reference")<0;
    public struct Bed
    {
        public Rect bounds;
        public bool round,flowers;
        public float height;
        public Bed(float x0,float z0,float x1,float z1,bool flowers=false,bool round=false,float height=float.NaN)
        {bounds=Rect.MinMaxRect(x0,z0,x1,z1);this.flowers=flowers;this.round=round;this.height=height;}
        public bool Contains(float x,float z,float inset=0)
        {
            if(round){float radius=bounds.width*.5f-inset;return radius>0&&(new Vector2(x,z)-bounds.center).sqrMagnitude<radius*radius;}
            return x>=bounds.xMin+inset&&x<=bounds.xMax-inset&&z>=bounds.yMin+inset&&z<=bounds.yMax-inset;
        }
        public float EdgeDistance(float x,float z)
        {
            if(round)return bounds.width*.5f-Vector2.Distance(new Vector2(x,z),bounds.center);
            return Mathf.Min(Mathf.Min(x-bounds.xMin,bounds.xMax-x),Mathf.Min(z-bounds.yMin,bounds.yMax-z));
        }
    }
    public static readonly Bed[] Beds={
        new Bed(32.3f,71.3f,44.4f,88.1f),new Bed(49.6f,73.4f,72.4f,88.1f),new Bed(77.6f,71.3f,88.1f,88.1f),
        new Bed(12.25f,114.2f,14.95f,118f,true),new Bed(19.65f,114.2f,22.35f,118f,true),
        new Bed(-14.95f,114.2f,-12.25f,118f,true),new Bed(-22.35f,114.2f,-19.65f,118f,true),
        new Bed(35.15f,136.15f,40.85f,141.85f,true),new Bed(50.15f,136.15f,55.85f,141.85f,true),
        new Bed(182.2f,136.4f,185.8f,140f,true,true,-.162f),new Bed(182.2f,181.4f,185.8f,185f,true,true,-.162f)
    };
    static readonly Rect[] Paths={
        Rect.MinMaxRect(32,88.4f,89,91.1f),Rect.MinMaxRect(45,71,77,73.1f),
        Rect.MinMaxRect(45,73,49,88.6f),Rect.MinMaxRect(73,73,77,88.6f),
        Rect.MinMaxRect(34.6f,75.8f,39.2f,78.2f),Rect.MinMaxRect(15.9f,108.9f,18.6f,122.5f),
        Rect.MinMaxRect(177,132,201.95f,190),Rect.MinMaxRect(230.05f,136,243,184),
        Rect.MinMaxRect(109,158,177,161),Rect.MinMaxRect(201.9f,136,230.1f,139.3f)
    };
    static readonly Rect[] CornerCourts={Rect.MinMaxRect(11.22f,109.03f,23.08f,122.43f),Rect.MinMaxRect(-23.08f,109.03f,-11.22f,122.43f)};
    public static bool OwnsGrass(float x,float z)
    {if(!Enabled||x< -24||x>187||z<70||z>191)return false;foreach(var bed in Beds)if(bed.Contains(x,z))return true;return false;}
    public static bool IsPaving(float x,float z,float margin=0)
    {
        if(!Enabled||x< -25||x>245||z<70||z>192)return false;
        foreach(var bed in Beds)if(bed.flowers&&bed.Contains(x,z))return false;
        foreach(var r in Paths)if(x>=r.xMin-margin&&x<=r.xMax+margin&&z>=r.yMin-margin&&z<=r.yMax+margin)return true;
        foreach(var r in CornerCourts)if(x>=r.xMin-margin&&x<=r.xMax+margin&&z>=r.yMin-margin&&z<=r.yMax+margin)return true;
        return false;
    }
    public static bool ExcludesGenericGrass(float x,float z)=>OwnsGrass(x,z)||IsPaving(x,z,.4f)||NeonDowntownPlan.ExcludesGenericGrass(x,z);
}

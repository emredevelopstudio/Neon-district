using UnityEngine;

public static class NeonSuzukaSite
{
    public static Rect Bounds => Rect.MinMaxRect(4900f,-2410f,7740f,-790f);
    // 7 x 7 km world plus the Neon Ring precinct and this circuit east of it.
    public static Rect MapBounds => Rect.MinMaxRect(NeonWorldBounds.MinX,NeonWorldBounds.RingPrecinctSouth,Bounds.xMax+100f,NeonWorldBounds.MaxZ);
    public static bool Contains(Vector3 p,float padding=0f)
    {
        Rect b=Bounds;return p.x>=b.xMin-padding&&p.x<=b.xMax+padding&&p.z>=b.yMin-padding&&p.z<=b.yMax+padding;
    }
}

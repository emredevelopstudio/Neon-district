using System.Collections.Generic;
using UnityEngine;

// Geometry inspection in the steering frame. Only referenced vertices count:
// G82's split meshes retain vertices from the other three wheels in their buffers.
public static class NeonWheelSpinGeometry
{
    public static bool TryMeasure(Transform rolling, Transform frame, out Vector3 axis, out Vector3 center, out string source)
    {
        axis=Vector3.right; center=frame.InverseTransformPoint(rolling.position); source="";
        List<Vector3> best=null; float bestRadius=0;
        foreach(var filter in rolling.GetComponentsInChildren<MeshFilter>(true))
        {
            var renderer=filter.GetComponent<Renderer>(); var mesh=filter.sharedMesh;
            if(renderer==null || !renderer.enabled || !filter.gameObject.activeInHierarchy || mesh==null || !mesh.isReadable) continue;
            var vertices=mesh.vertices; var used=new HashSet<int>(mesh.triangles); if(used.Count<24) continue;
            var points=new List<Vector3>(used.Count);
            foreach(int i in used) points.Add(frame.InverseTransformPoint(filter.transform.TransformPoint(vertices[i])));
            var bounds=new Bounds(points[0],Vector3.zero); foreach(var point in points) bounds.Encapsulate(point);
            // A complete rim or tyre has a large circular Y/Z footprint. Avoid
            // small off-centre logos/bolts and retain the denser mesh on ties.
            float radius=Mathf.Min(bounds.size.y,bounds.size.z);
            if(radius<.25f || radius>1.5f || radius<bestRadius-.015f) continue;
            if(best!=null && Mathf.Abs(radius-bestRadius)<.015f && best.Count>=points.Count) continue;
            best=points; bestRadius=radius; source=filter.name;
        }
        if(best==null) return false;
        Vector3 mean=Vector3.zero; foreach(var p in best) mean+=p; mean/=best.Count;
        // The least-variance principal axis of a circular rim/tyre is its axle.
        // Jacobi diagonalization handles camber and mirrored import transforms.
        var a=new double[3,3]; var vectors=new double[3,3];
        for(int i=0;i<3;i++) vectors[i,i]=1;
        foreach(var p in best) { var d=p-mean; for(int i=0;i<3;i++) for(int j=0;j<3;j++) a[i,j]+=(double)d[i]*d[j]; }
        for(int iter=0;iter<24;iter++)
        {
            int p=0,q=1; if(System.Math.Abs(a[0,2])>System.Math.Abs(a[p,q])){p=0;q=2;} if(System.Math.Abs(a[1,2])>System.Math.Abs(a[p,q])){p=1;q=2;}
            if(System.Math.Abs(a[p,q])<1e-10) break;
            double angle=.5*System.Math.Atan2(2*a[p,q],a[q,q]-a[p,p]), c=System.Math.Cos(angle),s=System.Math.Sin(angle);
            for(int k=0;k<3;k++){double x=a[k,p],y=a[k,q];a[k,p]=c*x-s*y;a[k,q]=s*x+c*y;}
            for(int k=0;k<3;k++){double x=a[p,k],y=a[q,k];a[p,k]=c*x-s*y;a[q,k]=s*x+c*y;}
            for(int k=0;k<3;k++){double x=vectors[k,p],y=vectors[k,q];vectors[k,p]=c*x-s*y;vectors[k,q]=s*x+c*y;}
        }
        int least=0; for(int i=1;i<3;i++) if(a[i,i]<a[least,least]) least=i;
        axis=new Vector3((float)vectors[0,least],(float)vectors[1,least],(float)vectors[2,least]).normalized;
        if(axis.x<0) axis=-axis;
        if(axis.x<.9f) return false;
        // Circumference extents locate the hub in its wheel plane; preserve the
        // authored axial offset so track width and brake placement do not shift.
        Vector3 u=Vector3.ProjectOnPlane(Vector3.up,axis).normalized,v=Vector3.Cross(axis,u);
        float uMin=float.PositiveInfinity,uMax=float.NegativeInfinity,vMin=uMin,vMax=uMax;
        foreach(var p in best){float pu=Vector3.Dot(p,u),pv=Vector3.Dot(p,v);uMin=Mathf.Min(uMin,pu);uMax=Mathf.Max(uMax,pu);vMin=Mathf.Min(vMin,pv);vMax=Mathf.Max(vMax,pv);}
        center=axis*Vector3.Dot(center,axis)+u*((uMin+uMax)*.5f)+v*((vMin+vMax)*.5f);
        return true;
    }
}

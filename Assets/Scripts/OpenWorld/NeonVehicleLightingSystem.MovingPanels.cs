using UnityEngine;

public sealed partial class NeonVehicleLightingSystem
{
    sealed class MovingOptic
    {
        public Transform transform,parent;
        public Vector3 position,scale;
        public Quaternion rotation;
    }
    readonly MovingOptic[] f82BootOptics=new MovingOptic[4];
    internal void ApplyF82BootPose(Matrix4x4 delta)
    {
        if(modelId!="bmw_m4_f82")return;
        for(int i=0;i<4;i++)
        {
            Transform optic=i<2?reverses[i]?.transform:reverseSpill[i-2]?.transform;
            if(optic==null){f82BootOptics[i]=null;continue;}
            var rest=f82BootOptics[i];
            if(rest==null||rest.transform!=optic)
                f82BootOptics[i]=rest=new MovingOptic{transform=optic,parent=optic.parent,position=optic.localPosition,rotation=optic.localRotation,scale=optic.localScale};
            if(rest.parent==null)continue;
            Matrix4x4 pose=delta*rest.parent.localToWorldMatrix*Matrix4x4.TRS(rest.position,rest.rotation,rest.scale);
            optic.SetPositionAndRotation(pose.GetColumn(3),pose.rotation);
        }
    }
}

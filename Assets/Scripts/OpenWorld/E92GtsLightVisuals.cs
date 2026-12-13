using System.Collections.Generic;
using UnityEngine;

// The supplied GTS uses one red-glass mesh for both rear lamps and the
// high-mounted brake lamp. Separate its original triangles so the two lamp
// functions can be switched independently without drawing shapes on the body.
public sealed class E92GtsLightVisuals : MonoBehaviour
{
    private readonly List<Mesh> meshes = new List<Mesh>();
    private readonly List<Material> materials = new List<Material>();
    private NeonVehicleLightingSystem lights;
    private Material left, right, center, leftCore, rightCore, leftReflector, rightReflector;
    private Renderer leftCover, rightCover, rearClearCover;
    private bool transparentRearCovers;
    private bool lastTail, lastBrake, applied;
    public bool Ready => left != null && right != null && center != null;
    public bool RearDetailReady => leftCore != null && rightCore != null && leftReflector != null && rightReflector != null && rearClearCover != null;

    public void Configure(NeonVehicleLightingSystem controller)
    {
        lights = controller;
        MeshFilter source = null;
        foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>())
            if (filter.name.ToLowerInvariant().Contains("m_glasscolor_red_high_red_glass"))
            { if (source != null) return; source = filter; }
        var renderer = source != null ? source.GetComponent<MeshRenderer>() : null;
        var original = source != null ? source.sharedMesh : null;
        var mat = renderer != null ? renderer.sharedMaterial : null;
        if (original == null || !original.isReadable || original.subMeshCount != 1 || mat == null ||
            !mat.HasProperty("emissiveFactor") || !mat.HasProperty("baseColorFactor"))
        { Debug.LogWarning("E92 GTS red lamp source unavailable."); return; }
        var groups = new[] { new List<int>(), new List<int>(), new List<int>() };
        Vector3[] vertices = original.vertices; int[] indices = original.GetTriangles(0);
        Matrix4x4 matrix = transform.worldToLocalMatrix * source.transform.localToWorldMatrix;
        for (int i = 0; i + 2 < indices.Length; i += 3)
        {
            Vector3 p = matrix.MultiplyPoint3x4((vertices[indices[i]] + vertices[indices[i + 1]] + vertices[indices[i + 2]]) / 3f);
            int group = Mathf.Abs(p.x) < .25f && p.y > .35f && p.z < -1f ? 2 : p.x < 0 ? 0 : 1;
            groups[group].Add(indices[i]); groups[group].Add(indices[i + 1]); groups[group].Add(indices[i + 2]);
        }
        foreach (var group in groups) if (group.Count == 0) { Debug.LogWarning("E92 GTS lamp groups are incomplete."); return; }
        var copies = new Material[3];
        for (int i = 0; i < 3; i++)
        {
            var mesh = Instantiate(original); mesh.name = original.name + " GTS lamp " + i; mesh.SetTriangles(groups[i],0); mesh.RecalculateBounds(); meshes.Add(mesh);
            Transform part = new GameObject("GTS original " + (i == 0 ? "left tail" : i == 1 ? "right tail" : "center brake")).transform;
            part.SetParent(source.transform.parent,false); part.localPosition=source.transform.localPosition; part.localRotation=source.transform.localRotation; part.localScale=source.transform.localScale;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var copy=part.gameObject.AddComponent<MeshRenderer>();copy.shadowCastingMode=renderer.shadowCastingMode;copy.receiveShadows=renderer.receiveShadows;
            copies[i]=new Material(mat){name=mat.name+" GTS lighting "+i}; copies[i].EnableKeyword("_EMISSIVE"); materials.Add(copies[i]); copy.sharedMaterial=copies[i];
            if(i==0)leftCover=copy;else if(i==1)rightCover=copy;
        }
        left=copies[0];right=copies[1];center=copies[2];renderer.enabled=false;
        SplitRearLightCluster();
        SplitRearRefracted();
        SplitRearClearCover();
        ConfigureRearCovers();
        Apply(false,false);
    }
    private void ConfigureRearCovers()
    {
        // The imported transmission shader does not make these layered covers
        // transparent in URP. Alpha changes on that shader hide the real optics
        // while off. Use a serialized URP transparent variant on the original
        // lens triangles, including the clear reverse-light window.
        var template = Resources.Load<Material>("E92GtsLampLens");
        if (template == null || !RearDetailReady) return;
        foreach (var cover in new[] { leftCover, rightCover, rearClearCover })
        {
            var material = new Material(template) { name = "E92 original rear lens " + cover.name };
            material.SetColor("_BaseColor", cover == rearClearCover
                ? new Color(.7f, .72f, .74f, .025f) : new Color(.4f, .008f, .006f, .16f));
            // Two source lens layers share the surface reflection budget.
            material.SetColor("_SpecColor", cover == rearClearCover
                ? new Color(.10f, .10f, .10f) : new Color(.16f, .16f, .16f));
            materials.Add(material);
            cover.sharedMaterial = material;
            cover.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            cover.receiveShadows = false;
        }
        transparentRearCovers = true;
    }
    private void SplitRearRefracted()
    {
        MeshFilter source=null;
        foreach(var filter in GetComponentsInChildren<MeshFilter>())
            if(filter.name.ToLowerInvariant().Contains("m_lightrefracted_high_light_r_0"))
            {if(source!=null)return;source=filter;}
        var renderer=source!=null?source.GetComponent<MeshRenderer>():null;
        var original=source!=null?source.sharedMesh:null;var mat=renderer!=null?renderer.sharedMaterial:null;
        if(original==null||!original.isReadable||original.subMeshCount!=1||mat==null||!mat.HasProperty("baseColorTexture")||!mat.HasProperty("emissiveTexture"))return;
        var texture=mat.GetTexture("baseColorTexture");if(texture==null)return;
        var groups=new[]{new List<int>(),new List<int>(),new List<int>()};Vector3[] vertices=original.vertices;int[] indices=original.GetTriangles(0);
        Matrix4x4 matrix=transform.worldToLocalMatrix*source.transform.localToWorldMatrix;
        for(int i=0;i+2<indices.Length;i+=3)
        {
            Vector3 p=matrix.MultiplyPoint3x4((vertices[indices[i]]+vertices[indices[i+1]]+vertices[indices[i+2]])/3f);
            int group=p.z < -1.5f && Mathf.Abs(p.x)>.3f ? (p.x<0?0:1) : 2;
            groups[group].Add(indices[i]);groups[group].Add(indices[i+1]);groups[group].Add(indices[i+2]);
        }
        foreach(var group in groups)if(group.Count==0)return;
        var core=new Material[2];
        for(int i=0;i<3;i++)
        {
            var mesh=Instantiate(original);mesh.name=original.name+" GTS refracted "+i;mesh.SetTriangles(groups[i],0);mesh.RecalculateBounds();meshes.Add(mesh);
            var part=new GameObject(source.name+" GTS refracted "+i).transform;part.SetParent(source.transform.parent,false);
            part.localPosition=source.transform.localPosition;part.localRotation=source.transform.localRotation;part.localScale=source.transform.localScale;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var copy=part.gameObject.AddComponent<MeshRenderer>();copy.shadowCastingMode=renderer.shadowCastingMode;copy.receiveShadows=renderer.receiveShadows;
            if(i==2)copy.sharedMaterial=mat;
            else
            {
                core[i]=new Material(mat){name=mat.name+" GTS rear reflector "+i};materials.Add(core[i]);core[i].EnableKeyword("_EMISSIVE");
                core[i].SetTexture("emissiveTexture",texture);
                if(core[i].HasProperty("emissiveTexture_ST")&&mat.HasProperty("baseColorTexture_ST"))core[i].SetVector("emissiveTexture_ST",mat.GetVector("baseColorTexture_ST"));
                if(core[i].HasProperty("emissiveTexture_texCoord")&&mat.HasProperty("baseColorTexture_texCoord"))core[i].SetFloat("emissiveTexture_texCoord",mat.GetFloat("baseColorTexture_texCoord"));
                if(core[i].HasProperty("baseColorFactor"))core[i].SetColor("baseColorFactor",new Color(.65f,.025f,.012f,1));
                copy.sharedMaterial=core[i];
            }
        }
        leftReflector=core[0];rightReflector=core[1];renderer.enabled=false;
    }
    private void SplitRearClearCover()
    {
        MeshFilter source=null;
        foreach(var filter in GetComponentsInChildren<MeshFilter>())
            if(filter.name.ToLowerInvariant().Contains("m_glass_window_high_glass_light_0"))
            {if(source!=null)return;source=filter;}
        var renderer=source!=null?source.GetComponent<MeshRenderer>():null;
        var original=source!=null?source.sharedMesh:null;
        if(original==null||!original.isReadable||original.subMeshCount!=1||renderer==null)return;
        var rear=new List<int>();var other=new List<int>();Vector3[] vertices=original.vertices;int[] indices=original.GetTriangles(0);
        Matrix4x4 matrix=transform.worldToLocalMatrix*source.transform.localToWorldMatrix;
        for(int i=0;i+2<indices.Length;i+=3)
        {
            Vector3 p=matrix.MultiplyPoint3x4((vertices[indices[i]]+vertices[indices[i+1]]+vertices[indices[i+2]])/3f);
            var group=p.z < -1.5f && Mathf.Abs(p.x)>.3f ? rear : other;
            group.Add(indices[i]);group.Add(indices[i+1]);group.Add(indices[i+2]);
        }
        if(rear.Count==0||other.Count==0)return;
        for(int i=0;i<2;i++)
        {
            var mesh=Instantiate(original);mesh.name=original.name+" GTS glass "+i;mesh.SetTriangles(i==0?rear:other,0);mesh.RecalculateBounds();meshes.Add(mesh);
            var part=new GameObject(source.name+" GTS glass "+i).transform;part.SetParent(source.transform.parent,false);
            part.localPosition=source.transform.localPosition;part.localRotation=source.transform.localRotation;part.localScale=source.transform.localScale;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var copy=part.gameObject.AddComponent<MeshRenderer>();copy.sharedMaterials=renderer.sharedMaterials;copy.shadowCastingMode=renderer.shadowCastingMode;copy.receiveShadows=renderer.receiveShadows;
            if(i==0)rearClearCover=copy;
        }
        renderer.enabled=false;
    }
    private void SplitRearLightCluster()
    {
        MeshFilter source = null;
        foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>())
            if (filter.name.ToLowerInvariant().Contains("m_lightcluster_high_ligth"))
            { if (source != null) return; source = filter; }
        var renderer = source != null ? source.GetComponent<MeshRenderer>() : null;
        var original = source != null ? source.sharedMesh : null;
        var mat = renderer != null ? renderer.sharedMaterial : null;
        if (original == null || !original.isReadable || original.subMeshCount != 1 || mat == null ||
            !mat.HasProperty("baseColorTexture") || !mat.HasProperty("emissiveTexture") || !mat.HasProperty("emissiveFactor")) return;
        var texture = mat.GetTexture("baseColorTexture"); if (texture == null) return;
        var groups = new[] { new List<int>(), new List<int>(), new List<int>() };
        Vector3[] vertices=original.vertices;int[] indices=original.GetTriangles(0);
        Matrix4x4 matrix=transform.worldToLocalMatrix*source.transform.localToWorldMatrix;
        for(int i=0;i+2<indices.Length;i+=3)
        {
            Vector3 p=matrix.MultiplyPoint3x4((vertices[indices[i]]+vertices[indices[i+1]]+vertices[indices[i+2]])/3f);
            int group=p.z < -1.5f && Mathf.Abs(p.x) > .3f ? (p.x < 0 ? 0 : 1) : 2;
            groups[group].Add(indices[i]);groups[group].Add(indices[i+1]);groups[group].Add(indices[i+2]);
        }
        foreach(var group in groups)if(group.Count==0)return;
        var core=new Material[2];
        for(int i=0;i<3;i++)
        {
            var mesh=Instantiate(original);mesh.name=original.name+" GTS light cluster "+i;mesh.SetTriangles(groups[i],0);mesh.RecalculateBounds();meshes.Add(mesh);
            Transform part=new GameObject(source.name+" GTS cluster "+i).transform;part.SetParent(source.transform.parent,false);
            part.localPosition=source.transform.localPosition;part.localRotation=source.transform.localRotation;part.localScale=source.transform.localScale;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var copy=part.gameObject.AddComponent<MeshRenderer>();copy.shadowCastingMode=renderer.shadowCastingMode;copy.receiveShadows=renderer.receiveShadows;
            if(i==2)copy.sharedMaterial=mat;
            else
            {
                core[i]=new Material(mat){name=mat.name+" GTS rear cluster "+i};materials.Add(core[i]);core[i].EnableKeyword("_EMISSIVE");
                core[i].SetTexture("emissiveTexture",texture);
                if(core[i].HasProperty("emissiveTexture_ST")&&mat.HasProperty("baseColorTexture_ST"))core[i].SetVector("emissiveTexture_ST",mat.GetVector("baseColorTexture_ST"));
                if(core[i].HasProperty("emissiveTexture_texCoord")&&mat.HasProperty("baseColorTexture_texCoord"))core[i].SetFloat("emissiveTexture_texCoord",mat.GetFloat("baseColorTexture_texCoord"));
                if(core[i].HasProperty("baseColorFactor"))core[i].SetColor("baseColorFactor",new Color(.7f,.06f,.035f,1));
                copy.sharedMaterial=core[i];
            }
        }
        leftCore=core[0];rightCore=core[1];renderer.enabled=false;
    }
    private void LateUpdate()
    {
        if (!Ready) return;
        Apply(lights != null && lights.PositionLightsOn, lights != null && lights.BrakeLightsOn);
    }
    private void Apply(bool tail,bool brake)
    {
        if(applied&&tail==lastTail&&brake==lastBrake)return;
        applied=true;lastTail=tail;lastBrake=brake;
        // Keep real transparent lenses visible in both states. Only the
        // reflector emission changes; the optical assembly does not disappear.
        // Retain the old lit fallback if the serialized lens is unavailable.
        if(leftCore!=null&&rightCore!=null)
        {
            leftCover.enabled=transparentRearCovers||(!tail&&!brake);
            rightCover.enabled=transparentRearCovers||(!tail&&!brake);
            if(rearClearCover!=null)rearClearCover.enabled=transparentRearCovers||(!tail&&!brake);
        }
        foreach(var material in new[]{left,right})
        {
            // Keep the tinted cover translucent; illuminate its modelled
            // reflectors rather than making the entire cover a red panel.
            material.SetColor("baseColorFactor",new Color(.25f,0,0,.08f));
            material.SetColor("emissiveFactor",Color.black);
        }
        foreach(var material in new[]{leftCore,rightCore,leftReflector,rightReflector})if(material!=null)
            material.SetColor("emissiveFactor",tail?new Color(.28f,.006f,.003f,1):Color.black);
        center.SetColor("baseColorFactor",new Color(brake ? .32f : .09f,0,0,.25f));
        center.SetColor("emissiveFactor",brake?new Color(1.2f,0,0,1):Color.black);
    }
    private void OnDestroy()
    {
        foreach(var mesh in meshes)if(mesh!=null)Destroy(mesh);
        foreach(var material in materials)if(material!=null)Destroy(material);
    }
}

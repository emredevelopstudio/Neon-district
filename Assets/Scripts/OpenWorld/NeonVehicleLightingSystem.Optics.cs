using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class NeonVehicleLightingSystem
{
    NeonVehicleLightProfile profile;
    bool replacementG82;
    readonly bool[] sharedTailBrake = new bool[2];
    bool parking, rearFog;
    Material positionWhite, fogRed;
    Material g82LowOptic, g82HighOptic;
    Material r34Tail, r34Brake;
    enum SourceOpticKind { Off, Running, Low, High, Reverse, Left, Right, Tail, VehicleRunning }
    sealed class OriginalOpticSlot { public Renderer renderer;public int index;public Material original,copy;public SourceOpticKind kind; }
    sealed class OriginalOpticMesh { public MeshFilter filter;public Mesh original,copy;public Renderer renderer;public Material[] materials,copies; }
    readonly List<OriginalOpticSlot> originalOpticSlots=new List<OriginalOpticSlot>();
    readonly List<OriginalOpticMesh> originalOpticMeshes=new List<OriginalOpticMesh>();
    bool m8OriginalHead,m8OriginalReverse,f82OriginalDrl;
    float m8OpticalYOffset;
    int sourceOpticState=-1;
    Renderer fogLens;
    readonly Light[] reverseSpill = new Light[2], redSpill = new Light[2];
    readonly Renderer[,] frontSweep = new Renderer[2,8], rearSweep = new Renderer[2,8];
    public bool PositionLightsOn => headlights || parking;
    public bool ParkingLightsOn => parking && !headlights;
    public bool RearFogAvailable => fogLens != null;
    public bool RearFogUsesInferredChamber { get; private set; }
    public bool ReverseUsesInferredChamber => modelId=="bugatti_chiron"||modelId=="porsche_911_gt3_rs_992";
    public bool RearFogOn => rearFog && headlights && RearFogAvailable;
    public string LightSignature => profile != null ? profile.Signature : "";
    public bool IndicatorIlluminated => NeonVehicleLightProfile.BlinkOn;

    // Explicit bindings for the replacement G82 and the actual 992 import.
    // These use measured, named source faces; the earlier CSR2/F82 tests cannot
    // identify this geometry because it uses a different material convention.
    void ExtractCurrentOptics(Transform model, Surface[,] surfaces, Surface middle)
    {
        ExtractNamedReverse(model,surfaces);
        if(modelId=="ferrari_laferrari")ExtractFerrariCoverOptics(model,surfaces);
        if(modelId=="porsche_911_gt3_rs_992")ExtractGt3Optics(model,surfaces,middle);
        if(modelId=="bmw_m8_f92")ExtractM8Reverse(model,surfaces);
        replacementG82=false;
        if(modelId=="bmw_m4_g82")foreach(var part in model.GetComponentsInChildren<MeshFilter>())
            if(part.name=="NeonG82_DRL_A"){replacementG82=true;break;}
        if(!replacementG82&&modelId!="porsche_911_turbo_s")return;
        foreach(var f in model.GetComponentsInChildren<MeshFilter>())
        {
            var r=f.GetComponent<Renderer>();var mesh=f.sharedMesh;
            if(r==null||!r.enabled||mesh==null||!mesh.isReadable)continue;
            var vertices=mesh.vertices;var materials=r.sharedMaterials;var matrix=transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
            Bounds currentChamber=default;bool chamberFound=false;
            if(modelId=="porsche_911_turbo_s"&&(f.name=="Mesh.422"||f.name=="Mesh.423"||f.name=="Mesh.424"))
                foreach(int index in mesh.triangles)
                {Vector3 point=matrix.MultiplyPoint3x4(vertices[index]);if(!chamberFound){currentChamber=new Bounds(point,Vector3.zero);chamberFound=true;}else currentChamber.Encapsulate(point);}
            var opticalUv=replacementG82&&f.name=="Mesh.236"?mesh.uv:null;
            var opticalNormals=opticalUv!=null?mesh.normals:null;
            for(int sub=0;sub<mesh.subMeshCount&&sub<materials.Length;sub++)
            {
                if(materials[sub]==null)continue;string name=materials[sub].name.ToLowerInvariant();
                if(!name.Contains("drl")&&!name.Contains("tail")&&!name.Contains("glass")&&!name.Contains("reflector"))continue;
                var indices=mesh.GetTriangles(sub);
                for(int k=0;k+2<indices.Length;k+=3)
                {
                    Vector3 a=matrix.MultiplyPoint3x4(vertices[indices[k]]),b=matrix.MultiplyPoint3x4(vertices[indices[k+1]]),c=matrix.MultiplyPoint3x4(vertices[indices[k+2]]);
                    Vector3 p=(a+b+c)/3f;Vector3 cross=Vector3.Cross(b-a,c-a);if(cross.sqrMagnitude<1e-18f)continue;
                    Vector3 n=cross/Mathf.Sqrt(cross.sqrMagnitude);int side=p.x<0?0:1;float sign=side==0?-1:1;
                    if(replacementG82)
                    {
                        // Eight original small LED projector faces use their
                        // own UV islands; the large housing islands end below
                        // v=.149. Keep every authored curve and smooth normal.
                        if(opticalUv!=null&&opticalUv.Length==vertices.Length)
                        {
                            Vector2 tex=(opticalUv[indices[k]]+opticalUv[indices[k+1]]+opticalUv[indices[k+2]])/3;
                            if(tex.x>.650f&&tex.x<.669f&&tex.y>.150f&&tex.y<.200f&&Mathf.Abs(p.x)>.48f)
                            {
                                bool upper=p.y>(Mathf.Abs(p.x)<.62f?-.0825f:-.0695f);
                                Vector3 na=n,nb=n,nc=n;
                                if(opticalNormals!=null&&opticalNormals.Length==vertices.Length)
                                {
                                    na=matrix.MultiplyVector(opticalNormals[indices[k]]).normalized;nb=matrix.MultiplyVector(opticalNormals[indices[k+1]]).normalized;nc=matrix.MultiplyVector(opticalNormals[indices[k+2]]).normalized;
                                }
                                surfaces[upper?6:7,side].AddOptical(a,b,c,na,nb,nc,.003f,opticalUv[indices[k]],opticalUv[indices[k+1]],opticalUv[indices[k+2]]);
                            }
                        }
                        if(name.Contains("front drl")&&p.z>1.5f){surfaces[0,side].Add(a,b,c,n,.003f);surfaces[3,side].Add(a,b,c,n,.006f);}
                        if(name.Contains("tail light")&&p.z< -1.5f)surfaces[1,side].Add(a,b,c,n,-.003f);
                        if(f.name=="Mesh.096"&&p.z< -2)
                            surfaces[9,side].AddClipped(a,b,c,n,-.016f,sign,.34f,.51f,.106f,.120f);
                        if(f.name=="Mesh.146"&&p.z< -2)
                            surfaces[10,side].AddClipped(a,b,c,n,-.016f,sign,.57f,.68f,.102f,.130f);
                        if(f.name=="Mesh.124"&&Mathf.Abs(p.x)<.18f&&p.y>.49f&&p.z< -1)
                            middle.Add(a,b,c,n,-.005f);
                    }
                    else
                    {
                        if(name.Contains("tail lights")&&p.z< -1.5f)
                            surfaces[1,side].Add(a,b,c,n,-.012f);
                        if(f.name=="Mesh.422"&&p.z< -1.6f)
                        {
                            surfaces[11,side].AddClipped(a,b,c,n,-.013f,sign,.48f,.76f,Mathf.Lerp(currentChamber.min.y,currentChamber.max.y,.62f),Mathf.Lerp(currentChamber.min.y,currentChamber.max.y,.95f));
                            surfaces[10,side].AddClipped(a,b,c,n,-.016f,sign,.48f,.76f,Mathf.Lerp(currentChamber.min.y,currentChamber.max.y,.08f),Mathf.Lerp(currentChamber.min.y,currentChamber.max.y,.35f));
                        }
                        if(f.name=="Mesh.423"&&p.z< -1.6f)
                            surfaces[9,side].AddClipped(a,b,c,n,-.014f,sign,.42f,.60f,currentChamber.min.y,currentChamber.max.y);
                        if(f.name=="Mesh.424"&&Mathf.Abs(p.x)<.25f&&p.z< -1f)
                            middle.Add(a,b,c,n,-.008f);
                    }
                }
            }
        }
    }
    static string LampLabel(Transform part,Transform model,string material)
    {
        string label=material;
        for(var node=part;node!=null&&node!=model;node=node.parent)label+=" "+node.name;
        return label.ToLowerInvariant();
    }
    void ExtractFerrariCoverOptics(Transform model,Surface[,] surfaces)
    {
        var rings=new[]{new Surface(),new Surface()};var clear=new[]{new Surface(),new Surface()};var amberFaces=new[]{new Surface(),new Surface()};
        var bounds=new Bounds[2];
        for(int side=0;side<2;side++){if(surfaces[1,side].triangles.Count==0)return;bounds[side]=SurfaceBounds(surfaces[1,side]);}
        foreach(var filter in model.GetComponentsInChildren<MeshFilter>())
        {
            var renderer=filter.GetComponent<Renderer>();var mesh=filter.sharedMesh;if(renderer==null||!renderer.enabled||mesh==null||!mesh.isReadable)continue;
            var materials=renderer.sharedMaterials;var vertices=mesh.vertices;var matrix=transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
            for(int sub=0;sub<mesh.subMeshCount&&sub<materials.Length;sub++)
            {
                if(materials[sub]==null||!materials[sub].name.ToLowerInvariant().StartsWith("head_lights_glasses.002",System.StringComparison.Ordinal))continue;
                var indices=mesh.GetTriangles(sub);
                for(int i=0;i+2<indices.Length;i+=3)
                {
                    Vector3 a=matrix.MultiplyPoint3x4(vertices[indices[i]]),b=matrix.MultiplyPoint3x4(vertices[indices[i+1]]),c=matrix.MultiplyPoint3x4(vertices[indices[i+2]]),p=(a+b+c)/3;
                    if(p.z> -1.8f)continue;var n=Vector3.Cross(b-a,c-a);if(n.sqrMagnitude<1e-18f)continue;n/=Mathf.Sqrt(n.sqrMagnitude);
                    int side=p.x<0?0:1;float sign=side==0?-1:1;var box=bounds[side];
                    float x=Mathf.Abs(box.center.x),y=box.center.y,rx=box.size.x*.5f,ry=box.size.y*.5f;
                    // Trace the authored circular emitter footprint on the
                    // actual outer curved cover; the inner source diodes sit
                    // too deep inside the opaque housing to illuminate it.
                    rings[side].AddClippedAnnulus(a,b,c,n,-.003f,sign,x,y,rx,ry,.66f);
                    clear[side].AddClippedEllipse(a,b,c,n,-.004f,sign,x,y,rx*.58f,ry*.58f);
                    amberFaces[side].AddClippedEllipse(a,b,c,n,-.006f,sign,x,y,rx*.58f,ry*.58f);
                }
            }
        }
        if(rings[0].triangles.Count==0||rings[1].triangles.Count==0)return;
        for(int side=0;side<2;side++){surfaces[1,side]=rings[side];surfaces[9,side]=clear[side];surfaces[10,side]=amberFaces[side];}
        Debug.Log("LAFERRARI ORIGINAL COVER OPTICS "+rings[0].triangles.Count+" / "+rings[1].triangles.Count);
    }
    void ExtractGt3Optics(Transform model,Surface[,] surfaces,Surface middle)
    {
        for(int side=0;side<2;side++)foreach(int kind in new[]{0,1,2,3,4,6,7,9,10,11})surfaces[kind,side]=new Surface();
        foreach(var filter in model.GetComponentsInChildren<MeshFilter>())
        {
            var renderer=filter.GetComponent<Renderer>();var mesh=filter.sharedMesh;if(renderer==null||!renderer.enabled||mesh==null||!mesh.isReadable)continue;
            var vertices=mesh.vertices;var materials=renderer.sharedMaterials;var matrix=transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
            string node=filter.name.ToLowerInvariant();
            for(int sub=0;sub<mesh.subMeshCount&&sub<materials.Length;sub++)
            {
                if(materials[sub]==null)continue;string material=materials[sub].name.ToLowerInvariant();
                bool point=node.Contains("headlight_")&&material.StartsWith("twixer_992_headlight_1.001",System.StringComparison.Ordinal);
                bool projector=node.Contains("headlight_")&&material.Contains("headlight_high");
                bool tail=material.Contains("taillight_running"),brake=material.Contains("brakelight_1.002");
                bool center=node.Contains("tailgate")&&node.Contains("brakelight_1");
                bool frontSignal=node.Contains("bumper_f")&&node.Contains("signal_");
                if(!point&&!projector&&!tail&&!brake&&!center&&!frontSignal)continue;
                var indices=mesh.GetTriangles(sub);
                for(int i=0;i+2<indices.Length;i+=3)
                {
                    Vector3 a=matrix.MultiplyPoint3x4(vertices[indices[i]]),b=matrix.MultiplyPoint3x4(vertices[indices[i+1]]),c=matrix.MultiplyPoint3x4(vertices[indices[i+2]]),p=(a+b+c)/3;
                    var normal=Vector3.Cross(b-a,c-a);if(normal.sqrMagnitude<1e-18f)continue;normal/=Mathf.Sqrt(normal.sqrMagnitude);int side=p.x<0?0:1;float sign=side==0?-1:1;
                    if(point&&p.z>1)surfaces[0,side].Add(a,b,c,normal,.003f);
                    if(projector&&p.z>1){surfaces[6,side].Add(a,b,c,normal,.003f);surfaces[7,side].Add(a,b,c,normal,.004f);}
                    if(frontSignal&&p.z>1)surfaces[3,side].AddClipped(a,b,c,normal,.003f,sign,.50f,.78f,-.207f,-.190f);
                    if(tail&&p.z<-.8f)surfaces[1,side].Add(a,b,c,normal,-.003f);
                    if(brake&&p.z<-.8f)
                    {
                        surfaces[11,side].AddClipped(a,b,c,normal,-.004f,sign,.46f,.80f,.128f,.157f);
                        surfaces[10,side].AddClipped(a,b,c,normal,-.006f,sign,.53f,.78f,.115f,.125f);
                        surfaces[9,side].AddClipped(a,b,c,normal,-.007f,sign,.46f,.53f,.094f,.114f);
                    }
                    if(center&&Mathf.Abs(p.x)<.055f&&p.y>.30f&&p.z<-.8f)middle.Add(a,b,c,normal,-.004f);
                }
            }
        }
    }
    void ExtractNamedReverse(Transform model,Surface[,] surfaces)
    {
        var reverse=new[]{new Surface(),new Surface()};
        foreach(var f in model.GetComponentsInChildren<MeshFilter>())
        {
            var r=f.GetComponent<Renderer>();var mesh=f.sharedMesh;
            if(r==null||!r.enabled||mesh==null||!mesh.isReadable)continue;
            var vertices=mesh.vertices;var materials=r.sharedMaterials;var matrix=transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
            for(int sub=0;sub<mesh.subMeshCount&&sub<materials.Length;sub++)
            {
                if(materials[sub]==null)continue;string label=LampLabel(f.transform,model,materials[sub].name);
                bool chironBar=modelId=="bugatti_chiron"&&f.name=="taillights";
                if(!label.Contains("revers")&&!label.Contains("backup")&&!chironBar)continue;
                var indices=mesh.GetTriangles(sub);
                for(int k=0;k+2<indices.Length;k+=3)
                {
                    Vector3 a=matrix.MultiplyPoint3x4(vertices[indices[k]]),b=matrix.MultiplyPoint3x4(vertices[indices[k+1]]),c=matrix.MultiplyPoint3x4(vertices[indices[k+2]]);
                    Vector3 p=(a+b+c)/3f;if(p.z>-.5f)continue;
                    Vector3 n=Vector3.Cross(b-a,c-a);if(n.sqrMagnitude<1e-18f)continue;n/=Mathf.Sqrt(n.sqrMagnitude);
                    if(chironBar)
                        reverse[p.x<0?0:1].AddClipped(a,b,c,n,-.008f,p.x<0?-1:1,0,.17f,-.4f,.48f);
                    else reverse[p.x<0?0:1].Add(a,b,c,n,-.004f);
                }
            }
        }
        for(int i=0;i<2;i++)if(reverse[i].triangles.Count>0)surfaces[9,i]=reverse[i];
    }

    public void SetParkingLights(bool enabled)
    {
        parking=enabled;
        if(enabled){headlights=highBeam=false;rearFog=false;}
        RefreshLights();
    }
    public void SetRearFog(bool enabled)
    {
        rearFog=enabled&&headlights&&RearFogAvailable;
        RefreshLights();
    }
    void ConfigureExtraOptics(Transform model, Surface[,] surfaces)
    {
        PrepareSourceOpticMaterials(model);
        if(positionWhite==null)positionWhite=MakeMaterial(Shader.Find("Universal Render Pipeline/Lit"),new Color(.96f,.95f,.91f),.22f);
        if(fogRed==null)fogRed=MakeMaterial(Shader.Find("Universal Render Pipeline/Lit"),new Color(.72f,.006f,.002f),3.5f);
        if(replacementG82&&g82LowOptic==null)
        {
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            g82LowOptic=MakeMaterial(shader,new Color(.48f,.48f,.46f),2.2f);
            g82HighOptic=MakeMaterial(shader,new Color(.48f,.48f,.46f),3.4f);
            foreach(var material in new[]{g82LowOptic,g82HighOptic}){material.SetFloat("_Smoothness",.82f);material.SetFloat("_Metallic",.15f);}
        }
        fogLens=null;
        RearFogUsesInferredChamber=false;
        var fog=new Surface();
        // The current R34 has an actual red right bumper lens, paired with
        // the original white reversing lens on the left. Never mirror white.
        if(modelId=="nissan_skyline_rb26" && model!=null)
        {
            foreach(var f in model.GetComponentsInChildren<MeshFilter>())
            {
                if(!string.Equals(f.name,"main_tranparent_0",System.StringComparison.OrdinalIgnoreCase)||f.sharedMesh==null||!f.sharedMesh.isReadable)continue;
                var mesh=f.sharedMesh;var vertices=mesh.vertices;var indices=mesh.triangles;
                var matrix=transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
                for(int k=0;k+2<indices.Length;k+=3)
                {
                    Vector3 a=matrix.MultiplyPoint3x4(vertices[indices[k]]),b=matrix.MultiplyPoint3x4(vertices[indices[k+1]]),c=matrix.MultiplyPoint3x4(vertices[indices[k+2]]);
                    Vector3 p=(a+b+c)/3f;if(p.z> -2.21f||p.y>-.10f||p.x<.19f||p.x>.34f)continue;
                    Vector3 cross=Vector3.Cross(b-a,c-a);if(cross.sqrMagnitude<1e-18f)continue;
                    fog.AddClipped(a,b,c,cross/Mathf.Sqrt(cross.sqrMagnitude),-.004f,1,.20f,.33f,-.20f,-.11f);
                }
            }
        }
        // Other imports with an explicitly labelled rear-fog chamber can use
        // it as-is. Unidentified lamps are reported instead of invented.
        if(model!=null)ExtractNamedExtras(model,fog);
        if(fog.triangles.Count==0&&model!=null)BuildCombinationFog(model,surfaces,fog);
        if(fog.triangles.Count>0)fogLens=Lens("Original rear fog lamp",fog,fogRed);
        for(int i=0;i<2;i++)
        {
            if(replacementG82){dippedProjectors[i].sharedMaterial=g82LowOptic;highProjectors[i].sharedMaterial=g82HighOptic;}
            reverseSpill[i]=null;redSpill[i]=null;
            Vector3 reverseAnchor=default;
            bool hasReverse=surfaces[2,i].triangles.Count>0;
            if(hasReverse)reverseAnchor=SurfaceBounds(surfaces[2,i]).center;
            else hasReverse=modelId=="bmw_m5_f90"&&TrySourceRearAnchor(model,i,true,out reverseAnchor);
            if(hasReverse)
            {
                reverseSpill[i]=Spill((i==0?"Left":"Right")+" reverse road light",reverseAnchor,LightType.Spot,new Color(1f,.985f,.95f),10,85);
                reverseSpill[i].spotAngle=112;reverseSpill[i].innerSpotAngle=65;
                reverseSpill[i].transform.localRotation=Quaternion.Euler(12,180,0);
                if(modelId=="toyota_supra_a80")
                {
                    // Keep the broad road beam clear of the protruding bumper.
                    reverseSpill[i].transform.localPosition+=Vector3.back*.30f;
                    reverseSpill[i].intensity=18f;
                }
            }
            var tail=surfaces[1,i].triangles.Count>0?surfaces[1,i]:surfaces[11,i];
            Vector3 rearAnchor=default;bool hasTail=tail.triangles.Count>0;
            if(hasTail){var bounds=SurfaceBounds(tail);rearAnchor=bounds.center;rearAnchor.z=bounds.min.z;}else hasTail=TrySourceRearAnchor(model,i,false,out rearAnchor);
            if(hasTail)
            {
                redSpill[i]=Spill((i==0?"Left":"Right")+" tail road reflection",rearAnchor,LightType.Spot,new Color(1f,.008f,.003f),2.1f,1);
                redSpill[i].spotAngle=145;redSpill[i].innerSpotAngle=40;redSpill[i].transform.localRotation=Quaternion.Euler(18,180,0);
                // The A80 bumper protrudes behind its lamps: place road spill
                // outside the bumper so the spots do not paint red blobs on it.
                if(modelId=="toyota_supra_a80")redSpill[i].transform.localPosition+=Vector3.back*.22f;
            }
            if(profile.SequentialIndicators)
            {
                BuildSweep(surfaces[3,i],i,frontSweep,"front");
                BuildSweep(surfaces[4,i],i,rearSweep,"rear");
            }
        }
    }
    Light Spill(string name,Vector3 anchor,LightType type,Color colour,float range,float power)
    {
        var go=new GameObject(name);go.transform.SetParent(rig,false);go.transform.localPosition=anchor+Vector3.back*.045f;
        var light=go.AddComponent<Light>();light.type=type;light.color=colour;light.range=range;light.intensity=power;light.shadows=LightShadows.None;light.enabled=false;return light;
    }
    static Bounds SurfaceBounds(Surface surface)
    {
        var bounds=new Bounds(surface.vertices[0],Vector3.zero);foreach(var vertex in surface.vertices)bounds.Encapsulate(vertex);return bounds;
    }
    void BuildSweep(Surface source,int side,Renderer[,] output,string label)
    {
        for(int segment=0;segment<8;segment++)output[side,segment]=null;
        if(source.triangles.Count==0)return;
        Bounds bounds=SurfaceBounds(source);float inside=Mathf.Min(Mathf.Abs(bounds.min.x),Mathf.Abs(bounds.max.x));
        float outside=Mathf.Max(Mathf.Abs(bounds.min.x),Mathf.Abs(bounds.max.x));
        if(outside-inside<.025f)return;
        for(int segment=0;segment<8;segment++)
        {
            var part=new Surface();float x0=Mathf.Lerp(inside,outside,segment/8f),x1=Mathf.Lerp(inside,outside,(segment+1)/8f);
            for(int k=0;k+2<source.triangles.Count;k+=3)
            {
                int a=source.triangles[k],b=source.triangles[k+1],c=source.triangles[k+2];
                part.AddClipped(source.vertices[a],source.vertices[b],source.vertices[c],source.normals[a],0,side==0?-1:1,x0,x1,bounds.min.y-.001f,bounds.max.y+.001f);
            }
            if(part.triangles.Count>0)output[side,segment]=Lens((side==0?"Left ":"Right ")+label+" original sequential segment "+segment,part,newCarAmber);
        }
    }
    void RefreshExtraOptics()
    {
        RefreshSourceOptics();
        if(!headlights)rearFog=false;
        if(frontOptics!=null)frontOptics.Running.SetColor("_EmissionColor",new Color(.98f,.98f,.96f)*(ParkingLightsOn?.22f:DaytimeRunningLightsOn?1.25f:.55f));
        if(fogLens!=null){fogLens.enabled=RearFogOn;fogLens.sharedMaterial=BrakeLightsOn?brakeRed:fogRed;}
        for(int i=0;i<2;i++)
        {
            if(f82OriginalDrl)heads[i].enabled=false;
            if(m8OriginalHead)heads[i].enabled=dippedProjectors[i].enabled=highProjectors[i].enabled=false;
            if(m8OriginalReverse)reverses[i].enabled=false;
            if(modelId=="nissan_skyline_rb26"&&r34Tail!=null){tails[i].sharedMaterial=r34Tail;brakes[i].sharedMaterial=r34Brake;}
            if(modelId=="ferrari_laferrari"){tails[i].sharedMaterial=newCarTail;brakes[i].sharedMaterial=newCarBrake;}
            if(replacementG82){dippedProjectors[i].sharedMaterial=g82LowOptic;highProjectors[i].sharedMaterial=g82HighOptic;}
            if(parking&&heads[i]!=null&&!m8OriginalHead&&!f82OriginalDrl){if(frontOptics==null)heads[i].sharedMaterial=positionWhite;heads[i].enabled=modelId!="bmw_m4_g82";}
            if(reverseSpill[i]!=null)reverseSpill[i].enabled=ReverseLightsOn;
            if(redSpill[i]!=null)
            {
                redSpill[i].enabled=PositionLightsOn||BrakeLightsOn||RearFogOn;
                redSpill[i].intensity=BrakeLightsOn?1.2f:RearFogOn?1f:.18f;
            }
            if(!profile.SequentialIndicators)continue;
            bool requested=i==0?LeftIndicatorOn:RightIndicatorOn;
            int lit=NeonVehicleLightProfile.BlinkOn?Mathf.Clamp(Mathf.CeilToInt(NeonVehicleLightProfile.BlinkPhase/.32f*8),1,8):0;
            bool hasFront=false,hasRear=false;
            for(int segment=0;segment<8;segment++)
            {
                if(frontSweep[i,segment]!=null){frontSweep[i,segment].enabled=requested&&segment<lit;hasFront=true;}
                if(rearSweep[i,segment]!=null){rearSweep[i,segment].enabled=requested&&segment<lit;hasRear=true;}
            }
            if(hasFront)frontIndicators[i].enabled=false;
            if(hasRear)rearIndicators[i].enabled=false;
        }
    }
    void DisposeExtraSourceMaterials()
    {
        foreach(var slot in originalOpticMeshes)
        {
            if(slot.filter!=null&&slot.filter.sharedMesh==slot.copy)slot.filter.sharedMesh=slot.original;
            if(slot.renderer!=null)
            {
                var current=slot.renderer.sharedMaterials;bool extrasOwned=current.Length==slot.copies.Length;
                for(int i=slot.materials.Length;i<current.Length&&i<slot.copies.Length;i++)extrasOwned&=current[i]==slot.copies[i];
                for(int i=0;i<slot.materials.Length&&i<current.Length;i++)if(current[i]==slot.copies[i])current[i]=slot.materials[i];
                if(extrasOwned)System.Array.Resize(ref current,slot.materials.Length);slot.renderer.sharedMaterials=current;
            }
        }
        originalOpticMeshes.Clear();
        foreach(var slot in originalOpticSlots)
        {
            if(slot.renderer!=null&&slot.index>=0){var materials=slot.renderer.sharedMaterials;if(slot.index<materials.Length&&materials[slot.index]==slot.copy){materials[slot.index]=slot.original;slot.renderer.sharedMaterials=materials;}}
            if(slot.copy!=null)Destroy(slot.copy);
        }
        originalOpticSlots.Clear();if(r34Tail!=null)Destroy(r34Tail);if(r34Brake!=null)Destroy(r34Brake);r34Tail=r34Brake=null;
        m8OriginalHead=m8OriginalReverse=f82OriginalDrl=false;sourceOpticState=-1;
    }
    static void OpticEmission(Material material,Color value)
    {
        material.EnableKeyword("_EMISSION");material.EnableKeyword("_EMISSIVE");
        if(material.HasProperty("_EmissionColor"))material.SetColor("_EmissionColor",value);
        if(material.HasProperty("emissiveFactor"))material.SetColor("emissiveFactor",value);
    }
    void PrepareSourceOpticMaterials(Transform model)
    {
        if(model==null)return;
        foreach(var renderer in model.GetComponentsInChildren<Renderer>())
        {
            if(!renderer.enabled)continue;var materials=renderer.sharedMaterials;bool changed=false;
            if(modelId=="bmw_m8_f92"&&materials.Length==1&&materials[0]!=null)
            {
                if(renderer.name=="Cube.058"&&materials[0].name.Replace(" (Instance)","")=="Head Light Led Tube"&&SplitSourceOptic(renderer,materials[0],new[]{SourceOpticKind.Running,SourceOpticKind.Low,SourceOpticKind.High},p=>M8LowFace(M8OpticPoint(p))?1:M8HighFace(M8OpticPoint(p))?2:0))
                {m8OriginalHead=true;continue;}
                if(renderer.name=="Cube.054"&&materials[0].name.Replace(" (Instance)","")=="indicatores"&&SplitSourceOptic(renderer,materials[0],new[]{SourceOpticKind.Left,SourceOpticKind.Right},p=>p.x<0?0:1))continue;
            }
            for(int i=0;i<materials.Length;i++)
            {
                var original=materials[i];if(original==null)continue;string name=original.name.ToLowerInvariant().Replace(" (instance)","");
                Vector3 centre=transform.InverseTransformPoint(renderer.bounds.center);string part=renderer.name.ToLowerInvariant();
                bool c63Source=modelId=="c63_coupe"&&name=="c63mat_lights1"&&(part.Contains("frontkit")||part.Contains("rearkit")||(part.Contains("sm_interior")&&centre.z< -1.5f&&Mathf.Abs(centre.x)<.3f));
                bool f82Drl=modelId=="bmw_m4_f82"&&name=="front drl";
                // The GT3 RS source has four separate diode meshes per lamp
                // in this material. Animate the original faces as well as the
                // extracted overlay so they remain visible behind the lens.
                bool gt3Drl=modelId=="porsche_911_gt3_rs_992"&&part.Contains("headlight_")&&name=="twixer_992_headlight_1.001";
                bool r35Drl=modelId=="nissan_gtr_r35_nismo"&&part=="ledstript_light_0";
                // Both imports need a controlled red material on their original rear emitter geometry.
                bool r35Tail=(modelId=="nissan_gtr_r35_nismo"&&part=="taillights.001_red light_0") ||
                    (modelId=="porsche_911_gt3_rs_992"&&name=="twixer_992_brakelight_1.002");
                bool m8Reverse=modelId=="bmw_m8_f92"&&renderer.name=="Cube.033"&&name=="head light led tube.001";
                bool r35Cover=modelId=="nissan_gtr_r35_nismo"&&(part=="headlights_glass_0"||part=="taillights.001_glass_0");
                if(r35Cover)
                {
                    // The supplied GLB makes this glass almost opaque black;
                    // the authored light guides are behind it. Retain the
                    // original covers and use the shipped transparent shader.
                    var template=Resources.Load<Material>("NeonAutomotiveGlazing");
                    if(template!=null)
                    {
                        var glass=new Material(template){name="R35 original transparent lamp cover"};
                        Color tint=part=="headlights_glass_0"?new Color(.82f,.88f,.92f,.13f):new Color(.48f,.06f,.045f,.15f);
                        if(glass.HasProperty("_BaseColor"))glass.SetColor("_BaseColor",tint);
                        if(glass.HasProperty("_Color"))glass.SetColor("_Color",tint);
                        if(glass.HasProperty("_Cull"))glass.SetFloat("_Cull",(float)CullMode.Off);
                        originalOpticSlots.Add(new OriginalOpticSlot{renderer=renderer,index=i,original=original,copy=glass,kind=SourceOpticKind.Off});materials[i]=glass;changed=true;
                    }
                }
                if(modelId=="ferrari_laferrari"&&name=="break_lights_glasses")
                {
                    var template=Resources.Load<Material>("E92GtsLampLens");
                    if(template!=null)
                    {
                        var glass=new Material(template){name="LaFerrari original transparent rear lamp cover"};
                        glass.SetColor("_BaseColor",new Color(.42f,.006f,.003f,.12f));OpticEmission(glass,Color.black);
                        originalOpticSlots.Add(new OriginalOpticSlot{renderer=renderer,index=i,original=original,copy=glass,kind=SourceOpticKind.Off});materials[i]=glass;changed=true;
                    }
                }
                if((modelId=="ferrari_laferrari"&&(name=="red_light"||name=="break_lights.001"||name=="tail_lights"))||c63Source||f82Drl||gt3Drl||r35Drl||r35Tail||m8Reverse)
                {
                    // The R35 red emitter is an untextured black glTF material
                    // whose emissive-strength extension does not reliably map
                    // to the player shader. Keep its original mesh but control
                    // it with the already-included URP lamp shader.
                    var copy=r35Tail?MakeMaterial(Shader.Find("Universal Render Pipeline/Lit"),new Color(.15f,.004f,.002f),.01f):new Material(original);
                    copy.name="Controlled imported lamp base "+original.name;OpticEmission(copy,Color.black);
                    originalOpticSlots.Add(new OriginalOpticSlot{renderer=renderer,index=i,original=original,copy=copy,kind=gt3Drl||r35Drl?SourceOpticKind.VehicleRunning:f82Drl?SourceOpticKind.Running:r35Tail?SourceOpticKind.Tail:m8Reverse?SourceOpticKind.Reverse:SourceOpticKind.Off});materials[i]=copy;changed=true;
                    f82OriginalDrl|=f82Drl;m8OriginalReverse|=m8Reverse;
                }
                if(modelId=="nissan_skyline_rb26"&&string.Equals(renderer.name,"main_tranparent_0",System.StringComparison.OrdinalIgnoreCase)&&name.Contains("tranparent")&&r34Tail==null)
                {
                    // Preserve the import's complete normal/roughness maps
                    // and actual UV layout instead of a flat red disc.
                    r34Tail=new Material(original){name="R34 original mapped tail reflector"};r34Brake=new Material(original){name="R34 original mapped brake reflector"};
                    Texture texture=original.HasProperty("baseColorTexture")?original.GetTexture("baseColorTexture"):null;
                    foreach(var material in new[]{r34Tail,r34Brake})if(texture!=null&&material.HasProperty("emissiveTexture"))material.SetTexture("emissiveTexture",texture);
                    OpticEmission(r34Tail,new Color(.48f,.012f,.006f));OpticEmission(r34Brake,new Color(2f,.045f,.015f));
                }
            }
            if(changed)renderer.sharedMaterials=materials;
        }
    }
    static bool M8LowFace(Vector3 p)=>Mathf.Abs(p.x)>.730f&&Mathf.Abs(p.x)<.785f&&p.y>-.044f&&p.y<-.014f&&p.z>1.962f&&p.z<1.982f;
    static bool M8HighFace(Vector3 p)=>Mathf.Abs(p.x)>.589f&&Mathf.Abs(p.x)<.645f&&p.y>-.066f&&p.y<-.036f&&p.z>2.087f&&p.z<2.107f;
    Vector3 M8OpticPoint(Vector3 point){point.y-=m8OpticalYOffset;return point;}
    void CalibrateSourceOpticSpace(Transform model)
    {
        m8OpticalYOffset=0;if(modelId!="bmw_m8_f92"||model==null)return;
        foreach(var renderer in model.GetComponentsInChildren<Renderer>())
            if(renderer.name=="Cube.058"&&renderer.sharedMaterial!=null&&renderer.sharedMaterial.name.StartsWith("Head Light Led Tube",System.StringComparison.Ordinal))
            {m8OpticalYOffset=transform.InverseTransformPoint(renderer.bounds.center).y+.06254f;return;}
    }
    bool SplitSourceOptic(Renderer renderer,Material original,SourceOpticKind[] kinds,System.Func<Vector3,int> group)
    {
        var filter=renderer.GetComponent<MeshFilter>();var source=filter!=null?filter.sharedMesh:null;if(source==null||!source.isReadable||source.subMeshCount!=1)return false;
        var vertices=source.vertices;var indices=source.GetTriangles(0);var sets=new List<int>[kinds.Length];for(int i=0;i<sets.Length;i++)sets[i]=new List<int>();
        var matrix=transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
        for(int k=0;k+2<indices.Length;k+=3){int part=group(matrix.MultiplyPoint3x4((vertices[indices[k]]+vertices[indices[k+1]]+vertices[indices[k+2]])/3));for(int i=0;i<3;i++)sets[part].Add(indices[k+i]);}
        foreach(var set in sets)if(set.Count==0)return false;
        var mesh=Instantiate(source);mesh.name=source.name+" original optical chambers";mesh.subMeshCount=sets.Length;for(int i=0;i<sets.Length;i++)mesh.SetTriangles(sets[i],i);generatedMeshes.Add(mesh);
        var copies=new Material[kinds.Length];
        for(int i=0;i<copies.Length;i++){copies[i]=new Material(original){name=original.name+" original "+kinds[i]};OpticEmission(copies[i],Color.black);originalOpticSlots.Add(new OriginalOpticSlot{renderer=renderer,index=-1,original=original,copy=copies[i],kind=kinds[i]});}
        originalOpticMeshes.Add(new OriginalOpticMesh{filter=filter,original=source,copy=mesh,renderer=renderer,materials=renderer.sharedMaterials,copies=copies});filter.sharedMesh=mesh;renderer.sharedMaterials=copies;return true;
    }
    void RefreshSourceOptics()
    {
        bool left=LeftIndicatorOn&&NeonVehicleLightProfile.BlinkOn,right=RightIndicatorOn&&NeonVehicleLightProfile.BlinkOn;
        int state=(DaytimeRunningLightsOn?1:0)|(PositionLightsOn?2:0)|(FrontLightsOn?4:0)|(HighBeamOn?8:0)|(ParkingLightsOn?16:0)|(ReverseLightsOn?32:0)|(left?64:0)|(right?128:0);
        if(state==sourceOpticState)return;sourceOpticState=state;
        foreach(var slot in originalOpticSlots)
        {
            if(slot.copy==null)continue;float power=0;Color colour=new Color(.98f,.98f,.96f);
            switch(slot.kind)
            {
                case SourceOpticKind.Running:power=ParkingLightsOn?.22f:DaytimeRunningLightsOn?1.1f:PositionLightsOn?.6f:0;break;
                case SourceOpticKind.VehicleRunning:power=ParkingLightsOn?.22f:DaytimeRunningLightsOn?1.1f:PositionLightsOn?.6f:0;break;
                case SourceOpticKind.Tail:power=PositionLightsOn?1.25f:0;colour=new Color(1f,.01f,.003f);break;
                case SourceOpticKind.Low:power=FrontLightsOn?.95f:0;break;
                case SourceOpticKind.High:power=HighBeamOn?1.5f:0;break;
                case SourceOpticKind.Reverse:power=ReverseLightsOn?1.4f:0;break;
                case SourceOpticKind.Left:power=left?1.4f:0;colour=new Color(1,.2f,.003f);break;
                case SourceOpticKind.Right:power=right?1.4f:0;colour=new Color(1,.2f,.003f);break;
            }
            OpticEmission(slot.copy,colour*power);
            if(slot.kind==SourceOpticKind.VehicleRunning||slot.kind==SourceOpticKind.Tail)
            {
                // Some imported shaders do not render emission without an
                // emissive texture. Modulate only the identified light mesh;
                // restore its authored colour exactly when switched off.
                Color lit=slot.kind==SourceOpticKind.Tail?new Color(.7f,.012f,.004f,1f):new Color(.9f,.9f,.88f,1f);
                foreach(string property in new[]{"_BaseColor","baseColorFactor","_Color"})
                    if(slot.copy.HasProperty(property)&&slot.original.HasProperty(property))
                        slot.copy.SetColor(property,power>0f?lit:slot.original.GetColor(property));
            }
            if((slot.kind==SourceOpticKind.Left||slot.kind==SourceOpticKind.Right)&&slot.copy.HasProperty("baseColorFactor"))slot.copy.SetColor("baseColorFactor",power>0?new Color(.8f,.18f,.003f,1):new Color(.11f,.035f,.002f,1));
        }
    }
    void ExtractM8Reverse(Transform model,Surface[,] surfaces)
    {
        foreach(var filter in model.GetComponentsInChildren<MeshFilter>())
        {
            if(filter.name!="Cube.033"||filter.sharedMesh==null||!filter.sharedMesh.isReadable)continue;
            var renderer=filter.GetComponent<Renderer>();if(renderer==null||renderer.sharedMaterial==null||renderer.sharedMaterial.name.Replace(" (Instance)","")!="Head Light Led Tube.001")continue;
            var mesh=filter.sharedMesh;var vertices=mesh.vertices;var indices=mesh.triangles;var matrix=transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
            for(int k=0;k+2<indices.Length;k+=3){var a=matrix.MultiplyPoint3x4(vertices[indices[k]]);var b=matrix.MultiplyPoint3x4(vertices[indices[k+1]]);var c=matrix.MultiplyPoint3x4(vertices[indices[k+2]]);var p=(a+b+c)/3;if(p.z> -1.5f)continue;var normal=Vector3.Cross(b-a,c-a);if(normal.sqrMagnitude<1e-18f)continue;surfaces[9,p.x<0?0:1].Add(a,b,c,normal.normalized,-.002f);}
        }
    }
    void ExtractNamedExtras(Transform model,Surface fog)
    {
        var center=new Surface();
        foreach(var f in model.GetComponentsInChildren<MeshFilter>())
        {
            var r=f.GetComponent<Renderer>();var mesh=f.sharedMesh;
            bool donorStop=modelId=="bmw_m8_f92"&&f.name.ToLowerInvariant().Contains("chmsl");
            if(r==null||(!r.enabled&&!donorStop)||mesh==null||!mesh.isReadable)continue;
            var vertices=mesh.vertices;var materials=r.sharedMaterials;var matrix=transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
            for(int sub=0;sub<mesh.subMeshCount&&sub<materials.Length;sub++)
            {
                if(materials[sub]==null)continue;
                string label=LampLabel(f.transform,model,materials[sub].name);
                bool isFog=label.Contains("fog")&&(label.Contains("rear")||label.Contains("back")||label.Contains("foglight")) ||
                    (modelId=="ferrari_laferrari"&&materials[sub].name.ToLowerInvariant().Contains("red_light")) ||
                    (replacementG82&&f.name=="Mesh.091");
                bool isCenter=label.Contains("chmsl")||label.Contains("thirdbrake")||label.Contains("center brake")||label.Contains("brakelight_alt")||
                    (modelId=="bmw_m4_f82"&&f.name=="Mesh.120")||
                    (modelId=="audi_r8_v10_gt"&&materials[sub].name.ToLowerInvariant()=="red_glass")||
                    (modelId=="c63_coupe"&&label.Contains("sm_interior")&&label.Contains("c63mat_lights1"))||
                    (modelId=="ferrari_laferrari"&&label.Contains("break_lights.001"))||(modelId=="lamborghini_svj"&&label.Contains("lights_brakelight"));
                if(!isFog&&!isCenter)continue;
                var indices=mesh.GetTriangles(sub);
                for(int k=0;k+2<indices.Length;k+=3)
                {
                    Vector3 a=matrix.MultiplyPoint3x4(vertices[indices[k]]),b=matrix.MultiplyPoint3x4(vertices[indices[k+1]]),c=matrix.MultiplyPoint3x4(vertices[indices[k+2]]);
                    Vector3 p=(a+b+c)/3f;
                    if(p.z>-.5f)continue;
                    if(replacementG82&&f.name=="Mesh.091"&&(p.x>-.335f||p.x<-.53f||p.y<.12f||p.y>.133f))continue;
                    Vector3 cross=Vector3.Cross(b-a,c-a);if(cross.sqrMagnitude<1e-18f)continue;
                    Vector3 normal=cross/Mathf.Sqrt(cross.sqrMagnitude);
                    if(isFog){fog.Add(a,b,c,normal,-.014f);if(replacementG82||modelId=="ferrari_laferrari")RearFogUsesInferredChamber=true;}
                    if(isCenter&&Mathf.Abs(p.x)<(modelId=="lamborghini_svj"?.34f:modelId=="audi_r8_v10_gt"?.43f:.25f)&&p.y>(modelId=="lamborghini_svj"?.15f:.22f))center.Add(a,b,c,normal,-.004f);
                }
            }
        }
        if(centerBrake==null&&center.triangles.Count>0&&modelId!="bmw")centerBrake=Lens("Center brake",center,newCarBrake);
    }
    void BuildCombinationFog(Transform model,Surface[,] surfaces,Surface target)
    {
        Surface source=surfaces[11,0].triangles.Count>0?surfaces[11,0]:surfaces[1,0];
        if(source.triangles.Count==0)
        {
            source=new Surface();
            foreach(var f in model.GetComponentsInChildren<MeshFilter>())
            {
                var r=f.GetComponent<Renderer>();var mesh=f.sharedMesh;
                if(r==null||!r.enabled||mesh==null||!mesh.isReadable)continue;
                var materials=r.sharedMaterials;bool relevant=false;
                foreach(var material in materials)
                {
                    if(material==null)continue;string label=LampLabel(f.transform,model,material.name);
                    if(modelId=="bugatti_chiron"?f.name=="taillights":
                        modelId=="bmw_m5_f90"?label.Contains("lod_a_boot_mm_lights")||f.name=="Object_35"||f.name=="M5 original outer tail surfaces":false){relevant=true;break;}
                }
                if(!relevant)continue;
                var vertices=mesh.vertices;var matrix=transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
                for(int sub=0;sub<mesh.subMeshCount;sub++)
                {
                    var indices=mesh.GetTriangles(sub);
                    for(int k=0;k+2<indices.Length;k+=3)
                    {
                        Vector3 a=matrix.MultiplyPoint3x4(vertices[indices[k]]),b=matrix.MultiplyPoint3x4(vertices[indices[k+1]]),c=matrix.MultiplyPoint3x4(vertices[indices[k+2]]);
                        Vector3 p=(a+b+c)/3f;if(p.x>-.15f||p.z>-.8f||p.y<-.35f||p.y>.45f)continue;
                        Vector3 n=Vector3.Cross(b-a,c-a);if(n.sqrMagnitude<1e-18f)continue;
                        source.Add(a,b,c,n/Mathf.Sqrt(n.sqrMagnitude),-.006f);
                    }
                }
            }
        }
        if(source.triangles.Count==0)return;
        Bounds bounds=SurfaceBounds(source);Rect region=profile.CombinationFogRegion;
        float inner=Mathf.Min(Mathf.Abs(bounds.min.x),Mathf.Abs(bounds.max.x)),outer=Mathf.Max(Mathf.Abs(bounds.min.x),Mathf.Abs(bounds.max.x));
        float x0=Mathf.Lerp(inner,outer,region.xMin),x1=Mathf.Lerp(inner,outer,region.xMax);
        float y0=Mathf.Lerp(bounds.min.y,bounds.max.y,region.yMin),y1=Mathf.Lerp(bounds.min.y,bounds.max.y,region.yMax);
        for(int k=0;k+2<source.triangles.Count;k+=3)
        {
            int a=source.triangles[k],b=source.triangles[k+1],c=source.triangles[k+2];
            target.AddClipped(source.vertices[a],source.vertices[b],source.vertices[c],source.normals[a],-.016f,-1,x0,x1,y0,y1);
        }
        // Detailed reflectors contain open spaces between their red guides.
        // When the preferred chamber rectangle lies in such a gap, use a
        // small region of the nearest existing red reflector triangle.
        if(target.triangles.Count==0)
        {
            Vector3 desired=new Vector3(-(x0+x1)*.5f,(y0+y1)*.5f,bounds.center.z),nearest=default;
            float distance=float.PositiveInfinity;
            for(int k=0;k+2<source.triangles.Count;k+=3)
            {
                Vector3 point=(source.vertices[source.triangles[k]]+source.vertices[source.triangles[k+1]]+source.vertices[source.triangles[k+2]])/3;
                float candidate=(point-desired).sqrMagnitude;if(candidate<distance){distance=candidate;nearest=point;}
            }
            float centre=Mathf.Abs(nearest.x);
            for(int k=0;k+2<source.triangles.Count;k+=3)
            {
                int a=source.triangles[k],b=source.triangles[k+1],c=source.triangles[k+2];
                target.AddClipped(source.vertices[a],source.vertices[b],source.vertices[c],source.normals[a],-.016f,-1,centre-.035f,centre+.035f,nearest.y-.025f,nearest.y+.025f);
            }
        }
        RearFogUsesInferredChamber=target.triangles.Count>0;
    }
    bool TrySourceBeamAnchor(Transform model,int side,out Vector3 anchor)
    {
        anchor=default;if(model==null)return false;
        bool found=false;Bounds bounds=default;
        foreach(var f in model.GetComponentsInChildren<MeshFilter>())
        {
            var r=f.GetComponent<Renderer>();var mesh=f.sharedMesh;
            if(r==null||!r.enabled||!r.gameObject.activeInHierarchy||mesh==null||!mesh.isReadable)continue;
            var materials=r.sharedMaterials;bool optical=false;
            foreach(var material in materials)
            {
                if(material==null)continue;string label=LampLabel(f.transform,model,material.name);
                if(label.Contains("headlight")&&!label.Contains("window")&&!label.Contains("glass")){optical=true;break;}
            }
            if(!optical)continue;
            var matrix=transform.worldToLocalMatrix*f.transform.localToWorldMatrix;var vertices=mesh.vertices;
            foreach(int index in mesh.triangles)
            {
                Vector3 p=matrix.MultiplyPoint3x4(vertices[index]);
                if((p.x<0?0:1)!=side||p.z<1.5f||p.z>2.8f||Mathf.Abs(p.x)<.3f||Mathf.Abs(p.x)>1.1f||p.y<-.4f||p.y>.4f)continue;
                if(!found){bounds=new Bounds(p,Vector3.zero);found=true;}else bounds.Encapsulate(p);
            }
        }
        if(found)anchor=bounds.center+Vector3.forward*.04f;return found;
    }
    bool TrySourceRearAnchor(Transform model,int side,bool reversing,out Vector3 anchor)
    {
        anchor=default;if(model==null)return false;bool found=false;Bounds bounds=default;
        foreach(var f in model.GetComponentsInChildren<MeshFilter>())
        {
            var r=f.GetComponent<Renderer>();var mesh=f.sharedMesh;
            if(r==null||mesh==null||!mesh.isReadable||(!r.enabled&&!reversing))continue;
            string label=LampLabel(f.transform,model,r.sharedMaterial!=null?r.sharedMaterial.name:"");
            bool lamp=reversing?label.Contains("m5 original reverse"):
                modelId=="bugatti_chiron"?f.name=="taillights":
                modelId=="bmw_m5_f90"?label.Contains("mm_lights"):false;
            if(!lamp)continue;
            var matrix=transform.worldToLocalMatrix*f.transform.localToWorldMatrix;var vertices=mesh.vertices;
            foreach(int index in mesh.triangles)
            {
                Vector3 p=matrix.MultiplyPoint3x4(vertices[index]);
                if((p.x<0?0:1)!=side||Mathf.Abs(p.x)<.15f||p.z> -1.6f||p.y<-.4f||p.y>.4f)continue;
                if(!found){bounds=new Bounds(p,Vector3.zero);found=true;}else bounds.Encapsulate(p);
            }
        }
        if(found)anchor=bounds.center;return found;
    }
}

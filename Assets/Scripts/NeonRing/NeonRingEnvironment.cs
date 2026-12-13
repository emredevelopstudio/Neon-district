using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Track-owned, spatially batched race architecture and real-model woodland.
/// All drivable geometry belongs to NeonRingCircuit; decoration never changes vehicle physics.</summary>
public sealed partial class NeonRingEnvironment : MonoBehaviour
{
    private readonly List<Mesh> meshes = new List<Mesh>();
    private readonly List<Material> materials = new List<Material>();
    private readonly List<Texture2D> textures = new List<Texture2D>();
    private NeonRingCircuit circuit;
    private Batch signSupports, signFaces, turnFaces;
    private readonly Plane[] forestPlanes=new Plane[6];
    public int LastSubmittedTreeInstances { get; private set; }
    public long LastSubmittedTreeTriangles { get; private set; }
    private readonly List<ForestDraw> forestDraws=new List<ForestDraw>();
    private readonly Dictionary<Material,Material> forestMaterials=new Dictionary<Material,Material>();
    public int InstancedTreeCount { get; private set; }
    private readonly HashSet<Mesh> forestSourceMeshes = new HashSet<Mesh>();
    public int ForestSourceVertexCount { get; private set; }
    private Material concrete, steel, dark, glass, white, red, blue, green, gravel, grass, fence, lamp;
    public int TreeCount { get; private set; }
    public int ArchitectureSections { get; private set; }
    public int SafetySections { get; private set; }
    public bool Built { get; private set; }

    private static Vector3 Side(float distance)
    { Vector3 f=NeonRingCircuit.Forward(distance); f.y=0f; f.Normalize(); return new Vector3(-f.z,0f,f.x); }
    private static Quaternion Frame(float distance)
    { Vector3 f=NeonRingCircuit.Forward(distance); f.y=0f; return Quaternion.LookRotation(f.normalized,Vector3.up); }
    private static float ExistingRoadDistance(Vector3 p) => NeonRingSite.GridRoadClearance(p);
    private static bool NearAccess(Vector3 p,float radius)
    {
        Vector3 previous=Vector3.zero; bool first=true;
        foreach(Vector3 q in NeonRingCircuit.AccessLine)
        {
            if(!first && Distance2D(p,previous,q)<radius) return true;
            previous=q; first=false;
        }
        return false;
    }
    private static float Distance2D(Vector3 p,Vector3 a,Vector3 b)
    {
        Vector2 ap=new Vector2(p.x-a.x,p.z-a.z), ab=new Vector2(b.x-a.x,b.z-a.z);
        return (ap-ab*Mathf.Clamp01(Vector2.Dot(ap,ab)/Mathf.Max(.001f,ab.sqrMagnitude))).magnitude;
    }
    private bool ClearDecoration(Vector3 p,float radius)
    {
        if(ExistingRoadDistance(p)<radius+28f || NearAccess(p,radius+10f) || NeonRingSite.IntersectsPreservedBuilding(p,radius+4f))return false;
        NeonRingCircuit.Nearest(p,out float distance,out float lateral);
        if(Mathf.Abs(lateral)<radius+12f)return false;
        foreach(var hit in Physics.OverlapBox(p+Vector3.up*4f,new Vector3(radius,4f,radius),Quaternion.identity,~0,QueryTriggerInteraction.Ignore))
        {
            if(hit==null || hit.transform.IsChildOf(circuit.transform) || hit.transform.IsChildOf(transform))continue;
            string n=hit.name;
            if(n.IndexOf("Buildings",StringComparison.OrdinalIgnoreCase)>=0 || n.IndexOf("Building",StringComparison.OrdinalIgnoreCase)>=0)return false;
        }
        return true;
    }

    // A W-section Armco beam, its posts and the transparent wire mesh are the
    // visible surfaces. Physical contact uses that same beam mesh, never an invisible fence box.
    // Engineered retaining faces are render-only and remain beyond the safety fence.
    // Actual terrain colour is now blended on its own mesh by NeonRingGroundVisual.
    private IEnumerator BuildLocalLandscapeDressingStages()
    {
        var walls=new Batch();var caps=new Batch();
        for(float s=0;s<NeonRingCircuit.Length;s+=5f)
        {
            if(s%100f<.01f)yield return null;
            for(int sign=-1;sign<=1;sign+=2)
            {
            if(sign>0 && s<1050f)continue;
            Vector3 a=NeonRingCircuit.Surface(s,sign*25f),b=NeonRingCircuit.Surface(s+5f,sign*25f);
            Vector3 outer0=NeonRingCircuit.Surface(s,sign*37f),outer1=NeonRingCircuit.Surface(s+5f,sign*37f);
            if(ExistingRoadDistance(a)<55f || ExistingRoadDistance(b)<55f || NearAccess(a,20f))continue;
            if(NeonRingSite.BuildingClearance(a)>50f || NeonRingSite.IntersectsPreservedBuilding(a,4f)||NeonRingSite.IntersectsPreservedBuilding(b,4f))continue;
            float h0=OpenWorldLandscape.GroundSurfaceHeight(outer0.x,outer0.z),h1=OpenWorldLandscape.GroundSurfaceHeight(outer1.x,outer1.z);
            if(Mathf.Max(h0-a.y,h1-b.y)<2.5f)continue;
            Vector3 ta=new Vector3(a.x,Mathf.Max(a.y+.4f,h0),a.z),tb=new Vector3(b.x,Mathf.Max(b.y+.4f,h1),b.z);
            Vector3 batter=Side(s)*sign*.35f;
            walls.Quad(a-Vector3.up*.15f,b-Vector3.up*.15f,tb+batter,ta+batter,5f,Mathf.Max(ta.y-a.y,tb.y-b.y),true);
            caps.Beam(ta+batter,tb+batter,.75f,.20f);
            // Repeated narrow piers and expansion lines articulate an engineered retaining face.
            walls.Beam(a+Side(s)*sign*.08f,ta+Side(s)*sign*.08f,.32f);
        }
        }
        Emit("Ring masonry retaining faces",walls,concrete,false,true);
        Emit("Ring retaining coping stones",caps,concrete,false,true);
    }

    private bool disposed;
    private readonly List<ForestTree> forestTrees=new List<ForestTree>(1100);
    private readonly Dictionary<(Mesh,Material,int),ForestDraw> forestDrawLookup=new Dictionary<(Mesh,Material,int),ForestDraw>();
    private readonly ForestDraw[,] billboardDraws=new ForestDraw[3,4];
    private ForestManifest forestManifest;
    private Light forestSun;
    private bool forestSunResolved;
    private Color lastBillboardTint=new Color(-1f,-1f,-1f);
    public int LastVisibleTrees { get; private set; }
    public bool ForestReady { get; private set; }

    [Serializable] private sealed class ForestManifest
    { public float[] aspectRatios; public float[] heightFractions; public float[] baseFractions; }
    private sealed class ForestDraw
    {
        internal Mesh Mesh;internal Material Material;internal int Submesh,Count;
        internal long Triangles;internal bool Billboard;
        internal Matrix4x4[] Matrices=new Matrix4x4[2048];internal Bounds Bounds;
        internal void Add(Matrix4x4 matrix,Bounds bounds)
        {
            if(Count==Matrices.Length)Array.Resize(ref Matrices,Matrices.Length*2);
            Matrices[Count]=matrix;
            if(Count++==0)Bounds=bounds;else Bounds.Encapsulate(bounds);
        }
    }
    private sealed class TreePart
    { internal Matrix4x4 Matrix;internal ForestDraw Draw; }
    private sealed class TreePrototype
    { internal TreePart[] Parts; }
    private sealed class ForestTree
    {
        internal Vector3 Position;internal float Height,Yaw;internal int Species;
        internal Bounds Bounds;internal Matrix4x4 Placement;
        internal TreePrototype Near,Far;
    }
    private static readonly string[] TreeRoots={
        "NeonRidgeNature/pine_sapling_small/pine_sapling_small_LOD",
        "NeonRidgeNature/fir_sapling_medium/fir_sapling_medium_LOD",
        "NeonRidgeNature/tree_small_02/tree_small_02_LOD"};
    private static readonly string[][] TreeNames={
        new[]{"pine_sapling_small_a","pine_sapling_small_b","pine_sapling_small_c"},
        new[]{"fir_sapling_medium_a_LOD0","fir_sapling_medium_b_LOD0","fir_sapling_medium_c_LOD0"},
        new[]{"tree_small_02_LOD0"}};

    // One normalized prototype per species/variant/LOD. Individual trees share source meshes;
    // no cluster can force hundreds of distant high-poly specimens into the visible pass.
    private TreePrototype MakeTreePrototype(GameObject asset,string node)
    {
        if(asset==null)return null;
        var source=new Dictionary<Material,List<CombineInstance>>();
        if(!CollectTree(asset,node,Vector3.zero,1f,0f,source))return null;
        var parts=new List<TreePart>();
        foreach(var pair in source)
        {
            if(!forestMaterials.TryGetValue(pair.Key,out var material))
            {
                material=new Material(pair.Key){name="Ring instanced "+pair.Key.name,enableInstancing=true};
                // Keep the original glTF PBR shader, normal/roughness textures,
                // alpha mode and species. A restrained source tint avoids a
                // second, glaring forest palette beside the shared meadow.
                string sourceName=pair.Key.name.ToLowerInvariant();
                if(sourceName.Contains("leaves") || sourceName.Contains("twig"))
                {
                    if(material.HasProperty("baseColorFactor"))
                        material.SetColor("baseColorFactor",material.GetColor("baseColorFactor")*new Color(.94f,.94f,.90f,1f));
                    if(material.HasProperty("_BaseColor"))
                        material.SetColor("_BaseColor",material.GetColor("_BaseColor")*new Color(.94f,.94f,.90f,1f));
                }
                // These models already use non-metallic photographed roughness.
                // Retain that map rather than replacing it with flat leaf gloss.
                if(material.HasProperty("roughnessFactor"))material.SetFloat("roughnessFactor",Mathf.Max(.92f,material.GetFloat("roughnessFactor")));
                materials.Add(material);forestMaterials.Add(pair.Key,material);
            }
            foreach(var part in pair.Value)
                parts.Add(new TreePart{Matrix=part.transform,Draw=GetForestDraw(part.mesh,material,part.subMeshIndex,false)});
        }
        return parts.Count==0?null:new TreePrototype{Parts=parts.ToArray()};
    }
    private ForestDraw GetForestDraw(Mesh mesh,Material material,int submesh,bool billboard)
    {
        var key=(mesh,material,submesh);
        if(forestDrawLookup.TryGetValue(key,out var result))return result;
        result=new ForestDraw{Mesh=mesh,Material=material,Submesh=submesh,Triangles=(long)mesh.GetIndexCount(submesh)/3,Billboard=billboard};
        forestDrawLookup.Add(key,result);forestDraws.Add(result);return result;
    }
    private void AddForestTree(Vector3 p,float height,float yaw,int species,TreePrototype near,TreePrototype far)
    {
        forestTrees.Add(new ForestTree{
            Position=p,Height=height,Yaw=yaw,Species=species,Near=near,Far=far,
            Bounds=new Bounds(p+Vector3.up*height*.5f,new Vector3(height*1.1f,height*1.06f,height*1.1f)),
            Placement=Matrix4x4.TRS(p,Quaternion.Euler(0f,yaw,0f),Vector3.one*height)});
    }
    private IEnumerator BuildForestStages(bool asynchronous)
    {
        var models=new GameObject[3,2];
        var requests=new ResourceRequest[3,2];
        if(asynchronous)
        {
            for(int species=0;species<3;species++)for(int lod=0;lod<2;lod++)
                requests[species,lod]=Resources.LoadAsync<GameObject>(TreeRoots[species]+(lod+1));
            for(int species=0;species<3;species++)for(int lod=0;lod<2;lod++)
            {
                while(!requests[species,lod].isDone)yield return null;
                models[species,lod]=requests[species,lod].asset as GameObject;
                yield return null;
            }
        }
        else for(int species=0;species<3;species++)for(int lod=0;lod<2;lod++)
            models[species,lod]=Resources.Load<GameObject>(TreeRoots[species]+(lod+1));
        var prototypes=new TreePrototype[3,3,2];
        for(int species=0;species<3;species++)for(int variant=0;variant<TreeNames[species].Length;variant++)for(int lod=0;lod<2;lod++)
        {
            prototypes[species,variant,lod]=MakeTreePrototype(models[species,lod],TreeNames[species][variant]);
            yield return null;
        }
        var manifest=Resources.Load<TextAsset>("NeonRingForest/Manifest");
        if(manifest!=null)forestManifest=JsonUtility.FromJson<ForestManifest>(manifest.text);
        if(forestManifest==null || forestManifest.aspectRatios==null || forestManifest.aspectRatios.Length!=3 ||
            forestManifest.heightFractions==null || forestManifest.heightFractions.Length!=3 ||
            forestManifest.baseFractions==null || forestManifest.baseFractions.Length!=3)
            throw new InvalidOperationException("Neon Ring forest billboard manifest is missing; run NeonRingForestBake before shipping.");
        Mesh quad=new Mesh{name="Ring actual-tree billboard quad"};
        quad.vertices=new[]{new Vector3(-.5f,0,0),new Vector3(.5f,0,0),new Vector3(-.5f,1,0),new Vector3(.5f,1,0)};
        quad.uv=new[]{Vector2.zero,Vector2.right,Vector2.up,Vector2.one};
        quad.triangles=new[]{0,1,2,1,3,2};quad.normals=new[]{Vector3.forward,Vector3.forward,Vector3.forward,Vector3.forward};
        quad.RecalculateBounds();meshes.Add(quad);
        Material billboardTemplate=Resources.Load<Material>("NeonRingForest/BillboardTemplate");
        if(billboardTemplate==null)throw new InvalidOperationException("Neon Ring forest billboard material missing.");
        for(int species=0;species<3;species++)for(int view=0;view<4;view++)
        {
            string path="NeonRingForest/Tree"+species+"_"+view;Texture2D texture;
            if(asynchronous)
            {
                var request=Resources.LoadAsync<Texture2D>(path);
                while(!request.isDone)yield return null;
                texture=request.asset as Texture2D;
            }
            else texture=Resources.Load<Texture2D>(path);
            if(texture==null)throw new InvalidOperationException("Neon Ring forest billboard missing: "+path);
            // Images are true alpha projections of the same CC0 source trees and already lit.
            var material=new Material(billboardTemplate){name="Ring tree projection "+species+" "+view,enableInstancing=true};
            materials.Add(material);material.SetTexture("_BaseMap",texture);SetColor(material,Color.white);
            SetFloat(material,"_AlphaClip",1f);SetFloat(material,"_Cutoff",.30f);SetFloat(material,"_Cull",0f);
            material.EnableKeyword("_ALPHATEST_ON");material.renderQueue=2450;
            billboardDraws[species,view]=GetForestDraw(quad,material,0,true);
            yield return null;
        }
        // Preserve the original deterministic 132 woodland and 887 grove placements.
        var random=new System.Random(731900);
        for(float start=0;start<NeonRingCircuit.Length;start+=650f)
        {
            for(float d=start+30f;d<Mathf.Min(start+650f,NeonRingCircuit.Length);d+=35f)
            {
                int species=random.Next(3),variant=random.Next(TreeNames[species].Length),sign=random.Next(2)==0?-1:1;
                float lateral=sign*(52f+(float)random.NextDouble()*52f);
                Vector3 p=NeonRingCircuit.Surface(d,lateral);
                var near=prototypes[species,variant,0];var far=prototypes[species,variant,1];
                if(near==null || far==null || !ClearDecoration(p,7f))continue;
                if(d<1050f && sign>0)continue;
                p.y=OpenWorldLandscape.GroundSurfaceHeight(p.x,p.z);
                if(p.x>4970f || p.x<4035f || p.z<-4970f)continue;
                float height=12f+(float)random.NextDouble()*7f,yaw=(float)random.NextDouble()*360f;
                AddForestTree(p,height,yaw,species,near,far);TreeCount++;
            }
            yield return null;
        }
        random=new System.Random(164773);
        for(float begin=0;begin<NeonRingCircuit.Length;begin+=240f)
        {
            for(float s=begin+8f;s<Mathf.Min(begin+240f,NeonRingCircuit.Length);s+=24f)
            for(int sign=-1;sign<=1;sign+=2)for(int row=0;row<2;row++)
            {
                int species=random.Next(5)==0?0:(random.Next(3)==0?1:2),variant=random.Next(TreeNames[species].Length);
                float lateral=sign*(51f+row*24f+(float)random.NextDouble()*13f);
                Vector3 p=NeonRingCircuit.Surface(s+(float)random.NextDouble()*10f,lateral);
                var near=prototypes[species,variant,0];var far=prototypes[species,variant,1];
                if(far==null || !ClearDecoration(p,5f) || p.x>4970f || p.x<4050f || p.z<-4970f)continue;
                if(s<450f && sign>0 && row==0)continue;
                p.y=OpenWorldLandscape.GroundSurfaceHeight(p.x,p.z);
                float height=13f+(float)random.NextDouble()*8f,yaw=(float)random.NextDouble()*360f;
                AddForestTree(p,height,yaw,species,near??far,far);InstancedTreeCount++;
            }
            yield return null;
        }
        ForestReady=true;
    }
    private void RenderForest(ScriptableRenderContext context,Camera camera)
    {
        if(NeonWorldLoading.SuppressCameraRendering(camera))return;
        if(!ForestReady || !isActiveAndEnabled || camera==null || camera.cameraType==CameraType.Preview)return;
        UpdateBillboardLighting();
        GeometryUtility.CalculateFrustumPlanes(camera,forestPlanes);
        Vector3 eye=camera.transform.position;
        LastSubmittedTreeInstances=0;LastSubmittedTreeTriangles=0;LastVisibleTrees=0;
        foreach(var draw in forestDraws)draw.Count=0;
        foreach(var tree in forestTrees)
        {
            float distance=(eye-tree.Position).magnitude;
            if(distance>1400f)continue;
            bool visible=GeometryUtility.TestPlanesAABB(forestPlanes,tree.Bounds);
            // Submit nearby off-screen real meshes as well: the engine retains their sun shadows.
            if(!visible && distance>95f)continue;
            if(visible)LastVisibleTrees++;
            if(distance<95f)
            {
                TreePrototype prototype=distance<48f?tree.Near:tree.Far;
                foreach(var part in prototype.Parts)part.Draw.Add(tree.Placement*part.Matrix,tree.Bounds);
            }
            else
            {
                Vector3 toCamera=eye-tree.Position;toCamera.y=0f;
                if(toCamera.sqrMagnitude<.001f)toCamera=Vector3.forward;
                float relative=Mathf.Atan2(toCamera.x,toCamera.z)*Mathf.Rad2Deg-tree.Yaw;
                int view=Mathf.RoundToInt(Mathf.Repeat((180f-relative)/90f,4f))%4;
                float height=tree.Height/forestManifest.heightFractions[tree.Species];
                Vector3 root=tree.Position-Vector3.up*(forestManifest.baseFractions[tree.Species]*height);
                var matrix=Matrix4x4.TRS(root,Quaternion.LookRotation(-toCamera),new Vector3(height*forestManifest.aspectRatios[tree.Species],height,1f));
                billboardDraws[tree.Species,view].Add(matrix,tree.Bounds);
            }
        }
        foreach(var draw in forestDraws)
        {
            if(draw.Count==0)continue;
            LastSubmittedTreeInstances+=draw.Count;LastSubmittedTreeTriangles+=draw.Triangles*draw.Count;
            var parameters=new RenderParams(draw.Material){camera=camera,worldBounds=draw.Bounds,
                shadowCastingMode=draw.Billboard?ShadowCastingMode.Off:ShadowCastingMode.On,
                receiveShadows=!draw.Billboard,lightProbeUsage=LightProbeUsage.Off};
            if(SystemInfo.supportsInstancing)
                for(int first=0;first<draw.Count;first+=511)
                    Graphics.RenderMeshInstanced(parameters,draw.Mesh,draw.Submesh,draw.Matrices,Mathf.Min(511,draw.Count-first),first);
            else for(int i=0;i<draw.Count;i++)Graphics.RenderMesh(parameters,draw.Mesh,draw.Submesh,draw.Matrices[i]);
        }
    }

    private void UpdateBillboardLighting()
    {
        // Follow the existing scene lighting without changing it. The normalization below is
        // NeonCityLighting's daylight preset; its evening preset tints projections blue/dark.
        Light sun=RenderSettings.sun;
        if(sun==null)
        {
            if(!forestSunResolved)
            {
                var sunObject=GameObject.Find("Sun");
                forestSun=sunObject!=null?sunObject.GetComponent<Light>():null;
                forestSunResolved=true;
            }
            sun=forestSun;
        }
        Color ambient=RenderSettings.ambientEquatorColor*RenderSettings.ambientIntensity;
        Color direct=sun!=null&&sun.isActiveAndEnabled?sun.color*(sun.intensity*.35f):Color.black;
        Color illumination=ambient+direct;
        // Projections already contain daylight and highlights. Do not brighten
        // those baked highlights another 25 percent at the real-mesh LOD edge.
        Color tint=new Color(Mathf.Clamp(illumination.r/.84f,.04f,1f)*.94f,
            Mathf.Clamp(illumination.g/.8364f,.04f,1f)*.94f,Mathf.Clamp(illumination.b/.806f,.04f,1f)*.90f,1f);
        if(tint==lastBillboardTint)return;
        lastBillboardTint=tint;
        for(int species=0;species<3;species++)for(int view=0;view<4;view++)
            SetColor(billboardDraws[species,view].Material,tint);
    }

    private static float ApronWidth(float distance)
    {
        float d=Mathf.Repeat(distance,NeonRingCircuit.Length);
        float ramp=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(120f,150f,d))*(1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(410f,440f,d)));
        return NeonRingCircuit.OuterWidth(d)+9f*ramp;
    }
    private IEnumerator BuildVergeAndApronStages()
    {
        var apron=new Batch();var greenPaint=new Batch();
        for(float d=120f;d<440f;d+=2f)
        {
            float e=Mathf.Min(d+2f,440f);
            Vector3 a=NeonRingCircuit.Surface(d,NeonRingCircuit.OuterWidth(d)),b=NeonRingCircuit.Surface(e,NeonRingCircuit.OuterWidth(e));
            Vector3 c=NeonRingCircuit.Surface(e,ApronWidth(e)),k=NeonRingCircuit.Surface(d,ApronWidth(d));
            if(NeonRingSite.IntersectsPreservedBuilding((a+b+c+k)*.25f,8f))continue;
            apron.Quad(a,k,c,b,ApronWidth(d)-NeonRingCircuit.OuterWidth(d),e-d);
        }
        Emit("Ring pit working apron",apron,ResourceMaterial("Asphalt",new Color(.16f,.17f,.17f)),true,true);
        for(float begin=0f;begin<NeonRingCircuit.Length;begin+=500f)
        {
            var meadow=new Batch();var deck=new Batch();var deckSides=new Batch();var runoff=new Batch();
            float end=Mathf.Min(begin+500f,NeonRingCircuit.Length);
            for(float d=begin;d<end-.01f;d+=5f)
            {
                float e=Mathf.Min(d+5f,end);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    float inner0=sign>0?ApronWidth(d):14f,inner1=sign>0?ApronWidth(e):14f;
                    Vector3 a=NeonRingCircuit.Surface(d,sign*inner0),b=NeonRingCircuit.Surface(e,sign*inner1);
                    bool bridge=Mathf.Min(ExistingRoadDistance(a),ExistingRoadDistance(b))<44f && Mathf.Min(a.y,b.y)>6f;
                    float deck0=sign>0?20.5f+18f*(NeonRingCircuit.PitOffset(d)/23f):20.5f,deck1=sign>0?20.5f+18f*(NeonRingCircuit.PitOffset(e)/23f):20.5f;
                    float out0=bridge?Mathf.Max(deck0,inner0):inner0+20f,out1=bridge?Mathf.Max(deck1,inner1):inner1+20f;
                    Vector3 c=NeonRingCircuit.Surface(e,sign*out1),k=NeonRingCircuit.Surface(d,sign*out0);
                    if(NearAccess((a+b+c+k)*.25f,11f))continue;
                    if(NeonRingSite.IntersectsPreservedBuilding(k,5f) || NeonRingSite.IntersectsPreservedBuilding(c,5f))continue;
                    // Never drape an embankment across another section of the course.
                    NeonRingCircuit.Nearest((c+k)*.5f,out float other,out _);
                    float delta=Mathf.Abs(Mathf.DeltaAngle(other/NeonRingCircuit.Length*360f,d/NeonRingCircuit.Length*360f))*NeonRingCircuit.Length/360f;
                    if(delta>65f && NeonRingCircuit.NearestDistance((c+k)*.5f)<23f)continue;
                    if(!bridge){c.y=OpenWorldLandscape.GroundSurfaceHeight(c.x,c.z);k.y=OpenWorldLandscape.GroundSurfaceHeight(k.x,k.z);}
                    Batch target=bridge?deck:meadow;
                    if(sign>0)target.Quad(a,k,c,b,out0-inner0,e-d);else target.Quad(a,b,c,k,e-d,out0-inner0);
                    if(bridge)
                    {
                        deckSides.Quad(k,c,c-Vector3.up*.75f,k-Vector3.up*.75f,e-d,.75f,true);
                        deckSides.Quad(a-Vector3.up*.75f,b-Vector3.up*.75f,c-Vector3.up*.75f,k-Vector3.up*.75f,e-d,out0-inner0,true);
                    }
                    // Small gravel beds sit on the existing solid asphalt runoff, outside the white line.
                    float bend=Vector3.SignedAngle(NeonRingCircuit.Forward(d-25f),NeonRingCircuit.Forward(d+25f),Vector3.up);
                    if(!bridge && d>1050f && Mathf.Abs(bend)>14f && Mathf.Sign(bend)==sign)
                    {
                        Vector3 r0=NeonRingCircuit.Surface(d,sign*9f)+Vector3.up*.006f,r1=NeonRingCircuit.Surface(e,sign*9f)+Vector3.up*.006f;
                        Vector3 r2=NeonRingCircuit.Surface(e,sign*13.8f)+Vector3.up*.006f,r3=NeonRingCircuit.Surface(d,sign*13.8f)+Vector3.up*.006f;
                        if(sign>0)runoff.Quad(r0,r3,r2,r1,4.8f,e-d);else runoff.Quad(r0,r1,r2,r3,e-d,4.8f);
                    }
                }
            }
            Emit("Ring grass embankment "+begin,meadow,grass,true,true);
            Emit("Ring bridge safety deck "+begin,deck,concrete,true,true);
            Emit("Ring bridge parapet underside "+begin,deckSides,concrete,false,true);
            Emit("Ring gravel runoff "+begin,runoff,gravel,false,true);
            yield return null;
        }
    }

    private void BuildBridgeArchitecture()
    {
        var slabs=new Batch();var abutments=new Batch();var trim=new Batch();
        for(float d=0f;d<NeonRingCircuit.Length;d+=4f)
        {
            Vector3 a=NeonRingCircuit.Point(d),b=NeonRingCircuit.Point(d+4f);
            foreach(float axis in new[]{-4000f,-3000f})
            {
                if((a.z-axis)*(b.z-axis)>0f || Mathf.Abs(b.z-a.z)<.001f)continue;
                float station=d+4f*Mathf.Clamp01((axis-a.z)/(b.z-a.z));
                Vector3 forward=NeonRingCircuit.Forward(station);forward.y=0;forward.Normalize();
                float span=(40f+23f*Mathf.Abs(forward.x))/Mathf.Max(.2f,Mathf.Abs(forward.z));
                for(float s=station-span;s<station+span;s+=4f)
                {
                    float next=Mathf.Min(station+span,s+4f);
                    Vector3 left0=NeonRingCircuit.Surface(s,-20.5f)-Vector3.up*.75f,left1=NeonRingCircuit.Surface(next,-20.5f)-Vector3.up*.75f;
                    Vector3 right0=NeonRingCircuit.Surface(s,Mathf.Max(20.5f+18f*(NeonRingCircuit.PitOffset(s)/23f),NeonRingCircuit.OuterWidth(s)))-Vector3.up*.75f;
                    Vector3 right1=NeonRingCircuit.Surface(next,Mathf.Max(20.5f+18f*(NeonRingCircuit.PitOffset(next)/23f),NeonRingCircuit.OuterWidth(next)))-Vector3.up*.75f;
                    slabs.Quad(left0,left1,right1,right0,4f,41f,true);
                    trim.Beam(left0+Vector3.up*.35f,left1+Vector3.up*.35f,.22f,.7f);
                    trim.Beam(right0+Vector3.up*.35f,right1+Vector3.up*.35f,.22f,.7f);
                }
                foreach(int sign in new[]{-1,1})
                {
                    float s=station+sign*span;Vector3 p=NeonRingCircuit.Point(s);
                    float ground=OpenWorldLandscape.GroundSurfaceHeight(p.x,p.z),top=p.y-.75f;
                    if(top-ground<.15f || NeonRingSite.IntersectsPreservedBuilding(p,24f))continue;
                    float height=top-ground;
                    abutments.Box(new Vector3(p.x,ground+height*.5f,p.z),new Vector3(42f,height,3.5f),Frame(s));
                    for(int wing=-1;wing<=1;wing+=2)
                    {
                        Vector3 end=p+Side(s)*wing*20.8f;
                        abutments.Box(new Vector3(end.x,ground+height*.5f,end.z),new Vector3(.45f,height,10f),Frame(s));
                    }
                }
                ArchitectureSections++;
            }
        }
        Emit("Ring bridge structural soffits",slabs,concrete,false,true);
        Emit("Ring bridge fascia girders",trim,steel,false,true);
        Emit("Ring bridge abutments",abutments,concrete,true,true);
    }

    private IEnumerator BuildSafetyStages()
    {
        const float sectionLength=500f, step=5f, offset=18f;
        for(float begin=0f;begin<NeonRingCircuit.Length;begin+=sectionLength)
        {
            var metal=new Batch(); var wire=new Batch();
            float end=Mathf.Min(begin+sectionLength,NeonRingCircuit.Length);
            for(float d=begin;d<end-.01f;d+=step)
            {
                float next=Mathf.Min(d+step,end);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    // Full-width access to the west-side pit, including the entry/exit taper.
                    if(sign>0 && d<180f)continue;
                    float railOffset0=sign>0?18f+17f*(NeonRingCircuit.PitOffset(d)/23f):offset;
                    float railOffset1=sign>0?18f+17f*(NeonRingCircuit.PitOffset(next)/23f):offset;
                    Vector3 a=NeonRingCircuit.Surface(d,sign*railOffset0),b=NeonRingCircuit.Surface(next,sign*railOffset1);
                    if(NearAccess((a+b)*.5f,17f))continue;
                    Vector3 sa=Side(d)*sign,sb=Side(next)*sign;
                    float[] y={.40f,.49f,.60f,.70f,.81f,.93f,1.02f};
                    float[] x={0f,-.07f,.045f,-.07f,.045f,-.07f,0f};
                    for(int k=0;k<y.Length-1;k++)
                        metal.Quad(a+Vector3.up*y[k]+sa*x[k],b+Vector3.up*y[k]+sb*x[k],
                            b+Vector3.up*y[k+1]+sb*x[k+1],a+Vector3.up*y[k+1]+sa*x[k+1],5f,.15f,true);
                    metal.Box(a+Vector3.up*.63f+sa*.14f,new Vector3(.14f,1.35f,.14f),Frame(d));
                    Vector3 fa=a+sa*1.6f, fb=b+sb*1.6f;
                    wire.Quad(fa+Vector3.up*.15f,fb+Vector3.up*.15f,fb+Vector3.up*3.1f-sb*.4f,fa+Vector3.up*3.1f-sa*.4f,5f,2.95f,true);
                    metal.Beam(fa,fa+Vector3.up*2.7f,.065f);
                    metal.Beam(fa+Vector3.up*2.7f,fa+Vector3.up*3.1f-sa*.4f,.065f);
                    metal.Beam(fa+Vector3.up*2.7f,fb+Vector3.up*2.7f,.038f);
                }
            }
            Emit("Ring safety beam "+SafetySections,metal,steel,true,true);
            Emit("Ring debris fence "+SafetySections,wire,fence,false,false);
            SafetySections++;
            yield return null;
        }
    }

    private void BuildEntranceArchitecture()
    {
        Vector3 p=NeonRingCircuit.Entrance,forward=Vector3.right;
        float best=float.PositiveInfinity;var path=NeonRingCircuit.AccessLine;
        for(int i=1;i<path.Count;i++)
        {float sq=(path[i]-p).sqrMagnitude;if(sq<best){best=sq;forward=path[i]-path[i-1];}}
        forward.y=0;forward.Normalize();Vector3 side=new Vector3(-forward.z,0,forward.x);Quaternion q=Quaternion.LookRotation(forward);
        var masonry=new Batch();var metal=new Batch();var windows=new Batch();var sign=new Batch();
        for(int n=-1;n<=1;n+=2)
        {
            Vector3 foot=p+side*n*7.2f;
            masonry.Box(foot+Vector3.up*.27f,new Vector3(.8f,.54f,.8f),q);
            metal.Box(foot+Vector3.up*3f,new Vector3(.24f,6f,.28f),q);
            metal.Beam(foot+Vector3.up*4.2f,foot-side*n*1.6f+Vector3.up*5.9f,.12f);
        }
        sign.Box(p+Vector3.up*6.05f,new Vector3(15.2f,1.1f,.38f),q);
        Label("Ring road entry sign","NEON RING CIRCUIT",p+Vector3.up*6.10f-forward*.21f,q,.29f,Color.white);
        Label("Ring entry driving mode sign","FREIES FAHREN  /  ZEITRENNEN",p+Vector3.up*5.73f-forward*.22f,q,.115f,new Color(.72f,.81f,.82f));
        Vector3 booth=p+side*14.5f+forward*3f;
        booth.y=OpenWorldLandscape.GroundSurfaceHeight(booth.x,booth.z)+.04f;
        if(!NeonRingSite.IntersectsPreservedBuilding(booth,4f))
        {
            masonry.Box(booth+Vector3.up*1.6f,new Vector3(3.8f,3.2f,4.5f),q);
            metal.Box(booth+Vector3.up*3.27f,new Vector3(4.2f,.2f,4.9f),q);
            metal.Box(booth+Vector3.up*.14f,new Vector3(3.95f,.28f,4.65f),q);
            Vector3 front=booth-side*1.93f;
            windows.Box(front+Vector3.up*2.1f,new Vector3(.08f,1.15f,3.45f),q);
            for(int i=-1;i<=1;i++)metal.Box(front-side*.07f+forward*i*1.15f+Vector3.up*2.1f,new Vector3(.10f,1.23f,.06f),q);
            metal.Box(front-side*.08f+Vector3.up*1.49f,new Vector3(.16f,.08f,3.62f),q);
            metal.Box(front-side*.08f+Vector3.up*2.71f,new Vector3(.16f,.08f,3.62f),q);
            metal.Box(booth-forward*2.28f+Vector3.up*1.15f,new Vector3(.95f,2.25f,.10f),q);
            windows.Box(booth-forward*2.35f+Vector3.up*1.73f,new Vector3(.67f,.65f,.035f),q);
            Label("Ring security booth lettering","CIRCUIT CONTROL",front-side*.13f+Vector3.up*2.95f,Quaternion.LookRotation(side),.13f,Color.white);
            ArchitectureSections++;
        }
        Emit("Ring entrance plinths and control booth",masonry,concrete,true,true);
        Emit("Ring entrance structural metal",metal,steel,true,true);
        Emit("Ring entrance glazing",windows,glass,false,true);
        Emit("Ring entrance overhead sign",sign,dark,true,true);
        ArchitectureSections++;
    }

    private void BuildPitComplex()
    {
        // Eight separately articulated bays, glazed race control above, open pit apron in front.
        // No decorative object is placed within the lane or its merge.
        var structure=new Batch();var metal=new Batch();var glazing=new Batch();var paint=new Batch();var accent=new Batch();
        float[] sites={180f,200f,220f,240f,260f,280f,300f,320f};
        int bays=0;
        foreach(float d in sites)
        {
            Vector3 s=Side(d),f=NeonRingCircuit.Forward(d); f.y=0;f.Normalize(); Quaternion q=Frame(d);
            Vector3 p=NeonRingCircuit.Surface(d,44f);
            if(!ClearDecoration(p,9.5f))continue;
            structure.Box(p+Vector3.up*3.5f,new Vector3(16f,7f,18.4f),q);
            // Front plane has a recessed dark shutter with 25 individually modelled slats.
            Vector3 front=p-s*8.04f;
            metal.Box(front+Vector3.up*2.1f,new Vector3(.15f,3.9f,14.1f),q);
            for(int slat=0;slat<25;slat++)
                paint.Box(front-s*.10f+Vector3.up*(.32f+slat*.14f),new Vector3(.08f,.105f,13.7f),q);
            metal.Box(front-s*.17f+Vector3.up*3.98f,new Vector3(.32f,.25f,15f),q);
            for(int post=-1;post<=1;post+=2)
                metal.Box(front+f*post*7.35f+Vector3.up*2.1f,new Vector3(.32f,4.2f,.24f),q);
            structure.Box(front-s*1.7f+Vector3.up*4.45f,new Vector3(3.6f,.23f,19.3f),q);
            accent.Box(front-s*3.54f+Vector3.up*4.45f,new Vector3(.10f,.29f,19.2f),q);
            glazing.Box(front-s*.07f+Vector3.up*5.63f,new Vector3(.08f,1.66f,16.8f),q);
            for(int mullion=-4;mullion<=4;mullion++)
                metal.Box(front-s*.14f+f*(mullion*2f)+Vector3.up*5.63f,new Vector3(.12f,1.8f,.07f),q);
            metal.Box(p+Vector3.up*7.06f,new Vector3(16.6f,.24f,19.2f),q);
            metal.Box(p+s*6.5f+Vector3.up*7.65f,new Vector3(2f,1f,4f),q);
            for(int vent=-3;vent<=3;vent++)
                paint.Box(p+s*7.52f+f*vent*.45f+Vector3.up*7.65f,new Vector3(.04f,.7f,.12f),q);
            Label("Ring pit bay "+(bays+1),"PIT  "+(bays+1).ToString("00"),front-s*.40f+Vector3.up*4.05f,
                Quaternion.LookRotation(s),.19f,Color.white);
            for(int k=-1;k<=1;k+=2)
                metal.Beam(front-s*2.9f+f*k*8.6f,front-s*2.9f+f*k*8.6f+Vector3.up*4.3f,.09f);
            bays++;
        }
        ArchitectureSections+=bays;
        Emit("Ring pit architecture",structure,concrete,true,true);
        Emit("Ring pit metalwork",metal,dark,false,true);
        Emit("Ring pit race control glazing",glazing,glass,false,true);
        Emit("Ring pit shutter slats",paint,white,false,true);
        Emit("Ring pit canopy accent",accent,red,false,true);
        if(bays==0)Debug.LogWarning("Neon Ring: no safe pit building sites survived the preservation survey.");

        // Trackside pit wall intentionally ends well before both tapers.
        var wall=new Batch();var wallTrim=new Batch();
        for(float d=130f;d<780f;d+=10f)
        {
            if(ExistingRoadDistance(NeonRingCircuit.Point(d))<45f || NearAccess(NeonRingCircuit.Surface(d,13f),18f))continue;
            Vector3 a=NeonRingCircuit.Surface(d,13f),b=NeonRingCircuit.Surface(d+10f,13f);
            wall.Beam(a+Vector3.up*.48f,b+Vector3.up*.48f,.44f,.96f);
            wallTrim.Beam(a+Vector3.up*1f,b+Vector3.up*1f,.46f,.08f);
        }
        Emit("Ring pit wall",wall,concrete,true,true);
        Emit("Ring pit wall cap",wallTrim,red,false,true);
        BuildPitLighting();
    }

    private void BuildPitLighting()
    {
        var fixtures=new Batch();var diffusers=new Batch();
        for(float d=160f;d<=760f;d+=75f)
        {
            Vector3 p=NeonRingCircuit.Surface(d,33f),s=Side(d);Quaternion q=Frame(d);
            if(!ClearDecoration(p,1f))continue;
            fixtures.Beam(p,p+Vector3.up*8f,.13f);
            fixtures.Beam(p+Vector3.up*8f,p-s*4f+Vector3.up*8.15f,.09f);
            fixtures.Box(p-s*3.6f+Vector3.up*8.11f,new Vector3(1.35f,.18f,.65f),q);
            diffusers.Box(p-s*3.6f+Vector3.up*8.0f,new Vector3(1.15f,.035f,.48f),q);
        }
        Emit("Ring pit lighting columns",fixtures,steel,false,true);
        Emit("Ring pit light diffusers",diffusers,lamp,false,false);
    }

    private void BuildGrandstand(float distance,float lateral,float width,int rows)
    {
        Vector3 p=NeonRingCircuit.Surface(distance,lateral),s=Side(distance),f=NeonRingCircuit.Forward(distance);f.y=0;f.Normalize();
        Quaternion q=Frame(distance);
        if(!ClearDecoration(p,Mathf.Min(16f,width*.3f)))return;
        // Spectators face the circuit. Terraced concrete risers support individually formed seats.
        Vector3 away=s*Mathf.Sign(lateral),toward=-away;
        var structure=new Batch();var frame=new Batch();var seats=new Batch();var seatAccent=new Batch();
        for(int row=0;row<rows;row++)
        {
            float h=.55f+row*.57f;Vector3 rowCenter=p+away*(row*1.15f)+Vector3.up*(h*.5f);
            structure.Box(rowCenter,new Vector3(1.17f,h,width),q);
            int columns=Mathf.FloorToInt(width/.65f);
            for(int col=0;col<columns;col++)
            {
                float along=(col-(columns-1)*.5f)*.65f;
                // Two central stair aisles remain visible and unoccupied.
                if(Mathf.Abs(along)<1.2f || Mathf.Abs(Mathf.Abs(along)-width*.33f)<.8f)continue;
                Vector3 seat=p+away*(row*1.15f)+f*along+Vector3.up*(h+.30f);
                Batch target=((col/5+row)%8==0)?seatAccent:seats;
                target.Box(seat,new Vector3(.48f,.09f,.49f),q);
                target.Box(seat+away*.22f+Vector3.up*.25f,new Vector3(.07f,.5f,.49f),q);
                frame.Box(seat-Vector3.up*.19f,new Vector3(.12f,.3f,.32f),q);
            }
        }
        float roofHeight=rows*.57f+3.3f;
        for(float along=-width*.5f;along<=width*.5f+.01f;along+=width/6f)
        {
            Vector3 back=p+f*along+away*(rows*1.15f+.25f);
            frame.Beam(back,back+Vector3.up*roofHeight,.22f);
            frame.Beam(back+Vector3.up*roofHeight,back+toward*(rows*1.15f+2f)+Vector3.up*(roofHeight-.7f),.18f);
            frame.Beam(back+Vector3.up*(roofHeight-2f),back+toward*4f+Vector3.up*(roofHeight-.24f),.13f);
        }
        structure.Box(p+away*(rows*1.15f*.5f)+Vector3.up*(roofHeight-.35f),new Vector3(rows*1.15f+3f,.20f,width+2f),q);
        frame.Beam(p+toward*.7f+f*(-width*.5f)+Vector3.up*1.25f,p+toward*.7f+f*(width*.5f)+Vector3.up*1.25f,.055f);
        for(float along=-width*.5f;along<=width*.5f;along+=3f)
            frame.Beam(p+toward*.7f+f*along,p+toward*.7f+f*along+Vector3.up*1.25f,.045f);
        frame.Box(p+toward*1.6f+Vector3.up*(roofHeight-.35f),new Vector3(.14f,.62f,width+2f),q);
        Emit("Ring grandstand terraces "+distance,structure,concrete,true,true);
        Emit("Ring grandstand structural steel "+distance,frame,steel,false,true);
        Emit("Ring grandstand moulded seats "+distance,seats,blue,false,true);
        Emit("Ring grandstand reserved seats "+distance,seatAccent,red,false,true);
        Label("Ring grandstand fascia "+distance,"NEON RING  /  GRANDSTAND",p+toward*1.70f+Vector3.up*(roofHeight-.35f),
            Quaternion.LookRotation(-toward),.32f,Color.white);
        ArchitectureSections++;
    }

    private void BuildStartAndBrakingSigns()
    {
        var metal=new Batch();var panels=new Batch();var paint=new Batch();
        const float start=0f;Vector3 p=NeonRingCircuit.Point(start),s=Side(start);Quaternion q=Frame(start);
        for(int sign=-1;sign<=1;sign+=2)
        {
            Vector3 foot=NeonRingCircuit.Surface(start,sign*10.5f);
            metal.Beam(foot,foot+Vector3.up*7.5f,.30f);
            metal.Beam(foot+Vector3.up*5f,foot-s*sign*1.8f+Vector3.up*7.3f,.16f);
        }
        panels.Box(p+Vector3.up*7.45f,new Vector3(22f,1.25f,.32f),q);
        Label("Ring start gantry lettering","NEON RING CIRCUIT",p+Vector3.up*7.48f-NeonRingCircuit.Forward(start)*.20f,q,.37f,Color.white);
        for(int i=-2;i<=2;i++)
            metal.Box(p+s*(i*.9f)+Vector3.up*6.38f,new Vector3(.55f,.55f,.18f),q);
        Emit("Ring starting gantry steel",metal,steel,true,true);
        Emit("Ring start panels",panels,dark,false,true);
        Emit("Ring start finish paint",paint,white,false,false);
        // Boards use the same eighteen surveyed corner stations as the track metadata.
        signSupports=new Batch();signFaces=new Batch();turnFaces=new Batch();float last=-1000f;
        for(int turn=0;turn<NeonRingCircuit.CornerDistances.Count;turn++)
        {
            float d=NeonRingCircuit.CornerDistances[turn];
            float bend=Vector3.Angle(NeonRingCircuit.Forward(d-30f),NeonRingCircuit.Forward(d+30f));
            if(bend>18f && d-last>170f)
            {last=d;for(int mark=1;mark<=3;mark++)BuildBoard(d-mark*50f,mark*50);}
            BuildBoard(d,-(turn+1));
        }
        Emit("Ring braking board supports",signSupports,steel,false,false);
        Emit("Ring braking board faces",signFaces,white,false,false);
        Emit("Ring corner number plaques",turnFaces,dark,false,false);
        signSupports=signFaces=turnFaces=null;
    }
    private static void PaintStrip(Batch batch,float d0,float d1,float l0,float l1)
    {
        batch.Quad(NeonRingCircuit.Surface(d0,l0)+Vector3.up*.008f,NeonRingCircuit.Surface(d0,l1)+Vector3.up*.008f,
            NeonRingCircuit.Surface(d1,l1)+Vector3.up*.008f,NeonRingCircuit.Surface(d1,l0)+Vector3.up*.008f,l1-l0,d1-d0,false);
    }
    private void BuildBoard(float distance,int metres)
    {
        Vector3 p=NeonRingCircuit.Surface(distance,-15.5f);if(NearAccess(p,16f))return;Quaternion q=Frame(distance);
        signSupports.Box(p+Vector3.up*.8f,new Vector3(.09f,1.6f,.09f),q);
        (metres<0?turnFaces:signFaces).Box(p+Vector3.up*1.8f,new Vector3(1.05f,.86f,.075f),q);
        string text=metres<0?"T"+(-metres).ToString("00"):metres.ToString();
        Label("Ring track board "+text+" at "+distance,text,p+Vector3.up*1.8f-NeonRingCircuit.Forward(distance)*.055f,q,.26f,metres<0?Color.white:new Color(.035f,.045f,.045f));
    }
    private bool CollectTree(GameObject asset,string nodeName,Vector3 ground,float height,float yaw,Dictionary<Material,List<CombineInstance>> batches)
    {
        Transform selected=null;
        if(nodeName=="tree_small_02_LOD0")selected=asset.transform;
        else foreach(Transform t in asset.GetComponentsInChildren<Transform>(true))if(t.name==nodeName){selected=t;break;}
        if(selected==null)return false;
        var filters=selected.GetComponentsInChildren<MeshFilter>(true);if(filters.Length==0)return false;
        Matrix4x4 root=asset.transform.worldToLocalMatrix;
        // Remove only the selected specimen's lateral distribution in the source file.
        Vector3 selectionOffset=root.MultiplyPoint3x4(selected.position);
        if(selected==asset.transform)selectionOffset=Vector3.zero;
        Bounds bounds=new Bounds();bool initialized=false;
        foreach(var mf in filters)
        {
            if(mf.sharedMesh==null)continue;
            Matrix4x4 m=Matrix4x4.Translate(-selectionOffset)*root*mf.transform.localToWorldMatrix;
            Bounds b=mf.sharedMesh.bounds;
            for(int i=0;i<8;i++)
            {
                Vector3 v=m.MultiplyPoint3x4(b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));
                if(!initialized){bounds=new Bounds(v,Vector3.zero);initialized=true;}else bounds.Encapsulate(v);
            }
        }
        if(!initialized || bounds.size.y<.1f)return false;
        float scale=height/bounds.size.y;
        Matrix4x4 placement=Matrix4x4.TRS(ground,Quaternion.Euler(0,yaw,0),Vector3.one*scale)*Matrix4x4.Translate(new Vector3(-bounds.center.x,-bounds.min.y,-bounds.center.z));
        foreach(var mf in filters)
        {
            var renderer=mf.GetComponent<Renderer>();if(mf.sharedMesh==null || renderer==null)continue;
            if (forestSourceMeshes.Add(mf.sharedMesh)) ForestSourceVertexCount += mf.sharedMesh.vertexCount;
            Material[] source=renderer.sharedMaterials;
            Matrix4x4 matrix=placement*Matrix4x4.Translate(-selectionOffset)*root*mf.transform.localToWorldMatrix;
            for(int sub=0;sub<mf.sharedMesh.subMeshCount && sub<source.Length;sub++)
            {
                Material material=source[sub];if(material==null)continue;
                if(!batches.TryGetValue(material,out var list)){list=new List<CombineInstance>();batches.Add(material,list);}
                list.Add(new CombineInstance{mesh=mf.sharedMesh,subMeshIndex=sub,transform=matrix});
            }
        }
        return true;
    }
    private Material ResourceMaterial(string key,Color fallback)
    {
        if(key=="Asphalt")return NeonRoadSurface.Shared;
        Material source=Resources.Load<Material>("NeonCity50/"+key)??Resources.Load<Material>("NeonCity40/"+key);
        if(source==null)return Solid("Ring "+key,fallback,.2f);
        Material material=new Material(source){name="Neon Ring "+key};materials.Add(material);return material;
    }
    private Material Solid(string name,Color color,float smoothness)
    {
        Shader shader=Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard");
        var result=new Material(shader){name=name};SetColor(result,color);SetFloat(result,"_Smoothness",smoothness);materials.Add(result);return result;
    }
    private static void SetColor(Material m,Color color){if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",color);if(m.HasProperty("_Color"))m.SetColor("_Color",color);}
    private static void SetFloat(Material m,string name,float value){if(m.HasProperty(name))m.SetFloat(name,value);}
    private Material MakeFenceMaterial()
    {
        const int n=128;var tex=new Texture2D(n,n,TextureFormat.RGBA32,true,false){name="Ring diamond wire mask",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear,anisoLevel=4};
        Color32[] pixels=new Color32[n*n];
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {int a=(x+y)%32,b=(x-y+256)%32;bool wire=a<2 || b<2;pixels[y*n+x]=new Color32(170,177,178,(byte)(wire?255:0));}
        tex.SetPixels32(pixels);tex.Apply(true,true);textures.Add(tex);
        // A serialized cutout template retains the alpha-test variant in Windows players.
        Material template=Resources.Load<Material>("NeonRing/FenceTemplate");
        Material m;
        if(template!=null){m=new Material(template){name="Ring galvanized diamond mesh"};materials.Add(m);}
        else m=Solid("Ring galvanized diamond mesh",Color.white,.3f);
        m.SetTexture("_BaseMap",tex);m.SetTextureScale("_BaseMap",new Vector2(2f,2f));
        SetFloat(m,"_AlphaClip",1f);SetFloat(m,"_Cutoff",.4f);SetFloat(m,"_Cull",0f);m.EnableKeyword("_ALPHATEST_ON");m.renderQueue=2450;return m;
    }
    private void Label(string name,string content,Vector3 position,Quaternion rotation,float size,Color color)
    {
        var go=new GameObject(name);go.transform.SetParent(transform,false);go.transform.SetPositionAndRotation(position,rotation);
        var label=go.AddComponent<TextMesh>();label.text=content;label.anchor=TextAnchor.MiddleCenter;label.alignment=TextAlignment.Center;label.fontSize=64;label.characterSize=size*.32f;label.color=color;
        var renderer=go.GetComponent<MeshRenderer>();renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
    }
    private void Emit(string name,Batch batch,Material material,bool collide,bool shadows)
    {
        if(batch.Vertices.Count==0)return;
        Mesh mesh=batch.Build(name);meshes.Add(mesh);
        var go=new GameObject(name);go.transform.SetParent(transform,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;
        var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=shadows?ShadowCastingMode.On:ShadowCastingMode.Off;
        if(collide){var collider=go.AddComponent<MeshCollider>();collider.sharedMesh=mesh;}
    }
    private void OnDestroy()
    {
        disposed=true;ForestReady=false;
        RenderPipelineManager.beginCameraRendering-=RenderForest;forestDraws.Clear();forestMaterials.Clear();forestTrees.Clear();forestDrawLookup.Clear();
        foreach(var m in meshes)Dispose(m);foreach(var m in materials)Dispose(m);foreach(var t in textures)Dispose(t);
        meshes.Clear();materials.Clear();textures.Clear();
    }
    private static void Dispose(UnityEngine.Object o){if(o==null)return;if(Application.isPlaying)Destroy(o);else DestroyImmediate(o);}

    private sealed class Batch
    {
        internal readonly List<Vector3> Vertices=new List<Vector3>();
        private readonly List<Vector2> uv=new List<Vector2>();private readonly List<int> triangles=new List<int>();
        internal void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float width,float height,bool doubleSided=false)
        {
            int i=Vertices.Count;Vertices.Add(a);Vertices.Add(b);Vertices.Add(c);Vertices.Add(d);
            uv.Add(Vector2.zero);uv.Add(new Vector2(width,0));uv.Add(new Vector2(width,height));uv.Add(new Vector2(0,height));
            triangles.Add(i);triangles.Add(i+1);triangles.Add(i+2);triangles.Add(i);triangles.Add(i+2);triangles.Add(i+3);
            if(doubleSided)Quad(d,c,b,a,width,height,false);
        }
        internal void GroundQuad(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {
            int i=Vertices.Count;Quad(a,b,c,d,1f,1f);
            uv[i]=new Vector2(a.x,a.z);uv[i+1]=new Vector2(b.x,b.z);uv[i+2]=new Vector2(c.x,c.z);uv[i+3]=new Vector2(d.x,d.z);
        }
        internal void Box(Vector3 p,Vector3 size,Quaternion q)
        {
            Vector3 h=size*.5f;Vector3 a=p+q*new Vector3(-h.x,-h.y,-h.z),b=p+q*new Vector3(h.x,-h.y,-h.z),c=p+q*new Vector3(h.x,-h.y,h.z),d=p+q*new Vector3(-h.x,-h.y,h.z);
            Vector3 e=a+q*Vector3.up*size.y,f=b+q*Vector3.up*size.y,g=c+q*Vector3.up*size.y,k=d+q*Vector3.up*size.y;
            Quad(a,e,f,b,size.x,size.y);Quad(b,f,g,c,size.z,size.y);Quad(c,g,k,d,size.x,size.y);Quad(d,k,e,a,size.z,size.y);Quad(e,k,g,f,size.z,size.x);Quad(a,b,c,d,size.x,size.z);
        }
        internal void Beam(Vector3 a,Vector3 b,float width,float height=-1f)
        {
            Vector3 delta=b-a;if(delta.sqrMagnitude<.0001f)return;
            Box((a+b)*.5f,new Vector3(width,height<0f?width:height,delta.magnitude),Quaternion.LookRotation(delta.normalized,Mathf.Abs(Vector3.Dot(delta.normalized,Vector3.up))>.99f?Vector3.forward:Vector3.up));
        }
        internal Mesh Build(string name)
        {
            var m=new Mesh{name=name,indexFormat=Vertices.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};m.SetVertices(Vertices);m.SetUVs(0,uv);m.SetTriangles(triangles,0);m.RecalculateNormals();m.RecalculateTangents();m.RecalculateBounds();return m;
        }
    }
}











using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonDistrict.LivingCity
{
    public sealed partial class CityVehiclePresentation
    {
        static readonly List<CityVehiclePresentation> lightCandidates=new List<CityVehiclePresentation>();
        static float nextBudget;
        static Vector3 lightingCamera;
        static NeonCityLighting lightingEnvironment;
        static Texture2D trafficBeamCookie;
        readonly List<Material> ownedLampMaterials=new List<Material>();
        readonly List<Mesh> ownedLampMeshes=new List<Mesh>();
        readonly Dictionary<Lamp,Material> dimTail=new Dictionary<Lamp,Material>();
        readonly Light[] roadLights=new Light[2];
        readonly NeonLampGlare.Source[] headGlare=new NeonLampGlare.Source[2];
        readonly NeonLampGlare.Group[] frontShape=new NeonLampGlare.Group[2],rearShape=new NeonLampGlare.Group[2];
        // Indicators (0 left, 1 right; front and rear) and reversing lamps.
        readonly List<NeonLampGlare.Group>[] indicatorShape={new List<NeonLampGlare.Group>(),new List<NeonLampGlare.Group>()};
        readonly List<NeonLampGlare.Group> reverseShape=new List<NeonLampGlare.Group>();
        Light rearReflection;
        bool commandBrake,commandReverse,projectionAllowed,underRoof;
        int commandIndicator;
        int lastLampBits=-1;
        MaterialPropertyBlock civilianLampBlock;
        static readonly int emissionColour=Shader.PropertyToID("_EmissionColor");
        static readonly int gltfEmission=Shader.PropertyToID("emissiveFactor");

        void PrepareTrafficOptics(Transform model)
        {
            PrepareOriginalTrafficChambers(model);
            PrepareModernRearGuides(model);
            PrepareRearIndicators(model);
            PrepareGolfTwoRearChambers(model);
            bool explicitTail=false;foreach(var lamp in lamps)if(lamp.Binding.Kind==CityTrafficLampKind.Tail)explicitTail=true;
            // Some source imports bundle white front and rear lenses in one
            // renderer. Separate only its original rear-facing triangles.
            int initial=lamps.Count;
            for(int i=0;i<initial;i++)
            {
                Lamp lamp=lamps[i];
                if(lamp.Binding.Kind==CityTrafficLampKind.Brake&&definition.Id!="traffic_golf_2025")
                {
                    var original=lamp.Binding.OffMaterial;
                    if(original.HasProperty("baseColorTexture")&&original.GetTexture("baseColorTexture")!=null)
                    {
                        var on=new Material(original){name=definition.Id+" original mapped brake"};
                        OpaqueLens(on);
                        if(on.HasProperty("emissiveTexture"))on.SetTexture("emissiveTexture",original.GetTexture("baseColorTexture"));SetEmission(on,Color.white*2.5f);ownedLampMaterials.Add(on);
                        var binding=lamp.Binding;lamp.Binding=new CityTrafficLampBinding{RendererPath=binding.RendererPath,Kind=binding.Kind,OffMaterial=binding.OffMaterial,OnMaterial=on};
                    }
                }
                if(lamp.Binding.Kind==CityTrafficLampKind.Headlight&&definition.Id=="traffic_golf_2025")
                {
                    var on=new Material(lamp.Binding.OnMaterial){name="Golf 2025 original LED face neutral white"};
                    if(on.HasProperty("_BaseColor"))on.SetColor("_BaseColor",new Color(.98f,.98f,.96f));
                    SetEmission(on,new Color(1f,.99f,.98f)*1.4f);ownedLampMaterials.Add(on);
                    var binding=lamp.Binding;
                    lamp.Binding=new CityTrafficLampBinding{RendererPath=binding.RendererPath,Kind=binding.Kind,OffMaterial=binding.OffMaterial,OnMaterial=on};
                }
                if(lamp.Binding.Kind==CityTrafficLampKind.Headlight)SplitWhiteReverse(lamp);
                if(!explicitTail&&lamp.Binding.Kind==CityTrafficLampKind.Brake&&!lamp.BrakeOnly)
                {
                    Color tailColour=new Color(1,.009f,.003f)*(definition.Id=="traffic_golf_2025"?.70f:.45f);
                    var tail=MappedLamp(lamp.Binding.OffMaterial,definition.Id+" original dim tail",tailColour);
                    OpaqueLens(tail);
                    if(tail.HasProperty("emissiveTexture")&&tail.HasProperty("baseColorTexture")&&tail.GetTexture("baseColorTexture")!=null)tail.SetTexture("emissiveTexture",tail.GetTexture("baseColorTexture"));
                    SetEmission(tail,tailColour);ownedLampMaterials.Add(tail);dimTail.Add(lamp,tail);
                }
            }
            PrepareMissingReverse(model);
            var headBounds=new Bounds[2];var found=new bool[2];Bounds rearBounds=default;bool rearFound=false;
            var rearSide=new Bounds[2];var rearSideFound=new bool[2];
            foreach(var lamp in lamps)
            {
                bool rear=(lamp.Binding.Kind==CityTrafficLampKind.Brake&&!lamp.BrakeOnly)||lamp.Binding.Kind==CityTrafficLampKind.Tail;
                if(lamp.Binding.Kind!=CityTrafficLampKind.Headlight&&!rear)continue;
                var f=lamp.Renderer.GetComponent<MeshFilter>();var mesh=f!=null?f.sharedMesh:null;
                if(mesh==null||!mesh.isReadable)continue;
                var vertices=mesh.vertices;var matrix=transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
                foreach(var index in mesh.triangles)
                {
                    Vector3 p=matrix.MultiplyPoint3x4(vertices[index]);
                    if(rear){if(p.z<-.8f){if(!rearFound){rearBounds=new Bounds(p,Vector3.zero);rearFound=true;}else rearBounds.Encapsulate(p);
                        int rs=p.x<0?0:1;if(!rearSideFound[rs]){rearSide[rs]=new Bounds(p,Vector3.zero);rearSideFound[rs]=true;}else rearSide[rs].Encapsulate(p);}continue;}
                    if(p.z<.8f)continue;
                    int side=p.x<0?0:1;
                    if(!found[side]){headBounds[side]=new Bounds(p,Vector3.zero);found[side]=true;}else headBounds[side].Encapsulate(p);
                }
            }
            for(int i=0;i<2;i++)if(found[i])
            {
                var go=new GameObject((i==0?"Left":"Right")+" original traffic headlamp projection");go.transform.SetParent(transform,false);go.transform.localPosition=headBounds[i].center+Vector3.forward*.025f;
                go.transform.localRotation=Quaternion.Euler(5,0,0);
                var light=go.AddComponent<Light>();roadLights[i]=light;light.type=LightType.Spot;
                light.color=TrafficBeamColour;
                if(trafficBeamCookie==null)trafficBeamCookie=NeonVehicleLightingSystem.MakeBeamCookie(false);
                light.cookie=trafficBeamCookie;light.intensity=definition.Id=="traffic_golf_2025"?340:300;light.range=36;light.spotAngle=54;light.innerSpotAngle=18;light.shadows=LightShadows.None;light.enabled=false;
                // Dazzle only when looking almost straight into the beam.
                var front=new Vector3(headBounds[i].center.x,headBounds[i].center.y,headBounds[i].max.z+.02f);
                headGlare[i]=NeonLampGlare.Register(transform,front,Vector3.forward,TrafficBeamColour,.34f);
                headGlare[i].ConeStart=.82f;headGlare[i].ConeFull=.97f;
            }
            PrepareShapeGlow();
            if(rearFound)
            {
                var go=new GameObject("Original traffic tail reflection");go.transform.SetParent(transform,false);var anchor=rearBounds.center;anchor.z=rearBounds.min.z-.06f;go.transform.localPosition=anchor;
                go.transform.localRotation=Quaternion.Euler(18,180,0);
                rearReflection=go.AddComponent<Light>();rearReflection.type=LightType.Spot;rearReflection.spotAngle=145;rearReflection.innerSpotAngle=40;rearReflection.color=new Color(1,.008f,.003f);rearReflection.range=2.3f;rearReflection.shadows=LightShadows.None;rearReflection.enabled=false;
            }
            lightCandidates.Add(this);lastLampBits=-1;
        }
        void PrepareModernRearGuides(Transform model)
        {
            if(definition.Id!="traffic_golf_2025")return;
            var sources=new List<Renderer>();
            foreach(var renderer in model.GetComponentsInChildren<Renderer>())
                if(renderer.enabled&&renderer.sharedMaterials.Length==1&&renderer.sharedMaterial!=null&&renderer.sharedMaterial.name.ToLowerInvariant().Contains("atlas_taillight"))sources.Add(renderer);
            if(sources.Count==0)return;
            // The stock red covers are glazing; the original atlas geometry
            // behind them contains the actual individual Golf LED guides.
            var glassTemplate=Resources.Load<Material>("E92GtsLampLens");
            foreach(var lamp in lamps)if(lamp.Binding.Kind==CityTrafficLampKind.Brake)
            {
                var glass=new Material(glassTemplate!=null?glassTemplate:lamp.Binding.OffMaterial){name="Golf 2025 original transparent red cover"};
                SetEmission(glass,Color.black);if(glass.HasProperty("_BaseColor"))glass.SetColor("_BaseColor",new Color(.30f,.006f,.003f,.12f));
                ownedLampMaterials.Add(glass);lamp.Renderer.sharedMaterial=glass;
            }
            lamps.RemoveAll(lamp=>lamp.Binding.Kind==CityTrafficLampKind.Brake);
            foreach(var renderer in sources)
            {
                var off=MappedLamp(null,"Golf 2025 original rear guides off",Color.black);off.SetColor("_BaseColor",new Color(.15f,.003f,.001f));ownedLampMaterials.Add(off);
                var on=MappedLamp(null,"Golf 2025 original rear guides brake",new Color(1,.01f,.003f)*2.4f);on.SetColor("_BaseColor",new Color(.15f,.003f,.001f));ownedLampMaterials.Add(on);
                renderer.sharedMaterial=off;lamps.Add(new Lamp{Renderer=renderer,Binding=new CityTrafficLampBinding{Kind=CityTrafficLampKind.Brake,OffMaterial=off,OnMaterial=on}});
            }
            foreach(var filter in model.GetComponentsInChildren<MeshFilter>())
                if(filter.name=="Object_158")AddOriginalLampSubset(filter,p=>Mathf.Abs(p.x)<.25f&&p.z<-.8f,CityTrafficLampKind.Brake,new Color(1,.008f,.002f)*2.4f,true);
        }
        void PrepareRearIndicators(Transform model)
        {
            if(definition.Id!="traffic_golf_2025")return;
            foreach(var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                // The six white reflector elements in each source lamp are
                // distinct from its red LED guides and tiny reversing chamber.
                if(filter.name!="Object_107"&&filter.name!="Object_168")continue;
                AddOriginalLampSubset(filter,p=>p.z<-.8f&&p.x<0,CityTrafficLampKind.IndicatorLeft,new Color(1,.28f,.003f)*2.4f);
                AddOriginalLampSubset(filter,p=>p.z<-.8f&&p.x>0,CityTrafficLampKind.IndicatorRight,new Color(1,.28f,.003f)*2.4f);
            }
        }
        void AddOriginalLampSubset(MeshFilter filter,Func<Vector3,bool> include,CityTrafficLampKind kind,Color emission,bool brakeOnly=false)
        {
            var source=filter.sharedMesh;var renderer=filter.GetComponent<Renderer>();if(source==null||renderer==null||!source.isReadable)return;
            var vertices=source.vertices;var matrix=transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;var selected=new List<int>();var indices=source.triangles;
            for(int i=0;i+2<indices.Length;i+=3)
                if(include(matrix.MultiplyPoint3x4((vertices[indices[i]]+vertices[indices[i+1]]+vertices[indices[i+2]])/3)))for(int j=0;j<3;j++)selected.Add(indices[i+j]);
            if(selected.Count==0)return;
            var mesh=Instantiate(source);mesh.name=definition.Id+" original "+kind+" "+filter.name;mesh.triangles=selected.ToArray();
            var projected=mesh.vertices;var inverse=matrix.inverse;foreach(int index in new HashSet<int>(selected))projected[index]=inverse.MultiplyPoint3x4(VisibleLampPoint(matrix.MultiplyPoint3x4(vertices[index])));mesh.vertices=projected;
            mesh.RecalculateBounds();ownedLampMeshes.Add(mesh);
            float faceZ=matrix.MultiplyPoint3x4((vertices[selected[0]]+vertices[selected[1]]+vertices[selected[2]])/3).z;
            var node=new GameObject(mesh.name);node.transform.SetParent(filter.transform,false);node.transform.position+=transform.forward*(faceZ>0?.002f:-.002f);node.AddComponent<MeshFilter>().sharedMesh=mesh;
            var target=node.AddComponent<MeshRenderer>();target.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            var off=new Material(renderer.sharedMaterial){name=mesh.name+" off"};SetEmission(off,Color.black);ownedLampMaterials.Add(off);
            var on=LampOverlay(renderer.sharedMaterial,mesh.name+" on",emission);ownedLampMaterials.Add(on);target.sharedMaterial=off;target.enabled=false;
            lamps.Add(new Lamp{Renderer=target,BrakeOnly=brakeOnly,Overlay=true,Binding=new CityTrafficLampBinding{Kind=kind,OffMaterial=off,OnMaterial=on}});
        }
        struct LensVertex
        {
            public Vector3 position,normal;public Vector2 uv;
            public static LensVertex Lerp(LensVertex a,LensVertex b,float t)=>new LensVertex{position=Vector3.Lerp(a.position,b.position,t),normal=Vector3.Lerp(a.normal,b.normal,t).normalized,uv=Vector2.Lerp(a.uv,b.uv,t)};
        }
        static void ClipLens(List<LensVertex> polygon,Func<LensVertex,float> plane)
        {
            if(polygon.Count==0)return;var result=new List<LensVertex>(polygon.Count+1);var previous=polygon[polygon.Count-1];float before=plane(previous);
            foreach(var current in polygon){float distance=plane(current);if((distance>=0)!=(before>=0))result.Add(LensVertex.Lerp(previous,current,before/(before-distance)));if(distance>=0)result.Add(current);previous=current;before=distance;}
            polygon.Clear();polygon.AddRange(result);
        }
        void PrepareGolfTwoRearChambers(Transform model)
        {
            if(definition.Id!="traffic_golf_ii")return;
            foreach(var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                if(filter.name!="brake_mesh")continue;
                var source=filter.sharedMesh;var renderer=filter.GetComponent<Renderer>();if(source==null||renderer==null||!source.isReadable)continue;
                var vertices=source.vertices;var normals=source.normals;var uv=source.uv;var indices=source.triangles;var matrix=transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                var original=renderer.sharedMaterial;var parts=new List<LensVertex>[6];for(int i=0;i<parts.Length;i++)parts[i]=new List<LensVertex>();
                for(int side=-1;side<=1;side+=2)
                {
                    bool found=false;Bounds bounds=default;
                    foreach(int index in indices){Vector3 point=matrix.MultiplyPoint3x4(vertices[index]);if(point.x*side<=0||point.z>-.8f)continue;if(!found){bounds=new Bounds(point,Vector3.zero);found=true;}else bounds.Encapsulate(point);}
                    if(!found)continue;
                    // Original Golf II assemblies: lower red chambers, upper
                    // outer amber section and upper inner clear window.
                    float splitY=bounds.min.y+bounds.size.y*.48f;
                    float splitX=Mathf.Min(Mathf.Abs(bounds.min.x),Mathf.Abs(bounds.max.x))+bounds.size.x*.32f;
                    for(int k=0;k+2<indices.Length;k+=3)
                    {
                        var tri=new List<LensVertex>(3);
                        for(int j=0;j<3;j++){int index=indices[k+j];tri.Add(new LensVertex{position=matrix.MultiplyPoint3x4(vertices[index]),normal=normals.Length==vertices.Length?matrix.MultiplyVector(normals[index]).normalized:Vector3.back,uv=uv.Length==vertices.Length?uv[index]:Vector2.zero});}
                        if(tri[0].position.x*side<=0||tri[0].position.z>-.8f)continue;
                        for(int chamber=0;chamber<3;chamber++)
                        {
                            var polygon=new List<LensVertex>(tri);
                            ClipLens(polygon,p=>chamber==0?splitY-p.position.y:p.position.y-splitY);
                            if(chamber>0)ClipLens(polygon,p=>chamber==1?splitX-Mathf.Abs(p.position.x):Mathf.Abs(p.position.x)-splitX);
                            var target=parts[(side<0?0:3)+chamber];
                            for(int j=1;j+1<polygon.Count;j++){target.Add(polygon[0]);target.Add(polygon[j]);target.Add(polygon[j+1]);}
                        }
                    }
                }
                foreach(var part in parts)if(part.Count==0)return;
                lamps.RemoveAll(lamp=>lamp.Renderer==renderer);renderer.enabled=false;
                for(int part=0;part<parts.Length;part++)
                {
                    int chamber=part%3;var kind=chamber==0?CityTrafficLampKind.Brake:chamber==1?CityTrafficLampKind.Reverse:part<3?CityTrafficLampKind.IndicatorLeft:CityTrafficLampKind.IndicatorRight;
                    var positions=new List<Vector3>();var normalList=new List<Vector3>();var tex=new List<Vector2>();var triangles=new List<int>();
                    foreach(var vertex in parts[part]){triangles.Add(positions.Count);positions.Add(vertex.position);normalList.Add(vertex.normal);tex.Add(vertex.uv);}
                    var mesh=new Mesh{name="Golf II original rear "+part+" "+kind};mesh.SetVertices(positions);mesh.SetNormals(normalList);mesh.SetUVs(0,tex);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();ownedLampMeshes.Add(mesh);
                    var node=new GameObject(mesh.name);node.transform.SetParent(transform,false);node.AddComponent<MeshFilter>().sharedMesh=mesh;var target=node.AddComponent<MeshRenderer>();target.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                    var off=new Material(original){name=mesh.name+" off"};SetEmission(off,Color.black);ownedLampMaterials.Add(off);
                    var on=new Material(off){name=mesh.name+" on"};if(on.HasProperty("emissiveTexture"))on.SetTexture("emissiveTexture",null);
                    SetEmission(on,chamber==0?new Color(1,.008f,.003f)*2.5f:chamber==1?new Color(1,.98f,.95f)*1.4f:new Color(1,.28f,.003f)*2.4f);ownedLampMaterials.Add(on);target.sharedMaterial=off;
                    lamps.Add(new Lamp{Renderer=target,Binding=new CityTrafficLampBinding{Kind=kind,OffMaterial=off,OnMaterial=on}});
                }
                return;
            }
        }
        void PrepareMissingReverse(Transform model)
        {
            foreach(var lamp in lamps)if(lamp.Binding.Kind==CityTrafficLampKind.Reverse)return;
            if(definition.Id=="traffic_golf_2025")
            {
                foreach(var filter in model.GetComponentsInChildren<MeshFilter>())
                    if(filter.name=="Object_166")AddOriginalLampSubset(filter,p=>p.z<-.8f,CityTrafficLampKind.Reverse,new Color(1,.98f,.95f)*1.6f);
                return;
            }
            foreach(var f in model.GetComponentsInChildren<MeshFilter>())
            {
                bool golf=definition.Id=="traffic_golf_ii"&&f.name=="brake_mesh";
                bool midsize=definition.Id=="traffic_midsize"&&f.name=="CarBody_LightW_0";
                bool modern=definition.Id=="traffic_golf_2025"&&f.name=="Golf2025_lens_2";
                if(!golf&&!midsize&&!modern)continue;
                var source=f.sharedMesh;var renderer=f.GetComponent<Renderer>();if(source==null||renderer==null||!source.isReadable)continue;
                var vertices=source.vertices;var normals=source.normals;var uv=source.uv;var indices=source.triangles;
                var matrix=transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
                var points=new List<Vector3>();var normalList=new List<Vector3>();var tex=new List<Vector2>();var triangles=new List<int>();
                for(int k=0;k+2<indices.Length;k+=3)
                {
                    var polygon=new List<LensVertex>(8);
                    for(int j=0;j<3;j++){int index=indices[k+j];polygon.Add(new LensVertex{position=matrix.MultiplyPoint3x4(vertices[index]),normal=normals.Length==vertices.Length?matrix.MultiplyVector(normals[index]).normalized:Vector3.back,uv=uv.Length==vertices.Length?uv[index]:Vector2.zero});}
                    if((polygon[0].position.z+polygon[1].position.z+polygon[2].position.z)/3>-.8f)continue;
                    // The Golf II's exported atlas has a separate clear window
                    // at u=.632-.700, v=.470-.532. Retain its actual UV detail.
                    if(golf){ClipLens(polygon,p=>p.uv.x-.632f);ClipLens(polygon,p=>.700f-p.uv.x);ClipLens(polygon,p=>p.uv.y-.470f);ClipLens(polygon,p=>.532f-p.uv.y);}
                    if(modern)ClipLens(polygon,p=>.62f-Mathf.Abs(p.position.x));
                    for(int j=1;j+1<polygon.Count;j++)foreach(var p in new[]{polygon[0],polygon[j],polygon[j+1]}){triangles.Add(points.Count);points.Add(p.position+Vector3.back*.003f);normalList.Add(p.normal);tex.Add(p.uv);}
                }
                if(points.Count==0)continue;
                var mesh=new Mesh{name=definition.Id+" original clear reversing chamber"};mesh.SetVertices(points);mesh.SetNormals(normalList);mesh.SetUVs(0,tex);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();ownedLampMeshes.Add(mesh);
                var node=new GameObject(mesh.name);node.transform.SetParent(transform,false);node.AddComponent<MeshFilter>().sharedMesh=mesh;var target=node.AddComponent<MeshRenderer>();target.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                var off=new Material(renderer.sharedMaterial){name=mesh.name+" off"};SetEmission(off,Color.black);ownedLampMaterials.Add(off);
                var on=new Material(off){name=mesh.name+" on"};SetEmission(on,new Color(1,.98f,.95f)*1.3f);ownedLampMaterials.Add(on);target.sharedMaterial=off;
                lamps.Add(new Lamp{Renderer=target,Binding=new CityTrafficLampBinding{Kind=CityTrafficLampKind.Reverse,OffMaterial=off,OnMaterial=on}});
                return;
            }
        }
        static void SetEmission(Material material,Color colour)
        {
            material.EnableKeyword("_EMISSION");material.EnableKeyword("_EMISSIVE");
            if(material.HasProperty("_EmissionColor"))material.SetColor("_EmissionColor",colour);
            if(material.HasProperty("emissiveFactor"))material.SetColor("emissiveFactor",colour);
        }
        static void OpaqueLens(Material material)
        {
            foreach(string property in new[]{"baseColorFactor","_BaseColor"})
                if(material.HasProperty(property)){var colour=material.GetColor(property);colour.a=1;material.SetColor(property,colour);}
        }
        void SplitWhiteReverse(Lamp lamp)
        {
            var filter=lamp.Renderer.GetComponent<MeshFilter>();var source=filter!=null?filter.sharedMesh:null;
            if(source==null||!source.isReadable||source.subMeshCount!=1)return;
            var vertices=source.vertices;var front=new List<int>();var rear=new List<int>();
            var matrix=transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
            var indices=source.GetTriangles(0);
            for(int k=0;k+2<indices.Length;k+=3)
            {
                Vector3 p=matrix.MultiplyPoint3x4((vertices[indices[k]]+vertices[indices[k+1]]+vertices[indices[k+2]])/3f);
                var list=p.z<-.8f?rear:front;list.Add(indices[k]);list.Add(indices[k+1]);list.Add(indices[k+2]);
            }
            if(front.Count==0||rear.Count==0)return;
            var frontMesh=Instantiate(source);frontMesh.SetTriangles(front,0);frontMesh.RecalculateBounds();filter.sharedMesh=frontMesh;ownedLampMeshes.Add(frontMesh);
            var rearMesh=Instantiate(source);rearMesh.SetTriangles(rear,0);rearMesh.RecalculateBounds();ownedLampMeshes.Add(rearMesh);
            var node=new GameObject("Original white reverse lenses");node.transform.SetParent(filter.transform,false);node.AddComponent<MeshFilter>().sharedMesh=rearMesh;
            var renderer=node.AddComponent<MeshRenderer>();renderer.sharedMaterial=lamp.Binding.OffMaterial;renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            var on=new Material(lamp.Binding.OnMaterial){name=definition.Id+" original reverse lenses lit"};SetEmission(on,new Color(1,.98f,.95f)*1.3f);ownedLampMaterials.Add(on);
            lamps.Add(new Lamp{Renderer=renderer,Binding=new CityTrafficLampBinding{Kind=CityTrafficLampKind.Reverse,OffMaterial=lamp.Binding.OffMaterial,OnMaterial=on}});
        }
        // Period-correct beam colour: LED (Golf 2025) cool white, xenon (E46)
        // neutral, later halogen (Polo) slightly warm, older halogen warm.
        Color TrafficBeamColour=>definition.Id switch
        {
            "traffic_golf_2025"=>new Color(.86f,.94f,1f),
            "traffic_bmw_e46"=>new Color(.94f,.975f,1f),
            "traffic_vw_polo" or "traffic_toyota_yaris"=>new Color(1f,.87f,.72f),
            "traffic_fox"=>new Color(1f,.81f,.60f),
            _=>new Color(1f,.93f,.82f)
        };
        // Glow points spread over this model's own lit headlamp and rear lamp
        // faces, per side, so each signature glows in its real shape.
        void PrepareShapeGlow()
        {
            var centres=new List<Vector3>[8];var areas=new List<float>[8];var faces=new List<Vector3>[8];
            for(int i=0;i<8;i++){centres[i]=new List<Vector3>();areas[i]=new List<float>();faces[i]=new List<Vector3>();}
            foreach(var lamp in lamps)
            {
                bool head=lamp.Binding.Kind==CityTrafficLampKind.Headlight;
                bool rear=(lamp.Binding.Kind==CityTrafficLampKind.Brake&&!lamp.BrakeOnly)||lamp.Binding.Kind==CityTrafficLampKind.Tail;
                if(!head&&!rear)continue;
                var f=lamp.Renderer.GetComponent<MeshFilter>();var mesh=f!=null?f.sharedMesh:null;
                if(mesh==null||!mesh.isReadable)continue;
                // The lamp binding switches the first material slot: that
                // submesh is the lens. Housing and chrome slots stay out.
                var vertices=mesh.vertices;var indices=mesh.subMeshCount>1?mesh.GetTriangles(0):mesh.triangles;var matrix=transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
                for(int k=0;k+2<indices.Length;k+=3)
                {
                    Vector3 a=matrix.MultiplyPoint3x4(vertices[indices[k]]),b=matrix.MultiplyPoint3x4(vertices[indices[k+1]]),c=matrix.MultiplyPoint3x4(vertices[indices[k+2]]);
                    Vector3 n=Vector3.Cross(b-a,c-a);float area=n.magnitude*.5f;
                    if(area<1e-8f)continue;
                    Vector3 centre=(a+b+c)/3f;
                    if(head?centre.z<.8f:centre.z>-.8f)continue;
                    // Wrap-around lamps (Fox) face mostly sideways: keep them as
                    // a fallback when a side has no lens face along the axis.
                    bool axial=Mathf.Abs(n.z)/(2f*area)>=.3f;
                    int slot=(head?0:2)+(centre.x<0?0:1)+(axial?0:4);NeonLampGlare.AddTriangleSamples(centres[slot],areas[slot],a,b,c,area);
                    faces[slot].Add(a);faces[slot].Add(b);faces[slot].Add(c);
                }
            }
            for(int slot=0;slot<4;slot++)if(centres[slot].Count==0){centres[slot]=centres[slot+4];areas[slot]=areas[slot+4];faces[slot]=faces[slot+4];}
            // Only the 2025 Golf has LED guides. Bulb lamps glow as a few broad
            // soft patches (reflector bowl, bulb chamber), not a chain of dots.
            bool led=definition.Id=="traffic_golf_2025";
            // LED guides: dense soft blobs along the guide. Bulb lamps: fewer,
            // larger blobs evenly over the whole lens (reflector glow).
            float spacing=led?.02f:.11f,size=led?0f:.2f;int count=led?90:3;
            for(int i=0;i<2;i++)
            {
                frontShape[i]=NeonLampGlare.RegisterShape(transform,centres[i],areas[i],Vector3.forward,TrafficBeamColour,spacing,count,-.15f,.45f,size);
                rearShape[i]=NeonLampGlare.RegisterShape(transform,centres[2+i],areas[2+i],Vector3.back,new Color(1f,.035f,.02f),spacing,count,-.35f,.35f,size*.85f);
                // The lens itself glows in HDR so the camera bloom forms the
                // real lamp shape; the soft points remain only for far cars.
                frontShape[i].SetEmitter(transform,faces[i],Vector3.forward);
                rearShape[i].SetEmitter(transform,faces[2+i],Vector3.back);
                if(!led){frontShape[i].EmitterScale=.3f;rearShape[i].EmitterScale=.45f;}
            }
            PrepareSignalGlow();
        }
        // Each indicator and reversing lens glows with real bloom while lit.
        void PrepareSignalGlow()
        {
            foreach(var lamp in lamps)
            {
                var kind=lamp.Binding.Kind;
                if(kind!=CityTrafficLampKind.IndicatorLeft&&kind!=CityTrafficLampKind.IndicatorRight&&kind!=CityTrafficLampKind.Reverse)continue;
                var f=lamp.Renderer.GetComponent<MeshFilter>();var mesh=f!=null?f.sharedMesh:null;
                if(mesh==null||!mesh.isReadable)continue;
                var vertices=mesh.vertices;var indices=mesh.subMeshCount>1?mesh.GetTriangles(0):mesh.triangles;var matrix=transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
                var centres=new[]{new List<Vector3>(),new List<Vector3>()};var areas=new[]{new List<float>(),new List<float>()};var faces=new[]{new List<Vector3>(),new List<Vector3>()};
                for(int k=0;k+2<indices.Length;k+=3)
                {
                    Vector3 a=matrix.MultiplyPoint3x4(vertices[indices[k]]),b=matrix.MultiplyPoint3x4(vertices[indices[k+1]]),c=matrix.MultiplyPoint3x4(vertices[indices[k+2]]);
                    float area=Vector3.Cross(b-a,c-a).magnitude*.5f;if(area<1e-8f)continue;
                    int end=(a+b+c).z>0f?0:1;
                    NeonLampGlare.AddTriangleSamples(centres[end],areas[end],a,b,c,area);faces[end].Add(a);faces[end].Add(b);faces[end].Add(c);
                }
                bool reverse=kind==CityTrafficLampKind.Reverse;
                Color colour=reverse?new Color(1f,.97f,.92f):new Color(1f,.38f,.02f);
                for(int end=0;end<2;end++)
                {
                    if(faces[end].Count<3)continue;
                    var axis=end==0?Vector3.forward:Vector3.back;
                    var group=NeonLampGlare.RegisterShape(transform,centres[end],areas[end],axis,colour,.04f,20,-.35f,.35f);
                    group.SetEmitter(transform,faces[end],axis);group.EmitterScale=reverse?.3f:.25f;
                    if(reverse)reverseShape.Add(group);else indicatorShape[kind==CityTrafficLampKind.IndicatorLeft?0:1].Add(group);
                }
            }
        }
        void ApplyLighting(bool braking,int indicator,bool reversing)
        {
            commandBrake=braking;commandIndicator=indicator;commandReverse=reversing;UpdateTrafficOptics();
        }
        static void SelectProjectionBudget()
        {
            if(Time.time<nextBudget)return;nextBudget=Time.time+.35f;
            var camera=Camera.main;if(camera==null)return;lightingCamera=camera.transform.position;
            if(lightingEnvironment==null)lightingEnvironment=FindFirstObjectByType<NeonCityLighting>();
            lightCandidates.RemoveAll(item=>item==null);
            lightCandidates.Sort((a,b)=>(a.transform.position-lightingCamera).sqrMagnitude.CompareTo((b.transform.position-lightingCamera).sqrMagnitude));
            int active=0;
            foreach(var item in lightCandidates)
            {
                bool near=item.isActiveAndEnabled&&(item.transform.position-lightingCamera).sqrMagnitude<55f*55f;
                item.underRoof=near&&Physics.Raycast(item.transform.position+Vector3.up*1.5f,Vector3.up,8,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                item.projectionAllowed=near&&active<4;if(item.projectionAllowed)active++;
            }
        }
        void UpdateTrafficOptics()
        {
            if(definition==null)return;SelectProjectionBudget();
            bool night=lightingEnvironment!=null&&(lightingEnvironment.IsNight||(lightingEnvironment.IsTransitioning&&lightingEnvironment.TargetIsNight))||underRoof||NeonWeatherSettings.RainAmount>.15f;
            bool blink=NeonVehicleLightProfile.BlinkOn;
            bool left=(commandIndicator<0||commandIndicator==2)&&blink,right=commandIndicator>0&&blink;
            int bits=(night?1:0)|(commandBrake?2:0)|(commandReverse?4:0)|(left?8:0)|(right?16:0);
            for(int i=0;i<2;i++)if(roadLights[i]!=null)roadLights[i].enabled=night&&projectionAllowed;
            if(rearReflection!=null){rearReflection.enabled=projectionAllowed&&(transform.position-lightingCamera).sqrMagnitude<25*25&&(night||commandBrake);rearReflection.intensity=commandBrake?.8f:.12f;}
            for(int i=0;i<2;i++)
            {
                if(headGlare[i]!=null)headGlare[i].Power=night?.8f:0f;
                frontShape[i]?.Set(night?.6f:0f);
                foreach(var g in indicatorShape[i])g.Set((i==0?left:right)?1f:0f);
                rearShape[i]?.Set(commandBrake?1f:night?.35f:0f);
                if(i==0)foreach(var g in reverseShape)g.Set(commandReverse?1f:0f);
            }
            if(bits==lastLampBits)return;lastLampBits=bits;
            foreach(var lamp in lamps)
            {
                bool on;
                switch(lamp.Binding.Kind)
                {
                    case CityTrafficLampKind.Headlight:on=night||definition.Id=="traffic_golf_2025";break;
                    case CityTrafficLampKind.Tail:on=night;break;
                    case CityTrafficLampKind.Brake:on=commandBrake;break;
                    case CityTrafficLampKind.Reverse:on=commandReverse;break;
                    case CityTrafficLampKind.IndicatorLeft:on=left;break;
                    case CityTrafficLampKind.IndicatorRight:on=right;break;
                    default:on=false;break;
                }
                lamp.On=on;
                if(lamp.Overlay)lamp.Renderer.enabled=on||(night&&dimTail.ContainsKey(lamp));
                lamp.Renderer.sharedMaterial=on?lamp.Binding.OnMaterial:night&&dimTail.TryGetValue(lamp,out var tail)?tail:lamp.Binding.OffMaterial;
                if(civilian)SetCivilianLampEmission(lamp,night);
            }
        }

        void SetCivilianLampEmission(Lamp lamp,bool night)
        {
            Color colour;
            switch(lamp.Binding.Kind)
            {
                case CityTrafficLampKind.Headlight:
                    colour=TrafficBeamColour*(night?3.35f:lamp.On?1.25f:0);
                    break;
                case CityTrafficLampKind.Brake:
                    colour=new Color(1f,.025f,.009f)*(commandBrake?4.65f:night&&dimTail.ContainsKey(lamp)?1.08f:0);
                    break;
                case CityTrafficLampKind.Tail:
                    colour=new Color(1f,.025f,.009f)*(night?1.08f:0);
                    break;
                default:return;
            }
            lamp.Renderer.GetPropertyBlock(civilianLampBlock);
            civilianLampBlock.SetColor(emissionColour,colour);
            civilianLampBlock.SetColor(gltfEmission,colour);
            lamp.Renderer.SetPropertyBlock(civilianLampBlock);
        }
        void OnDestroy()
        {
            lightCandidates.Remove(this);
            for(int i=0;i<2;i++){NeonLampGlare.Unregister(headGlare[i]);NeonLampGlare.Unregister(frontShape[i]);NeonLampGlare.Unregister(rearShape[i]);foreach(var g in indicatorShape[i])NeonLampGlare.Unregister(g);}
            foreach(var g in reverseShape)NeonLampGlare.Unregister(g);
            foreach(var material in ownedLampMaterials)if(material!=null)Destroy(material);
            foreach(var mesh in ownedLampMeshes)if(mesh!=null)Destroy(mesh);
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonDistrict.LivingCity
{
    public sealed partial class CityVehiclePresentation
    {
        static Texture LampTexture(Material source)
        {
            if(source==null)return null;
            foreach(string key in new[]{"baseColorTexture","_BaseMap","_MainTex"})if(source.HasProperty(key)&&source.GetTexture(key)!=null)return source.GetTexture(key);
            return null;
        }
        static Material MappedLamp(Material original,string name,Color emission,Texture mask=null)
        {
            var material=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=name};
            Color tint=Color.white;
            if(original!=null)foreach(string key in new[]{"baseColorFactor","_BaseColor"})if(original.HasProperty(key)){tint=original.GetColor(key);break;}
            tint.a=1;material.SetColor("_BaseColor",tint);material.SetFloat("_Smoothness",.65f);material.SetFloat("_Metallic",.05f);material.SetFloat("_Cull",0);
            var texture=LampTexture(original);if(texture!=null)material.SetTexture("_BaseMap",texture);
            Texture glow=mask;
            if(glow==null&&original!=null&&original.HasProperty("_EmissionMap"))glow=original.GetTexture("_EmissionMap");
            if(glow==null)glow=texture;if(glow!=null)material.SetTexture("_EmissionMap",glow);
            if(original!=null&&original.HasProperty("normalTexture")&&original.GetTexture("normalTexture")!=null)
            {material.SetTexture("_BumpMap",original.GetTexture("normalTexture"));material.EnableKeyword("_NORMALMAP");}
            SetEmission(material,emission);return material;
        }
        void MakeLampGlazing(Transform model,string node,Color colour)
        {
            var template=Resources.Load<Material>("E92GtsLampLens");if(template==null)return;
            foreach(var renderer in model.GetComponentsInChildren<Renderer>())if(renderer.name==node)
            {var glass=new Material(template){name=definition.Id+" original clear lamp cover "+node};glass.SetColor("_BaseColor",colour);SetEmission(glass,Color.black);ownedLampMaterials.Add(glass);renderer.sharedMaterial=glass;}
        }
        void PrepareOriginalTrafficChambers(Transform model)
        {
            CaptureLampCovers(model);
            foreach(var lamp in lamps)
            {
                var on=new Material(lamp.Binding.OnMaterial){name=definition.Id+" two-sided original lamp "+lamp.Binding.Kind};
                if(on.HasProperty("_Cull"))on.SetFloat("_Cull",0);ownedLampMaterials.Add(on);
                var binding=lamp.Binding;lamp.Binding=new CityTrafficLampBinding{RendererPath=binding.RendererPath,Kind=binding.Kind,OffMaterial=binding.OffMaterial,OnMaterial=on};
                if(lamp.Binding.Kind==CityTrafficLampKind.Headlight||lamp.Binding.Kind==CityTrafficLampKind.IndicatorLeft||lamp.Binding.Kind==CityTrafficLampKind.IndicatorRight)ProjectBoundLamp(lamp.Renderer);
            }
            if(definition.Id=="traffic_fox")
            {
                MakeLampGlazing(model,"Object_47",new Color(.55f,.55f,.55f,.09f));
                foreach(var filter in model.GetComponentsInChildren<MeshFilter>())
                {
                    if(filter.name=="Object_37")
                    {AddOriginalLampSubset(filter,p=>p.z>.8f&&p.x<0,CityTrafficLampKind.IndicatorLeft,new Color(1,.28f,.003f)*2);AddOriginalLampSubset(filter,p=>p.z>.8f&&p.x>0,CityTrafficLampKind.IndicatorRight,new Color(1,.28f,.003f)*2);}
                    if(filter.name=="Object_41")AddOriginalLampSubset(filter,p=>p.z<-.8f,CityTrafficLampKind.Reverse,new Color(1,.98f,.95f)*1.6f);
                    if(filter.name=="IndicatorLeft"||filter.name=="IndicatorRight")
                    {
                        var old=lamps.Find(l=>l.Renderer==filter.GetComponent<Renderer>());if(old==null)continue;
                        var kind=old.Binding.Kind;old.Renderer.sharedMaterial=old.Binding.OffMaterial;lamps.Remove(old);
                        AddOriginalLampSubset(filter,p=>p.z<-.8f,kind,new Color(.8f,.14f,.003f)*1.2f);
                    }
                }
            }
            if(definition.Id=="traffic_golf_2025")foreach(string name in new[]{"Object_91","Object_152","Golf2025_lens_2"})MakeLampGlazing(model,name,new Color(.55f,.55f,.55f,.08f));
            if(definition.Id=="traffic_bmw_e46")PrepareE46Chambers();
            if(definition.Id=="traffic_vw_polo")PreparePoloChambers(model);
            if(definition.Id=="traffic_toyota_yaris")PrepareYarisChambers(model);
        }
        bool SourceBounds(MeshFilter filter,out Bounds bounds)
        {
            bounds=default;var mesh=filter.sharedMesh;if(mesh==null||!mesh.isReadable)return false;
            var matrix=transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;var vertices=mesh.vertices;bool found=false;
            foreach(int index in mesh.triangles){var p=matrix.MultiplyPoint3x4(vertices[index]);if(!found){bounds=new Bounds(p,Vector3.zero);found=true;}else bounds.Encapsulate(p);}return found;
        }
        void PrepareE46Chambers()
        {
            var heads=new List<Lamp>();foreach(var lamp in lamps)if(lamp.Binding.Kind==CityTrafficLampKind.Headlight)heads.Add(lamp);
            foreach(var lamp in heads)
            {
                var filter=lamp.Renderer.GetComponent<MeshFilter>();if(filter==null||!SourceBounds(filter,out var bounds))continue;
                lamp.Renderer.sharedMaterial=lamp.Binding.OffMaterial;lamps.Remove(lamp);
                float inner=Mathf.Min(Mathf.Abs(bounds.min.x),Mathf.Abs(bounds.max.x));
                float radius=Mathf.Min(bounds.size.x*.20f,bounds.size.y*.39f);
                foreach(float position in new[]{.28f,.72f})AddE46Reflector(filter,inner+bounds.size.x*position,bounds.center.y,radius,bounds.size.y*.35f);
            }
            var originals=new List<Lamp>();foreach(var lamp in lamps)if(lamp.Binding.Kind==CityTrafficLampKind.Brake)originals.Add(lamp);
            foreach(var lamp in originals)
            {
                var filter=lamp.Renderer.GetComponent<MeshFilter>();if(filter==null||!SourceBounds(filter,out var bounds))continue;
                float divider=bounds.min.y+bounds.size.y*.48f;
                float inner=Mathf.Min(Mathf.Abs(bounds.min.x),Mathf.Abs(bounds.max.x)),outer=Mathf.Max(Mathf.Abs(bounds.min.x),Mathf.Abs(bounds.max.x));
                float chamber=inner+(outer-inner)*.35f;bool left=bounds.center.x<0;
                AddTrafficChamber(filter,CityTrafficLampKind.Brake,new Color(1,.008f,.003f)*2.5f,null,p=>divider-p.position.y);
                AddTrafficChamber(filter,CityTrafficLampKind.Reverse,new Color(1,.98f,.95f)*1.6f,null,p=>p.position.y-divider,p=>chamber-Mathf.Abs(p.position.x));
                AddTrafficChamber(filter,left?CityTrafficLampKind.IndicatorLeft:CityTrafficLampKind.IndicatorRight,new Color(1,.28f,.003f)*2.4f,null,p=>p.position.y-divider,p=>Mathf.Abs(p.position.x)-chamber);
                lamp.Renderer.sharedMaterial=lamp.Binding.OffMaterial;lamp.Renderer.enabled=true;lamps.Remove(lamp);
            }
        }
        static Texture2D e46ReflectorMask;
        void AddE46Reflector(MeshFilter source,float x,float y,float rx,float ry)
        {
            if(e46ReflectorMask==null)
            {
                const int size=128;var pixels=new Color[size*size];
                for(int py=0;py<size;py++)for(int px=0;px<size;px++)
                {
                    float u=(px+.5f)/size*2-1,v=(py+.5f)/size*2-1,r=Mathf.Sqrt(u*u+v*v),angle=Mathf.Atan2(v,u);
                    float ribs=.5f+.5f*Mathf.Cos(angle*24+r*18);
                    float value=(.16f+.67f*Mathf.Exp(-r*r*5)+.25f*ribs)*(1-Mathf.SmoothStep(.82f,1,r));pixels[py*size+px]=new Color(value,value,value,1);
                }
                e46ReflectorMask=new Texture2D(size,size,TextureFormat.RGBA32,false,true){name="E46 halogen reflector flutes",wrapMode=TextureWrapMode.Clamp};e46ReflectorMask.SetPixels(pixels);e46ReflectorMask.Apply(false,true);
            }
            var planes=new Func<LensVertex,float>[32];for(int i=0;i<planes.Length;i++){float angle=i*Mathf.PI*2/planes.Length,nx=Mathf.Cos(angle),ny=Mathf.Sin(angle);planes[i]=p=>1-(Mathf.Abs(p.position.x)-x)/rx*nx-(p.position.y-y)/ry*ny;}
            int count=lamps.Count;AddTrafficChamber(source,CityTrafficLampKind.Headlight,new Color(1,.94f,.83f)*1.2f,e46ReflectorMask,planes);
            if(lamps.Count==count)return;var mesh=lamps[lamps.Count-1].Renderer.GetComponent<MeshFilter>().sharedMesh;var vertices=mesh.vertices;var uv=new Vector2[vertices.Length];
            for(int i=0;i<uv.Length;i++)uv[i]=new Vector2((Mathf.Abs(vertices[i].x)-x)/(rx*2)+.5f,(vertices[i].y-y)/(ry*2)+.5f);mesh.uv=uv;
        }
        void AddTrafficChamber(MeshFilter filter,CityTrafficLampKind kind,Color emission,Texture mask,params Func<LensVertex,float>[] planes)
        {
            var source=filter.sharedMesh;var renderer=filter.GetComponent<Renderer>();if(source==null||renderer==null||!source.isReadable)return;
            var vertices=source.vertices;var normals=source.normals;var uv=source.uv;var indices=source.triangles;var matrix=transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
            var positions=new List<Vector3>();var normalList=new List<Vector3>();var tex=new List<Vector2>();var triangles=new List<int>();
            bool buffered=BufferedChambers;
            var reusable=buffered?new List<LensVertex>(16):null;var scratch=buffered?new List<LensVertex>(16):null;
            void Append(LensVertex vertex)
            {
                float depth=kind==CityTrafficLampKind.IndicatorLeft||kind==CityTrafficLampKind.IndicatorRight?.008f:kind==CityTrafficLampKind.Reverse?.006f:.004f;
                triangles.Add(positions.Count);positions.Add(vertex.position+Vector3.forward*(vertex.position.z>0?depth:-depth));normalList.Add(vertex.normal);tex.Add(vertex.uv);
            }
            for(int i=0;i+2<indices.Length;i+=3)
            {
                var polygon=buffered?reusable:new List<LensVertex>(8);polygon.Clear();
                for(int j=0;j<3;j++){int index=indices[i+j];polygon.Add(new LensVertex{position=matrix.MultiplyPoint3x4(vertices[index]),normal=normals.Length==vertices.Length?matrix.MultiplyVector(normals[index]).normalized:Vector3.back,uv=uv.Length==vertices.Length?uv[index]:Vector2.zero});}
                var reference=buffered&&chamberVerify?new List<LensVertex>(polygon):null;
                foreach(var plane in planes){if(buffered)ClipLensBuffered(polygon,scratch,plane);else ClipLens(polygon,plane);}
                if(reference!=null){foreach(var plane in planes)ClipLens(reference,plane);if(!VerifyChamberPolygon(polygon,reference))polygon=reference;}
                for(int j=1;j+1<polygon.Count;j++)
                {
                    if(buffered){Append(polygon[0]);Append(polygon[j]);Append(polygon[j+1]);}
                    else foreach(var vertex in new[]{polygon[0],polygon[j],polygon[j+1]})Append(vertex);
                }
            }
            if(positions.Count==0)return;
            var mesh=new Mesh{name=definition.Id+" original chamber "+kind};mesh.SetVertices(positions);mesh.SetNormals(normalList);mesh.SetUVs(0,tex);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();mesh.RecalculateTangents();ownedLampMeshes.Add(mesh);
            var node=new GameObject(mesh.name);node.transform.SetParent(transform,false);node.AddComponent<MeshFilter>().sharedMesh=mesh;var target=node.AddComponent<MeshRenderer>();target.shadowCastingMode=ShadowCastingMode.Off;
            var off=MappedLamp(renderer.sharedMaterial,mesh.name+" off",Color.black,mask);var on=LampOverlay(renderer.sharedMaterial,mesh.name+" on",emission,mask);ownedLampMaterials.Add(off);ownedLampMaterials.Add(on);target.sharedMaterial=off;target.enabled=false;
            lamps.Add(new Lamp{Renderer=target,Overlay=true,Binding=new CityTrafficLampBinding{Kind=kind,OffMaterial=off,OnMaterial=on}});
        }
        static Material LampOverlay(Material original,string name,Color emission,Texture mask=null)
        {
            var template=Resources.Load<Material>("M8RearLampLens");
            var material=template!=null?new Material(template){name=name}:MappedLamp(original,name,emission,mask);
            // Only emitted light is added over the authored lens photograph.
            // An unlit or masked-out chamber must never paint over its neighbour.
            material.SetColor("_BaseColor",Color.clear);material.SetFloat("_Surface",1);material.SetFloat("_SrcBlend",(float)BlendMode.One);material.SetFloat("_DstBlend",(float)BlendMode.One);material.SetFloat("_ZWrite",0);material.SetFloat("_Cull",0);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");material.renderQueue=(int)RenderQueue.Transparent;
            material.SetTexture("_EmissionMap",mask);SetEmission(material,emission);return material;
        }
        struct LampCoverFace {public Vector3 a,b,c;}
        readonly List<LampCoverFace> lampCovers=new List<LampCoverFace>();
        void CaptureLampCovers(Transform model)
        {
            lampCovers.Clear();
            foreach(var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                bool selected=definition.Id=="traffic_golf_2025"?(filter.name=="Object_99"||filter.name=="Object_158"||filter.name=="Object_91"||filter.name=="Object_152"||filter.name.StartsWith("Golf2025_lens_",StringComparison.Ordinal)):
                    definition.Id=="traffic_fox"&&(filter.name=="Object_46"||filter.name=="Object_47"||filter.name=="Object_49")||
                    definition.Id=="traffic_bmw_e46"&&(filter.name=="Object_2"||filter.name=="Object_3");
                var mesh=filter.sharedMesh;if(!selected||mesh==null||!mesh.isReadable)continue;
                var matrix=transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;var vertices=mesh.vertices;var indices=mesh.triangles;
                for(int i=0;i+2<indices.Length;i+=3)lampCovers.Add(new LampCoverFace{a=matrix.MultiplyPoint3x4(vertices[indices[i]]),b=matrix.MultiplyPoint3x4(vertices[indices[i+1]]),c=matrix.MultiplyPoint3x4(vertices[indices[i+2]])});
            }
            BuildLampCoverIndex();
        }
        Vector3 ProjectLampPointReference(Vector3 p)
        {
            float outer=p.z;bool front=p.z>0;
            foreach(var face in lampCovers)
            {
                var v0=face.b-face.a;var v1=face.c-face.a;var v2=p-face.a;
                float determinant=v0.x*v1.y-v1.x*v0.y;if(Mathf.Abs(determinant)<.0000001f)continue;
                float u=(v2.x*v1.y-v1.x*v2.y)/determinant,v=(v0.x*v2.y-v2.x*v0.y)/determinant;
                if(u<-.001f||v<-.001f||u+v>1.001f)continue;
                float z=face.a.z+u*v0.z+v*v1.z;
                if(Mathf.Abs(z-p.z)>.25f)continue;
                outer=front?Mathf.Max(outer,z):Mathf.Min(outer,z);
            }
            p.z=outer+(front?.003f:-.003f);return p;
        }
        void ProjectBoundLamp(Renderer renderer)
        {
            if(lampCovers.Count==0&&definition.Id!="traffic_bmw_e46")return;var filter=renderer.GetComponent<MeshFilter>();var source=filter!=null?filter.sharedMesh:null;if(source==null||!source.isReadable)return;
            var mesh=Instantiate(source);var vertices=mesh.vertices;var matrix=transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;var inverse=matrix.inverse;
            foreach(int index in new HashSet<int>(mesh.triangles))vertices[index]=inverse.MultiplyPoint3x4(VisibleLampPoint(matrix.MultiplyPoint3x4(vertices[index])));
            mesh.vertices=vertices;mesh.RecalculateBounds();filter.sharedMesh=mesh;ownedLampMeshes.Add(mesh);
        }
        sealed class PhotoMask {public Texture2D texture;public Rect bounds;}
        static readonly Dictionary<(Texture,string),PhotoMask> photoMasks=new Dictionary<(Texture,string),PhotoMask>();
        static PhotoMask OriginalPhotoMask(Texture original,string mode)
        {
            if(original==null||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return null;
            var key=(original,mode);if(photoMasks.TryGetValue(key,out var cached)&&cached.texture!=null)return cached;
            int width=Mathf.Min(1024,original.width),height=Mathf.Max(1,Mathf.RoundToInt(original.height*(float)width/original.width));
            var previous=RenderTexture.active;var target=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);var copy=new Texture2D(width,height,TextureFormat.RGBA32,false,true);
            try{Graphics.Blit(original,target);RenderTexture.active=target;copy.ReadPixels(new Rect(0,0,width,height),0,0);copy.Apply();}finally{RenderTexture.active=previous;RenderTexture.ReleaseTemporary(target);}
            var pixels=copy.GetPixels();UnityEngine.Object.Destroy(copy);int minX=width,minY=height,maxX=-1,maxY=-1;
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)
            {
                int i=y*width+x;Color c=pixels[i];float brightest=Mathf.Max(c.r,Mathf.Max(c.g,c.b)),darkest=Mathf.Min(c.r,Mathf.Min(c.g,c.b));float u=(x+.5f)/width,v=(y+.5f)/height;
                bool white=darkest>brightest*.70f&&brightest>.12f;
                bool selected=mode=="red"?c.r>c.g*1.4f&&c.r>c.b*1.5f&&c.r>.04f:
                    mode=="rear-amber"?u>.39f&&u<.60f&&v>.60f&&brightest>.10f&&c.g>c.r*.32f:
                    mode=="rear-reverse"?u>.60f&&u<.75f&&v>.60f&&white:
                    mode=="front-amber"?c.r>.12f&&c.g>.025f&&c.g<c.r*.7f&&c.b<c.g*.65f:
                    mode=="yaris-front"?u>.88f&&u<.95f&&v>.84f&&white:
                    mode=="yaris-front-amber"?u>.88f&&u<.95f&&v>.84f&&c.r>c.g*1.25f&&c.g>c.b*1.3f:
                    mode=="yaris-red"?u>.47f&&u<.70f&&v>.05f&&v<.13f&&c.r>c.g*1.5f&&c.r>c.b*1.4f:
                    mode=="yaris-reverse"?u>.47f&&u<.70f&&v>.075f&&v<.10f&&brightest>.05f&&c.g>c.r*.35f&&c.b>c.r*.15f:
                    mode=="yaris-rear-amber"?u>.47f&&u<.70f&&v>.10f&&v<.118f&&brightest>.05f&&c.g>c.r*.32f:white;
                float value=selected?Mathf.Clamp01(Mathf.Sqrt(brightest)*1.2f):0;pixels[i]=new Color(value,value,value,1);
                if(value>.01f){minX=Mathf.Min(minX,x);maxX=Mathf.Max(maxX,x);minY=Mathf.Min(minY,y);maxY=Mathf.Max(maxY,y);}
            }
            var texture=new Texture2D(width,height,TextureFormat.RGBA32,false,true){name="Original traffic photo emission "+mode,wrapMode=TextureWrapMode.Clamp};texture.SetPixels(pixels);texture.Apply(false,true);
            var result=new PhotoMask{texture=texture,bounds=maxX>=0?Rect.MinMaxRect((float)minX/width,(float)minY/height,(maxX+1f)/width,(maxY+1f)/height):new Rect(0,0,1,1)};photoMasks[key]=result;return result;
        }
        void PreparePoloChambers(Transform model)
        {
            MeshFilter front=null,rear=null;foreach(var filter in model.GetComponentsInChildren<MeshFilter>()){if(filter.name=="Object_3")front=filter;if(filter.name=="Object_5")rear=filter;}
            if(front==null||rear==null)return;foreach(var lamp in lamps)lamp.Renderer.enabled=false;lamps.Clear();
            foreach(int side in new[]{-1,1})
            {
                var white=OriginalPhotoMask(LampTexture(front.GetComponent<Renderer>().sharedMaterial),"white");
                var red=OriginalPhotoMask(LampTexture(rear.GetComponent<Renderer>().sharedMaterial),"red");var reverse=OriginalPhotoMask(LampTexture(rear.GetComponent<Renderer>().sharedMaterial),"rear-reverse");var turn=OriginalPhotoMask(LampTexture(rear.GetComponent<Renderer>().sharedMaterial),"rear-amber");
                var frontMesh=front.sharedMesh;var matrix=transform.worldToLocalMatrix*front.transform.localToWorldMatrix;var vertices=frontMesh.vertices;
                float inner=float.MaxValue,outer=0;foreach(int index in frontMesh.triangles){float x=matrix.MultiplyPoint3x4(vertices[index]).x*side;if(x>.35f){inner=Mathf.Min(inner,x);outer=Mathf.Max(outer,x);}}
                float divider=Mathf.Lerp(inner,outer,.72f);
                AddTrafficChamber(front,CityTrafficLampKind.Headlight,new Color(1,.95f,.85f)*.7f,white?.texture,p=>p.position.x*side-.35f,p=>divider-p.position.x*side);
                AddTrafficChamber(front,side<0?CityTrafficLampKind.IndicatorLeft:CityTrafficLampKind.IndicatorRight,new Color(.8f,.14f,.003f)*1.2f,white?.texture,p=>p.position.x*side-divider);
                AddTrafficChamber(rear,CityTrafficLampKind.Brake,new Color(1,.008f,.003f)*2.5f,red?.texture,p=>p.position.x*side-.3f);
                AddPhotoChamber(rear,CityTrafficLampKind.Reverse,new Color(1,.98f,.95f)*1.6f,reverse,side);
                AddPhotoChamber(rear,side<0?CityTrafficLampKind.IndicatorLeft:CityTrafficLampKind.IndicatorRight,new Color(1,.28f,.003f)*2.4f,turn,side);
            }
        }
        void PrepareYarisChambers(Transform model)
        {
            MeshFilter original=null;foreach(var filter in model.GetComponentsInChildren<MeshFilter>())if(filter.name=="Object_17")original=filter;
            if(original==null)return;foreach(var lamp in lamps)lamp.Renderer.enabled=false;lamps.Clear();
            var texture=LampTexture(original.GetComponent<Renderer>().sharedMaterial);
            foreach(int side in new[]{-1,1})
            {
                AddPhotoChamber(original,CityTrafficLampKind.Headlight,new Color(1,.95f,.85f)*.7f,OriginalPhotoMask(texture,"yaris-front"),side,true);
                AddPhotoChamber(original,side<0?CityTrafficLampKind.IndicatorLeft:CityTrafficLampKind.IndicatorRight,new Color(1,.28f,.003f)*2.4f,OriginalPhotoMask(texture,"yaris-front-amber"),side,true);
                AddPhotoChamber(original,CityTrafficLampKind.Brake,new Color(1,.008f,.003f)*2.5f,OriginalPhotoMask(texture,"yaris-red"),side,false);
                AddPhotoChamber(original,CityTrafficLampKind.Reverse,new Color(1,.98f,.95f)*1.6f,OriginalPhotoMask(texture,"yaris-reverse"),side,false);
                AddPhotoChamber(original,side<0?CityTrafficLampKind.IndicatorLeft:CityTrafficLampKind.IndicatorRight,new Color(1,.28f,.003f)*2.4f,OriginalPhotoMask(texture,"yaris-rear-amber"),side,false);
            }
        }
        void AddPhotoChamber(MeshFilter filter,CityTrafficLampKind kind,Color emission,PhotoMask mask,int side,bool? front=null)
        {
            Rect uv=mask!=null?mask.bounds:new Rect(0,0,1,1);
            AddTrafficChamber(filter,kind,emission,mask?.texture,p=>p.position.x*side-.3f,p=>p.uv.x-uv.xMin,p=>uv.xMax-p.uv.x,p=>p.uv.y-uv.yMin,p=>uv.yMax-p.uv.y,p=>!front.HasValue?1:front.Value?p.position.z-.8f:-p.position.z-.8f);
        }
    }
}

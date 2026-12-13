using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonDistrict.LivingCity
{
    public sealed partial class CityPedestrian
    {
        // Values are sRGB swatches. glTF baseColorFactor is a linear multiplier.
        static readonly Color32[] Outerwear = {
            new(65,74,79,255), new(68,79,58,255), new(59,73,95,255), new(122,93,70,255),
            new(111,62,60,255), new(96,108,105,255), new(119,112,98,255), new(63,67,61,255)
        };
        static readonly Color32[] Trousers = {
            new(49,60,75,255), new(65,64,61,255), new(81,89,100,255), new(83,76,63,255)
        };
        // Tints multiply the authored skin photograph (including facial shading).
        static readonly Color[] SkinFilters = {
            new(.99f,.97f,.94f), new(.83f,.72f,.64f), new(.64f,.48f,.39f),
            new(.91f,.82f,.74f), new(.49f,.33f,.25f), new(.76f,.62f,.52f)
        };
        static readonly int BaseColor = Shader.PropertyToID("baseColorFactor");
        static readonly int Roughness = Shader.PropertyToID("roughnessFactor");
        static readonly int NormalScale = Shader.PropertyToID("normalTexture_scale");
        enum Surface { Coat, Denim, Skin, Shoes }
        struct Finish { public Renderer renderer; public int slot; public Surface surface; public Texture albedo,normal; }
        readonly List<Finish> finishes = new();
        MaterialPropertyBlock finish;
        Transform figure;
        int wardrobe;
        float figureScale, preferredPace = 1.25f;
        float glance, glanceDirection;
        internal Renderer Contact { get; private set; }
        static Material contactMaterial;
        static Mesh contactMesh;
        static Texture2D contactFalloff;
        bool hasFloor;
        RaycastHit floor;

        static uint Mix(uint x)
        {
            unchecked { x ^= x >> 16; x *= 0x7feb352d; x ^= x >> 15; x *= 0x846ca68b; return x ^ (x >> 16); }
        }

        static bool WardrobeSurface(Material m,out Surface surface)
        {
            surface=default;
            if(!m || !m.HasProperty(BaseColor))return false;
            string name=m.name;
            if(name.Contains("original top"))surface=Surface.Coat;
            else if(name.Contains("original bottom"))surface=Surface.Denim;
            else if(name.Contains("body.body"))surface=Surface.Skin;
            else if(name.Contains("body.shoes01"))surface=Surface.Shoes;
            else return false;
            return true;
        }

        internal void IndexFinishes()
        {
            if (!figure) return;
            finishes.Clear();
            foreach (var renderer in figure.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; ++i)
                {
                    var m = materials[i];
                    if (!WardrobeSurface(m,out var surface)) continue;
                    finishes.Add(new Finish { renderer = renderer, slot = i, surface = surface,
                        albedo=m.HasProperty("baseColorTexture")?CitySurfaceSampler.For(m.GetTexture("baseColorTexture")):null,
                        normal=m.HasProperty("normalTexture")?CitySurfaceSampler.For(m.GetTexture("normalTexture")):null });
                }
            }
            Dress(wardrobe);
        }

        void Dress(int variant)
        {
            wardrobe = variant;
            uint id = Mix((uint)variant + 1);
            figureScale = Mathf.Lerp(.96f,1.045f,(id & 255)/255f);
            if (!figure) return;
            figure.localScale = Vector3.one * (1.75f / 1.89f * figureScale);
            glanceDirection = (id & 256) == 0 ? -1f : 1f;
            preferredPace = (id % 13 == 0) ? 2.45f : Mathf.Lerp(1.07f,1.53f,((id >> 9) & 255)/255f);
            finish ??= new MaterialPropertyBlock();
            foreach (var s in finishes)
            {
                finish.Clear();
                Color tint;
                float rough;
                switch(s.surface)
                {
                    case Surface.Coat:
                        tint = ((Color)Outerwear[(id >> 8) % Outerwear.Length]).linear;
                        rough = .86f; finish.SetFloat(NormalScale,1.06f); break;
                    case Surface.Denim:
                        tint = ((Color)Trousers[(id >> 16) % Trousers.Length]).linear;
                        rough = .95f; finish.SetFloat(NormalScale,.96f); break;
                    case Surface.Skin:
                        tint = SkinFilters[(id >> 20) % SkinFilters.Length]; rough = .80f; finish.SetFloat(NormalScale,.76f); break;
                    default:
                        tint = Color.Lerp(new Color(.50f,.46f,.42f),Color.white,(id & 255)/255f);
                        rough = .66f; break;
                }
                if(s.albedo)finish.SetTexture("baseColorTexture",s.albedo);
                if(s.normal)finish.SetTexture("normalTexture",s.normal);
                finish.SetVector(BaseColor,new Vector4(tint.r,tint.g,tint.b,1));
                finish.SetFloat(Roughness,rough); s.renderer.SetPropertyBlock(finish,s.slot);
            }
        }

        internal static void PrepareContact(System.Action<Material,Mesh,int> queue)
        {
            if (!contactMaterial)
            {
                var shader = Resources.Load<Shader>("NeonGraphics/VehicleContactShadow");
                if (!shader) return;
                contactFalloff = new Texture2D(32,32,TextureFormat.RGBA32,false,true) {name="Pedestrian footing",wrapMode=TextureWrapMode.Clamp};
                var pixels = new Color32[32*32];
                for (int y=0;y<32;y++) for (int x=0;x<32;x++)
                {
                    float u=(x-15.5f)/15.5f, v=(y-15.5f)/15.5f;
                    float a=Mathf.Max(0,1-u*u-v*v);
                    pixels[y*32+x]=new Color32(0,0,0,(byte)(255*a*a));
                }
                contactFalloff.SetPixels32(pixels);contactFalloff.Apply(false,true);
                contactMaterial=new Material(shader){name="Pedestrian pavement contact",mainTexture=contactFalloff};
                contactMaterial.SetFloat("_Strength",.35f);
                contactMesh = new Mesh { name="Sidewalk contact" };
                contactMesh.vertices = new[]{new Vector3(-.48f,0,-.41f),new Vector3(-.48f,0,.41f),new Vector3(.48f,0,.41f),new Vector3(.48f,0,-.41f)};
                contactMesh.uv = new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right};
                contactMesh.triangles=new[]{0,1,2,0,2,3};contactMesh.UploadMeshData(true);
            }
            queue?.Invoke(contactMaterial,contactMesh,0);
        }
        void CreateContact()
        {
            PrepareContact(null);
            if (!contactMaterial) return;
            var go=new GameObject("Shoe contact");go.transform.SetParent(transform,false);
            go.AddComponent<MeshFilter>().sharedMesh=contactMesh;
            Contact=go.AddComponent<MeshRenderer>();Contact.sharedMaterial=contactMaterial;
            Contact.shadowCastingMode=ShadowCastingMode.Off;Contact.receiveShadows=false;
            Contact.lightProbeUsage=LightProbeUsage.Off;Contact.reflectionProbeUsage=ReflectionProbeUsage.Off;
            Contact.forceRenderingOff=true;
        }
        void AlignFigure(float dt)
        {
            if (!figure) return;
            if (hasFloor)
            {
                var p=transform.position;
                float height=Vector3.Dot(floor.point-p,floor.normal)/floor.normal.y;
                figure.localPosition=Vector3.up*height;
                if (Contact)
                {
                    Contact.forceRenderingOff=false;
                    Contact.transform.SetPositionAndRotation(p+Vector3.up*height+floor.normal*.012f,Quaternion.FromToRotation(Vector3.up,floor.normal)*transform.rotation);
                }
            }
            if(streetAnimator){figure.localRotation=Quaternion.identity;return;}
            float target=Speed<.05f && !crossing && Time.time<pauseUntil ? glanceDirection*15f : 0;
            glance=Mathf.MoveTowards(glance,target,32f*dt);
            figure.localRotation=Quaternion.Euler(0,glance,0);
        }
    }
}

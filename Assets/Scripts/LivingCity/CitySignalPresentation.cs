using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace NeonDistrict.LivingCity
{
    /// <summary>One signal display per existing physics post; no second collider or damage model when environment physics is installed.</summary>
    [DefaultExecutionOrder(1000)]
    public sealed class CitySignalPresentation : MonoBehaviour
    {
        private sealed class SavedRenderer { public Renderer Renderer; public bool Enabled; }
        private sealed class Head { public CityApproach Approach; public Renderer Red,Amber,Green; }
        private sealed class Mast
        {
            public CityEnvironmentBridge.SignalReference Signal;
            public GameObject View;
            public readonly List<Head> Heads=new List<Head>(2);
            public Renderer PedestrianRed,PedestrianGreen;
            public bool Broken;
        }
        private static readonly Vector3[] Positions={new Vector3(-10,0,90),new Vector3(-10,0,110),new Vector3(10,0,90),new Vector3(10,0,110)};
        private readonly Mast[] masts=new Mast[4];
        private readonly CityEnvironmentBridge.SignalReference[] candidates=new CityEnvironmentBridge.SignalReference[4];
        private readonly List<SavedRenderer> originals=new List<SavedRenderer>();
        private readonly Dictionary<Renderer,SavedRenderer> savedById=new Dictionary<Renderer,SavedRenderer>();
        private readonly List<Renderer> rendererBuffer=new List<Renderer>(96);
        private readonly List<Transform> signalOwners=new List<Transform>(4);
        private readonly HashSet<string> brokenIds=new HashSet<string>();
        private readonly List<Material> materials=new List<Material>();
        private CityIntersection junction;
        private Material off,red,amber,green,metal;
        private Mesh lensMesh;
        private float nextBindingScan;
        private NeonWorldStreamer streamer;
        private int chunkRevision=-1;
        private Transform westChunk,eastChunk,citySignalLod;
        private bool environmentMode,everReady,subscribed,disposed;
        private int standaloneBroken;
        public bool UsesEnvironmentPhysics=>environmentMode;
        public int BrokenMasts=>environmentMode?brokenIds.Count:standaloneBroken;
        public int HeadCount
        {
            get
            {
                int n=0;
                foreach(var mast in masts)if(mast!=null&&mast.View!=null)
                    foreach(var head in mast.Heads)if(head.Red!=null&&head.Amber!=null&&head.Green!=null)n++;
                return n;
            }
        }
        public bool ReadyForTraffic
        {
            get
            {
                if(junction==null||HeadCount!=8)return false;
                foreach(var mast in masts)
                {
                    if(mast==null||mast.View==null||!mast.View.activeInHierarchy)return false;
                    if(environmentMode&&(mast.Signal==null||!mast.Signal.ColliderReady))return false;
                }
                return true;
            }
        }
        public void Initialize(CityIntersection controller)
        {
            if(junction!=null||controller==null)return;
            junction=controller;environmentMode=CityEnvironmentBridge.Available;
            off=Mat(new Color(.035f,.035f,.035f),0);red=Mat(new Color(1,.025f,.013f),1.35f);amber=Mat(new Color(1,.41f,.025f),1.35f);green=Mat(new Color(.025f,1,.22f),1.35f);metal=Mat(new Color(.12f,.15f,.16f),0);
            lensMesh = CreateLensMesh();
            for(int i=0;i<masts.Length;i++)masts[i]=new Mast();
            streamer=FindFirstObjectByType<NeonWorldStreamer>();
            ScanOriginalRenderers();
            if(environmentMode)
            {
                subscribed=CityEnvironmentBridge.Subscribe(EnvironmentSignalChanged);
                RefreshEnvironmentBindings();
            }
            else for(int i=0;i<masts.Length;i++)BuildStandalone(i);
            Camera.onPreCull+=BeforeCamera;
            RenderPipelineManager.beginCameraRendering+=BeforePipelineCamera;
            SceneManager.sceneLoaded+=SceneLoaded;
            UpdateIndications();
        }
        private void SceneLoaded(Scene scene,LoadSceneMode mode)
        {
            nextBindingScan=0f;
            if(streamer==null){streamer=FindFirstObjectByType<NeonWorldStreamer>();chunkRevision=-1;}
            foreach(var root in scene.GetRootGameObjects())ScanOriginalRenderers(root.transform);
            ObserveCrossingOwners();PruneOriginalRenderers();
        }
        private void EnvironmentSignalChanged(string stableId,bool operational)
        {
            if(disposed||junction==null)return;
            // Materialize creates loose renderer fragments before this public event.
            // Bind by registry identity, then suppress those fragments in the same call.
            RefreshEnvironmentBindings();
            foreach(var mast in masts)
                if(mast.Signal!=null&&mast.Signal.StableId==stableId&&!operational)Fail(mast);
            HideReleasedRenderers();EnforceHidden();UpdateIndications();
        }
        private void LateUpdate()
        {
            if(junction==null||disposed)return;
            if(environmentMode)
            {
                // Missing streamed posts must not bypass the registry polling
                // interval while the player is away from the intersection.
                if(Time.unscaledTime>=nextBindingScan)
                {
                    nextBindingScan=Time.unscaledTime+.25f;RefreshEnvironmentBindings();
                }
                foreach(var mast in masts)if(mast.Signal!=null&&mast.Signal.IsAlive&&!mast.Signal.IsOperational)Fail(mast);
            }
            ObserveCrossingOwners();
            HideReleasedRenderers();EnforceHidden();UpdateIndications();
            if(ReadyForTraffic)everReady=true;
            else if(everReady)junction.SetFailed();
        }
        private void RefreshEnvironmentBindings()
        {
            if(!environmentMode||junction==null)return;
            for(int i=0;i<masts.Length;i++)candidates[i]=masts[i].Signal;
            CityEnvironmentBridge.CollectSignals(Positions,candidates);
            bool changed=false;
            for(int i=0;i<masts.Length;i++)
            {
                var mast=masts[i];var next=candidates[i];
                Component previousProp=mast.Signal==null?null:mast.Signal.Prop;
                Component nextProp=next==null?null:next.Prop;
                if(previousProp!=nextProp||mast.View==null)
                {
                    if(everReady&&previousProp!=nextProp)junction.SetFailed();
                    ClearView(mast);mast.Signal=next;mast.Broken=false;changed=true;
                    if(next!=null&&next.IsAlive)
                    {
                        // The registry pivot is the combined fixture bounds, not precisely the pole axis.
                        Vector3 local=Positions[i]-next.OriginalPosition;
                        BuildVisual(i,next.Prop.transform,local,false);
                    }
                }
                else mast.Signal=next;
                if(next!=null&&next.IsAlive&&!next.IsOperational)Fail(mast);
            }
            if(changed)
            {
                signalOwners.Clear();
                foreach(var mast in masts)
                    if(mast.Signal!=null&&mast.Signal.Prop!=null)
                    {
                        Transform owner=mast.Signal.Prop.transform.parent;
                        if(owner!=null&&!signalOwners.Contains(owner)){signalOwners.Add(owner);ScanOriginalRenderers(owner);}
                    }
                PruneOriginalRenderers();
            }
        }
        private void BuildStandalone(int index)
        {
            BuildVisual(index,transform,Vector3.zero,true);
            var mast=masts[index];mast.View.transform.position=Positions[index];
            var body=mast.View.AddComponent<Rigidbody>();body.mass=55;body.isKinematic=true;body.interpolation=RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;body.centerOfMass=new Vector3(0,1.8f,0);
            mast.View.AddComponent<CityBreakableSignal>().Initialize(this,junction,body);
        }
        private void BuildVisual(int index,Transform parent,Vector3 local,bool standaloneCollision)
        {
            var mast=masts[index];var root=new GameObject("Living City controlled signal "+index);
            root.transform.SetParent(parent,false);root.transform.localPosition=local;root.transform.localRotation=Quaternion.identity;root.transform.localScale=Vector3.one;mast.View=root;
            int sx=Positions[index].x<0?-1:1,sz=Positions[index].z<100?-1:1;
            Part(root.transform,"Living City metal pole",new Vector3(0,2.15f,0),new Vector3(.13f,4.3f,.13f),metal,standaloneCollision);
            AddHead(mast,root.transform,sz<0?CityApproach.South:CityApproach.North,new Vector3(0,3.75f,sz*.21f),new Vector3(0,0,sz));
            AddHead(mast,root.transform,sx<0?CityApproach.West:CityApproach.East,new Vector3(sx*.21f,3.75f,0),new Vector3(sx,0,0));
            Part(root.transform,"Living City pedestrian housing",new Vector3(0,2.45f,-sz*.20f),new Vector3(.34f,.56f,.25f),metal,false);
            mast.PedestrianRed=Part(root.transform,"Living City pedestrian stop",new Vector3(0,2.59f,-sz*.34f),new Vector3(.20f,.18f,.035f),red,false);
            mast.PedestrianGreen=Part(root.transform,"Living City pedestrian walk",new Vector3(0,2.31f,-sz*.34f),new Vector3(.20f,.18f,.035f),off,false);
        }
        private void AddHead(Mast mast,Transform parent,CityApproach approach,Vector3 position,Vector3 face)
        {
            var holder=new GameObject("Living City signal head "+approach).transform;holder.SetParent(parent,false);holder.localPosition=position;holder.localRotation=Quaternion.LookRotation(face);
            Part(holder,"Living City signal housing",Vector3.zero,new Vector3(.46f,1.12f,.32f),metal,false);
            mast.Heads.Add(new Head{Approach=approach,
                Red=Lens(holder,"Living City red lens",.35f,red),
                Amber=Lens(holder,"Living City amber lens",0,off),
                Green=Lens(holder,"Living City green lens",-.35f,off)});
        }
        private Renderer Lens(Transform holder, string name, float height, Material material)
        {
            var lens = new GameObject(name);
            lens.transform.SetParent(holder, false);
            lens.transform.localPosition = new Vector3(0, height, .163f);
            lens.AddComponent<MeshFilter>().sharedMesh = lensMesh;
            var renderer = lens.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return renderer;
        }
        private static Mesh CreateLensMesh()
        {
            const int sides = 16;
            var vertices = new Vector3[sides * 2 + 1];
            var triangles = new int[sides * 9];
            vertices[0] = new Vector3(0, 0, .028f);
            for (int side = 0; side < sides; side++)
            {
                float angle = side * 2 * Mathf.PI / sides;
                var direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
                int inner = side + 1, outer = side + 1 + sides;
                int nextInner = (side + 1) % sides + 1, nextOuter = nextInner + sides;
                vertices[inner] = direction * .095f + Vector3.forward * .023f;
                vertices[outer] = direction * .117f;
                int i = side * 9;
                triangles[i] = 0; triangles[i + 1] = inner; triangles[i + 2] = nextInner;
                triangles[i + 3] = inner; triangles[i + 4] = outer; triangles[i + 5] = nextOuter;
                triangles[i + 6] = inner; triangles[i + 7] = nextOuter; triangles[i + 8] = nextInner;
            }
            var mesh = new Mesh { name = "Shared curved signal lens", vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            return mesh;
        }
        private static bool IsOriginalSignal(Renderer renderer)
        {
            string n=renderer.gameObject.name;
            if(n=="Workshop crossing signals"||n=="Workshop signal red"||n=="Workshop signal amber"||n=="Workshop signal green")return true;
            if(n=="City40 round red lenses"||n=="City40 round amber lenses"||n=="City40 round green lenses")return true;
            for(Transform t=renderer.transform;t!=null;t=t.parent)if(t.name=="City40 crossing signal furniture LOD")return true;
            if(n.StartsWith("Released Workshop crossing signals",StringComparison.Ordinal)||n.StartsWith("Released Workshop signal red",StringComparison.Ordinal)||n.StartsWith("Released Workshop signal amber",StringComparison.Ordinal)||n.StartsWith("Released Workshop signal green",StringComparison.Ordinal))return true;
            return false;
        }
        private void RememberAndHide(Renderer renderer)
        {
            if(renderer==null)return;
            if(!savedById.TryGetValue(renderer,out var saved)||saved.Renderer!=renderer)
            {
                saved=new SavedRenderer{Renderer=renderer,Enabled=renderer.enabled};originals.Add(saved);savedById[renderer]=saved;
            }
            // Another visual owner/LOD may re-enable an already recorded renderer.
            renderer.enabled=false;
        }
        private void ScanOriginalRenderers()
        {
            // Initial authored/additive content is discovered once. Streamed
            // crossing owners and late City40 decoration are tracked below.
            foreach(var renderer in FindObjectsByType<Renderer>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                if(IsOriginalSignal(renderer))RememberAndHide(renderer);
            PruneOriginalRenderers();
        }
        private void ScanOriginalRenderers(Transform owner)
        {
            rendererBuffer.Clear();owner.GetComponentsInChildren<Renderer>(true,rendererBuffer);
            foreach(var renderer in rendererBuffer)if(renderer!=null&&IsOriginalSignal(renderer))RememberAndHide(renderer);
        }
        private void ObserveCrossingOwners()
        {
            if(streamer==null)return;
            if(chunkRevision!=streamer.ChunkRevision||
               (!ReferenceEquals(westChunk,null)&&westChunk==null)||(!ReferenceEquals(eastChunk,null)&&eastChunk==null))
            {
                chunkRevision=streamer.ChunkRevision;
                Transform west=streamer.transform.Find("Chunk 04-05"),east=streamer.transform.Find("Chunk 05-05");
                if(west!=null&&west!=westChunk)ScanOriginalRenderers(west);
                if(east!=null&&east!=eastChunk)ScanOriginalRenderers(east);
                westChunk=west;eastChunk=east;PruneOriginalRenderers();
            }
            // This small known child is published after chunk generation. Its
            // identity changes on decoration/reload without a chunk-count change.
            Transform lod=eastChunk!=null?eastChunk.Find("City 4.0 public realm/City 4.0 streets/City40 crossing signal furniture LOD"):null;
            if(lod!=null&&lod!=citySignalLod)ScanOriginalRenderers(lod);
            citySignalLod=lod;
        }
        private void PruneOriginalRenderers()
        {
            for(int i=originals.Count-1;i>=0;i--)if(originals[i].Renderer==null)
            { if(!ReferenceEquals(originals[i].Renderer,null))savedById.Remove(originals[i].Renderer); originals.RemoveAt(i); }
        }
        private void HideReleasedRenderers()
        {
            if(!environmentMode)return;
            foreach(var mast in masts)
            {
                if(mast==null||mast.Signal==null||mast.Signal.Prop==null)continue;
                rendererBuffer.Clear();mast.Signal.Prop.GetComponentsInChildren<Renderer>(true,rendererBuffer);
                foreach(var renderer in rendererBuffer)if(renderer!=null&&IsOriginalSignal(renderer))RememberAndHide(renderer);
            }
        }
        private void EnforceHidden(){foreach(var saved in originals)if(saved.Renderer!=null)saved.Renderer.enabled=false;}
        private void BeforeCamera(Camera camera){BeforeRender();}
        private void BeforePipelineCamera(ScriptableRenderContext context,Camera camera){BeforeRender();}
        private void BeforeRender()
        {
            if(disposed||junction==null)return;
            // Environment.Tick can enable its released renderer cache again; suppression wins immediately before rendering.
            ObserveCrossingOwners();HideReleasedRenderers();EnforceHidden();UpdateIndications();
        }
        private void UpdateIndications()
        {
            foreach(var mast in masts)
            {
                if(mast==null)continue;
                foreach(var head in mast.Heads)
                {
                    CitySignal state=junction.Signal(head.Approach);
                    if(head.Red!=null)head.Red.sharedMaterial=state==CitySignal.Red?red:off;
                    if(head.Amber!=null)head.Amber.sharedMaterial=state==CitySignal.Amber?amber:off;
                    if(head.Green!=null)head.Green.sharedMaterial=state==CitySignal.Green?green:off;
                }
                if(mast.PedestrianRed!=null)mast.PedestrianRed.sharedMaterial=junction.PedestrianGreen?off:red;
                if(mast.PedestrianGreen!=null)mast.PedestrianGreen.sharedMaterial=junction.PedestrianGreen?green:off;
            }
        }
        private void Fail(Mast mast)
        {
            junction.SetFailed();if(mast.Broken)return;mast.Broken=true;
            if(mast.Signal!=null&&!string.IsNullOrEmpty(mast.Signal.StableId))brokenIds.Add(mast.Signal.StableId);
        }
        internal void ReportBroken(){standaloneBroken++;}
        private Material Mat(Color color,float emission)
        {
            var shader=Shader.Find("Universal Render Pipeline/Lit");if(shader==null)shader=Shader.Find("Standard");var m=new Material(shader){color=color};
            if(emission>0){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",color*emission);}materials.Add(m);return m;
        }
        private static Renderer Part(Transform parent,string label,Vector3 p,Vector3 size,Material material,bool collision)
        {
            var obj=GameObject.CreatePrimitive(PrimitiveType.Cube);obj.name=label;obj.transform.SetParent(parent,false);obj.transform.localPosition=p;obj.transform.localScale=size;
            var renderer=obj.GetComponent<Renderer>();renderer.sharedMaterial=material;
            if(!collision){var collider=obj.GetComponent<Collider>();collider.enabled=false;Destroy(collider);}return renderer;
        }
        private void ClearView(Mast mast)
        {
            if(mast.View!=null){mast.View.SetActive(false);Destroy(mast.View);}
            mast.View=null;mast.Heads.Clear();mast.PedestrianRed=mast.PedestrianGreen=null;
        }
        private void OnDestroy()
        {
            disposed=true;Camera.onPreCull-=BeforeCamera;RenderPipelineManager.beginCameraRendering-=BeforePipelineCamera;SceneManager.sceneLoaded-=SceneLoaded;
            if(subscribed)CityEnvironmentBridge.Unsubscribe(EnvironmentSignalChanged);
            foreach(var mast in masts)if(mast!=null)ClearView(mast);
            foreach(var saved in originals)if(saved.Renderer!=null)saved.Renderer.enabled=saved.Enabled;
            originals.Clear();savedById.Clear();rendererBuffer.Clear();signalOwners.Clear();brokenIds.Clear();
            foreach(var material in materials)if(material!=null)Destroy(material);
            if (lensMesh != null) Destroy(lensMesh);
        }
    }

    /// <summary>Standalone fallback only; the environment-integrated mode creates none of these colliders or rigidbodies.</summary>
    public sealed class CityBreakableSignal : MonoBehaviour
    {
        private CitySignalPresentation presentation;private CityIntersection junction;private Rigidbody body;
        public bool Broken {get;private set;}
        public void Initialize(CitySignalPresentation view,CityIntersection controller,Rigidbody rigidbody){presentation=view;junction=controller;body=rigidbody;}
        private void OnCollisionEnter(Collision collision)
        {
            if(Broken||body==null||collision.rigidbody==null||collision.rigidbody.isKinematic||collision.relativeVelocity.magnitude<6f)return;
            Broken=true;body.isKinematic=false;if(junction!=null)junction.SetFailed();if(presentation!=null)presentation.ReportBroken();
            if(collision.contactCount>0)
            {
                var contact=collision.GetContact(0);Vector3 intoPole=Vector3.ProjectOnPlane(transform.position-collision.collider.bounds.center,Vector3.up).normalized;
                Vector3 impulse=Vector3.ProjectOnPlane(collision.impulse,Vector3.up);if(Vector3.Dot(impulse,intoPole)<0)impulse=-impulse;
                impulse=Vector3.ClampMagnitude(impulse,body.mass*collision.relativeVelocity.magnitude);body.AddForceAtPosition(impulse,contact.point,ForceMode.Impulse);
            }
        }
    }
}

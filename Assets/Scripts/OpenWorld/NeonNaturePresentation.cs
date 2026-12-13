using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Stopwatch=System.Diagnostics.Stopwatch;

// Observes streamed owners and presents the resident original-asset tree bank.
public sealed class NeonNaturePresentation:MonoBehaviour
{
 static NeonNaturePresentation active;
 bool bankReady;
 static Bounds treeMeshBounds;
 sealed class Group
 {
  public Transform owner;
  public bool denseForest;
  public readonly List<Matrix4x4> trees=new List<Matrix4x4>();
  public readonly List<float> fadePadding=new List<float>();
  public Bounds bounds;
  public void Add(Matrix4x4 tree)
  {
   Vector3 crown=(Vector3)tree.GetColumn(3)+Vector3.up*6;
   var box=new Bounds(crown,Vector3.one*25);
   if(trees.Count==0)bounds=box;else bounds.Encapsulate(box);
   trees.Add(tree);
   // Fade in the shader is evaluated per world-space fragment. Submit a
   // mesh past a threshold only if its rotated crown can reach that range.
   Vector3 center=tree.MultiplyVector(treeMeshBounds.center);
   Vector3 extents=treeMeshBounds.extents;
   float x=Mathf.Abs(center.x)+Mathf.Abs(tree.m00)*extents.x+Mathf.Abs(tree.m01)*extents.y+Mathf.Abs(tree.m02)*extents.z;
   float z=Mathf.Abs(center.z)+Mathf.Abs(tree.m20)*extents.x+Mathf.Abs(tree.m21)*extents.y+Mathf.Abs(tree.m22)*extents.z;
   fadePadding.Add(Mathf.Sqrt(x*x+z*z)+.25f); // Wind and rain displacement.
  }
 }
 readonly Dictionary<Transform,Group> groups=new Dictionary<Transform,Group>();
 NeonNatureRendererDiscovery discovery;
 static readonly List<Transform> pendingDiscoveryRoots=new List<Transform>(256);
 readonly List<MeshRenderer> discoveryRenderers=new List<MeshRenderer>(64);
 readonly List<Collider> discoveryColliders=new List<Collider>(64);
 readonly List<LODGroup> discoveryLods=new List<LODGroup>(32);
 readonly List<Material> discoveryMaterials=new List<Material>(16);
 public static NeonNatureRendererDiscovery.Counters DiscoveryCounters=>active!=null?active.discovery?.Totals:null;
 readonly List<Transform> dead=new List<Transform>();readonly HashSet<Renderer> seen=new HashSet<Renderer>();
 readonly Mesh[,] meshes=new Mesh[3,3];readonly Material[] materials=new Material[3];
 readonly List<Matrix4x4>[] draws={new List<Matrix4x4>(),new List<Matrix4x4>(),new List<Matrix4x4>()};
 readonly List<Matrix4x4>[] denseDraws={new List<Matrix4x4>(),new List<Matrix4x4>(),new List<Matrix4x4>()};
 readonly List<Matrix4x4> denseDistantShadows=new List<Matrix4x4>();
 readonly Plane[] frustum=new Plane[6];
 static readonly Vector4[] LodFades={new Vector4(0,0,35,55),new Vector4(35,55,130,200),new Vector4(130,200,700,900)};
 // The original Ridge trees have up to 120,000 leaf vertices per model.
 // Use the same tree bank and silhouettes, with shorter high-mesh ranges
 // where dozens of crowns can appear in the same view.
 static readonly Vector4[] DenseLodFades={new Vector4(0,0,16,26),new Vector4(16,26,55,85),new Vector4(55,85,700,900)};
 internal static bool UseReferenceRidgeLodsForProbe { get; set; }
 // Diagnostics only: render-cost isolation of tree shadow casting.
 internal static bool DiagnosticNoTreeShadows { get; set; }
 // Shadow casting from the LOD2 crown (7.2k leaf vertices) instead of the
 // visible LOD0/LOD1 meshes (120k/26k). Soft shadows hide the difference;
 // on Neon Ridge tree shadows cost about 4 ms of a 27-31 ms GPU frame.
 internal static bool LowDetailTreeShadows { get; set; } = true;
 // Dense forests: scales the LOD1 -> LOD2 transition distance (diagnostics/tuning).
 static float denseMidScale=1f,denseNearScale=1f;
 internal static float DenseNearScale { get=>denseNearScale; set{denseNearScale=Mathf.Clamp(value,.3f,1.5f);DetailScale=detailScale;} }
 internal static float DenseMidScale { get=>denseMidScale; set{denseMidScale=Mathf.Clamp(value,.3f,1.5f);DetailScale=detailScale;} }
 readonly List<Matrix4x4> proxyShadows=new List<Matrix4x4>();
 static readonly Vector4[] OptionLodFades=new Vector4[3],OptionDenseLodFades=new Vector4[3];
 static float detailScale=1f;
 public static float DetailScale
 {
  get=>detailScale;
  set
  {
   detailScale=Mathf.Clamp(value,.5f,1.5f);
   for(int lod=0;lod<3;lod++)
   {
    OptionLodFades[lod]=ScaleFade(LodFades[lod],lod,detailScale);
    OptionDenseLodFades[lod]=ScaleFade(DenseLodFades[lod],lod,detailScale);
   }
   OptionDenseLodFades[0].z*=denseNearScale;OptionDenseLodFades[0].w*=denseNearScale;
   OptionDenseLodFades[1].x*=denseNearScale;OptionDenseLodFades[1].y*=denseNearScale;
   OptionDenseLodFades[1].z*=denseMidScale;OptionDenseLodFades[1].w*=denseMidScale;
   OptionDenseLodFades[2].x*=denseMidScale;OptionDenseLodFades[2].y*=denseMidScale;
  }
 }
 static Vector4 ScaleFade(Vector4 fade,int lod,float scale)
 {
  fade.x*=scale;fade.y*=scale;
  // Preserve every tree and its 900m skyline fade. Only the transitions
  // between the existing near, middle and distant meshes change.
  if(lod<2){fade.z*=scale;fade.w*=scale;}
  return fade;
 }
 static NeonNaturePresentation(){DetailScale=1f;}
 readonly Matrix4x4[] buffer=new Matrix4x4[1023];MaterialPropertyBlock block;
 // Opt-in, allocation-free CPU attribution. Frame IDs let the Windows trace
 // distinguish fresh measurements from a coroutine that slept this frame.
 public static bool ProfileEnabled{get;private set;}
 public static int LastDrawFrame{get;private set;}=-1;
 public static double LastDrawMs{get;private set;}
 public static double LastCullMs{get;private set;}
 public static double LastSubmitMs{get;private set;}
 public static int LastDrawCalls{get;private set;}
 public static int LastNearInstances{get;private set;}
 public static int LastMediumInstances{get;private set;}
 public static int LastFarInstances{get;private set;}
 public static int LastRefreshFrame{get;private set;}=-1;
 public static double LastRefreshMs{get;private set;}
 public static int LastRegistrationFrame{get;private set;}=-1;
 public static double LastRegistrationMs{get;private set;}
 static double Elapsed(long start)=>(Stopwatch.GetTimestamp()-start)*1000d/Stopwatch.Frequency;
 void Awake(){NeonMapWorldQaIsolation.Register(NeonMapWorldQaIsolation.Path.Nature,this);ProfileEnabled=System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-neon-nature-profile")>=0;LastDrawFrame=LastRefreshFrame=LastRegistrationFrame=-1;LastDrawMs=LastCullMs=LastSubmitMs=LastRefreshMs=LastRegistrationMs=0;}
 static void RecordRefresh(long start){if(!ProfileEnabled)return;if(LastRefreshFrame!=Time.frameCount)LastRefreshMs=0;LastRefreshFrame=Time.frameCount;LastRefreshMs+=Elapsed(start);}
 static void RecordRegistration(long start){if(!ProfileEnabled)return;if(LastRegistrationFrame!=Time.frameCount)LastRegistrationMs=0;LastRegistrationFrame=Time.frameCount;LastRegistrationMs+=Elapsed(start);}
 [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]static void Install(){SceneManager.sceneLoaded-=OnSceneLoaded;SceneManager.sceneLoaded+=OnSceneLoaded;}
 static void OnSceneLoaded(Scene scene,LoadSceneMode mode)
 {
  if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity")return;
  foreach(var presenter in FindObjectsByType<NeonNaturePresentation>(FindObjectsInactive.Include,FindObjectsSortMode.None))if(presenter.gameObject.scene==scene)return;
  var owner=new GameObject("CC0 landscape presentation");SceneManager.MoveGameObjectToScene(owner,scene);owner.AddComponent<NeonNaturePresentation>();
 }
 static readonly Dictionary<Transform,(IReadOnlyList<Matrix4x4> trees,bool shortLods)> pendingCityTrees=
  new Dictionary<Transform,(IReadOnlyList<Matrix4x4>,bool)>();
 [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
 static void ResetPendingCityTrees(){pendingCityTrees.Clear();pendingDiscoveryRoots.Clear();}
 public static void RegisterCityTreeInstances(Transform owner,IReadOnlyList<Matrix4x4> trees,bool shortLods=false)
 {
  if(owner==null||trees.Count==0)return;ObservePublishedRoot(owner);
  trees=NeonVegetationReservations.FilterExactInstances(trees);
  if(NeonCityVegetation.TryRegisterTrees(owner,trees))return;
  if(!RegisterTreeInstances(owner,trees,shortLods))pendingCityTrees[owner]=(trees,shortLods);
 }
 IEnumerator Start(){
  active=this;
  block=new MaterialPropertyBlock();
  string[] names={"Bark","Branches","Leaves"};for(int part=0;part<3;part++){materials[part]=Resources.Load<Material>("NeonNature/"+names[part]);for(int lod=0;lod<3;lod++)meshes[part,lod]=Resources.Load<Mesh>("NeonNature/"+names[part]+lod);}
  for(int part=0;part<3;part++)for(int lod=0;lod<3;lod++)if(materials[part]==null||meshes[part,lod]==null){Debug.LogError("Original tree bank incomplete: part "+part+", LOD "+lod);yield break;}
  treeMeshBounds=meshes[0,0].bounds;
  foreach(var mesh in meshes)treeMeshBounds.Encapsulate(mesh.bounds);
  bankReady=true;
  int cityTrees=0;
  foreach(var placement in pendingCityTrees)
   if(RegisterTreeInstances(placement.Key,placement.Value.trees,placement.Value.shortLods))cityTrees+=placement.Value.trees.Count;
  pendingCityTrees.Clear();
  Debug.Log("CITY TREE BANK: instanced initial plantings="+cityTrees);
  RenderPipelineManager.beginCameraRendering+=Draw;
  discovery=new NeonNatureRendererDiscovery(ObserveRenderer);
  foreach(var root in pendingDiscoveryRoots)if(root!=null)discovery.Enqueue(root);pendingDiscoveryRoots.Clear();
  // Exactly one initial global renderer array, during initial world setup.
  // Its old 48-new-renderer yields retain the original installation schedule.
  var initial=FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);int initialBudget=0;
  foreach(var renderer in initial){if(renderer==null||seen.Contains(renderer))continue;discovery.ObserveScene(renderer.gameObject.scene);ObserveRenderer(renderer);if(++initialBudget%48==0)yield return null;}
  initial=null;float nextCleanup=0;
  while(true){
   long refreshTicks=ProfileEnabled?Stopwatch.GetTimestamp():0;
   if(Time.unscaledTime>=nextCleanup){nextCleanup=Time.unscaledTime+1;dead.Clear();foreach(var item in groups)if(item.Key==null)dead.Add(item.Key);foreach(var t in dead)groups.Remove(t);seen.RemoveWhere(r=>r==null);}
   discovery.Tick(.5,192);RecordRefresh(refreshTicks);yield return null;
  }
 }
 void ObserveRenderer(MeshRenderer r){
    if(r==null||!r.gameObject.activeInHierarchy||seen.Contains(r))return;seen.Add(r);discovery?.RecordNewRenderer();
    var parent=r.transform.parent;
    if(parent!=null&&!groups.ContainsKey(parent)&&parent.name=="Workshop-style trees"&&r.name=="Tree trunks"){
     RegisterTreeGroup(parent);
    }else if(parent!=null&&!groups.ContainsKey(parent)&&(parent.name.StartsWith("City50 spreading lime ")||parent.name.StartsWith("City50 upright hornbeam ")||parent.name.StartsWith("City40 branching tree "))){
     discoveryRenderers.Clear();parent.GetComponentsInChildren(false,discoveryRenderers);var all=discoveryRenderers;if(all.Count>0){Bounds bounds=all[0].bounds;foreach(var mr in all)bounds.Encapsulate(mr.bounds);Vector3 p=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);var group=new Group{owner=parent};group.Add(Matrix4x4.TRS(p,Quaternion.Euler(0,p.x*21,0),Vector3.one*(bounds.size.y/7)));group=FilterExactGroup(group);groups[parent]=group;if(group.trees.Count==0){discoveryColliders.Clear();parent.GetComponentsInChildren(false,discoveryColliders);foreach(var collider in discoveryColliders)collider.enabled=false;}discoveryLods.Clear();parent.GetComponentsInChildren(false,discoveryLods);foreach(var lod in discoveryLods)lod.enabled=false;foreach(var mr in all)mr.enabled=false;}
    }
    if(r.GetComponentInParent<PrototypeCarController>()==null){discoveryMaterials.Clear();r.GetSharedMaterials(discoveryMaterials);var mats=discoveryMaterials;bool changed=false;for(int i=0;i<mats.Count;i++)if(mats[i]!=null){string n=mats[i].name;
      if(n=="RoadPaint"||n=="EnvRoadWhite"||n=="RoadMarking"||n=="Markings"||n=="Road markings"){var m=NeonRoadSurface.WhitePaint;if(m!=null){mats[i]=m;changed=true;}}
      if(n=="Paving"||n=="EnvPavement"||n=="Pavement"){mats[i]=NeonLandscapeSurface.Paving;changed=true;}
     }if(changed)r.SetSharedMaterials(mats);}

 }
 public static void ObservePublishedRoot(Transform root)
 {
  if(root==null)return;
  if(active!=null&&active.discovery!=null)active.discovery.Enqueue(root);
  else if(!pendingDiscoveryRoots.Contains(root))pendingDiscoveryRoots.Add(root);
 }
#if UNITY_EDITOR
 // Frozen installed D1 policy body: native equivalence fixture compares this independent
 // reference with the production walk/list implementation on actual meshes.
 public void EditorVisitFrozenDiscoveryReference(MeshRenderer r){
    if(r==null||!r.gameObject.activeInHierarchy||seen.Contains(r))return;seen.Add(r);
    var parent=r.transform.parent;
    if(parent!=null&&!groups.ContainsKey(parent)&&parent.name=="Workshop-style trees"&&r.name=="Tree trunks"){
     RegisterTreeGroup(parent);
    }else if(parent!=null&&!groups.ContainsKey(parent)&&(parent.name.StartsWith("City50 spreading lime ")||parent.name.StartsWith("City50 upright hornbeam ")||parent.name.StartsWith("City40 branching tree "))){
     var all=parent.GetComponentsInChildren<MeshRenderer>();if(all.Length>0){Bounds bounds=all[0].bounds;foreach(var mr in all)bounds.Encapsulate(mr.bounds);Vector3 p=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);var group=new Group{owner=parent};group.Add(Matrix4x4.TRS(p,Quaternion.Euler(0,p.x*21,0),Vector3.one*(bounds.size.y/7)));group=FilterExactGroup(group);groups[parent]=group;if(group.trees.Count==0)foreach(var collider in parent.GetComponentsInChildren<Collider>())collider.enabled=false;foreach(var lod in parent.GetComponentsInChildren<LODGroup>())lod.enabled=false;foreach(var mr in all)mr.enabled=false;}
    }
    if(r.GetComponentInParent<PrototypeCarController>()==null){var mats=r.sharedMaterials;bool changed=false;for(int i=0;i<mats.Length;i++)if(mats[i]!=null){string n=mats[i].name;
      if(n=="RoadPaint"||n=="EnvRoadWhite"||n=="RoadMarking"||n=="Markings"||n=="Road markings"){var m=NeonRoadSurface.WhitePaint;if(m!=null){mats[i]=m;changed=true;}}
      if(n=="Paving"||n=="EnvPavement"||n=="Pavement"){mats[i]=NeonLandscapeSurface.Paving;changed=true;}
     }if(changed)r.sharedMaterials=mats;}

 }
 public static NeonNaturePresentation EditorDiscoveryActive{get=>active;set=>active=value;}
 public void EditorPrepareDiscoveryAudit()
 {
  active=this;bankReady=true;string[] names={"Bark","Branches","Leaves"};
  for(int part=0;part<3;part++){materials[part]=Resources.Load<Material>("NeonNature/"+names[part]);for(int lod=0;lod<3;lod++){meshes[part,lod]=Resources.Load<Mesh>("NeonNature/"+names[part]+lod);if(meshes[part,lod]==null)throw new System.InvalidOperationException("Actual original tree mesh missing");}}
  treeMeshBounds=meshes[0,0].bounds;foreach(var mesh in meshes)treeMeshBounds.Encapsulate(mesh.bounds);
  discovery=new NeonNatureRendererDiscovery(ObserveRenderer,false);
 }
 public void EditorObserveDiscoveryScene(Scene scene)=>discovery.ObserveScene(scene);
 public void EditorQueueDiscoveryRoot(Transform root)=>discovery.Enqueue(root);
 public void EditorTickDiscovery()=>discovery.Tick(.5,192);
 public bool EditorDiscoverySaw(MeshRenderer renderer)=>seen.Contains(renderer);
 public NeonNatureRendererDiscovery.Counters EditorDiscoveryCounters=>discovery.Totals;
 public string EditorDiscoveryGroups(Transform root)
 {
  var rows=new List<string>();foreach(var pair in groups){if(pair.Key==null||!pair.Key.IsChildOf(root))continue;string path=pair.Key.name;for(var p=pair.Key.parent;p!=null&&p!=root;p=p.parent)path=p.name+"/"+path;var values=new List<int>();foreach(var matrix in pair.Value.trees)for(int i=0;i<16;i++)values.Add(System.BitConverter.SingleToInt32Bits(matrix[i]));foreach(float padding in pair.Value.fadePadding)values.Add(System.BitConverter.SingleToInt32Bits(padding));rows.Add(path+"|"+pair.Value.denseForest+"|"+string.Join(",",values));}rows.Sort(System.StringComparer.Ordinal);return string.Join("\n",rows);
 }
#endif

 public static void RegisterTreeGroup(Transform parent)
 {
  if(active==null||!active.bankReady||parent==null||active.groups.ContainsKey(parent))return;
  long registrationTicks=ProfileEnabled?Stopwatch.GetTimestamp():0;
  try{
  var trunk=parent.Find("Tree trunks");if(trunk==null)return;
  var filter=trunk.GetComponent<MeshFilter>();var mesh=filter!=null?filter.sharedMesh:null;
  if(mesh==null||!mesh.isReadable||mesh.vertexCount%18!=0)return;
  var group=new Group{owner=parent};var vertices=mesh.vertices;
  for(int first=0;first<vertices.Length;first+=18)
  {
   Vector3 p=Vector3.zero;for(int n=0;n<8;n++)p+=vertices[first+n*2];p=trunk.TransformPoint(p/8);
   float size=(vertices[first+1].y-vertices[first].y)/3.1f;
   float variety=Mathf.PerlinNoise(p.x*.071f+173,p.z*.071f+381);
   // The source crown is narrower on X than Z. Natural aspect variation around
   // a round broadleaf canopy avoids repeating a thin acacia-like silhouette.
   var scale=new Vector3(Mathf.Lerp(1.20f,1.48f,variety),1,Mathf.Lerp(.99f,.80f,variety))*size;
   group.Add(Matrix4x4.TRS(p,Quaternion.Euler(0,Mathf.Repeat(p.x*17+p.z*31,360),0),scale));
  }
  string landscape=parent.parent!=null?parent.parent.name:"";
  if(landscape=="Landscape Forest"||landscape=="Landscape Mountains")AddWoodland(group,parent.position);
  else if(landscape is "Landscape Coast" or "Landscape Suburbs" or "Landscape Highway" or "Landscape Motorsport")
  {
   group.denseForest=true;
   AddShelterbelts(group,parent.position);
  }
  group=FilterExactGroup(group);
  active.groups[parent]=group;
  NeonForestLegacyStems.Attach(parent,group.trees);
  foreach(var renderer in parent.GetComponentsInChildren<MeshRenderer>()){renderer.enabled=false;active.seen.Add(renderer);}
  }finally{RecordRegistration(registrationTicks);}
 }

 static Group FilterExactGroup(Group source)
 {
  var retained=NeonVegetationReservations.FilterExactInstances(source.trees);
  if(ReferenceEquals(retained,source.trees))return source;
  var result=new Group{owner=source.owner,denseForest=source.denseForest};
  foreach(var matrix in retained)result.Add(matrix);
  return result;
 }

 static void AddShelterbelts(Group group,Vector3 origin)
 {
  // Short, separated groups at field edges. The old tree line is within 36 m
  // of the road and legacy building footprints start at least 70 m inside.
  int cellX=Mathf.RoundToInt(origin.x/OpenWorldLandscape.ChunkSize);
  int cellZ=Mathf.RoundToInt(origin.z/OpenWorldLandscape.ChunkSize);
  for(int edge=0;edge<4;edge++)
  {
   bool vertical=edge<2;
   bool low=(edge&1)==0;
   if(vertical&&(low?cellX<=-5:cellX>=4)||!vertical&&(low?cellZ<=-5:cellZ>=4))continue;
   for(int pocket=0;pocket<3;pocket++)
   {
    uint seed=WoodlandHash(cellX*23+edge*5+pocket,cellZ*29+pocket*7);
    if((seed&255)<109)continue;
    float first=111f+pocket*265f+((seed>>8)&63);
    int count=4+(int)((seed>>19)&3);
    for(int i=0;i<count;i++)
    {
     uint scatter=WoodlandHash(unchecked((int)seed)+i,cellZ);
     float along=first+i*7.2f+((scatter>>12)&7)*.42f;
     float distance=47f+((scatter>>4)&15)*.93f;
     float inside=low?distance:OpenWorldLandscape.ChunkSize-distance;
     float x=origin.x+(vertical?inside:along),z=origin.z+(vertical?along:inside);
     if(OpenWorldLandscape.RegionalFrontageOccupies(x,z,7f)||NeonDestinations.Reserves(x,z,7f)||
        NeonOpenWorldRoads.ConnectorDistance(x,z)<24f||NeonPhase5A2RegionalRoads.Distance(x,z)<24f||
        NeonPhase5AIntegration.RoadClearance(x,z)<10f||NeonPhase5A3Highway.Clearance(x,z)<13f||
        NeonPhase5A3ResidentialRoads.Clearance(x,z)<12f||NeonPhase5A3MountainRoad.Distance(x,z)<24f||
        NeonRingSite.InDrivingCorridor(x,z,15f)||NeonWorldExpansionPlan.Occupies(x,z,5f))continue;
     float height=OpenWorldLandscape.GroundSurfaceHeight(x,z);
     float size=.64f+((scatter>>22)&63)*(.43f/63f);
     group.Add(Matrix4x4.TRS(new Vector3(x,height,z),Quaternion.Euler(0,(scatter&255)*1.40625f,0),
      new Vector3(size*1.10f,size,size*.88f)));
    }
   }
  }
 }
 // Explicit placements reuse the resident source bank in isolated circuits,
 // without creating and then decoding thousands of temporary primitive trees.
 public static bool CanRegisterTreeInstances=>active!=null&&active.bankReady;
 public static bool RegisterTreeInstances(Transform owner,IReadOnlyList<Matrix4x4> instances,bool denseForest=false)
 {
  if(!CanRegisterTreeInstances||owner==null||instances==null)return false;
  long registrationTicks=ProfileEnabled?Stopwatch.GetTimestamp():0;
  instances=NeonVegetationReservations.FilterExactInstances(instances);
  var group=new Group{owner=owner,denseForest=denseForest};for(int i=0;i<instances.Count;i++)group.Add(instances[i]);
  active.groups[owner]=group;RecordRegistration(registrationTicks);return true;
 }
 // Decorative placements are appended only to the resident render bank.
 // The old trunk meshes still own all existing environment colliders.
 static void AddWoodland(Group group,Vector3 origin)
 {
  const int cells=24;
  const float spacing=OpenWorldLandscape.ChunkSize/cells;
  const float treeGap=9f;
  int firstX=Mathf.RoundToInt(origin.x/spacing),firstZ=Mathf.RoundToInt(origin.z/spacing);
  int legacyCount=group.trees.Count;
  for(int z=0;z<cells;z++)for(int x=0;x<cells;x++)
  {
   uint seed=WoodlandHash(firstX+x,firstZ+z);
   float wx=origin.x+(x+.15f+(seed&255)/255f*.7f)*spacing;
   float wz=origin.z+(z+.15f+((seed>>8)&255)/255f*.7f)*spacing;
   float edge=Mathf.Min(Mathf.Min(wx-origin.x,origin.x+OpenWorldLandscape.ChunkSize-wx),
                       Mathf.Min(wz-origin.z,origin.z+OpenWorldLandscape.ChunkSize-wz));
   if(edge<43f)continue;
   float grove=Mathf.PerlinNoise(wx*.0081f+164f,wz*.0081f+37f);
   float verge=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(90f,220f,edge));
   float density=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.45f,.69f,grove))*Mathf.Lerp(.48f,.88f,verge);
   if(((seed>>16)&255)/255f>=density)continue;
   if(NeonDestinations.Reserves(wx,wz,7f)||NeonOpenWorldRoads.ConnectorDistance(wx,wz)<32f||NeonPhase5A2RegionalRoads.Distance(wx,wz)<32f||
      NeonPhase5AIntegration.RoadClearance(wx,wz)<12f||NeonPhase5A3Highway.Clearance(wx,wz)<15f||
      NeonPhase5A3ResidentialRoads.Clearance(wx,wz)<15f||NeonPhase5A3MountainRoad.Distance(wx,wz)<32f||
      NeonRingSite.InDrivingCorridor(wx,wz,18f)||NeonWorldExpansionPlan.Occupies(wx,wz,5f))continue;

   bool close=false;
   for(int i=0;i<legacyCount;i++)
   {
    Vector4 tree=group.trees[i].GetColumn(3);
    float dx=wx-tree.x,dz=wz-tree.z;
    if(dx*dx+dz*dz>=treeGap*treeGap)continue;
    close=true;
    break;
   }
   if(close)continue;
   float y=OpenWorldLandscape.GroundSurfaceHeight(wx,wz);
   float riseX=OpenWorldLandscape.GroundSurfaceHeight(wx+3f,wz)-y;
   float riseZ=OpenWorldLandscape.GroundSurfaceHeight(wx,wz+3f)-y;
   if(riseX*riseX+riseZ*riseZ>9f)continue;
   uint style=WoodlandHash(firstX+x+211,firstZ+z-173);
   float size=Mathf.Lerp(.82f,1.43f,((style>>8)&255)/255f);
   var scale=new Vector3(size*1.25f,size,size*.91f);
   group.Add(Matrix4x4.TRS(new Vector3(wx,y-.025f,wz),Quaternion.Euler(0,style%360,0),scale));
  }
 }

 static uint WoodlandHash(int x,int z)
 {
  unchecked
  {
   uint value=(uint)x*374761393u+(uint)z*668265263u+0x9e3779b9u;
   value=(value^(value>>13))*1274126177u;
   return value^(value>>16);
  }
 }

 public static int TreeInstanceCount(Transform owner)=>active!=null&&owner!=null&&active.groups.TryGetValue(owner,out var group)?group.trees.Count:0;
 // Each tree's 25 m bounds is inside the bounds of its group. A plane that
 // contains the group cannot reject an individual crown.
 int GroupPlanes(Bounds box)
 {
  int mask=0;
  Vector3 e=box.extents, centre=box.center;
  for(int i=0;i<frustum.Length;i++)
  {
   var plane=frustum[i]; var n=plane.normal;
   float radius=Mathf.Abs(n.x)*e.x+Mathf.Abs(n.y)*e.y+Mathf.Abs(n.z)*e.z;
   float d=plane.GetDistanceToPoint(centre);
   if(d < -radius) return -1;
   if(d <= radius) mask|=1<<i;
  }
  return mask;
 }
 bool CrownVisible(Vector3 centre,int mask)
 {
  for(int i=0;mask!=0;i++,mask>>=1)
   if((mask&1)!=0 && frustum[i].GetDistanceToPoint(centre) < -crownRadii[i]) return false;
  return true;
 }
 readonly float[] crownRadii=new float[6];
 void Draw(ScriptableRenderContext context,Camera cam){
  bool isolated=NeonMapWorldQaIsolation.BeginDraw(NeonMapWorldQaIsolation.Path.Nature,this,cam,bankReady&&cam.cameraType==CameraType.Game&&!NeonWorldLoading.SuppressCameraRendering(cam),groups.Count);
  if(isolated||NeonPerformanceQa.HideVegetation)return;
  if(NeonWorldLoading.SuppressCameraRendering(cam))return;
  if(cam.cameraType!=CameraType.Game)return;foreach(var list in draws)list.Clear();
  foreach(var list in denseDraws)list.Clear();
  denseDistantShadows.Clear();proxyShadows.Clear();
  long drawTicks=ProfileEnabled?Stopwatch.GetTimestamp():0;
  GeometryUtility.CalculateFrustumPlanes(cam,frustum);
  for(int i=0;i<frustum.Length;i++){
   var n=frustum[i].normal;crownRadii[i]=12.5f*(Mathf.Abs(n.x)+Mathf.Abs(n.y)+Mathf.Abs(n.z));
  }
  Vector3 eye=cam.transform.position;
  var pipeline=GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
  float shadowRadius=(pipeline!=null?pipeline.shadowDistance:QualitySettings.shadowDistance)+18f;
  var suzuka=NeonGraphicsPresentation.NativeBudgetLevel>=2?NeonSuzukaRuntime.Instance:null;
  Transform circuitTrees=suzuka!=null && suzuka.Circuit!=null?suzuka.Circuit.transform:null;
  foreach(var group in groups.Values)
  {
   if(group.trees.Count==0)continue;
   int planes=GroupPlanes(group.bounds);
   if(planes<0||group.owner==null||!group.owner.gameObject.activeInHierarchy||NeonWorldStreamer.IsPreparingTransform(group.owner))continue;
   Vector3 nearest=group.bounds.ClosestPoint(eye);
   float groupDx=eye.x-nearest.x,groupDz=eye.z-nearest.z;
   if(groupDx*groupDx+groupDz*groupDz>=900f*900f)continue;
   bool dense=(group.denseForest || group.owner==circuitTrees)&&!UseReferenceRidgeLodsForProbe;
   var fades=dense?OptionDenseLodFades:OptionLodFades;
   var batches=dense?denseDraws:draws;
   for(int i=0;i<group.trees.Count;i++)
   {
   var matrix=group.trees[i];Vector3 p=matrix.GetColumn(3);
   float dx=eye.x-p.x,dz=eye.z-p.z;
   float distanceSquared=dx*dx+dz*dz;
   if(distanceSquared>=900f*900f||!CrownVisible(p+Vector3.up*6,planes))continue;
   float distance=Mathf.Sqrt(distanceSquared);
   // Every source part shares complementary LOD and 700-900m distance fades.
   // The fade completes inside the guaranteed neighbouring kilometre, leaving
   // space for crown bounds and the driving camera before another chunk loads.
   float padding=group.fadePadding[i];
   bool shadowQueued=false;
   for(int lod=0;lod<3;lod++)
   {
    if(distance<fades[lod].x-padding||distance>=fades[lod].w+padding)continue;
    batches[lod].Add(matrix);
    if(LowDetailTreeShadows)
    {
     // One LOD2 shadow per tree, also while two visible LODs cross-fade.
     if(!shadowQueued&&distance<shadowRadius&&(lod<2||dense)){proxyShadows.Add(matrix);shadowQueued=true;}
    }
    else if(dense&&lod==2&&distance<shadowRadius)denseDistantShadows.Add(matrix);
   }
   }
  }
  long submitTicks=0;
  if(ProfileEnabled){LastDrawFrame=Time.frameCount;LastCullMs=Elapsed(drawTicks);LastDrawCalls=0;LastNearInstances=draws[0].Count+denseDraws[0].Count;LastMediumInstances=draws[1].Count+denseDraws[1].Count;LastFarInstances=draws[2].Count+denseDraws[2].Count;submitTicks=Stopwatch.GetTimestamp();}
  block.SetVector("_FadeOrigin",new Vector4(eye.x,eye.y,eye.z,1));
  for(int lod=0;lod<3;lod++){
   var shadows=lod<2&&!LowDetailTreeShadows?ShadowCastingMode.On:ShadowCastingMode.Off;
   SubmitTrees(draws[lod],lod,OptionLodFades[lod],shadows,cam);
   SubmitTrees(denseDraws[lod],lod,OptionDenseLodFades[lod],shadows,cam);
  }
  if(LowDetailTreeShadows)SubmitTrees(proxyShadows,2,new Vector4(0,0,OptionDenseLodFades[2].z,OptionDenseLodFades[2].w),ShadowCastingMode.ShadowsOnly,cam);
  else SubmitTrees(denseDistantShadows,2,OptionDenseLodFades[2],ShadowCastingMode.ShadowsOnly,cam);
  if(ProfileEnabled){LastSubmitMs=Elapsed(submitTicks);LastDrawMs=Elapsed(drawTicks);}
 }
 void SubmitTrees(List<Matrix4x4> trees,int lod,Vector4 fade,ShadowCastingMode shadows,Camera camera)
 {
  if(trees.Count==0)return;
  if(DiagnosticNoTreeShadows){if(shadows==ShadowCastingMode.ShadowsOnly)return;shadows=ShadowCastingMode.Off;}
  block.SetVector("_Fade",fade);
  for(int start=0;start<trees.Count;start+=buffer.Length)
  {
   int count=Mathf.Min(buffer.Length,trees.Count-start);
   trees.CopyTo(start,buffer,0,count);
   for(int part=0;part<3;part++){
    Graphics.DrawMeshInstanced(meshes[part,lod],0,materials[part],buffer,count,block,shadows,true,0,camera,LightProbeUsage.Off);
    NeonMapWorldQaIsolation.Submit(this,camera,meshes[part,lod],0,count);
   }
   if(ProfileEnabled)LastDrawCalls+=3;
  }
 }
 void OnDestroy(){discovery?.Dispose();NeonMapWorldQaIsolation.Unregister(this);if(active==this)active=null;RenderPipelineManager.beginCameraRendering-=Draw;}
}

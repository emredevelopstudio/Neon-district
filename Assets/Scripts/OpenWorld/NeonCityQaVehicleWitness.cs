using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

// Read-only, outside measurement intervals. No visual, tuning or physics edits.
public static class NeonCityQaVehicleWitness
{
    const float StockWheelDampingMultiplier=.20f;
    public const string DampingPolicyId="AUTHORED_WHEN_DISABLED_STOCK_0.2_AFTER_FIXED_UPDATE";
    [Serializable] public sealed class Snapshot
    {
        public string utc,vehicleId,resource,sourceMeshDescriptorSha256,actualSourceMeshDescriptorSha256;
        public string sourceReadableGeometrySha256,meshFingerprintScope,sourceRendererInventorySha256,selectedRendererInventorySha256,selectedRendererVisibilitySha256;
        public string loadoutSha256,physicsSha256,cameraDescriptorSha256;
        public string selectedAllRendererVisibilitySha256,selectedOwnedRainRendererVisibilitySha256,selectedRendererVisibilityScope;
        public int selectedOwnedRainRenderers,selectedActiveSourceRenderers;public long selectedActiveSourceRendererTriangles;
        public bool isolated,launchValid,stock,sourceMeshReferencesVerified,sourceAllMeshesReadable;
        public bool controllerEnabled,controllerActiveInHierarchy,controllerActiveAndEnabled,dampingPolicyVerified,savedPowertrainMigrated;public string profileVehicleId;
        public long physicsStepIndex;public float stockWheelDampingMultiplier;public string dampingPolicy;
        public int frame,sourceRenderers,sourceUniqueMeshes,selectedRenderers,selectedActiveRenderers,allVehicleRenderers,allVehicleActiveRenderers,boundWheels;
        public long sourceRendererTriangles,selectedRendererTriangles,selectedActiveRendererTriangles,allVehicleActiveRendererTriangles;
        public int[] savedLevels,currentLevels;public int engine,transmission,tires,nitro,gearCount;
        public bool powertrainMigrated,powertrainPending,componentPowertrain,drivetrainPending;
        public bool espEnabled,tcsEnabled,absEnabled,manualTransmission,engineRunning;
        public string handling,drivetrain,requestedDrivetrain;
        public float mass,brakeTorque;public Vector3 centerOfMass;
        public long memoryReads,memoryWrites,forwardedPreferenceCalls;
        public List<MeshRow> sourceMeshes=new List<MeshRow>();public List<RendererRow> selectedRendererRows=new List<RendererRow>();
        public List<WheelRow> wheels=new List<WheelRow>();public CameraRow camera;
    }
    [Serializable] public sealed class MeshRow
    {public string name,descriptorSha256,readableGeometrySha256;public int vertices,submeshes;public long triangles;public bool readable;}
    [Serializable] public sealed class RendererRow
    {public string path,type,mesh,meshDescriptorSha256;public bool enabled,active,forceRenderingOff,sourceMeshReference,ownedRainBeadMeshReference;public string generatedOwner,generatedSourcePath;public long triangles;public string[] materials,shaders;}
    [Serializable] public sealed class WheelRow
    {public string path;public Vector3 localPosition,center,scale;public Quaternion localRotation;public float radius,mass,suspensionDistance,wheelDampingRate,authoredWheelDampingRate,expectedWheelDampingRate,spring,damper,springTarget;public bool dampingMatchesControllerState;public float forwardPeakSlip,forwardPeak,forwardSlideSlip,forwardSlide,forwardStiffness,sidePeakSlip,sidePeak,sideSlideSlip,sideSlide,sideStiffness;public bool steering,driven;}
    [Serializable] public sealed class CameraRow
    {public string name;public bool enabled,active,orthographic,targetTexture,allowDynamicResolution;public float fov,nearClip,farClip,aspect,orthographicSize;public Rect rect;public int cullingMask,width,height;public Vector3 position,bodyLocalPosition;public Quaternion rotation,bodyLocalRotation;}
    static readonly Dictionary<Mesh,MeshRow> meshCache=new Dictionary<Mesh,MeshRow>();
    static void Need(bool value,string reason){if(!value)throw new InvalidOperationException("City QA vehicle: "+reason);}
    static string Sha(byte[] data){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();}
    static string TextSha(string data)=>Sha(Encoding.UTF8.GetBytes(data));
    static string PathOf(Transform root,Transform child)
    {var parts=new List<string>();for(var p=child;p!=null&&p!=root;p=p.parent)parts.Add(p.name+"#"+p.GetSiblingIndex());parts.Reverse();return string.Join("/",parts);}
    static Mesh MeshOf(Renderer renderer)
    {if(renderer is SkinnedMeshRenderer skin)return skin.sharedMesh;return renderer.TryGetComponent<MeshFilter>(out var filter)?filter.sharedMesh:null;}
    // Read-only provenance from the actual gameplay owner's private Patch list.
    // Names never authorize geometry; exact renderer/mesh/filter/material references do.
    static Dictionary<Renderer,string> OwnedRainBeads(PrototypeCarController car,Transform selected,HashSet<Mesh> sourceMeshes)
    {
        var result=new Dictionary<Renderer,string>();const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        foreach(var owner in car.GetComponents<NeonVehicleRainBeads>())
        {
            var type=typeof(NeonVehicleRainBeads);var field=type.GetField("patches",flags);var chassis=type.GetField("chassis",flags);var waterField=type.GetField("water",flags);
            Need(field!=null&&chassis!=null&&waterField!=null,"rain owner private provenance fields missing");
            var patches=field.GetValue(owner) as IEnumerable;Need(patches!=null,"rain owner patch inventory missing");
            foreach(var patch in patches)
            {
                var patchType=patch.GetType();var filter=patchType.GetField("filter",flags).GetValue(patch) as MeshFilter;var original=patchType.GetField("source",flags).GetValue(patch) as Renderer;var droplets=patchType.GetField("droplets",flags).GetValue(patch) as Renderer;var mesh=patchType.GetField("mesh",flags).GetValue(patch) as Mesh;var water=waterField.GetValue(owner) as Material;
                Need((chassis.GetValue(owner) as Transform)==car.transform&&filter!=null&&original!=null&&droplets!=null&&mesh!=null&&water!=null,"rain owner source/renderer/mesh/material absent");
                Need(filter.transform.IsChildOf(selected)&&filter.GetComponent<Renderer>()==original&&sourceMeshes.Contains(filter.sharedMesh),"rain patch source is outside actual original selected mesh set");
                Need(droplets.transform.parent==filter.transform&&MeshOf(droplets)==mesh&&droplets.TryGetComponent<MeshFilter>(out var generatedFilter)&&generatedFilter.sharedMesh==mesh,"rain patch renderer/mesh/filter-parent references changed");
                var materials=droplets.sharedMaterials;Need(materials.Length==1&&materials[0]==water,"rain patch does not use its actual owner water material");
                Need(!result.ContainsKey(droplets),"rain patch renderer claimed twice");result.Add(droplets,PathOf(selected,filter.transform));
            }
        }
        return result;
    }
    // Observe ordinary Start/Update/FixedUpdate completion before a QA camera
    // freezes this existing car. No profile loads/setters or private callbacks.
    public static IEnumerator AwaitNormalStockStartup(PrototypeCarController car,double deadline)
    {
        Need(car!=null&&NeonCityQaPlayerPrefs.Isolated&&NeonCityQaPlayerPrefs.LaunchValid,"protected normal stock startup required");
        int firstFrame=Time.frameCount;long firstStep=car.PhysicsStepIndex;
        while(true)
        {
            Need(car!=null&&Time.realtimeSinceStartupAsDouble<deadline,"normal stock Start/profile/fixed-step readiness timeout");
            var selection=car.GetComponent<VillaVehicleSelection>();var profile=car.GetComponent<NeonTuningProfile>();
            if(Time.frameCount>=firstFrame+2&&car.PhysicsStepIndex>=firstStep+2&&!NeonWorldLoading.IsLoading&&Time.timeScale>0&&car.isActiveAndEnabled&&selection!=null&&profile!=null&&profile.isActiveAndEnabled&&selection.ActiveVehicleId==NeonCityQaPlayerPrefs.VehicleId&&profile.VehicleId==selection.ActiveVehicleId)yield break;
            yield return null;
        }
    }
    static MeshRow Describe(Mesh mesh)
    {
        if(meshCache.TryGetValue(mesh,out var cached))return cached;
        var row=new MeshRow{name=mesh.name,vertices=mesh.vertexCount,submeshes=mesh.subMeshCount,readable=mesh.isReadable};
        using(var bytes=new MemoryStream())using(var writer=new BinaryWriter(bytes))
        {
            writer.Write(mesh.name);writer.Write(mesh.vertexCount);writer.Write(mesh.subMeshCount);var b=mesh.bounds;
            foreach(float value in new[]{b.center.x,b.center.y,b.center.z,b.extents.x,b.extents.y,b.extents.z})writer.Write(value);
            foreach(var attribute in mesh.GetVertexAttributes()){writer.Write((int)attribute.attribute);writer.Write((int)attribute.format);writer.Write(attribute.dimension);writer.Write(attribute.stream);}
            for(int i=0;i<mesh.subMeshCount;i++){writer.Write((int)mesh.GetTopology(i));writer.Write(mesh.GetIndexCount(i));writer.Write(mesh.GetIndexStart(i));writer.Write(mesh.GetBaseVertex(i));if(mesh.GetTopology(i)==MeshTopology.Triangles)row.triangles+=(long)mesh.GetIndexCount(i)/3;}
            writer.Flush();row.descriptorSha256=Sha(bytes.ToArray());
        }
        if(mesh.isReadable)
        {
            using(var bytes=new MemoryStream())using(var writer=new BinaryWriter(bytes))
            {
                writer.Write(row.descriptorSha256);
                foreach(var p in mesh.vertices){writer.Write(p.x);writer.Write(p.y);writer.Write(p.z);}
                foreach(var p in mesh.normals){writer.Write(p.x);writer.Write(p.y);writer.Write(p.z);}
                foreach(var p in mesh.tangents){writer.Write(p.x);writer.Write(p.y);writer.Write(p.z);writer.Write(p.w);}
                foreach(var p in mesh.colors){writer.Write(p.r);writer.Write(p.g);writer.Write(p.b);writer.Write(p.a);}
                var uv=new List<Vector4>();for(int channel=0;channel<8;channel++){mesh.GetUVs(channel,uv);writer.Write(channel);writer.Write(uv.Count);foreach(var p in uv){writer.Write(p.x);writer.Write(p.y);writer.Write(p.z);writer.Write(p.w);}}
                for(int i=0;i<mesh.subMeshCount;i++)foreach(int index in mesh.GetIndices(i,true))writer.Write(index);
                writer.Flush();row.readableGeometrySha256=Sha(bytes.ToArray());
            }
        }
        meshCache.Add(mesh,row);return row;
    }
    static RendererRow RendererOf(Transform root,Renderer renderer,HashSet<Mesh> source)
    {
        var mesh=MeshOf(renderer);var row=new RendererRow{path=PathOf(root,renderer.transform),type=renderer.GetType().Name,enabled=renderer.enabled,active=renderer.gameObject.activeInHierarchy,forceRenderingOff=renderer.forceRenderingOff};
        if(mesh!=null){var proof=Describe(mesh);row.mesh=mesh.name;row.meshDescriptorSha256=proof.descriptorSha256;row.triangles=proof.triangles;row.sourceMeshReference=source.Contains(mesh);}
        var materials=renderer.sharedMaterials;row.materials=new string[materials.Length];row.shaders=new string[materials.Length];
        for(int i=0;i<materials.Length;i++){var material=materials[i];row.materials[i]=material!=null?material.name:null;var shader=material!=null?material.shader:null;row.shaders[i]=shader!=null?shader.name:null;}
        return row;
    }
    public static Snapshot Capture(PrototypeCarController car,Camera camera)
    {
        Need(car!=null,"production controller missing");var selection=car.GetComponent<VillaVehicleSelection>();var profile=car.GetComponent<NeonTuningProfile>();var tuning=car.GetComponent<VehicleTuning>();var body=car.GetComponent<Rigidbody>();
        Need(selection!=null&&profile!=null&&tuning!=null&&body!=null,"production selection/tuning/body missing");
        var s=new Snapshot{utc=DateTime.UtcNow.ToString("o"),frame=Time.frameCount,vehicleId=selection.ActiveVehicleId,isolated=NeonCityQaPlayerPrefs.Isolated,launchValid=NeonCityQaPlayerPrefs.LaunchValid};
        s.resource=VillaVehicleSelection.ResourcePath(s.vehicleId);var source=Resources.Load<GameObject>(s.resource);Need(source!=null,"selected source prefab unavailable");
        var selected=car.transform.Find("Selected car - "+s.vehicleId);Need(selected!=null,"selected instantiated body missing");
        var sourceMeshes=new HashSet<Mesh>();var sourceRows=new List<string>();
        foreach(var renderer in source.GetComponentsInChildren<Renderer>(true))
        {s.sourceRenderers++;var mesh=MeshOf(renderer);if(mesh==null)continue;sourceMeshes.Add(mesh);s.sourceRendererTriangles+=Describe(mesh).triangles;sourceRows.Add(JsonUtility.ToJson(RendererOf(source.transform,renderer,sourceMeshes)));}
        Need(sourceMeshes.Count>0,"source mesh proof empty");s.sourceUniqueMeshes=sourceMeshes.Count;s.sourceAllMeshesReadable=true;
        var meshRows=new List<string>();var geometryRows=new List<string>();foreach(var mesh in sourceMeshes){var row=Describe(mesh);s.sourceMeshes.Add(row);meshRows.Add(row.descriptorSha256);geometryRows.Add(row.readableGeometrySha256??"UNREADABLE:"+row.descriptorSha256);s.sourceAllMeshesReadable&=row.readable;}
        meshRows.Sort(StringComparer.Ordinal);geometryRows.Sort(StringComparer.Ordinal);sourceRows.Sort(StringComparer.Ordinal);s.sourceMeshDescriptorSha256=TextSha(string.Join("\n",meshRows));s.sourceReadableGeometrySha256=TextSha(string.Join("\n",geometryRows));s.sourceRendererInventorySha256=TextSha(string.Join("\n",sourceRows));
        s.meshFingerprintScope="Complete original Resources sharedMesh set plus exact gameplay NeonVehicleRainBeads private Patch renderer/mesh/source-filter/parent/water-material references for additional selected geometry; every renderer remains inventoried; descriptor includes layout/bounds/topology/index counts. Readable source meshes additionally hash positions/normals/tangents/colors/all8UV channels/all draw indices, cached once outside timings; unreadable meshes are explicitly marked, not claimed as content hashes.";
        s.sourceMeshReferencesVerified=true;var actualSource=new HashSet<Mesh>();var stableRows=new List<string>();var visibilityRows=new List<string>();var allVisibilityRows=new List<string>();var ownedVisibilityRows=new List<string>();var rainOwners=OwnedRainBeads(car,selected,sourceMeshes);
        foreach(var renderer in selected.GetComponentsInChildren<Renderer>(true))
        {
            var row=RendererOf(selected,renderer,sourceMeshes);
            if(!row.sourceMeshReference&&rainOwners.TryGetValue(renderer,out var rainSource)){row.ownedRainBeadMeshReference=true;row.generatedOwner=typeof(NeonVehicleRainBeads).FullName;row.generatedSourcePath=rainSource;s.selectedOwnedRainRenderers++;}
            s.selectedRendererRows.Add(row);s.selectedRenderers++;s.selectedRendererTriangles+=row.triangles;
            string visibleRow=row.path+"|"+row.enabled+"|"+row.active+"|"+row.forceRenderingOff;allVisibilityRows.Add(visibleRow);
            if(row.sourceMeshReference)visibilityRows.Add(visibleRow);else if(row.ownedRainBeadMeshReference)ownedVisibilityRows.Add(visibleRow);
            if(row.sourceMeshReference&&row.enabled&&row.active&&!row.forceRenderingOff){s.selectedActiveSourceRenderers++;s.selectedActiveSourceRendererTriangles+=row.triangles;}
            if(row.enabled&&row.active&&!row.forceRenderingOff){s.selectedActiveRenderers++;s.selectedActiveRendererTriangles+=row.triangles;}
            var mesh=MeshOf(renderer);if(mesh!=null){s.sourceMeshReferencesVerified&=row.sourceMeshReference||row.ownedRainBeadMeshReference;if(row.sourceMeshReference)actualSource.Add(mesh);}
            // Visibility is checked separately: pure-world Green intentionally hides
            // the complete original car, while retaining the same source geometry.
            stableRows.Add(row.path+"|"+row.type+"|"+row.meshDescriptorSha256+"|"+string.Join(";",row.materials)+"|"+string.Join(";",row.shaders)+"|"+row.ownedRainBeadMeshReference+"|"+row.generatedOwner+"|"+row.generatedSourcePath);
        }
        var actualMeshRows=new List<string>();foreach(var mesh in actualSource)actualMeshRows.Add(Describe(mesh).descriptorSha256);actualMeshRows.Sort(StringComparer.Ordinal);s.actualSourceMeshDescriptorSha256=TextSha(string.Join("\n",actualMeshRows));
        stableRows.Sort(StringComparer.Ordinal);visibilityRows.Sort(StringComparer.Ordinal);s.selectedRendererInventorySha256=TextSha(string.Join("\n",stableRows));s.selectedRendererVisibilitySha256=TextSha(string.Join("\n",visibilityRows));allVisibilityRows.Sort(StringComparer.Ordinal);ownedVisibilityRows.Sort(StringComparer.Ordinal);s.selectedAllRendererVisibilitySha256=TextSha(string.Join("\n",allVisibilityRows));s.selectedOwnedRainRendererVisibilitySha256=TextSha(string.Join("\n",ownedVisibilityRows));s.selectedRendererVisibilityScope="Original source-mesh renderer mask only; all selected renderer states remain in rows/all-mask, owned rain visibility separately recorded and may change with normal weather";
        foreach(var renderer in car.GetComponentsInChildren<Renderer>(true)){s.allVehicleRenderers++;if(renderer.enabled&&renderer.gameObject.activeInHierarchy&&!renderer.forceRenderingOff){s.allVehicleActiveRenderers++;var mesh=MeshOf(renderer);if(mesh!=null)s.allVehicleActiveRendererTriangles+=Describe(mesh).triangles;}}
        s.savedLevels=new int[NeonTuningProfile.CategoryCount];s.currentLevels=new int[s.savedLevels.Length];s.profileVehicleId=profile.VehicleId;s.savedPowertrainMigrated=profile.SavedPowertrainMigrated;s.stock=s.profileVehicleId==s.vehicleId&&!s.savedPowertrainMigrated&&!profile.CurrentPowertrainMigrated;
        for(int i=0;i<s.savedLevels.Length;i++){s.savedLevels[i]=profile.GetSavedLevel(i);s.currentLevels[i]=profile.GetLevel(i);int value=NeonTuningProfile.DefaultLevel(s.vehicleId,i);s.stock&=s.savedLevels[i]==value&&s.currentLevels[i]==value;}
        s.engine=tuning.EngineLevel;s.transmission=tuning.TransmissionLevel;s.tires=tuning.TireLevel;s.nitro=tuning.NitroLevel;s.gearCount=tuning.GearCount;
        s.stock&=s.engine==0&&s.transmission==0&&s.tires==0&&s.nitro==0&&s.gearCount==6;
        s.powertrainMigrated=profile.CurrentPowertrainMigrated;s.componentPowertrain=car.AppliedPowertrainSetup.HasValue;s.powertrainPending=car.PowertrainChangePending;s.drivetrainPending=car.DrivetrainChangePending;
        s.handling=car.CurrentHandlingMode.ToString();s.drivetrain=car.CurrentDrivetrain.ToString();s.requestedDrivetrain=car.RequestedDrivetrain.ToString();s.stock&=s.handling=="Sport"&&s.drivetrain==PrototypeCarController.StockDrivetrainForVehicle(s.vehicleId).ToString()&&s.requestedDrivetrain==s.drivetrain&&!s.componentPowertrain&&!s.powertrainPending&&!s.drivetrainPending;
        var assist=car.GetComponent<VehicleAssistSystem>();s.espEnabled=assist!=null&&assist.EspEnabled;s.tcsEnabled=assist!=null&&assist.TcsEnabled;s.absEnabled=car.absEnabled;s.manualTransmission=car.ManualTransmission;s.engineRunning=car.EngineRunning;s.stock&=s.espEnabled&&s.tcsEnabled&&s.absEnabled&&!s.manualTransmission&&s.engineRunning;
        s.mass=body.mass;s.brakeTorque=car.brakeTorque;s.centerOfMass=body.centerOfMass;
        // OnDisable restores the production authored value. FixedUpdate applies
        // the existing stock0.20 loss policy. Neither state is a configuration
        // change: hash the actual controller's authored source and the policy,
        // retain and strictly verify every actual applied value separately.
        s.controllerEnabled=car.enabled;s.controllerActiveInHierarchy=car.gameObject.activeInHierarchy;s.controllerActiveAndEnabled=car.isActiveAndEnabled;s.physicsStepIndex=car.PhysicsStepIndex;
        s.stockWheelDampingMultiplier=StockWheelDampingMultiplier;s.dampingPolicy=DampingPolicyId;s.dampingPolicyVerified=!s.controllerActiveAndEnabled||s.physicsStepIndex>0;
        var configurationWheels=new List<WheelConfig>();
        foreach(var wheel in car.wheels){Need(wheel!=null&&wheel.collider!=null,"wheel collider absent");var w=wheel.collider;var sp=w.suspensionSpring;var f=w.forwardFriction;var side=w.sidewaysFriction;var row=new WheelRow{path=PathOf(car.transform,w.transform),localPosition=w.transform.localPosition,localRotation=w.transform.localRotation,scale=w.transform.localScale,center=w.center,radius=w.radius,mass=w.mass,suspensionDistance=w.suspensionDistance,wheelDampingRate=w.wheelDampingRate,spring=sp.spring,damper=sp.damper,springTarget=sp.targetPosition,forwardPeakSlip=f.extremumSlip,forwardPeak=f.extremumValue,forwardSlideSlip=f.asymptoteSlip,forwardSlide=f.asymptoteValue,forwardStiffness=f.stiffness,sidePeakSlip=side.extremumSlip,sidePeak=side.extremumValue,sideSlideSlip=side.asymptoteSlip,sideSlide=side.asymptoteValue,sideStiffness=side.stiffness,steering=wheel.steering,driven=wheel.driven};row.authoredWheelDampingRate=car.OriginalWheelDamping(w);row.expectedWheelDampingRate=s.controllerActiveAndEnabled?Mathf.Max(.001f,row.authoredWheelDampingRate*StockWheelDampingMultiplier):row.authoredWheelDampingRate;row.dampingMatchesControllerState=!float.IsNaN(row.authoredWheelDampingRate)&&!float.IsInfinity(row.authoredWheelDampingRate)&&row.authoredWheelDampingRate>=0&&row.wheelDampingRate==row.expectedWheelDampingRate;s.dampingPolicyVerified&=row.dampingMatchesControllerState;s.wheels.Add(row);configurationWheels.Add(new WheelConfig{path=row.path,localPosition=row.localPosition,localRotation=row.localRotation,localScale=row.scale,center=row.center,radius=row.radius,mass=row.mass,suspensionDistance=row.suspensionDistance,wheelDampingRate=row.authoredWheelDampingRate,spring=row.spring,damper=row.damper,springTarget=row.springTarget,steering=row.steering,driven=row.driven});}
        var porscheVisuals=selected.GetComponent<PorscheGt3RsVisuals>();s.boundWheels=porscheVisuals!=null?porscheVisuals.BoundWheelCount:0;
        var loadout=new StringBuilder();loadout.Append(s.vehicleId).Append('|').Append(s.handling).Append('|').Append(s.drivetrain).Append('|').Append(s.requestedDrivetrain).Append('|').Append(s.componentPowertrain).Append('|').Append(s.powertrainPending).Append('|').Append(s.drivetrainPending).Append('|').Append(s.espEnabled).Append('|').Append(s.tcsEnabled).Append('|').Append(s.absEnabled).Append('|').Append(s.manualTransmission).Append('|').Append(s.engineRunning);foreach(int v in s.savedLevels)loadout.Append('|').Append(v);foreach(int v in s.currentLevels)loadout.Append('|').Append(v);foreach(int v in new[]{s.engine,s.transmission,s.tires,s.nitro,s.gearCount})loadout.Append('|').Append(v);s.loadoutSha256=TextSha(loadout.ToString());
        // Serialize floats as their roundtrip JSON values; body/world pose and
        // wheel visual spin are intentionally outside the invariant config hash.
        s.physicsSha256=TextSha(JsonUtility.ToJson(car.CurrentVehicleProfile)+"|"+JsonUtility.ToJson(new PhysicsRows{mass=body.mass,brake=car.brakeTorque,linearDamping=body.linearDamping,angularDamping=body.angularDamping,stockWheelDampingMultiplier=StockWheelDampingMultiplier,center=body.centerOfMass,wheels=configurationWheels}));
        if(camera!=null){s.camera=new CameraRow{name=camera.name,enabled=camera.enabled,active=camera.gameObject.activeInHierarchy,orthographic=camera.orthographic,targetTexture=camera.targetTexture!=null,allowDynamicResolution=camera.allowDynamicResolution,fov=camera.fieldOfView,nearClip=camera.nearClipPlane,farClip=camera.farClipPlane,aspect=camera.aspect,orthographicSize=camera.orthographicSize,rect=camera.rect,cullingMask=camera.cullingMask,width=Screen.width,height=Screen.height,position=camera.transform.position,rotation=camera.transform.rotation,bodyLocalPosition=car.transform.InverseTransformPoint(camera.transform.position),bodyLocalRotation=Quaternion.Inverse(car.transform.rotation)*camera.transform.rotation};s.cameraDescriptorSha256=TextSha(JsonUtility.ToJson(s.camera));}
        s.memoryReads=NeonCityQaPlayerPrefs.MemoryReads;s.memoryWrites=NeonCityQaPlayerPrefs.MemoryWrites;s.forwardedPreferenceCalls=NeonCityQaPlayerPrefs.ForwardedCalls;return s;
    }
    [Serializable] sealed class WheelConfig{public string path;public Vector3 localPosition,localScale,center;public Quaternion localRotation;public float radius,mass,suspensionDistance,wheelDampingRate,spring,damper,springTarget;public bool steering,driven;}
    [Serializable] sealed class PhysicsRows{public float mass,brake,linearDamping,angularDamping,stockWheelDampingMultiplier;public Vector3 center;public List<WheelConfig> wheels;}
    public static void AssertStock(Snapshot s,bool visible)
    {AssertInitializedStock(s,visible,true);}
    public static void AssertInitializedStock(Snapshot s,bool visible,bool requireNativeFramebuffer)
    {
        Need(s!=null&&s.isolated&&s.launchValid&&s.forwardedPreferenceCalls==0,"process preference isolation incomplete");
        Need(s.vehicleId==NeonCityQaPlayerPrefs.VehicleId&&s.stock,"actual stock Porsche loadout differs");
        Need(s.dampingPolicy==DampingPolicyId&&s.stockWheelDampingMultiplier==StockWheelDampingMultiplier&&s.dampingPolicyVerified,"actual applied wheel damping does not match the authored source/current controller phase; active controllers must complete a native fixed step");
        Need(s.sourceMeshReferencesVerified&&s.sourceUniqueMeshes>0&&s.selectedRenderers>0&&s.sourceRendererTriangles>0&&s.selectedRendererTriangles>0&&s.boundWheels==4,"source mesh or four-wheel binding proof incomplete");
        Need(s.actualSourceMeshDescriptorSha256==s.sourceMeshDescriptorSha256,"actual selected body does not contain the complete source mesh set");
        if(visible)Need(s.selectedActiveSourceRenderers>0&&s.selectedActiveSourceRendererTriangles>0,"required visible original Porsche source body was hidden");
        Need(s.wheels.Count==4&&s.camera!=null&&s.camera.enabled&&s.camera.active&&!s.camera.targetTexture,"actual wheel/camera descriptor unavailable");
        if(requireNativeFramebuffer)Need(s.camera.width==1920&&s.camera.height==1080,"native1080 framebuffer descriptor unavailable");
    }
    public static void AssertSameConfig(Snapshot before,Snapshot after,bool visible)
    {AssertSameInitializedConfig(before,after,visible,true);}
    public static void AssertSameInitializedConfig(Snapshot before,Snapshot after,bool visible,bool requireNativeFramebuffer)
    {
        AssertInitializedStock(after,visible,requireNativeFramebuffer);Need(before!=null,"initial vehicle witness missing");
        Need(before.vehicleId==after.vehicleId&&before.sourceMeshDescriptorSha256==after.sourceMeshDescriptorSha256&&before.sourceReadableGeometrySha256==after.sourceReadableGeometrySha256&&before.selectedRendererInventorySha256==after.selectedRendererInventorySha256&&before.loadoutSha256==after.loadoutSha256&&before.physicsSha256==after.physicsSha256,"vehicle geometry/loadout/physics changed between witnesses");
        if(visible)Need(before.selectedRendererVisibilitySha256==after.selectedRendererVisibilitySha256,"visible source renderer inventory changed");
    }
    public static void AssertCameraConfig(Snapshot before,Snapshot after)
    {
        var a=before?.camera;var b=after?.camera;Need(a!=null&&b!=null,"camera config witness missing");
        Need(a.enabled==b.enabled&&a.active==b.active&&a.orthographic==b.orthographic&&a.targetTexture==b.targetTexture&&a.allowDynamicResolution==b.allowDynamicResolution&&a.fov==b.fov&&a.nearClip==b.nearClip&&a.farClip==b.farClip&&a.aspect==b.aspect&&a.rect==b.rect&&a.cullingMask==b.cullingMask&&a.width==b.width&&a.height==b.height,"actual camera lens/framebuffer/config changed");
    }
}

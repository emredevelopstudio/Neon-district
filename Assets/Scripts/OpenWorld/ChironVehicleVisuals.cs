using System;
using System.Collections.Generic;
using UnityEngine;

// Bound only to the normalized CIORBYN Chiron prefab, never to parked neighbours.
public sealed class ChironVehicleVisuals : MonoBehaviour
{
    sealed class Wheel {
        public NeonWheelVisualPose pose; public WheelCollider collider; public Transform steer, roll; public Vector3 rest; public float angle; }
    readonly List<Wheel> wheels = new List<Wheel>();
    readonly List<Material> materials = new List<Material>();
    readonly Dictionary<Renderer, Material[]> lamps = new Dictionary<Renderer, Material[]>();
    readonly Dictionary<Material,bool> signalLeft = new Dictionary<Material,bool>();
    readonly List<Mesh> signalMeshes = new List<Mesh>();
    int lastLampBits=-1;
    PrototypeCarController car;
    NeonVehicleLightingSystem lights;
    Transform steering, needle, spoiler;
    Quaternion steeringRest, needleRest, spoilerRest;
    TextMesh digital, rpmText, centerSpeed, gearText;
    float wheelAngle, spoilerAngle;
    public bool Ready => wheels.Count == 4 && steering != null && needle != null;
    public int DisplayedSpeed { get; private set; }
    public string DisplayedGear { get; private set; }
    public float DisplayedRpm { get; private set; }

    public void Configure(PrototypeCarController controller)
    {
        if (car != null || controller == null) return;
        car = controller;
        lights = car.GetComponent<NeonVehicleLightingSystem>();
        steering = Find("steering_Pivot"); needle = Find("speedo_Pivot"); spoiler = Find("spoiler_Pivot");
        if (steering != null) steeringRest = steering.localRotation;
        if (needle != null) needleRest = needle.localRotation;
        if (spoiler != null) spoilerRest = spoiler.localRotation;
        var available = new List<Transform>();
        foreach (string n in new[] { "wheel_lf", "wheel_rf", "wheel_lb", "wheel_rb" })
        { Transform t = Find(n); if (t != null) available.Add(t); }
        if (available.Count != 4 || car.wheels == null || car.wheels.Length != 4) return;
        foreach (var wheel in car.wheels)
        {
            if (wheel?.collider == null) continue;
            Transform match = null; float best = float.PositiveInfinity;
            foreach (Transform t in available)
            {
                float distance = (t.position - wheel.collider.transform.TransformPoint(wheel.collider.center)).sqrMagnitude;
                if (distance < best) { best = distance; match = t; }
            }
            if (match == null || best > 1.2f) continue;
            available.Remove(match);
            string suffix = match.name.Substring(6);
            var steer = new GameObject("Chiron suspension " + suffix).transform;
            steer.SetParent(transform, false); steer.position = match.position;
            var roll = new GameObject("Chiron rolling " + suffix).transform;
            roll.SetParent(steer, false);
            match.SetParent(roll, true);
            var hub = Find("hub_" + suffix);
            if (hub != null) hub.SetParent(steer, true);
            wheels.Add(new Wheel { collider = wheel.collider, steer = steer, roll = roll, rest = steer.localPosition });
        }
        if (needle != null)
        {
            // Both displays sit alongside the original central 500 km/h dial.
            var point = transform.InverseTransformPoint(needle.position);
            digital = MakeText("Chiron live speed and gear", point + new Vector3(.125f, -.008f, -.028f), .0038f);
            rpmText = MakeText("Chiron live engine rpm", point + new Vector3(-.126f, -.008f, -.028f), .0032f);
            centerSpeed = MakeText("Chiron central live speed", point + new Vector3(0,-.035f,-.014f), .0018f, .052f, .020f);
            gearText = MakeText("Chiron central live gear", point + new Vector3(0,.034f,-.014f), .0017f, .032f, .020f);
        }
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            if (r.name != "headlights" && r.name != "drl" && r.name != "brakelights" && r.name != "taillights" &&
                r.name != "turnlights_f" && r.name != "turnlights_r" && r.name != "interiorlights") continue;
            if(r.name.StartsWith("turnlights")&&SplitOriginalSignals(r))continue;
            var copies = r.materials; lamps.Add(r, copies);
            foreach (Material mat in copies) { mat.EnableKeyword("_EMISSION"); materials.Add(mat); }
        }
        UpdateReadings(car.SpeedKmh, car.EngineRpm, car.GearLabel);
    }
    bool SplitOriginalSignals(Renderer renderer)
    {
        var filter=renderer.GetComponent<MeshFilter>();var source=filter!=null?filter.sharedMesh:null;
        if(source==null||!source.isReadable)return false;
        var vertices=source.vertices;var sourceMaterials=renderer.sharedMaterials;
        var matrix=car.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
        var sides=new List<int>[2,source.subMeshCount];int left=0,right=0;
        for(int sub=0;sub<source.subMeshCount;sub++)
        {
            sides[0,sub]=new List<int>();sides[1,sub]=new List<int>();
            var indices=source.GetTriangles(sub);
            for(int k=0;k+2<indices.Length;k+=3)
            {
                Vector3 p=matrix.MultiplyPoint3x4((vertices[indices[k]]+vertices[indices[k+1]]+vertices[indices[k+2]])/3f);int side=p.x<0?0:1;
                sides[side,sub].Add(indices[k]);sides[side,sub].Add(indices[k+1]);sides[side,sub].Add(indices[k+2]);if(side==0)left++;else right++;
            }
        }
        if(left==0||right==0)return false;
        for(int side=0;side<2;side++)
        {
            var mesh=Instantiate(source);mesh.name=renderer.name+" original "+(side==0?"left":"right");
            for(int sub=0;sub<source.subMeshCount;sub++)mesh.SetTriangles(sides[side,sub],sub);mesh.RecalculateBounds();signalMeshes.Add(mesh);
            var node=new GameObject(renderer.name);node.transform.SetParent(filter.transform,false);node.AddComponent<MeshFilter>().sharedMesh=mesh;
            var target=node.AddComponent<MeshRenderer>();var copies=new Material[sourceMaterials.Length];
            for(int i=0;i<copies.Length;i++)
            {
                if(sourceMaterials[i]==null)continue;var copy=new Material(sourceMaterials[i]);copy.EnableKeyword("_EMISSION");copies[i]=copy;materials.Add(copy);signalLeft.Add(copy,side==0);
            }
            target.sharedMaterials=copies;target.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;target.receiveShadows=false;lamps.Add(target,copies);
        }
        renderer.enabled=false;return true;
    }
    Transform Find(string name)
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }
    TextMesh MakeText(string name, Vector3 point, float size, float width=.115f, float height=.082f)
    {
        var node = new GameObject(name); node.transform.SetParent(transform, false);
        node.transform.localPosition = point;
        node.transform.localRotation = Quaternion.Euler(15f, 0, 0);
        var screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
        screen.name = name + " dark display";
        var displayCollider = screen.GetComponent<Collider>();
        displayCollider.enabled = false;
        Destroy(displayCollider);
        screen.transform.SetParent(node.transform, false);
        screen.transform.localPosition = Vector3.forward * .002f;
        screen.transform.localScale = new Vector3(width,height,1);
        // Shader.Find can return null in a player when a shader is stripped.
        // The imported Chiron's serialized materials keep their shader in the
        // build, so use one of those as a fallback and never abort car selection.
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
        {
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                Material source = renderer.sharedMaterial;
                if (source != null && source.shader != null) { shader = source.shader; break; }
            }
        }
        if (shader != null)
        {
            var material = new Material(shader);
            material.SetColor("_BaseColor",new Color(.004f,.008f,.014f)); material.SetFloat("_Cull",0);
            materials.Add(material); screen.GetComponent<Renderer>().sharedMaterial=material;
        }
        else Destroy(screen);
        var text = node.AddComponent<TextMesh>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.GetComponent<Renderer>().sharedMaterial = text.font.material;
        text.fontSize = 64; text.characterSize = size;
        text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center;
        text.color = new Color(.78f,.9f,1f); text.lineSpacing = .8f;
        return text;
    }
    public void UpdateReadings(float speedKmh, float rpm, string gear)
    {
        DisplayedSpeed = Mathf.Clamp(Mathf.RoundToInt(Mathf.Abs(speedKmh)), 0, 500);
        DisplayedRpm = Mathf.Clamp(rpm, 0, 8000);
        DisplayedGear = gear;
        if (digital != null) digital.text = DisplayedSpeed + "\nkm/h";
        if (rpmText != null) rpmText.text = Mathf.RoundToInt(DisplayedRpm) + "\nrpm";
        if (centerSpeed != null) centerSpeed.text = DisplayedSpeed.ToString();
        if (gearText != null) gearText.text = gear;
        if (needle != null) needle.localRotation = needleRest * Quaternion.AngleAxis(-DisplayedSpeed * 270f / 500f, Vector3.up);
    }
    void LateUpdate()
    {
        if (car == null) return;
        foreach (var wheel in wheels)
        {
            if (wheel.collider == null) continue;
            if (wheel.pose == null) wheel.pose = new NeonWheelVisualPose(wheel.collider, wheel.steer, wheel.roll);
            wheel.pose.Update();
        }
        wheelAngle = Mathf.Lerp(wheelAngle, -car.SteeringAngle * 12f, 1f - Mathf.Exp(-18f * Time.deltaTime));
        if (steering != null) steering.localRotation = steeringRest * Quaternion.AngleAxis(wheelAngle, Vector3.up);
        UpdateReadings(car.SpeedKmh, car.EngineRpm, car.GearLabel);
        float target = car.BrakeInput && car.SpeedKmh > 70 ? 38f : car.SpeedKmh > 120 ? 12f : 0f;
        spoilerAngle = Mathf.MoveTowards(spoilerAngle, target, Time.deltaTime * 30f);
        if (spoiler != null) spoiler.localRotation = spoilerRest * Quaternion.AngleAxis(spoilerAngle, Vector3.right);
        bool head = lights != null && lights.PositionLightsOn;
        bool blink=NeonVehicleLightProfile.BlinkOn;
        int bits=(head?1:0)|(car.EngineRunning?2:0)|(lights!=null&&lights.FrontLightsOn?4:0)|
            (lights!=null&&lights.DaytimeRunningLightsOn?8:0)|(lights!=null&&lights.ParkingLightsOn?16:0)|
            (lights!=null&&lights.BrakeLightsOn?32:0)|(lights!=null&&blink&&lights.LeftIndicatorOn?64:0)|
            (lights!=null&&blink&&lights.RightIndicatorOn?128:0)|(lights!=null&&lights.HighBeamOn?256:0);
        if(bits==lastLampBits)return;lastLampBits=bits;
        foreach (var pair in lamps)
        {
            bool indicator = pair.Key.name.StartsWith("turnlights");
            foreach (Material mat in pair.Value)
            {
                if(mat==null)continue;
                Color emission = Color.black;
                if (pair.Key.name == "headlights") emission = lights != null && lights.FrontLightsOn ? new Color(1f,1f,.98f)*(lights.HighBeamOn?3.2f:2.2f) : Color.black;
                if (pair.Key.name == "drl") emission = lights != null && (lights.DaytimeRunningLightsOn || lights.PositionLightsOn) ? new Color(.98f,.975f,.95f) * (lights.ParkingLightsOn ? .22f : lights.DaytimeRunningLightsOn ? .8f : .4f) : Color.black;
                if (pair.Key.name == "taillights") emission = head ? Color.red * .8f : Color.black;
                if (pair.Key.name == "brakelights") emission = lights != null && lights.BrakeLightsOn ? Color.red * 3f : Color.black;
                if (pair.Key.name == "interiorlights") emission = car.EngineRunning ? new Color(.35f,.52f,.8f) : Color.black;
                if (indicator && lights != null && NeonVehicleLightProfile.BlinkOn)
                {
                    bool left = signalLeft.TryGetValue(mat,out bool measuredLeft)?measuredLeft:
                        mat.name.ToLowerInvariant().Contains(" lf") || mat.name.ToLowerInvariant().Contains(" lr");
                    if ((left && lights.LeftIndicatorOn) || (!left && lights.RightIndicatorOn)) emission = new Color(3f,.6f,0);
                }
                mat.SetColor("_EmissionColor", emission);
            }
        }
    }
    void OnDestroy() { foreach (Material mat in materials) if (mat != null) Destroy(mat);foreach(var mesh in signalMeshes)if(mesh!=null)Destroy(mesh); }
}

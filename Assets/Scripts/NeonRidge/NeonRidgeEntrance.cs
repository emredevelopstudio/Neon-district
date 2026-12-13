using System.Collections.Generic;
using UnityEngine;

/// <summary>Small access apron at the current phase-5A road-grid connection.</summary>
public sealed class NeonRidgeEntrance : MonoBehaviour
{
    public static readonly Vector3 Center = new Vector3(2014f, 0f, 650f);
    private static readonly Vector3 GateCenter = new Vector3(2018f, 3.7f, 650f);
    private static readonly Vector3 GateSafetyHalfExtents = new Vector3(.65f, 3.9f, 6.3f);
    private readonly List<Material> ownedMaterials = new List<Material>();
    private Transform leftArm, rightArm;
    private BoxCollider leftArmCollider, rightArmCollider;
    private bool gateBuilt, sessionOpen;
    private float gateAngle;
    public bool BarrierClosed => leftArmCollider != null && rightArmCollider != null && leftArmCollider.enabled && rightArmCollider.enabled;
    public bool BarrierFullyOpen => gateBuilt && gateAngle >= 89.99f && !BarrierClosed;
    public void Build(Material asphalt)
    {
        var road = asphalt != null ? asphalt : NewMaterial(new Color(.16f,.17f,.18f));
        var steel = NewMaterial(new Color(.18f,.2f,.22f));
        var paint = NewMaterial(new Color(.85f,.87f,.82f));
        var panel = NewMaterial(new Color(.035f,.075f,.09f));
        var red = NewMaterial(new Color(.72f,.07f,.055f));
        // The apron meets the eastern edge of the existing 14 m road at x=2007.
        Box("Raceway entrance apron", new Vector3(2014f,-.025f,650f), new Vector3(14f,.1f,34f), road, true);
        for(int i=-1;i<=1;i++)
            Box("Parking stripe", new Vector3(2015f,.032f,650f+i*5f), new Vector3(9f,.012f,.10f), paint, false);
        Box("Raceway gate left", new Vector3(2018f,2.15f,643.8f), new Vector3(.35f,4.3f,.35f), steel, true);
        Box("Raceway gate right", new Vector3(2018f,2.15f,656.2f), new Vector3(.35f,4.3f,.35f), steel, true);
        Box("Raceway gate sign", new Vector3(2018f,4.55f,650f), new Vector3(.35f,1f,12.8f), panel, false);
        var label = new GameObject("Raceway gate lettering"); label.transform.SetParent(transform,false);
        label.transform.position = new Vector3(2017.79f,4.58f,650f);
        // Face the road approach so the lettering is readable to arriving drivers.
        label.transform.rotation = Quaternion.Euler(0,90,0);
        var text = label.AddComponent<TextMesh>(); text.text = "NEON RIDGE RACEWAY"; text.anchor=TextAnchor.MiddleCenter;
        text.alignment=TextAlignment.Center; text.characterSize=.2f; text.fontSize=42; text.color=Color.white;
        leftArm = CreateArm("Raceway barrier left", new Vector3(2018f,1.15f,643.98f), 1f, paint, red, out leftArmCollider);
        rightArm = CreateArm("Raceway barrier right", new Vector3(2018f,1.15f,656.02f), -1f, paint, red, out rightArmCollider);
        BuildSecurityBooth(steel, panel, paint);
        gateBuilt = true;
        Physics.SyncTransforms();
        // A saved or test-positioned vehicle may already be in the sweep area.
        // Never spawn an enabled barrier collider through that vehicle.
        gateAngle = Occupied() ? 90f : 0f;
        ApplyArmAngles();
        SetArmColliders(gateAngle <= 0f);
    }
    private void BuildSecurityBooth(Material steel, Material dark, Material paint)
    {
        // The booth sits on the apron beyond the north end of the gate. All
        // pieces are visual only: the lane, gate sweep and existing colliders
        // remain exactly as before.
        Material wall = NewMaterial(new Color(.56f, .57f, .53f));
        Material glass = NewMaterial(new Color(.11f, .20f, .22f));
        Material lamp = NewMaterial(new Color(.88f, .83f, .66f));
        Box("Security booth shell", new Vector3(2018f,1.45f,661f), new Vector3(3f,2.85f,3f), wall, false);
        Box("Security booth base trim", new Vector3(2018f,.14f,661f), new Vector3(3.08f,.22f,3.08f), steel, false);
        Box("Security booth flat roof", new Vector3(2018f,2.97f,661f), new Vector3(3.32f,.18f,3.32f), steel, false);
        Box("Security booth roof edging", new Vector3(2018f,3.08f,661f), new Vector3(3.36f,.06f,3.36f), paint, false);

        // The street-facing elevation looks toward negative x. The shallow
        // glass and frames sit in front of the wall instead of changing it.
        for (int i = -1; i <= 1; i += 2)
        {
            float z = 661f + i * .66f;
            Box("Security booth front window", new Vector3(2016.46f,1.78f,z), new Vector3(.08f,1.06f,1.02f), glass, false);
            Box("Security booth window sill", new Vector3(2016.40f,1.22f,z), new Vector3(.18f,.07f,1.12f), steel, false);
            Box("Security booth window top frame", new Vector3(2016.40f,2.34f,z), new Vector3(.12f,.06f,1.12f), steel, false);
            for (int side = -1; side <= 1; side += 2)
                Box("Security booth window side frame", new Vector3(2016.40f,1.78f,z + side*.53f), new Vector3(.12f,1.18f,.06f), steel, false);
        }
        Box("Security booth door", new Vector3(2018.35f,1.11f,662.54f), new Vector3(.90f,2.12f,.08f), dark, false);
        Box("Security booth door window", new Vector3(2018.35f,1.65f,662.60f), new Vector3(.62f,.65f,.04f), glass, false);
        Box("Security booth door handle", new Vector3(2018.65f,1.04f,662.62f), new Vector3(.06f,.17f,.04f), paint, false);
        Box("Security booth sign panel", new Vector3(2016.43f,2.63f,661f), new Vector3(.10f,.30f,1.80f), dark, false);
        var label = new GameObject("Security booth sign lettering");
        label.transform.SetParent(transform,false);
        label.transform.position = new Vector3(2016.36f,2.63f,661f);
        label.transform.rotation = Quaternion.Euler(0f,90f,0f);
        var text = label.AddComponent<TextMesh>();
        text.text = "SECURITY"; text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center;
        text.characterSize = .09f; text.fontSize = 42; text.color = Color.white;

        // A fixture is modelled, not an additional realtime light or collider.
        Box("Security lamp mast", new Vector3(2010.5f,1.95f,663.4f), new Vector3(.12f,3.85f,.12f), steel, false);
        Box("Security lamp arm", new Vector3(2010.95f,3.84f,663.4f), new Vector3(.95f,.10f,.10f), steel, false);
        Box("Security lamp housing", new Vector3(2011.37f,3.79f,663.4f), new Vector3(.40f,.12f,.34f), steel, false);
        Box("Security lamp lens", new Vector3(2011.37f,3.71f,663.4f), new Vector3(.32f,.04f,.26f), lamp, false);
    }
    private Transform CreateArm(string name, Vector3 hinge, float direction, Material white, Material red, out BoxCollider collider)
    {
        var pivot = new GameObject(name + " hinge"); pivot.transform.SetParent(transform, false); pivot.transform.position = hinge;
        var arm = GameObject.CreatePrimitive(PrimitiveType.Cube); arm.name = name; arm.transform.SetParent(pivot.transform, false);
        arm.transform.localPosition = new Vector3(0f, 0f, direction*3f); arm.transform.localScale = new Vector3(.18f, .18f, 6f);
        arm.GetComponent<Renderer>().sharedMaterial = white; collider = arm.GetComponent<BoxCollider>(); collider.enabled = false;
        // Narrow red bands are render-only; the physical shape remains one box per arm.
        for (int i=0; i<5; i++)
        {
            var stripe=GameObject.CreatePrimitive(PrimitiveType.Cube); stripe.name=name+" red band " + (i+1);
            stripe.transform.SetParent(pivot.transform,false); stripe.transform.localPosition=new Vector3(0f,0f,direction*(.8f+i*1.05f));
            stripe.transform.localScale=new Vector3(.19f,.19f,.42f); stripe.GetComponent<Renderer>().sharedMaterial=red;
            var extra=stripe.GetComponent<Collider>(); extra.enabled=false;
            if (Application.isPlaying) Destroy(extra); else DestroyImmediate(extra);
        }
        return pivot.transform;
    }
    /// <summary>Keep the barrier raised while the race menu or session is active.</summary>
    public void SetSessionOpen(bool open)
    {
        sessionOpen = open;
        if (open) SetArmColliders(false);
    }
    private void Update()
    {
        if (!gateBuilt) return;
        // A closed barrier is an ordinary physical obstacle. Occupancy prevents
        // it from lowering through somebody; it does not open for approaching cars.
        bool alreadyClosed = gateAngle <= .001f && BarrierClosed;
        bool shouldOpen = sessionOpen || NeonSceneAwakens.RidgePassageRequested || (!alreadyClosed && Occupied());
        if (shouldOpen) SetArmColliders(false);
        gateAngle = Mathf.MoveTowards(gateAngle, shouldOpen ? 90f : 0f, Time.deltaTime*120f);
        ApplyArmAngles();
        if (!shouldOpen && gateAngle <= .001f && !BarrierClosed)
        {
            Physics.SyncTransforms();
            if (!Occupied()) SetArmColliders(true);
        }
    }
    private bool Occupied()
    {
        foreach (Collider hit in Physics.OverlapBox(GateCenter, GateSafetyHalfExtents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit == null || !hit.enabled || hit.transform.IsChildOf(transform)) continue;
            if (hit.attachedRigidbody != null || hit is CharacterController) return true;
        }
        return false;
    }
    private void ApplyArmAngles()
    {
        if (leftArm != null) leftArm.localRotation = Quaternion.Euler(-gateAngle,0f,0f);
        if (rightArm != null) rightArm.localRotation = Quaternion.Euler(gateAngle,0f,0f);
    }
    private void SetArmColliders(bool enabled)
    {
        if (leftArmCollider != null) leftArmCollider.enabled = enabled;
        if (rightArmCollider != null) rightArmCollider.enabled = enabled;
    }
    private void OnDisable() { SetArmColliders(false); }
    private void OnEnable()
    {
        if (!gateBuilt) return;
        Physics.SyncTransforms();
        gateAngle = sessionOpen || Occupied() ? 90f : 0f;
        ApplyArmAngles(); SetArmColliders(gateAngle <= 0f);
    }
    private void Box(string name,Vector3 position,Vector3 size,Material material,bool collider)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(transform,false);
        go.transform.position=position;go.transform.localScale=size;go.GetComponent<Renderer>().sharedMaterial=material;
        if(!collider) { var c=go.GetComponent<Collider>(); c.enabled=false; if(Application.isPlaying) Destroy(c); else DestroyImmediate(c); }
    }
    private Material NewMaterial(Color color)
    {
        var material=new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        if(material.HasProperty("_BaseColor")) material.SetColor("_BaseColor",color);
        if(material.HasProperty("_Color")) material.SetColor("_Color",color);
        ownedMaterials.Add(material); return material;
    }
    private void OnDestroy()
    {
        foreach(var material in ownedMaterials) if(material!=null) { if(Application.isPlaying) Destroy(material); else DestroyImmediate(material); }
    }
}

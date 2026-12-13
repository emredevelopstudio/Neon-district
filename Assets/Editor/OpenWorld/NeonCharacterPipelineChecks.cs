using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class NeonCharacterPipelineChecks
{
    public static void Run()
    {
        Check(Application.isBatchMode && NeonSaveSystem.IsIsolatedUiTest, "isolated editor");
        var asset = Resources.Load<TextAsset>(NeonCharacterRegistry.Resource);
        Check(asset != null, "character catalogue exists");
        Check(NeonCharacterRegistry.TryLoad(asset.text, out var catalog) &&
            !NeonCharacterRegistry.TryLoad("{", out _) &&
            !NeonCharacterRegistry.TryLoad(asset.text.Replace("1.83", "2.83"), out _) &&
            !NeonCharacterRegistry.TryLoad(asset.text.Replace("Characters/martin", "Characters/unknown"), out _),
            "valid catalogue, invalid JSON, out-of-range heights and wrong override paths rejected");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(0f, 1.5f, 0);
        floor.transform.localScale = new Vector3(30, 1, 30);
        Physics.SyncTransforms();
        try
        {
            var all = new HashSet<string> { "player", "martin", "mira", "niko", "leyla", "jona", "lea", "hana", "selin", "ada", "cem", "rafa" };
            foreach (var entry in catalog.characters)
            {
                var model = NeonCharacterRegistry.Load(entry.id.ToUpperInvariant());
                Check(model.Asset != null && model.Entry.id == entry.id, entry.name + " resolves to a rigged model");
                var character = NeonCharacterPresence.Create(model, null);
                Check(character != null, entry.name + " can be instantiated");
                try
                {
                    character.transform.position = new Vector3(0f, 2.18f, 0);
                    bool grounded = character.Ground();
                    bool measured = character.TryMeasureVisible(out var bounds);
                    float clearance = character.transform.position.y + bounds.min.y - 2f;
                    Check(grounded && measured && Mathf.Abs(bounds.size.y - entry.height) < .02f && Mathf.Abs(clearance) < .02f,
                        $"{entry.name} has model height and floor clearance within two centimetres (ground={grounded}, height={bounds.size.y:F3}, clearance={clearance:F3})");
                    if (!model.Override) Check(character.HasIdle && character.HasWalk && character.HasSeat,
                        entry.name + " fallback has rig-matched standing, walking and seating clips");
                    if (entry.id == "player" && character.Bone("upperarm_r") != null && character.HasWalk)
                        CheckMotionAndMirror(character);
                    if (entry.id == "martin" && !model.Override)
                        Check(character.HasIdle && character.HasSeat && character.Head != null,
                            "the Martin used at the roadside and behind the wheel has bones and standing/sitting clips");
                }
                finally { if (character != null) Object.DestroyImmediate(character.gameObject); }
                all.Remove(entry.id);
            }
            Check(all.Count == 0, "all story actors and the player are in the catalogue");
            CheckOverride();
        }
        finally { Object.DestroyImmediate(floor); }
        NeonCustomerDeliveryChecks.Run();
        Debug.Log("NEON CHARACTER PIPELINE PASS");
    }

    private static void CheckMotionAndMirror(NeonCharacterPresence character)
    {
        var animation = character.GetComponentInChildren<Animation>();
        var shoulder = character.Bone("upperarm_r");
        var forearm = character.Bone("lowerarm_r");
        var hand = character.Bone("hand_r");
        var thigh = character.Bone("upperleg_l") ?? character.Bone("thigh_l");
        Check(character.HasIdle && character.HasWalk && shoulder != null && forearm != null && hand != null && thigh != null,
            "player has authored motion and separate shoulder, elbow, hand and leg joints");
        animation.Stop();
        var walk = animation.GetClip("NeonMotion_Walk");
        walk.SampleAnimation(animation.gameObject, 0);
        var firstShoulder = shoulder.rotation;
        var firstElbow = forearm.localRotation;
        var firstHand = hand.position;
        var firstLeg = thigh.rotation;
        float armTravel = 0f, elbowTravel = 0f, handTravel = 0f, legTravel = 0f;
        for (int frame = 1; frame < 17; frame++)
        {
            walk.SampleAnimation(animation.gameObject, walk.length * (frame / 17f));
            armTravel = Mathf.Max(armTravel, Quaternion.Angle(shoulder.rotation, firstShoulder));
            elbowTravel = Mathf.Max(elbowTravel, Quaternion.Angle(forearm.localRotation, firstElbow));
            handTravel = Mathf.Max(handTravel, Vector3.Distance(hand.position, firstHand));
            legTravel = Mathf.Max(legTravel, Quaternion.Angle(thigh.rotation, firstLeg));
        }
        Check(armTravel > 2f && elbowTravel > 1f && handTravel > .025f && legTravel > 3f,
            $"walking drives shoulder, elbow, hand and leg ({armTravel:F1}°, {elbowTravel:F1}°, {handTravel:F3} m, {legTravel:F1}°)");
        character.ConfigureFirstPerson();
        int hidden = HiddenSkins(character);
        character.RenderFullReflection(true);
        Check(hidden > HiddenSkins(character), "reflection pass makes the same live full-body rig and face visible");
        character.RenderFullReflection(false);
        Check(hidden == HiddenSkins(character), "reflection restores normal first-person visibility");
    }

    private static int HiddenSkins(NeonCharacterPresence character)
    {
        int hidden = 0;
        foreach (var skin in character.GetComponentsInChildren<SkinnedMeshRenderer>()) if (!skin.enabled) hidden++;
        return hidden;
    }

    private static void CheckOverride()
    {
        const string folder = "Assets/Resources/Characters";
        string key = "pipeline_qa_" + Guid.NewGuid().ToString("N");
        string path = folder + "/" + key + ".prefab";
        var entry = new NeonCharacterRegistry.Entry { id = key, name = "QA humanoid", resource = "Characters/" + key,
            fallback = NeonCharacterRegistry.Sam, height = 1.69f, importYaw = 90f };
        var fallback = NeonCharacterRegistry.Load(entry);
        Check(fallback.Asset != null && !fallback.Override, "an absent replacement uses the supplied human fallback");
        var altered = new GameObject("QA scaled and displaced armature");
        try
        {
            var rig = Object.Instantiate(fallback.Asset, altered.transform);
            rig.transform.localPosition = new Vector3(1.5f, 3, -2);
            rig.transform.localScale *= 1.7f;
            Object.DestroyImmediate(rig.GetComponentInChildren<Animation>());
            Check(PrefabUtility.SaveAsPrefabAsset(altered, path) != null, "temporary rigged override prefab imports");
            var model = NeonCharacterRegistry.Load(entry);
            Check(model.Override && model.Asset != null && model.Path == entry.resource, "Resources override wins over fallback");
            var character = NeonCharacterPresence.Create(model, null);
            try
            {
                Check(character != null && Quaternion.Angle(character.ModelRoot.localRotation, Quaternion.Euler(0, 90, 0)) < .1f &&
                    character.TryMeasureVisible(out var bounds) && Mathf.Abs(bounds.min.y) < .02f && Mathf.Abs(bounds.size.y - 1.69f) < .02f,
                    "override compensates for its scale, orientation and displaced pivot");
                var upper = character.Bone("upperarm_r");
                var lower = character.Bone("lowerarm_r");
                Check(!character.HasIdle && upper != null && lower != null &&
                    Vector3.Dot((lower.position - upper.position).normalized, Vector3.down) > .87f,
                    "a rig without an idle clip loads with relaxed arms instead of a T-pose");
            }
            finally { if (character != null) Object.DestroyImmediate(character.gameObject); }
        }
        finally { Object.DestroyImmediate(altered); AssetDatabase.DeleteAsset(path); }
    }

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
        Debug.Log("NEON CHARACTER PASS · " + description);
    }
}

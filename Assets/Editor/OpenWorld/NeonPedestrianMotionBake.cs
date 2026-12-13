using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Copy the licensed generic rig curves for Mecanim. Other users of the source GLB keep their legacy clips.
public static class NeonPedestrianMotionBake
{
    const string Source = "Assets/Resources/GarageCharacter/sam-locomotion.glb";
    const string Folder = "Assets/Resources/CityPedestrianMotion";
    public static void Build()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Resources","CityPedestrianMotion");
        var originals = AssetDatabase.LoadAllAssetsAtPath(Source).OfType<AnimationClip>().ToArray();
        string[] names = { "Idle_Standing", "Walk_Relaxed", "Walk_Brisk", "Jog" };
        var clips = new AnimationClip[names.Length];
        for (int i=0; i<names.Length; i++)
        {
            var original = originals.Single(c => c.name == names[i]);
            string path = Folder + "/" + names[i] + ".anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (!clip) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip,path); }
            EditorUtility.CopySerialized(original,clip);
            clip.name=names[i]; clip.legacy=false;
            var settings=AnimationUtility.GetAnimationClipSettings(clip); settings.loopTime=true;
            AnimationUtility.SetAnimationClipSettings(clip,settings);
            EditorUtility.SetDirty(clip); clips[i]=clip;
        }
        string asset=Folder+"/StreetWalk.controller";
        var ctrl=AssetDatabase.LoadAssetAtPath<AnimatorController>(asset);
        if(!ctrl)
        {
            ctrl=AnimatorController.CreateAnimatorControllerAtPath(asset);
            ctrl.AddParameter("Pace",AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Cycle",AnimatorControllerParameterType.Float);
            var state=ctrl.CreateBlendTreeInController("Street locomotion",out var tree);
            tree.blendType=BlendTreeType.Simple1D; tree.blendParameter="Pace"; tree.useAutomaticThresholds=false;
            tree.AddChild(clips[0],0); tree.AddChild(clips[1],.72f); tree.AddChild(clips[1],1.204f);
            tree.AddChild(clips[2],1.574f); tree.AddChild(clips[3],2.593f);
            state.timeParameter="Cycle"; state.timeParameterActive=true; state.writeDefaultValues=false;
            EditorUtility.SetDirty(tree); EditorUtility.SetDirty(ctrl);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("STREET LOCOMOTION BAKE PASS: "+clips.Length+" embedded clips, five blend thresholds");
    }
}

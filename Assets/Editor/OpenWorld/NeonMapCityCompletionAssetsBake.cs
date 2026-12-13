#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
public static class NeonMapCityCompletionAssetsBake
{
 public static void Run(){try{Bake();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
 public static void Bake()
 {
  if(Application.isPlaying)throw new InvalidOperationException("Offline asset setup only");
  const string shaderPath="Assets/Resources/NeonMapFacade/CompactGridWindows.shader",materialPath="Assets/Resources/NeonMapFacade/CompactGridWindows.mat";
  AssetDatabase.ImportAsset(shaderPath,ImportAssetOptions.ForceSynchronousImport);
  var shader=AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);if(shader==null||!shader.isSupported)throw new InvalidOperationException("Compact grid shader missing/unsupported");
  foreach(var message in ShaderUtil.GetShaderMessages(shader))if(message.severity==UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)throw new InvalidOperationException(message.message);
  var value=new Material(shader){name="Native shared compact grid windows",enableInstancing=true};
  var old=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
  if(old==null)AssetDatabase.CreateAsset(value,materialPath);else{EditorUtility.CopySerialized(value,old);EditorUtility.SetDirty(old);UnityEngine.Object.DestroyImmediate(value);}
  AssetDatabase.SaveAssets();
  Debug.Log("C11 compact grid shader/material prepared; original map/placements/roads/colliders unchanged; actual geometry/visual/FPS review remains required");
 }
}
#endif

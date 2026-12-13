using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Validate the actual importer products before exporting the production scene.
public static class NeonExteriorPackBuild
{
    public static void Run()
    {
        try
        {
            const string root="Assets/ExternalPacks/Resources/ExteriorPack/";
            var models=Directory.GetFiles(root+"Models","*.ndmodel");
            if(models.Length!=19)throw new InvalidDataException("Expected 19 exterior models");
            int levels=0, masks=0, cutouts=0, lodTrees=0;
            foreach(var file in models)
            {
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(file.Replace('\\','/'));
                if(!prefab)throw new InvalidDataException("Import failed: "+file);
                var group=prefab.GetComponent<LODGroup>();var lods=group.GetLODs();
                if(lods.Length==3)lodTrees++;
                if(group.fadeMode!=LODFadeMode.CrossFade)throw new InvalidDataException(file);
                foreach(var lod in lods)
                {
                    levels++;
                    var r=lod.renderers[0];var mesh=r.GetComponent<MeshFilter>().sharedMesh;
                    if(!mesh || mesh.bounds.size.sqrMagnitude<.001f || !mesh.HasVertexAttribute(VertexAttribute.Tangent))
                        throw new InvalidDataException("Invalid native mesh: "+file);
                    if(mesh.subMeshCount!=r.sharedMaterials.Length)throw new InvalidDataException(file);
                    foreach(var m in r.sharedMaterials)
                    {
                        if(!m || m.shader.name!="Universal Render Pipeline/Lit")throw new InvalidDataException("Invalid material: "+file);
                        if(m.GetTexture("_MetallicGlossMap"))masks++;
                        if(m.IsKeywordEnabled("_ALPHATEST_ON"))
                        {
                            if(m.GetFloat("_Cull")!=0 || !m.GetTexture("_BaseMap"))throw new InvalidDataException(file);
                            cutouts++;
                        }
                        var normal=m.GetTexture("_BumpMap");
                        if(normal && ((TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(normal))).textureType!=TextureImporterType.NormalMap)
                            throw new InvalidDataException("Normal type: "+file);
                    }
                }
            }
            if(lodTrees!=11 || masks<1 || cutouts<1)throw new InvalidDataException("Incomplete LOD/material import");
            foreach(var file in Directory.GetFiles(root+"Ground","*.mat"))
            {
                var m=AssetDatabase.LoadAssetAtPath<Material>(file.Replace('\\','/'));
                foreach(var key in new[]{"_BaseMap","_BumpMap","_MetallicGlossMap"})
                {
                    var texture=m.GetTexture(key);
                    if(!texture || texture.width!=2048 || texture.anisoLevel!=16)throw new InvalidDataException(file+" "+key);
                }
            }
            var sky=Resources.Load<Material>("ExteriorPack/Sky/LateAfternoon");
            if(!sky || sky.GetTexture("_MainTex").width!=8192)throw new InvalidDataException("HDR panorama resolution");
            Debug.Log("EXTERIOR IMPORT PASS models="+models.Length+" levels="+levels+" metalSmooth="+masks+" cutout="+cutouts);
            NeonGrafikBuild.Run();
        }
        catch(Exception error)
        {
            Debug.LogError("EXTERIOR IMPORT FAILED "+error);
            EditorApplication.Exit(1);
        }
    }
}
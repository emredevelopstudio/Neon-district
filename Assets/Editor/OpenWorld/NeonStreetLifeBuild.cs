using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class NeonStreetLifeBuild
{
    public static void Run()
    {
        try
        {
            NeonStreetParkingBake.Bake();
            const string folder = "ExteriorPack/";
            var names = new HashSet<string> {"fern","leaf-patch","barrel"};
            foreach (var group in new[] {"Models","StreetFurniture"})
            foreach (var prop in Resources.LoadAll<GameObject>(folder+group))
            {
                if (!names.Add(prop.name)) throw new InvalidDataException(prop.name);
                foreach (var renderer in prop.GetComponentsInChildren<MeshRenderer>(true))
                    foreach (var mat in renderer.sharedMaterials)
                        if (!mat || !mat.shader.isSupported) throw new InvalidDataException(prop.name);
            }
            int parked = 0, posts = 0;
            foreach (var car in Resources.LoadAll<NeonStreetParking>(folder+"Parking"))
            {
                if (!car.nearMesh || !car.farMesh || car.slots.Length!=car.nearMesh.subMeshCount ||
                    car.farMesh.subMeshCount!=car.slots.Length) throw new InvalidDataException(car.name);
                names.Add(car.name);
            }
            int sites=0;
            foreach (var data in Resources.LoadAll<TextAsset>(folder+"Sites"))
            {
                if (data.name=="StreetExtensions") continue;
                sites++;
                using var reader=new BinaryReader(new MemoryStream(data.bytes));
                if(reader.ReadInt32()!=1)throw new InvalidDataException(data.name);
                int count=reader.ReadInt32();
                for(int i=0;i<count;i++)
                {
                    string key=System.Text.Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32()));
                    if(!names.Contains(key))throw new InvalidDataException(data.name+" / "+key);
                    reader.BaseStream.Position+=5*sizeof(float);
                    if(key.StartsWith("park-"))parked++;
                    if(key=="delineator")posts++;
                }
            }
            if(sites<=4 || parked!=8 || posts<20)throw new InvalidDataException($"Sites={sites} parked={parked} posts={posts}");
            Debug.Log($"STREET LIFE IMPORT PASS sites={sites} parked={parked} delineators={posts}");
            NeonExteriorPackBuild.Run();
        }
        catch(Exception e)
        {
            Debug.LogError("STREET LIFE BUILD FAILED "+e);
            EditorApplication.Exit(1);
        }
    }
}
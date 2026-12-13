using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonDistrict.LivingCity
{
    public sealed partial class CityVehiclePresentation
    {
        static Mesh rotorMesh;
        static Material rotorSteel;
        readonly Renderer[] brakeRotors = new Renderer[4];

        // Lathed hub, swept face and outer edge. Axis is +X, towards the outside of the car.
        static void PrepareRotor()
        {
            if (rotorMesh && rotorSteel) return;
            const int segments = 24;
            Vector2[] section = {new(.11f,.075f),new(.33f,.075f),new(.39f,.016f),
                                 new(.63f,.016f),new(.63f,-.033f),new(.35f,-.033f)};
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            for (int j=0;j<section.Length-1;j++)
            {
                var a=section[j]; var b=section[j+1];
                var slope=new Vector2(b.x-a.x,a.y-b.y).normalized;
                int first=vertices.Count;
                for(int i=0;i<=segments;i++)
                {
                    float angle=i*(2*Mathf.PI/segments);
                    var radial=new Vector3(0,Mathf.Cos(angle),Mathf.Sin(angle));
                    vertices.Add(Vector3.right*a.y+radial*a.x);
                    vertices.Add(Vector3.right*b.y+radial*b.x);
                    var normal=Vector3.right*slope.x+radial*slope.y;
                    normals.Add(normal); normals.Add(normal);
                    if(i==segments)continue;
                    int k=first+2*i;
                    triangles.Add(k);triangles.Add(k+1);triangles.Add(k+3);
                    triangles.Add(k);triangles.Add(k+3);triangles.Add(k+2);
                }
            }
            rotorMesh=new Mesh { name="Civilian machined brake rotor" };
            rotorMesh.SetVertices(vertices);rotorMesh.SetNormals(normals);
            rotorMesh.SetUVs(0,new Vector2[vertices.Count]);
            rotorMesh.SetTriangles(triangles,0);rotorMesh.UploadMeshData(true);
            rotorSteel=new Material(Resources.Load<Shader>(FinishPath+"CivilianSurface")) { name="Civilian brushed steel" };
            rotorSteel.SetColor("_BaseColor",new Color32(104,107,109,255));
            rotorSteel.SetFloat("_Metallic",.82f);rotorSteel.SetFloat("_Smoothness",.46f);
        }

        void AttachRotors()
        {
            if(!civilian || definition.WheelPositions.Length!=4) return;
            PrepareRotor();
            for(int i=0;i<wheels.Length;i++)
            {
                if(!wheels[i]) continue;
                var centre=definition.WheelPositions[i];
                float side=Mathf.Sign(centre.x);
                var go=new GameObject("Brake rotor");
                go.transform.SetPositionAndRotation(transform.TransformPoint(centre),
                    transform.rotation*Quaternion.Euler(0,side<0?180:0,0));
                go.transform.localScale=Vector3.one*definition.WheelRadius;
                go.transform.SetParent(wheels[i],true);
                go.AddComponent<MeshFilter>().sharedMesh=rotorMesh;
                var renderer=go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=rotorSteel;renderer.shadowCastingMode=ShadowCastingMode.Off;
                brakeRotors[i]=renderer;
            }
        }
    }
}

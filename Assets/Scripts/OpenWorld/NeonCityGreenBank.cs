using System;
using UnityEngine;

public sealed class NeonCityGreenBank:ScriptableObject
{
    [Serializable] public class Lod {public Mesh bark,branches,leaves;}
    [Serializable] public class Species {public string name;public Material bark,branches,leaves;public Lod[] lods;}
    public Species[] trees;
    public Mesh lawnNear,lawnFar,flower;
    public Material lawnNearMaterial,lawnFarMaterial,flowerMaterial;
}

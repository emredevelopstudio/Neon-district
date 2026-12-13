using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Bank references only, under the existing cover. No prefab instantiation,
// source mutation, geometry bake or complete city-cell cache load.
public static partial class NeonWorldShaderWarmup
{
    public static int LastMatureBanks {get;private set;}
    public static int LastMaturePairs {get;private set;}
    public static int LastNativeBanks { get; private set; }
    public static int LastNativePairs { get; private set; }
    public static int LastNativeMissingBanks { get; private set; }
    public static int LastQueuedLayouts { get; private set; }
    public static int LastInstancedLayouts { get; private set; }

    static string VertexLayoutKey(Mesh mesh)
    {
        var text=new StringBuilder().Append((int)mesh.indexFormat).Append('/').Append(mesh.vertexBufferCount);
        foreach(var a in mesh.GetVertexAttributes())text.Append('|').Append((int)a.attribute).Append(':').Append((int)a.format).Append(':').Append(a.dimension).Append(':').Append(a.stream).Append(':').Append(mesh.GetVertexAttributeOffset(a.attribute));
        for(int s=0;s<mesh.vertexBufferCount;s++)text.Append('|').Append(s).Append(':').Append(mesh.GetVertexBufferStride(s));
        return text.ToString();
    }

    static IEnumerator CollectNativeMap(NeonWorldStreamer streamer,Action<GameObject,bool> collect,Action<Material,Mesh,int,bool> add)
    {
        LastNativeBanks=LastNativePairs=LastNativeMissingBanks=0;LastMatureBanks=LastMaturePairs=0;
        if(!NeonMapRebuildMode.Enabled)yield break;
        if(!NeonWorldLoading.IsLoading)throw new InvalidOperationException("Native material collection requires the existing opaque loading cover");
        var representatives=new Dictionary<string,Mesh>(StringComparer.Ordinal);
        if(streamer!=null)
        {
            collect(streamer.gameObject,false);
            foreach(var filter in streamer.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh=filter.sharedMesh;if(mesh==null||mesh.subMeshCount==0)continue;
                string key=VertexLayoutKey(mesh);if(!representatives.ContainsKey(key))representatives.Add(key,mesh);
            }
        }
        string[] paths={NeonMapFacadeBank.ResourcePath,NeonMapBuildingVariantsBank.ResourcePath,NeonMapNaturalAssetBank.Resource,"NeonForest/Bank","NeonCityGreen/Bank",NeonMapExternalBuildingBank.ActiveResourcePath,NeonMapParcelFrontageBank.ResourcePath,NeonMapParcelPropsBank.ResourcePath,NeonMapStreetLampBank.ResourcePath};
        Type[] types={typeof(NeonMapFacadeBank),typeof(NeonMapBuildingVariantsBank),typeof(NeonMapNaturalAssetBank),typeof(NeonForestBank),typeof(NeonCityGreenBank),typeof(NeonMapExternalBuildingBank),typeof(NeonMapParcelFrontageBank),typeof(NeonMapParcelPropsBank),typeof(NeonMapStreetLampBank)};
        var matureRequest=Resources.LoadAsync<NeonMatureTreeBank>(NeonMatureTreeBank.Resource);
        var requests=new ResourceRequest[paths.Length];
        // The reference world builds from the measured modern palette. The
        // legacy optional variants bank has no consumers in this world.
        bool useVariants = !NeonReferenceWorldRevision.Enabled;
        for (int i = 0; i < requests.Length; i++)
            if (useVariants || types[i] != typeof(NeonMapBuildingVariantsBank))
                requests[i] = Resources.LoadAsync(paths[i], types[i]);
        for(int i=0;i<requests.Length;i++)
        {
            if (requests[i] == null) continue;
            var wait = WaitForResource(requests[i], paths[i]);
            while (wait.MoveNext()) yield return wait.Current;
            if(requests[i].asset!=null)LastNativeBanks++;else LastNativeMissingBanks++;
        }
        void Pair(Material material,Mesh mesh,int submesh=0)
        {
            if(material==null||mesh==null||submesh<0||submesh>=mesh.subMeshCount)return;
            LastNativePairs++;add(material,mesh,submesh,false);
            if(material.enableInstancing&&SystemInfo.supportsInstancing)add(material,mesh,submesh,true);
        }
        void Parts(NeonMapNaturalAssetBank.Part[] parts)
        {if(parts!=null)foreach(var p in parts)if(p!=null&&p.mesh!=null&&p.materials!=null)for(int s=0;s<p.mesh.subMeshCount&&s<p.materials.Length;s++)Pair(p.materials[s],p.mesh,s);}
        void ForestParts(NeonForestBank.Part[] parts)
        {if(parts!=null)foreach(var p in parts)if(p!=null)Pair(p.material,p.mesh);}
        var facade=requests[0].asset as NeonMapFacadeBank;
        if(facade!=null)
        {
            foreach(var mesh in representatives.Values)
            {
                foreach(var binding in facade.bindings)if(binding!=null)Pair(binding.replacement,mesh);
                Pair(facade.distantWindowMaterial,mesh);
            }
            Pair(facade.signMaterial,facade.signMesh);
        }
        var variants=requests[1]?.asset as NeonMapBuildingVariantsBank;
        if(variants!=null)foreach(var t in variants.Templates)if(t!=null&&t.Prefab!=null)
        {
            // GetComponentsInChildren(true) includes every authored LOD.
            foreach(var r in t.Prefab.GetComponentsInChildren<MeshRenderer>(true))
            {var filter=r.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)continue;var materials=r.sharedMaterials;for(int s=0;s<materials.Length&&s<filter.sharedMesh.subMeshCount;s++)Pair(materials[s],filter.sharedMesh,s);}
        }
        var nature=requests[2].asset as NeonMapNaturalAssetBank;
        if(nature!=null)foreach(var s in nature.species)if(s!=null){Parts(s.near);Parts(s.middle);Parts(s.far);}
        var trees = WaitForResource(matureRequest, NeonMatureTreeBank.Resource);
        while (trees.MoveNext()) yield return trees.Current;
        var mature=matureRequest.asset as NeonMatureTreeBank;
        if(mature!=null&&mature.approvedForRuntime&&nature!=null&&mature.baseGeometrySha256==nature.geometrySha256&&mature.basePoseSha256==NeonMatureTreeBank.PoseHash(nature.placements))
        {
            LastMatureBanks=1;int before=LastNativePairs;
            foreach(var s in mature.species)if(s!=null){Parts(s.near);Parts(s.middle);Parts(s.far);}
            LastMaturePairs=LastNativePairs-before;
        }
        var forest=requests[3].asset as NeonForestBank;
        if(forest!=null)
        {
            if(forest.species!=null)foreach(var s in forest.species)if(s!=null){ForestParts(s.near);ForestParts(s.middle);if(s.views!=null)foreach(var m in s.views)Pair(m,forest.billboard);}
            ForestParts(forest.shrubs);ForestParts(forest.shrubsMiddle);ForestParts(forest.ferns);ForestParts(forest.nettles);ForestParts(forest.wildflowers);
            if(forest.firCrown?.mesh)Pair(forest.firCrown.material,forest.firCrown.mesh);
            if(forest.broadleafCrown?.mesh)Pair(forest.broadleafCrown.material,forest.broadleafCrown.mesh);
        }
        var green=requests[4].asset as NeonCityGreenBank;
        if(green!=null)
        {
            Pair(green.lawnNearMaterial,green.lawnNear);Pair(green.lawnFarMaterial,green.lawnFar);Pair(green.flowerMaterial,green.flower);
            if(green.trees!=null)foreach(var t in green.trees)if(t!=null&&t.lods!=null)foreach(var l in t.lods)if(l!=null){Pair(t.bark,l.bark);Pair(t.branches,l.branches);Pair(t.leaves,l.leaves);}
        }
        var original=requests[5].asset as NeonMapExternalBuildingBank;
        if(original!=null)foreach(var e in original.Entries)if(e!=null)collect(e.Prefab,false);
        if (NeonReferenceWorldRevision.Enabled)
            {
                NeonCityFacadeDetails.CollectWarmup(add);
                NeonDistrictSurroundings.CollectWarmup(add);
                NeonExteriorPlaces.CollectWarmup(add);
            }
        var frontage=requests[6].asset as NeonMapParcelFrontageBank;
        if(frontage!=null)
        {
            foreach(var p in frontage.plantParts)if(p!=null){Pair(p.material,p.near);Pair(p.material,p.middle);}
            bool a=false,b=false,c=false,d=false;
            foreach(var t in frontage.tiles)if(t!=null)
            {
                if(!a&&t.paving!=null){Pair(frontage.paving,t.paving);a=true;}if(!b&&t.soil!=null){Pair(frontage.soil,t.soil);b=true;}
                if(!c&&t.edging!=null){Pair(frontage.edging,t.edging);c=true;}if(!d&&t.paint!=null){Pair(frontage.paint,t.paint);d=true;}
                if(a&&b&&c&&d)break;
            }
        }
        var props=requests[7].asset as NeonMapParcelPropsBank;
        if(props!=null)foreach(var e in props.entries)if(e!=null)foreach(var l in e.levels)if(l!=null)foreach(var p in l.parts)if(p!=null)Pair(p.material,p.mesh,p.submesh);
        var lamps=requests[8].asset as NeonMapStreetLampBank;
        if(lamps!=null)foreach(var p in lamps.parts)if(p!=null)
        {
            foreach(var mesh in new[]{p.near,p.middle,p.far})if(mesh!=null)
                foreach(var materials in new[]{p.day,p.night})if(materials!=null)for(int s=0;s<mesh.subMeshCount&&s<materials.Length;s++)Pair(materials[s],mesh,s);
        }
    }
}

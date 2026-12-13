using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonDistrict.LivingCity
{
    internal static class CitySurfaceSampler
    {
        static readonly Dictionary<Texture2D,Texture2D> filtered = new();

        // These GLB maps may also be used in cutscenes. Keep the sampler local to city materials.
        internal static Texture For(Texture source)
        {
            if(source is not Texture2D map || map.mipmapCount<2) return source;
            if(map.anisoLevel==16 && Mathf.Abs(map.mipMapBias+.15f)<.01f) return map;
            if(filtered.TryGetValue(map,out var copy)) return copy;
            if((SystemInfo.copyTextureSupport & CopyTextureSupport.Basic)==0)return map;
            // Embedded glTF images discard their CPU pixels. Retain the original GPU format
            // and mip chain, and give the private sampler its own GPU resource at load time.
            TextureFormat format=map.format;
            if(format==TextureFormat.DXT1Crunched)format=TextureFormat.DXT1;
            if(format==TextureFormat.DXT5Crunched)format=TextureFormat.DXT5;
            copy=new Texture2D(map.width,map.height,format,map.mipmapCount,!map.isDataSRGB,true);
            copy.name=map.name+" (city sampler)";
            copy.wrapModeU=map.wrapModeU;copy.wrapModeV=map.wrapModeV;
            copy.ignoreMipmapLimit=map.ignoreMipmapLimit;
            copy.Apply(false,true);
            if(copy.graphicsFormat!=map.graphicsFormat || copy.activeMipmapLimit!=map.activeMipmapLimit)
            {
                Object.Destroy(copy);
                filtered.Add(map,map);
                return map;
            }
            Graphics.CopyTexture(map,copy);
            copy.anisoLevel=16; copy.mipMapBias=-.15f; copy.filterMode=FilterMode.Trilinear;
            filtered.Add(map,copy);
            return copy;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Release()
        {
            foreach(var pair in filtered) if(pair.Value && pair.Value!=pair.Key) Object.Destroy(pair.Value);
            filtered.Clear();
        }
    }
}

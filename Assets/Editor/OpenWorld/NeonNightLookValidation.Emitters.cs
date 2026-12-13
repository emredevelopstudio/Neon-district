#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

public static partial class NeonNightLookValidation
{
    static readonly bool CheckEmitters=Environment.GetCommandLineArgs().Contains("-neon-check-emitters");
    static ReflectionProbe testProbe;
    static NeonWetLightEmitters testLights;
    static int testRequest, testStep;
    static string probeSite;
    static Material capturedBluePaint;

    static void CheckCoats()
    {
        var paint=comparisonCar.GetComponentsInChildren<Renderer>().SelectMany(r=>r.sharedMaterials)
            .First(m=>m && m.name.StartsWith("carPaint",StringComparison.OrdinalIgnoreCase));
        foreach (var m in new[]{paint,capturedBluePaint})
        {
            Require(m.shader.isSupported && m.HasProperty("clearcoatFactor"),m.name+" coat graph");
            Require(m.IsKeywordEnabled("_CLEARCOAT"),m.name+" active clearcoat variant");
            Near(m.GetFloat("clearcoatFactor"),.95f,m.name+" coat");
            Near(m.GetFloat("clearcoatRoughnessFactor"),.10f,m.name+" roughness");
        }
        var tuning = comparisonCar.GetComponent<NeonTuningProfile>();
        tuning.BeginPreview();
        tuning.SetPreviewLevel(11,2); Near(paint.GetFloat("clearcoatFactor"),0,"matte");
        tuning.SetPreviewLevel(11,1); Near(paint.GetFloat("clearcoatFactor"),.95f,"metallic after matte");
        tuning.SetPreviewLevel(10,2); Near(paint.GetFloat("clearcoatFactor"),.95f,"repaint");
        tuning.Cancel(); Near(paint.GetFloat("clearcoatFactor"),.95f,"restored original");
        Debug.Log("NIGHT COAT PASS E92 / R34, matte, metallic, repaint and cancel");
    }

    // Re-render just the low-poly emitters on an isolated mask, then translate the
    // probe. This distinguishes real light in the cubemap from a populated CPU list.
    static bool CheckProbe(string site,bool road)
    {
        if (!testProbe)
        {
            var owner=new GameObject("Isolated cubemap proof");
            testProbe=owner.AddComponent<ReflectionProbe>();
            testProbe.mode=ReflectionProbeMode.Realtime;
            testProbe.refreshMode=ReflectionProbeRefreshMode.ViaScripting;
            testProbe.timeSlicingMode=ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            testProbe.clearFlags=ReflectionProbeClearFlags.SolidColor; testProbe.backgroundColor=Color.black;
            testProbe.size=Vector3.zero; testProbe.shadowDistance=0; testProbe.hdr=true;
            testProbe.resolution=32; testProbe.farClipPlane=110; testProbe.cullingMask=1<<26;
            testLights=new NeonWetLightEmitters(owner.transform);
            owner.GetComponentInChildren<MeshRenderer>().gameObject.layer=26;
        }
        if (probeSite != site)
        {
            probeSite=site;
            testProbe.transform.position=Camera.main.transform.position+Vector3.up;
            testLights.Begin(testProbe);
            Debug.Log($"NIGHT PROBE {site} yard={testLights.YardCount} signs={testLights.SignCount} lamps={testLights.LampCount}");
            if (road) Require(testLights.SignCount>0 && testLights.LampCount>0,site+" native signs and lamps");
            else
            {
                Require(testLights.YardCount>0,site+" lit yard");
                var cones=UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                    .Where(r=>r.name=="Yard light cones" && r.enabled && r.bounds.SqrDistance(Camera.main.transform.position)<68*68).ToArray();
                Require(cones.Length>0,site+" nearby night cones");
            }
            testStep=0; testRequest=testProbe.RenderProbe(); return false;
        }
        if (!testProbe.IsFinishedRendering(testRequest)) return false;
        int visible=CountLuminousTexels(testProbe.realtimeTexture);
        Debug.Log($"NIGHT CUBE {site} displaced={testStep!=0} luminousTexels={visible}");
        if (testStep++==0)
        {
            Require(visible>0,site+" HDR emission in actual cubemap");
            testProbe.transform.position+=Vector3.right*4;
            testRequest=testProbe.RenderProbe(); return false;
        }
        Require(visible==0,site+" unrelated camera exclusion");
        // Forward+ retains VisibleReflectionProbe references through the frame.
        // Keep the probe and texture alive until the isolated scene closes.
        testLights.End();
        testProbe.transform.position=Vector3.up*20000;
        return true;
    }

    static int CountLuminousTexels(RenderTexture cube)
    {
        var old=RenderTexture.active;
        var read=new Texture2D(cube.width,cube.height,TextureFormat.RGBAFloat,false,true);
        try
        {
            int n=0;
            for(int face=0;face<6;face++)
            {
                Graphics.SetRenderTarget(cube,0,(CubemapFace)face);
                read.ReadPixels(new Rect(0,0,cube.width,cube.height),0,0,false);
                n+=read.GetPixels().Count(c=>c.maxColorComponent>.12f);
            }
            return n;
        }
        finally {RenderTexture.active=old;UnityEngine.Object.DestroyImmediate(read);}
    }
}
#endif

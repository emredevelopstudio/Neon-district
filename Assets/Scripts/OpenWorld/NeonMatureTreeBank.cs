using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEngine;

// Optional park substitutions only. This owns neither the original placement
// array nor NeonForest/Bank. Every original TRS remains bit-identical.
public sealed class NeonMatureTreeBank:ScriptableObject
{
    public const string Resource="NeonMatureTrees/Bank";
    public int format=1;
    public bool approvedForRuntime;
    public string baseGeometrySha256,basePoseSha256,sourceInputsSha256,geometrySha256;
    public string mapSha256,terrainGeometrySha256,profileHash,buildingSha256,parcelGeometrySha256,urbanProducerPinsSha256;
    public int poiRevision;
    public NeonMapNaturalAssetBank.Species[] species=Array.Empty<NeonMapNaturalAssetBank.Species>();
    [Serializable] public sealed class Override
    {public string placementId,originalPoseSha256;public int species;public float clearanceRadius;}
    public Override[] overrides=Array.Empty<Override>();
    [Serializable] public sealed class MeshProof{public Mesh mesh;public Material material;public int submesh;public string meshSha256,pbrSha256,originalSourceSha256;}
    [Serializable] public sealed class SourceProof{public string sourceId,originalSourceSha256,colliderSha256;public float farStartMetres=90;public MeshProof[] meshes=Array.Empty<MeshProof>();}
    public SourceProof[] proofs=Array.Empty<SourceProof>();

    static readonly Dictionary<string,float> farStarts=new Dictionary<string,float>(StringComparer.Ordinal);
    public static bool FarEligible(NeonMapNaturalAssetBank.Species source,float scale,float squaredDistance)
    {return !farStarts.TryGetValue(source.id,out float start)||squaredDistance>=Mathf.Pow(start*Mathf.Max(1,scale),2);}
    public static int SourceLod(NeonMapNaturalAssetBank.Species source,float scale,float squaredDistance,int oldLod)
    {return !farStarts.ContainsKey(source.id)||oldLod==0?oldLod:FarEligible(source,scale,squaredDistance)?2:1;}
    public static string Hash(byte[] bytes)
    {using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    static void Pose(BinaryWriter writer,NeonMapNaturalAssetBank.Placement p)
    {writer.Write(p.id??"");writer.Write(p.mapFillId??"");writer.Write(p.district??"");writer.Write(p.species);writer.Write(p.chunkX);writer.Write(p.chunkZ);writer.Write(p.position.x);writer.Write(p.position.y);writer.Write(p.position.z);writer.Write(p.yaw);writer.Write(p.scale);}
    public static string PoseHash(NeonMapNaturalAssetBank.Placement p)
    {using(var stream=new MemoryStream()){using(var writer=new BinaryWriter(stream,System.Text.Encoding.UTF8,true))Pose(writer,p);return Hash(stream.ToArray());}}
    public static string PoseHash(NeonMapNaturalAssetBank.Placement[] placements)
    {using(var stream=new MemoryStream()){using(var writer=new BinaryWriter(stream,System.Text.Encoding.UTF8,true)){writer.Write(placements.Length);foreach(var p in placements)Pose(writer,p);}return Hash(stream.ToArray());}}

    // Double precision exactly represents the product of two binary32 inputs.
    // TwoSum retains any rounding residual when adding the one-metre margin;
    // upward binary32 rounding therefore never understates that exact envelope.
    public static float RequiredClearanceRadius(float sourceRadius,float scale)
    {
        if(!(sourceRadius>0)||float.IsInfinity(sourceRadius)||!(scale>0)||float.IsInfinity(scale))return float.PositiveInfinity;
        double product=(double)sourceRadius*(double)scale,sum=product+1d;
        double recovered=sum-product,residual=(product-(sum-recovered))+(1d-recovered);
        float rounded=(float)sum;if(float.IsInfinity(rounded))return float.PositiveInfinity;
        if((double)rounded<sum||(double)rounded==sum&&residual>0)rounded=BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(rounded)+1);
        return rounded;
    }
    static bool FinitePositive(float value)=>value>0&&!float.IsInfinity(value);
    public static string LastAttachRejection{get;private set;}
    static bool RejectAttachment(string reason,Dictionary<string,int> replacements,bool log=true)
    {replacements.Clear();LastAttachRejection=reason;if(log)Debug.LogWarning("MATURE_BANK_ATTACH_REJECT "+reason);return false;}

    public static bool TryAttach(NeonMapNaturalAssetBank original,out NeonMapNaturalAssetBank.Species[] palette,out Dictionary<string,int> replacements)
    {
        palette=original==null?null:original.species;replacements=new Dictionary<string,int>(StringComparer.Ordinal);LastAttachRejection=null;
        var bank=Resources.Load<NeonMatureTreeBank>(Resource);if(bank==null)return RejectAttachment("optional resource absent",replacements,false);
        bool diagnostic=NeonSaveSystem.IsDiagnosticRun&&Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-mature-trees-candidate")>=0;
        var inputs=Resources.Load<TextAsset>("NeonMatureTrees/SourceInputs");
        // Stale optional banks fall back to the fully validated Nature bank.
        // Upstream Nature publication never depends on this optional resource.
        if(original==null||original.species==null||original.placements==null||!original.geometryReviewed)return RejectAttachment("original Nature bank incomplete/unreviewed",replacements);
        if(bank.format!=1||(!bank.approvedForRuntime&&!diagnostic))return RejectAttachment("format/approval",replacements);
        if(bank.baseGeometrySha256!=original.geometrySha256)return RejectAttachment("base geometry",replacements);
        if(bank.basePoseSha256!=PoseHash(original.placements))return RejectAttachment("original placement poses",replacements);
        if(inputs==null||Hash(inputs.bytes)!=bank.sourceInputsSha256)return RejectAttachment("source input bytes",replacements);
        if(bank.mapSha256!=original.mapSha256||bank.terrainGeometrySha256!=original.terrainGeometrySha256||bank.profileHash!=original.profileHash||bank.buildingSha256!=original.buildingSha256||bank.parcelGeometrySha256!=original.parcelGeometrySha256||bank.urbanProducerPinsSha256!=original.urbanProducerPinsSha256||bank.poiRevision!=original.poiRevision)return RejectAttachment("map/terrain/profile/building/parcel/producer/POI headers",replacements);
        if(bank.species==null||bank.species.Length==0||bank.overrides==null||bank.overrides.Length==0)return RejectAttachment("empty palette/overrides",replacements);
        var placements=original.placements.ToDictionary(p=>p.id,StringComparer.Ordinal);
        foreach(var p in bank.overrides)
        {
            if(p==null||p.placementId==null||!p.placementId.StartsWith("map:park:",StringComparison.Ordinal)||!placements.TryGetValue(p.placementId,out var source)||p.originalPoseSha256!=PoseHash(source)||p.species<0||p.species>=bank.species.Length||source.species<0||source.species>=original.species.Length||original.species[source.species]==null||!original.species[source.species].tree||bank.species[p.species]==null||!bank.species[p.species].tree||!(source.scale>=.85f&&source.scale<=1.25f)||replacements.ContainsKey(p.placementId))return RejectAttachment("invalid unchanged park override "+(p==null?"<null>":p.placementId),replacements);
            float required=RequiredClearanceRadius(bank.species[p.species].actualVertexRadius,source.scale);
            if(!FinitePositive(p.clearanceRadius)||!FinitePositive(required)||p.clearanceRadius<required)return RejectAttachment("certified clearance "+p.placementId+" stored="+p.clearanceRadius.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+" required="+required.ToString("R",System.Globalization.CultureInfo.InvariantCulture),replacements);
            replacements.Add(p.placementId,original.species.Length+p.species);
        }
        foreach(var s in bank.species)if(s==null||!s.tree||s.near==null||s.middle==null||s.far==null||s.trunk==null||s.triangles==null||s.triangles.Length!=3||s.triangles.Any(t=>t<=0))return RejectAttachment("source mesh/trunk/triangle metadata",replacements);
        if(bank.proofs==null||bank.proofs.Length!=bank.species.Length)return RejectAttachment("source proofs",replacements);
        var starts=new Dictionary<string,float>(StringComparer.Ordinal);
        foreach(var proof in bank.proofs){if(proof==null||string.IsNullOrEmpty(proof.sourceId)||!FinitePositive(proof.farStartMetres)||proof.farStartMetres<90||starts.ContainsKey(proof.sourceId))return RejectAttachment("source far threshold",replacements);starts.Add(proof.sourceId,proof.farStartMetres);}
        farStarts.Clear();foreach(var pair in starts)farStarts.Add(pair.Key,pair.Value);
        palette=original.species.Concat(bank.species).ToArray();NeonMatureTreeWorkTrace.Bind(bank,original);return true;
    }
}

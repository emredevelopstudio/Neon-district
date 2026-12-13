using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// A build snapshot records its own absolute directory and baseline parcel
// layout. The same editor sources are present in both projects for GPS pinning.
public static class NeonCareerSnapshotReview
{
    const string Root = "CareerSnapshotInputs";
    const string Placement = "Assets/Resources/NeonMap/UrbanLayout.json";
    const string Accepted = "Assets/Editor/NeonExactPreview/ParcelFrontage/Accepted.plan.json";
    const string ParcelReport = "Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Karten-Neubau-Bauflaechen-Pruefung.json";
    const string Activation = "Assets/Resources/NeonMap/ExactRoadAcceptance.json";
    const string MatureBankPath = "Assets/Resources/NeonMatureTrees/Bank.asset";
    const string MatureRun = Root + "/MatureSelection.json";
    const string MatureCases = "Tools/CityCompletion20261113/Green/MatureNativeFixture/Cases.json";
    [Serializable] sealed class Receipt { public Evidence[] reports; }
    [Serializable] sealed class Evidence { public string path; }
    [Serializable] sealed class MatureSelection
    {
        public string startedUtc, baselineBankSha256, selectionSha256, originalPoseSha256;
        public int placements;
    }
    [Serializable] sealed class MatureReport
    {
        public bool passed;
        public string utc, geometrySha256, sourceInputsSha256, basePoseSha256;
        public NeonMatureTreeNativeFixture.RuntimeAttachmentResult runtimeAttachment;
    }
    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    static string MatureSelectionHash(NeonMatureTreeBank bank)
    {
        // Match an individual park root, tree family, original pose and clearance.
        // The Nature producer pins may change between builds while these stay equal.
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        {
            foreach (var item in bank.overrides.OrderBy(entry => entry.placementId, StringComparer.Ordinal))
            {
                writer.Write(item.placementId);
                writer.Write(bank.species[item.species].id);
                writer.Write(item.originalPoseSha256);
                writer.Write(item.clearanceRadius);
            }
            writer.Flush();
            return NeonMatureTreeBank.Hash(stream.ToArray());
        }
    }

    static MatureSelection ReadMatureSelection()
    {
        var bank = AssetDatabase.LoadAssetAtPath<NeonMatureTreeBank>(MatureBankPath);
        MatureSelection selection;
        if (File.Exists(MatureRun))
            selection = JsonUtility.FromJson<MatureSelection>(File.ReadAllText(MatureRun));
        else
        {
            var previous = JsonUtility.FromJson<MatureReport>(File.ReadAllText(MatureCases));
            var check = previous.runtimeAttachment;
            string fileHash = NeonMatureTreeBank.Hash(File.ReadAllBytes(MatureBankPath));
            Require(previous.passed && bank != null && bank.approvedForRuntime &&
                    check != null && check.passed && !check.diagnosticOnly && check.nativeClearanceCertified &&
                    check.bankFileShaAfter == fileHash && previous.geometrySha256 == bank.geometrySha256 &&
                    previous.sourceInputsSha256 == bank.sourceInputsSha256 &&
                    previous.basePoseSha256 == bank.basePoseSha256 && check.positiveReplacementCount == bank.overrides.Length,
                    "Previous serialized and natively reviewed mature-tree selection required");
            selection = new MatureSelection {
                baselineBankSha256 = fileHash, originalPoseSha256 = bank.basePoseSha256,
                selectionSha256 = MatureSelectionHash(bank), placements = bank.overrides.Length
            };
        }
        var original = Resources.Load<NeonMapNaturalAssetBank>(NeonMapNaturalAssetBank.Resource);
        Require(selection != null && selection.placements > 0 && original != null &&
                selection.originalPoseSha256 == NeonMatureTreeBank.PoseHash(original.placements),
                "The current Nature bank moved the originally reviewed park roots");
        return selection;
    }

    static void SetMatureReviewStart(string startedUtc)
    {
        var selection = ReadMatureSelection();
        selection.startedUtc = startedUtc;
        File.WriteAllText(MatureRun, JsonUtility.ToJson(selection,true), new UTF8Encoding(false));
    }

    static void StartMatureReview()
    {
        SetMatureReviewStart(DateTime.UtcNow.ToString("o"));
        // This public fixture owns the editor exit status. It first checks the
        // Nature bank before URP initialization, then keeps the actual GPU and
        // pipeline instance throughout the bake, native cases and approval.
        NeonMatureTreeNativeFixture.RunBakeValidateApprove();
    }

    static void CheckMatureReview()
    {
        var selection = JsonUtility.FromJson<MatureSelection>(File.ReadAllText(MatureRun));
        var result = JsonUtility.FromJson<MatureReport>(File.ReadAllText(MatureCases));
        var check = result.runtimeAttachment;
        var bank = AssetDatabase.LoadAssetAtPath<NeonMatureTreeBank>(MatureBankPath);
        var original = Resources.Load<NeonMapNaturalAssetBank>(NeonMapNaturalAssetBank.Resource);
        var inputs = Resources.Load<TextAsset>("NeonMatureTrees/SourceInputs");
        Require(selection != null && !string.IsNullOrEmpty(selection.startedUtc) &&
                result.passed && check != null && check.passed && !check.diagnosticOnly &&
                check.serializedReloaded && check.nativeClearanceCertified && check.positiveTryAttachInvoked &&
                string.CompareOrdinal(result.utc, selection.startedUtc) >= 0 &&
                check.negativeControls.Count == 3 && check.negativeControls.All(c => c.passed && c.actualTryAttachInvoked),
                "Fresh native mature-tree GPU/source and serialized attachment cases required");
        Require(bank != null && bank.approvedForRuntime && original != null && inputs != null &&
                result.geometrySha256 == bank.geometrySha256 && check.geometrySha256 == bank.geometrySha256 &&
                bank.baseGeometrySha256 == original.geometrySha256 && check.baseGeometrySha256 == original.geometrySha256 &&
                bank.basePoseSha256 == selection.originalPoseSha256 && bank.basePoseSha256 == NeonMatureTreeBank.PoseHash(original.placements) &&
                bank.sourceInputsSha256 == NeonMatureTreeBank.Hash(inputs.bytes) &&
                bank.sourceInputsSha256 == NeonMatureTreeBake.CurrentInputsSha256() &&
                bank.sourceInputsSha256 == result.sourceInputsSha256 && bank.sourceInputsSha256 == check.sourceInputsSha256 &&
                check.bankFileShaAfter == NeonMatureTreeBank.Hash(File.ReadAllBytes(MatureBankPath)) &&
                check.originalBankFileShaAfter == NeonMatureTreeBank.Hash(File.ReadAllBytes(AssetDatabase.GetAssetPath(original))),
                "Mature fixture belongs to different serialized banks or producer inputs");
        Require(bank.overrides.Length == selection.placements && check.positiveReplacementCount == selection.placements &&
                MatureSelectionHash(bank) == selection.selectionSha256, "Mature park replacements, pose, family or clearance changed");
        Debug.Log($"MATURE_SELECTION_RETAINED {selection.placements} roots; selection={selection.selectionSha256}; base={original.geometrySha256}");
    }
    public static void Run()
    {
        try
        {
            Require(Application.isBatchMode && !Application.isPlaying, "Offline snapshot required");
            string expected = File.ReadAllText(Root + "/directory.txt").Trim();
            Require(string.Equals(Path.GetFullPath("."), expected, StringComparison.OrdinalIgnoreCase), "Snapshot location differs");
            var previous = JsonUtility.FromJson<NeonMapUrbanLayout.BakeDocument>(File.ReadAllText(Root + "/UrbanLayout.json"));
            var current = NeonMapUrbanLayout.ValidateReviewedBakeDocument(File.ReadAllText(Placement));
            Require(current.payloadJson == previous.payloadJson && current.payloadSha256 == previous.payloadSha256 &&
                    current.sourceInputsSha256 == previous.sourceInputsSha256, "World placement or spatial inputs changed");
            var args = Environment.GetCommandLineArgs();
            int option = Array.IndexOf(args, "-career-review-step");
            Require(option >= 0 && option + 1 < args.Length, "Missing career review step");
            var step = args[option + 1];
            switch (step)
            {
                case "details":
                    NeonMapUrbanBakeBuilder.ValidateCurrentResourceForBuild();
                    if (!NeonReferenceUrbanPhysicalValidation.Export().passed)
                        throw new InvalidOperationException("Current physical bodies, POIs or terrain failed");
                    var cache = NeonMapUrbanGeometryCacheBake.Bake();
                    Require(cache.passed && cache.cachedBuildings == cache.reusedBuildings, "Placed source meshes differ");
                    NeonMapPedestrianBakeBuilder.PrepareValidateAndPublish();
                    NeonMapPedestrianBakeBuilder.ValidateCurrentBankForBuild();
                    break;
                case "frontage":
                    var plan = JsonUtility.FromJson<NeonMapParcelFrontageBank.Plan>(File.ReadAllText(Root + "/Accepted.plan.json"));
                    Require(plan.pins.urbanPayloadSha256 == current.payloadSha256, "Frontage owner differs");
                    plan.pins.urbanFileSha256 = NeonReferenceRelayoutMigration.Hash(Placement);
                    plan.pins.parcelAuditSha256 = NeonReferenceRelayoutMigration.Hash(ParcelReport);
                    var planPath = Root + "/Frontages.json";
                    File.WriteAllText(planPath, JsonUtility.ToJson(plan,true), new UTF8Encoding(false));
                    var proof = NeonMapParcelFrontageBuilder.PrepareCandidateFrom(planPath);
                    Require(proof.acceptedFeatures == plan.features.Length && File.ReadAllText(Accepted) == File.ReadAllText(planPath), "A reviewed feature changed");
                    var surface = NeonMapParcelFrontageValidation.Export();
                    Require(surface.actualGeometryPass && surface.sourceInputsUnchanged && surface.intersections == 0, "Frontage geometry failed");
                    NeonMapParcelFrontageBuilder.PublishGeometryReviewedBank();
                    break;
                case "props":
                    NeonMapParcelPropsBake.Bake();
                    NeonMapParcelPropsBake.ValidateForBuild();
                    break;
                case "nature":
                    NeonMapNaturalAssetBake.Bake();
                    NeonMapNaturalAssetValidation.ValidateForBuild();
                    // Publishing Nature invalidates a previous mature review even when all roots are identical.
                    if (File.Exists(MatureRun)) SetMatureReviewStart(null);
                    break;
                case "mature":
                    StartMatureReview();
                    return;
                case "navigation":
                    if (File.Exists(MatureRun)) CheckMatureReview();
                    NeonExactRoadWorld.AuditForce = true;
                    NeonExactPoiLayout.AuditForce = true;
                    var old = Resources.Load<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactBakeResource);
                    Require(old != null && old.candidateTest && old.qaPending, "Initial candidate missing");
                    string publishedDigest = old.networkGeometrySha256;
                    string sourceRevision = old.sourceRevision;
                    var reports = JsonUtility.FromJson<Receipt>(Resources.Load<TextAsset>(
                        NeonEuropeanRoadNetwork.ExactCandidateEvidenceResource).text);
                    var activation = JsonUtility.FromJson<NeonExactRoadActivation.Manifest>(File.ReadAllText(Activation));
                    Require(activation.qaPending && sourceRevision == activation.sourceRevision, "Initial candidate differs");
                    // The production graph includes the asphalt-checked junctions
                    // and private ports. Build() alone only returns their parent.
                    NeonExactNavigationValidation.Validate();
                    var reviewed = AssetDatabase.LoadAssetAtPath<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactPreviewPath);
                    Require(reviewed != null && reviewed.sourceRevision == NeonExactNavigationBakeTool.SourceRevision(),
                        "Missing fresh current-world navigation review");
                    var network = NeonEuropeanRoadNetwork.RestoreExactBake(reviewed);
                    Require(NeonEuropeanRoadNetwork.ExactNetworkDigest(network) == publishedDigest, "Reviewed GPS geometry differs");
                    var export = NeonExactNavigationBakeTool.ExportCandidateForWindows(network, reports.reports.Select(r => r.path).ToArray());
                    activation.sourceRevision = export.sourceRevision;
                    activation.navigationInputsSha256 = export.navigationInputsSha256;
                    File.WriteAllText(Activation, JsonUtility.ToJson(activation,true), new UTF8Encoding(false));
                    AssetDatabase.ImportAsset(Activation, ImportAssetOptions.ForceSynchronousImport);
                    NeonExactRoadWorld.AuditForce = false;
                    NeonExactPoiLayout.AuditForce = false;
                    NeonReferenceWorldBuildReadiness.ValidateForBuild();
                    break;
                default: throw new ArgumentException("Unknown snapshot review step");
            }
            Debug.Log("CAREER SNAPSHOT PASS " + step);
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }
}

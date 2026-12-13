using System;
using System.Collections.Generic;

// Explicit model-view coverage contract only. It never changes normal14,
// streets, cameras, source poses, runtime instance checks or measurement policy.
public sealed partial class NeonRealBuildingQaInput
{
    public const string CurrentActiveFamilyPolicy="current-active-assigned-model-families-v1";
    public string coveragePolicy;
    public string[] activeAssignedTemplateIds;
    public static string[] ActiveAssignedFamilyIds(NeonMapBuildingVariantsBank bank)
    {
        if(bank==null||bank.Assignments==null||bank.Assignments.Length==0||bank.Templates==null)throw new InvalidOperationException("Published nonempty assigned model bank required.");
        var known=new HashSet<string>(StringComparer.Ordinal);foreach(var t in bank.Templates)
            if(t==null||string.IsNullOrEmpty(t.Id)||!known.Add(t.Id))throw new InvalidOperationException("Empty/duplicate actual template.");
        var active=new HashSet<string>(StringComparer.Ordinal);foreach(var a in bank.Assignments)
        {
            if(a==null||string.IsNullOrEmpty(a.TemplateId)||!known.Contains(a.TemplateId))throw new InvalidOperationException("Actual assignment has an unknown/empty model family.");
            active.Add(a.TemplateId);
        }
        var result=new List<string>(active);result.Sort(StringComparer.Ordinal);return result.ToArray();
    }
    public static void ValidateActiveFamilyCoverageIfDeclared(NeonRealBuildingQaInput input,NeonMapBuildingVariantsBank bank)
    {
        if(input==null)throw new InvalidOperationException("Actual model input missing.");
        if(string.IsNullOrEmpty(input.coveragePolicy))
        {
            if(input.activeAssignedTemplateIds!=null&&input.activeAssignedTemplateIds.Length!=0)throw new InvalidOperationException("Active model IDs require their explicit coverage policy.");
            return; // Original format2 partial view inputs retain their old scope.
        }
        if(input.coveragePolicy!=CurrentActiveFamilyPolicy||input.cases==null||input.activeAssignedTemplateIds==null)throw new InvalidOperationException("Unknown/incomplete active model coverage policy.");
        var current=ActiveAssignedFamilyIds(bank);var declared=new HashSet<string>(StringComparer.Ordinal);var rendered=new HashSet<string>(StringComparer.Ordinal);
        foreach(var id in input.activeAssignedTemplateIds)if(string.IsNullOrEmpty(id)||!declared.Add(id))throw new InvalidOperationException("Empty/duplicate declared active family.");
        foreach(var c in input.cases)if(c==null||string.IsNullOrEmpty(c.templateId)||!rendered.Add(c.templateId))throw new InvalidOperationException("Current coverage requires one actual case per assigned family.");
        if(current.Length!=input.cases.Count||declared.Count!=current.Length||!declared.SetEquals(current)||!rendered.SetEquals(current))throw new InvalidOperationException("Actual published assigned families differ from complete current case coverage. Unused retired templates are not required, missing active models are not waived.");
    }
}

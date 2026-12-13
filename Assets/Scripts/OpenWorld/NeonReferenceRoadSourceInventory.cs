using System;
using System.Collections.Generic;

// Exact expected identities for the newly authored reference revision. Counts
// are consequences of the complete source sets, never a permit for missing roads.
public static class NeonReferenceRoadSourceInventory
{
    public static HashSet<string> Native()
    {
        var layout=NeonExactRoadLayout.Shared;var plan=NeonMasterPlan.Load();
        if(plan==null||plan.Lines.Count<=0||layout.NativeLineCount!=plan.Lines.Count||layout.ExcludedCloverComponentCount!=0||layout.AdditionLineCount!=0)throw new InvalidOperationException("Incomplete current native map inventory");
        var result=new HashSet<string>(StringComparer.Ordinal);foreach(var line in layout.Lines)if(!result.Add(line.Id))throw new InvalidOperationException("Duplicate current native source: "+line.Id);
        if(result.Count!=plan.Lines.Count)throw new InvalidOperationException("Native source multiset differs from current parsed map");return result;
    }
    public static HashSet<string> All()
    {
        var result=Native();
        void Add(string id){if(string.IsNullOrEmpty(id)||!result.Add(id))throw new InvalidOperationException("Duplicate/empty current world source: "+id);}
        foreach(var reference in NeonMapRoadReferences.Visible)Add(reference.Id);
        foreach(string id in new[]{"private:reference:neon-ring:pit","private:reference:suzuka:pit","access:home","access:workshop","access:fontanelles","access:meditation","access:raceway"})Add(id);
        foreach(var site in NeonDestinations.All)Add(site.RoadId);return result;
    }
    public static void RequireObserved(HashSet<string> all,HashSet<string> native)
    {
        if(all==null||native==null||!native.SetEquals(Native())||!all.SetEquals(All()))throw new InvalidOperationException("Observed network sources differ from the complete current authored map, preserved references or functional private accesses");
    }
}

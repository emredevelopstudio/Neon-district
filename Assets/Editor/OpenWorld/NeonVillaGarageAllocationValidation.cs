using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class NeonVillaGarageAllocationValidation
{
    public static void Run()
    {
        try
        {
            var type = typeof(VillaGarageTransition).Assembly.GetType("NeonVillaGarageAllocation", true);
            var migrate = type.GetMethod("Migrate", BindingFlags.Static | BindingFlags.NonPublic);
            var move = type.GetMethod("TryMove", BindingFlags.Static | BindingFlags.NonPublic);
            var owned = new List<string> { "a", "b", "c", "d", "e" };
            var layout = migrate.Invoke(null, new object[] { owned, new List<string> { "a", "b", "c" }, new List<string> { "b", "d" }, 2, 2 });
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var first = (List<string>)layout.GetType().GetField("First", flags).GetValue(layout);
            var second = (List<string>)layout.GetType().GetField("Second", flags).GetValue(layout);
            var overflow = (List<string>)layout.GetType().GetField("Overflow", flags).GetValue(layout);
            var unique = new HashSet<string>(first); unique.UnionWith(second); unique.UnionWith(overflow);
            if (first.Count != 2 || second.Count != 2 || overflow.Count != 1 || unique.Count != owned.Count)
                throw new InvalidOperationException("migration lost or duplicated a vehicle");
            if ((bool)move.Invoke(null, new object[] { layout, true, "a", 2 })) throw new InvalidOperationException("moved into full garage");
            if (!(bool)move.Invoke(null, new object[] { layout, true, "a", 3 }) || first.Contains("a") || !second.Contains("a"))
                throw new InvalidOperationException("move failed");
            Debug.Log("GARAGE ALLOCATION PASS: duplicates, capacity, overflow and move");
            EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogError("GARAGE ALLOCATION FAIL: " + error); EditorApplication.Exit(1); }
    }
}

using System;
using System.Reflection;
using System.Runtime.CompilerServices;

static class Jit
{
    static int Main(string[] args)
    {
        var assembly = Assembly.LoadFrom(args[0]);
        int ok = 0, bad = 0;
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        for (int n = 1; n < args.Length; n++)
        {
            var type = assembly.GetType(args[n], true);
            foreach (var method in type.GetMethods(all))
            {
                if (method.IsAbstract || method.ContainsGenericParameters) continue;
                try { RuntimeHelpers.PrepareMethod(method.MethodHandle); ok++; }
                catch (Exception error) { bad++; Console.WriteLine("FAIL " + type.Name + "." + method.Name + " " + error.GetType().Name + ": " + error.Message); }
            }
        }
        Console.WriteLine("JIT ok " + ok + " fail " + bad);
        return bad == 0 ? 0 : 1;
    }
}

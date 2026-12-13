using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
class InspectAssembly
{
    static void Main(string[] args)
    {
        var resolver=new DefaultAssemblyResolver();resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[0])));
        using(var assembly=AssemblyDefinition.ReadAssembly(args[0],new ReaderParameters{AssemblyResolver=resolver,ReadSymbols=false}))
        using(var writer=new StreamWriter(args[1]))
        foreach(var type in assembly.MainModule.GetTypes().Where(t=>args.Skip(2).Any(root=>t.FullName==root||t.FullName.StartsWith(root+"/"))))
        {
            writer.WriteLine("TYPE "+type.FullName);
            foreach(var field in type.Fields)writer.WriteLine("FIELD "+field.FullName);
            foreach(var method in type.Methods)
            {
                writer.WriteLine("METHOD "+method.FullName);
                if(method.HasBody)foreach(var instruction in method.Body.Instructions)writer.WriteLine(instruction);
            }
        }
    }
}

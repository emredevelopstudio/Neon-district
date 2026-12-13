using System;
using System.IO;
using Mono.Cecil;
class PublicizeReference
{
    static void Main(string[] args)
    {
        if(File.Exists(args[1]))throw new Exception("Reference output already exists");
        var resolver=new DefaultAssemblyResolver();resolver.AddSearchDirectory(args[2]);
        using(var assembly=AssemblyDefinition.ReadAssembly(args[0],new ReaderParameters{AssemblyResolver=resolver,ReadingMode=ReadingMode.Immediate}))
        {
            foreach(var t in assembly.MainModule.GetTypes())
            {
                t.Attributes=(t.Attributes&~TypeAttributes.VisibilityMask)|(t.IsNested?TypeAttributes.NestedPublic:TypeAttributes.Public);
                foreach(var m in t.Methods)m.Attributes=(m.Attributes&~MethodAttributes.MemberAccessMask)|MethodAttributes.Public;
                foreach(var f in t.Fields)f.Attributes=(f.Attributes&~FieldAttributes.FieldAccessMask)|FieldAttributes.Public;
            }
            assembly.Write(args[1]);
        }
    }
}

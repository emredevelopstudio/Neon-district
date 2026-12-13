using Mono.Cecil; using Mono.Cecil.Cil; using System.Text.RegularExpressions;
// Vergleicht Konstruktoren zweier DLLs als Multimenge von Anweisungen (Reihenfolge egal).
ModuleDefinition Load(string p){ var r=new DefaultAssemblyResolver(); r.AddSearchDirectory(Path.GetDirectoryName(args[0])); return ModuleDefinition.ReadModule(p,new ReaderParameters{AssemblyResolver=r}); }
var a=Load(args[0]); var b=Load(args[1]);
string Op(Instruction i){ if(i.Operand is FieldReference f && f.DeclaringType.Name=="<PrivateImplementationDetails>"){ var d=f.Resolve(); return i.OpCode+" DATA"+Convert.ToHexString(d.InitialValue);} if(i.Operand is Instruction) return i.OpCode+" ->"; return Regex.Replace(i.OpCode+" "+i.Operand,@"d__\d+|DisplayClass\d+_\d+|b__\d+_\d+",""); }
foreach(var name in args.Skip(2)){ var t=a.GetType(name); var u=b.GetType(name);
  foreach(var m in t.Methods.Where(x=>x.IsConstructor)){ var n=u.Methods.First(x=>x.FullName==m.FullName);
    var x=m.Body.Instructions.Select(Op).OrderBy(s=>s).ToList(); var y=n.Body.Instructions.Select(Op).OrderBy(s=>s).ToList();
    Console.WriteLine((x.SequenceEqual(y)?"GLEICH ":"ANDERS ")+m.FullName+" "+x.Count+"/"+y.Count);
    if(!x.SequenceEqual(y)){ foreach(var s in x.Except(y)) Console.WriteLine("  nur A: "+s); foreach(var s in y.Except(x)) Console.WriteLine("  nur B: "+s);} } }

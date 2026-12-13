using Mono.Cecil; using Mono.Cecil.Cil;
ModuleDefinition Load(string p){ var r=new DefaultAssemblyResolver(); r.AddSearchDirectory(Path.GetDirectoryName(args[0])); return ModuleDefinition.ReadModule(p,new ReaderParameters{AssemblyResolver=r}); }
var a=Load(args[0]); var b=Load(args[1]);
string Op(Instruction i){ if(i.Operand is FieldReference f && f.DeclaringType.Name=="<PrivateImplementationDetails>"){ var d=f.Resolve(); return i.OpCode+" DATA["+string.Join(",",Enumerable.Range(0,d.InitialValue.Length/4).Select(j=>BitConverter.ToSingle(d.InitialValue,4*j)))+"]"; }
  if(i.Operand is Instruction t) return i.OpCode+" ->"+t.Offset; if(i.Operand is Instruction[] ts) return i.OpCode+" switch"+ts.Length; return i.OpCode+" "+i.Operand; }
var tb=b.GetTypes().ToDictionary(t=>t.FullName); int diffs=0, methods=0;
var only=args.Skip(2).ToHashSet(); foreach(var t in a.GetTypes()){ if(only.Count>0 && !only.Contains(t.FullName)) continue; if(!tb.TryGetValue(t.FullName,out var u)){Console.WriteLine("missing type "+t.FullName);continue;}
  foreach(var m2 in u.Methods.Where(x=>!t.Methods.Any(y=>y.FullName==x.FullName))) {Console.WriteLine("new method "+m2.FullName);diffs++;}
  foreach(var m in t.Methods.Where(x=>x.HasBody)){ methods++; var n=u.Methods.FirstOrDefault(x=>x.FullName==m.FullName); if(n==null){Console.WriteLine("missing method "+m.FullName);diffs++;continue;}
    var x=m.Body.Instructions.Select(Op).ToList(); var y=n.Body.Instructions.Select(Op).ToList();
    if(x.Count!=y.Count){Console.WriteLine("COUNT "+m.FullName);diffs++;continue;}
    for(int k=0;k<x.Count;k++) if(x[k]!=y[k]){Console.WriteLine($"{t.Name}.{m.Name} #{k}: {x[k]}  =>  {y[k]}");diffs++;} } }
Console.WriteLine($"types {a.GetTypes().Count()}/{b.GetTypes().Count()} methods {methods} differing instructions {diffs}");

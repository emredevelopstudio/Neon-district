using Mono.Cecil; using Mono.Cecil.Cil;
// (Kopie aus Tools/Fahrphysik-GTS20261123, erweitert um generische externe Methoden)
// transplant <target.dll> <source.dll> <out.dll> <method full name>...
// Copies the listed method bodies (or whole new methods) from a player-compiled source assembly into the
// deployed target assembly. All Assembly-CSharp references are re-bound to the target's own definitions.
var tPath=args[0]; var sPath=args[1]; var oPath=args[2]; var names=args.Skip(3).Where(a=>!a.StartsWith("--")).ToList();
var res=new DefaultAssemblyResolver(); res.AddSearchDirectory(Path.GetDirectoryName(tPath));
var tAsm=AssemblyDefinition.ReadAssembly(tPath,new ReaderParameters{AssemblyResolver=res,ReadingMode=ReadingMode.Immediate});
var sAsm=AssemblyDefinition.ReadAssembly(sPath,new ReaderParameters{AssemblyResolver=res,ReadingMode=ReadingMode.Immediate});
var T=tAsm.MainModule; var S=sAsm.MainModule;
void Fail(string m){Console.Error.WriteLine("FAIL "+m);Environment.Exit(2);}
bool Internal(TypeReference t)=> t.Scope==S || (t.Scope is ModuleDefinition md && md==S) || (t.Scope is AssemblyNameReference a && a.Name==S.Assembly.Name.Name);
TypeDefinition TDef(TypeReference t){ var d=T.GetType(t.FullName.Replace('/', '/')); if(d==null) d=T.GetTypes().FirstOrDefault(x=>x.FullName==t.FullName); if(d==null && t.Name.StartsWith("__JobReflectionRegistrationOutput__") && !t.IsNested){ var st=t.Resolve(); d=new TypeDefinition(st.Namespace,st.Name,st.Attributes,T.TypeSystem.Object); T.Types.Add(d); Console.WriteLine("+ new type "+d.FullName); }
  if(d==null) Fail("type missing in target: "+t.FullName); return d; }
TypeReference MapT(TypeReference t, IGenericParameterProvider ctx){
  if(t==null) return null;
  if(t is GenericParameter gp) return gp.Owner is MethodReference ? ((MethodDefinition)ctx).GenericParameters[gp.Position] : gp; // methods here are non-generic
  if(t is ArrayType at) return new ArrayType(MapT(at.ElementType,ctx),at.Rank);
  if(t is ByReferenceType br) return new ByReferenceType(MapT(br.ElementType,ctx));
  if(t is PointerType pt) return new PointerType(MapT(pt.ElementType,ctx));
  if(t is RequiredModifierType rm) return new RequiredModifierType(MapT(rm.ModifierType,ctx),MapT(rm.ElementType,ctx));
  if(t is GenericInstanceType gi){ var g=new GenericInstanceType(MapT(gi.ElementType,ctx)); foreach(var a in gi.GenericArguments) g.GenericArguments.Add(MapT(a,ctx)); return g; }
  if(Internal(t)) return TDef(t);
  return T.ImportReference(t);
}
string Sig(MethodReference m)=> m.Name+"("+string.Join(",",m.Parameters.Select(p=>p.ParameterType.FullName))+")"+m.ReturnType.FullName;
MethodReference MapM(MethodReference m, IGenericParameterProvider ctx){
  if(m is GenericInstanceMethod gim){ var g=new GenericInstanceMethod(MapM(gim.ElementMethod,ctx)); foreach(var a in gim.GenericArguments) g.GenericArguments.Add(MapT(a,ctx)); return g; }
  var decl=MapT(m.DeclaringType,ctx);
  if(decl is TypeDefinition td){ var d=td.Methods.FirstOrDefault(x=>Sig(x)==Sig(m)); if(d==null) Fail("method missing in target: "+m.FullName); return d; }
  // External method (incl. generic methods such as GetComponent<T>): Cecil imports it with its own generic parameters.
  if(!Internal(m.DeclaringType.GetElementType()) && !(m.DeclaringType is GenericInstanceType gt && gt.GenericArguments.Any(a=>Internal(a.GetElementType())))) return T.ImportReference(m);
  // external or generic-instance declaring type: rebuild reference with mapped types
  var r=new MethodReference(m.Name,MapT(m.ReturnType,ctx),decl){HasThis=m.HasThis,ExplicitThis=m.ExplicitThis,CallingConvention=m.CallingConvention};
  foreach(var p in m.Parameters) r.Parameters.Add(new ParameterDefinition(MapT(p.ParameterType,ctx)));
  foreach(var g in m.GenericParameters) r.GenericParameters.Add(new GenericParameter(g.Name,r));
  return Internal(m.DeclaringType.GetElementType())? r : T.ImportReference(r);
}
FieldReference MapF(FieldReference f, IGenericParameterProvider ctx){
  var decl=MapT(f.DeclaringType,ctx);
  if(decl is TypeDefinition td){
    var d=td.Fields.FirstOrDefault(x=>x.Name==f.Name);
    if(d==null && td.Name=="<PrivateImplementationDetails>"){ var sf=f.Resolve(); d=new FieldDefinition(sf.Name,sf.Attributes,MapT(sf.FieldType,ctx)){InitialValue=sf.InitialValue}; td.Fields.Add(d); Console.WriteLine("  + data field "+sf.Name); }
    // New private fields of an existing type (state of a transplanted method). Their initial value is the default;
    // a field initializer would live in the constructor, which is not transplanted.
    if(d==null && args.Contains("--add-fields")){ var sf=f.Resolve(); if(sf!=null && !sf.IsLiteral){ d=new FieldDefinition(sf.Name,sf.Attributes,MapT(sf.FieldType,ctx)); td.Fields.Add(d); Console.WriteLine("  + field "+td.Name+"."+sf.Name); } }
    if(d==null) Fail("field missing in target: "+f.FullName); return d; }
  return T.ImportReference(new FieldReference(f.Name,MapT(f.FieldType,ctx),decl));
}
foreach(var full in names){
  var sm=S.GetTypes().SelectMany(t=>t.Methods).SingleOrDefault(x=>x.FullName==full); if(sm==null) Fail("source method not found: "+full);
  var tt=TDef(sm.DeclaringType);
  var tm=tt.Methods.SingleOrDefault(x=>x.FullName==full);
  if(tm==null){ tm=new MethodDefinition(sm.Name,sm.Attributes,T.TypeSystem.Void){ImplAttributes=sm.ImplAttributes}; tt.Methods.Add(tm);
    tm.ReturnType=MapT(sm.ReturnType,tm); foreach(var p in sm.Parameters) tm.Parameters.Add(new ParameterDefinition(p.Name,p.Attributes,MapT(p.ParameterType,tm)));
    Console.WriteLine("+ new method "+tm.FullName); }
  else Console.WriteLine("~ body "+tm.FullName);
  var body=new MethodBody(tm){InitLocals=sm.Body.InitLocals,MaxStackSize=sm.Body.MaxStackSize};
  foreach(var v in sm.Body.Variables) body.Variables.Add(new VariableDefinition(MapT(v.VariableType,tm)));
  var map=new Dictionary<Instruction,Instruction>();
  foreach(var i in sm.Body.Instructions){ var n=Instruction.Create(OpCodes.Nop); n.OpCode=i.OpCode; map[i]=n; body.Instructions.Add(n); }
  foreach(var i in sm.Body.Instructions){ var n=map[i]; object o=i.Operand;
    n.Operand = o switch {
      null=>null, Instruction x=>map[x], Instruction[] xs=>xs.Select(x=>map[x]).ToArray(),
      VariableDefinition v=>body.Variables[v.Index], ParameterDefinition p=> p.Index<0? body.ThisParameter : tm.Parameters[p.Index],
      MethodReference m=>MapM(m,tm), FieldReference f=>MapF(f,tm), TypeReference t=>MapT(t,tm), CallSite c=>throw new Exception("calli"),
      _=>o }; }
  foreach(var h in sm.Body.ExceptionHandlers) body.ExceptionHandlers.Add(new ExceptionHandler(h.HandlerType){TryStart=map[h.TryStart],TryEnd=h.TryEnd==null?null:map[h.TryEnd],HandlerStart=map[h.HandlerStart],HandlerEnd=h.HandlerEnd==null?null:map[h.HandlerEnd],CatchType=MapT(h.CatchType,tm),FilterStart=h.FilterStart==null?null:map[h.FilterStart]});
  tm.Body=body;
}
tAsm.Write(oPath); Console.WriteLine("written "+oPath);

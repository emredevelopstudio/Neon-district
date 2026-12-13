using Mono.Cecil; using Mono.Cecil.Cil; using System.Text.RegularExpressions;
// graft <target.dll> <source.dll> <out.dll> <suffix> <type>...
// Brings the listed types of the deployed target up to the state of the player-compiled source: changed method
// bodies are replaced, missing methods, fields and whole types are added. Compiler-generated helpers that belong to
// changed methods are copied under a suffixed name, so they never collide with helpers of untouched methods.
var tPath=args[0]; var sPath=args[1]; var oPath=args[2]; var suffix=args[3]; var syncNames=args.Skip(4).ToList();
var res=new DefaultAssemblyResolver(); res.AddSearchDirectory(Path.GetDirectoryName(tPath)); foreach(var d in (Environment.GetEnvironmentVariable("GRAFT_REFS")??"").Split(';',StringSplitOptions.RemoveEmptyEntries)) res.AddSearchDirectory(d);
var T=AssemblyDefinition.ReadAssembly(tPath,new ReaderParameters{AssemblyResolver=res,ReadingMode=ReadingMode.Immediate}).MainModule;
var S=AssemblyDefinition.ReadAssembly(sPath,new ReaderParameters{AssemblyResolver=res,ReadingMode=ReadingMode.Immediate}).MainModule;
void Fail(string m){Console.Error.WriteLine("FAIL "+m);Environment.Exit(2);}
bool Internal(TypeReference t){t=t.GetElementType(); while(t.DeclaringType!=null)t=t.DeclaringType; return t.Scope==S||(t.Scope is ModuleDefinition md&&md==S)||(t.Scope is AssemblyNameReference a&&a.Name==S.Assembly.Name.Name);}
var tTypes=T.GetTypes().ToDictionary(t=>t.FullName);
var sTypes=S.GetTypes().ToDictionary(t=>t.FullName);
var typeMap=new Dictionary<TypeDefinition,TypeDefinition>(); var methodMap=new Dictionary<MethodDefinition,MethodDefinition>();
var work=new Queue<Action>(); int newTypes=0,newMethods=0,newFields=0,bodies=0;
bool Generated(string n)=>n.StartsWith("<");
TypeDefinition TDef(TypeReference r){
  var s=r.Resolve(); if(s==null)Fail("unresolved "+r.FullName);
  if(typeMap.TryGetValue(s,out var known))return known;
  bool closure=s.DeclaringType!=null&&Generated(s.Name)&&s.DeclaringType.Name!="<PrivateImplementationDetails>";
  if(!closure&&tTypes.TryGetValue(s.FullName,out var t)){typeMap[s]=t;return t;}
  return CloneType(s,closure);
}
TypeDefinition CloneType(TypeDefinition s,bool closure){
  var t=new TypeDefinition(s.Namespace,closure?s.Name+suffix:s.Name,s.Attributes){PackingSize=s.PackingSize,ClassSize=s.ClassSize};
  typeMap[s]=t; newTypes++; Console.WriteLine("+ type "+s.FullName+(closure?" as "+t.Name:""));
  if(s.HasGenericParameters)Fail("generic type "+s.FullName);
  if(s.DeclaringType!=null)TDef(s.DeclaringType).NestedTypes.Add(t); else T.Types.Add(t);
  if(s.BaseType!=null)t.BaseType=MapT(s.BaseType,null);
  foreach(var i in s.Interfaces)t.Interfaces.Add(new InterfaceImplementation(MapT(i.InterfaceType,null)));
  foreach(var f in s.Fields){var n=new FieldDefinition(f.Name,f.Attributes,MapT(f.FieldType,null)){Offset=f.Offset};if(f.HasConstant)n.Constant=f.Constant;if(f.InitialValue!=null&&f.InitialValue.Length>0)n.InitialValue=f.InitialValue;t.Fields.Add(n);}
  foreach(var m in s.Methods)MakeMethod(m,t,m.Name);
  foreach(var m in s.Methods){var sm=m;work.Enqueue(()=>CopyBody(sm,methodMap[sm]));}
  foreach(var n in s.NestedTypes)TDef(n);
  foreach(var p in s.Properties){var np=new PropertyDefinition(p.Name,p.Attributes,MapT(p.PropertyType,null));if(p.GetMethod!=null)np.GetMethod=methodMap[p.GetMethod];if(p.SetMethod!=null)np.SetMethod=methodMap[p.SetMethod];t.Properties.Add(np);}
  return t;
}
MethodDefinition MakeMethod(MethodDefinition m,TypeDefinition owner,string name){
  var n=new MethodDefinition(name,m.Attributes,T.TypeSystem.Void){ImplAttributes=m.ImplAttributes,SemanticsAttributes=m.SemanticsAttributes}; owner.Methods.Add(n); methodMap[m]=n; newMethods++;
  if(m.HasGenericParameters)Fail("generic method "+m.FullName);
  n.ReturnType=MapT(m.ReturnType,n); foreach(var p in m.Parameters){var np=new ParameterDefinition(p.Name,p.Attributes,MapT(p.ParameterType,n));if(p.HasConstant)np.Constant=p.Constant;n.Parameters.Add(np);}
  foreach(var o in m.Overrides)n.Overrides.Add(MapM(o,n));
  return n;
}
TypeReference MapT(TypeReference t,IGenericParameterProvider ctx){
  if(t==null)return null;
  if(t is GenericParameter gp){return gp.Owner is MethodReference?Fail2("generic method parameter "+gp):gp;}
  if(t is ArrayType at){var na=new ArrayType(MapT(at.ElementType,ctx),at.Rank);if(at.Rank>1){na.Dimensions.Clear();foreach(var d in at.Dimensions)na.Dimensions.Add(new ArrayDimension(d.LowerBound,d.UpperBound));}return na;}
  if(t is ByReferenceType br)return new ByReferenceType(MapT(br.ElementType,ctx));
  if(t is PointerType pt)return new PointerType(MapT(pt.ElementType,ctx));
  if(t is RequiredModifierType rm)return new RequiredModifierType(MapT(rm.ModifierType,ctx),MapT(rm.ElementType,ctx));
  if(t is GenericInstanceType gi){var g=new GenericInstanceType(MapT(gi.ElementType,ctx));foreach(var a in gi.GenericArguments)g.GenericArguments.Add(MapT(a,ctx));return g;}
  return Internal(t)?TDef(t):T.ImportReference(t);
}
TypeReference Fail2(string m){Fail(m);return null;}
string Sig(MethodReference m)=>m.Name+"("+string.Join(",",m.Parameters.Select(p=>p.ParameterType.FullName))+")"+m.ReturnType.FullName;
MethodReference MapM(MethodReference m,IGenericParameterProvider ctx){
  if(m is GenericInstanceMethod gim){var g=new GenericInstanceMethod(MapM(gim.ElementMethod,ctx));foreach(var a in gim.GenericArguments)g.GenericArguments.Add(MapT(a,ctx));return g;}
  if(Internal(m.DeclaringType)&&m.DeclaringType is not GenericInstanceType&&m.DeclaringType is not ArrayType){
    var sm=m.Resolve(); if(sm==null)Fail("unresolved "+m.FullName);
    if(methodMap.TryGetValue(sm,out var known))return known;
    var owner=TDef(sm.DeclaringType);
    if(methodMap.TryGetValue(sm,out known))return known;
    if(Generated(sm.Name)){ // local function or lambda of a changed method
      var n=MakeMethod(sm,owner,sm.Name+suffix); Console.WriteLine("+ helper "+n.Name); work.Enqueue(()=>CopyBody(sm,n)); return n; }
    var d=owner.Methods.FirstOrDefault(x=>Sig(x)==Sig(sm));
    if(d==null){ if(!syncNames.Contains(sm.DeclaringType.FullName))Fail("method missing in target: "+sm.FullName);
      var n=MakeMethod(sm,owner,sm.Name); Console.WriteLine("+ method "+n.FullName); work.Enqueue(()=>CopyBody(sm,n)); return n; }
    methodMap[sm]=d; return d;
  }
  var decl=MapT(m.DeclaringType,ctx);
  var r=new MethodReference(m.Name,T.TypeSystem.Void,decl){HasThis=m.HasThis,ExplicitThis=m.ExplicitThis,CallingConvention=m.CallingConvention};
  foreach(var g in m.GenericParameters)r.GenericParameters.Add(new GenericParameter(g.Name,r));
  TypeReference MG(TypeReference t){ // keep the open generic signature of external generic methods
    if(t is GenericParameter gp&&gp.Owner is MethodReference)return r.GenericParameters[gp.Position];
    if(t is GenericParameter)return t;
    if(t is ArrayType at)return new ArrayType(MG(at.ElementType),at.Rank);
    if(t is ByReferenceType br)return new ByReferenceType(MG(br.ElementType));
    if(t is RequiredModifierType rm)return new RequiredModifierType(MapT(rm.ModifierType,ctx),MG(rm.ElementType));
    if(t is GenericInstanceType gi){var g=new GenericInstanceType(MapT(gi.ElementType,ctx));foreach(var a in gi.GenericArguments)g.GenericArguments.Add(MG(a));return g;}
    return MapT(t,ctx);
  }
  r.ReturnType=MG(m.ReturnType); foreach(var p in m.Parameters)r.Parameters.Add(new ParameterDefinition(MG(p.ParameterType)));
  return r;
}
FieldReference MapF(FieldReference f,IGenericParameterProvider ctx){
  if(Internal(f.DeclaringType)&&f.DeclaringType is not GenericInstanceType){
    var sf=f.Resolve(); var owner=TDef(sf.DeclaringType);
    var d=owner.Fields.FirstOrDefault(x=>x.Name==sf.Name);
    if(d==null){ if(!syncNames.Contains(sf.DeclaringType.FullName)&&owner.Name!="<PrivateImplementationDetails>")Fail("field missing in target: "+sf.FullName);
      d=new FieldDefinition(sf.Name,sf.Attributes,MapT(sf.FieldType,null)); if(sf.HasConstant)d.Constant=sf.Constant; if(sf.InitialValue!=null&&sf.InitialValue.Length>0)d.InitialValue=sf.InitialValue; owner.Fields.Add(d); newFields++; }
    else if(d.FieldType.FullName!=MapT(sf.FieldType,null).FullName)Fail("field type differs: "+sf.FullName);
    return d;
  }
  return T.ImportReference(new FieldReference(f.Name,MapT(f.FieldType,ctx),MapT(f.DeclaringType,ctx)));
}
void CopyBody(MethodDefinition sm,MethodDefinition tm){
  if(!sm.HasBody)return; bodies++;
  var body=new MethodBody(tm){InitLocals=sm.Body.InitLocals,MaxStackSize=sm.Body.MaxStackSize};
  foreach(var v in sm.Body.Variables)body.Variables.Add(new VariableDefinition(MapT(v.VariableType,tm)));
  var map=new Dictionary<Instruction,Instruction>();
  foreach(var i in sm.Body.Instructions){var n=Instruction.Create(OpCodes.Nop);n.OpCode=i.OpCode;map[i]=n;body.Instructions.Add(n);}
  foreach(var i in sm.Body.Instructions)map[i].Operand=i.Operand switch{
    null=>null,Instruction x=>map[x],Instruction[] xs=>xs.Select(x=>map[x]).ToArray(),
    VariableDefinition v=>body.Variables[v.Index],ParameterDefinition p=>p.Index<0?body.ThisParameter:tm.Parameters[p.Index],
    MethodReference m=>MapM(m,tm),FieldReference f=>MapF(f,tm),TypeReference t=>MapT(t,tm),CallSite=>throw new Exception("calli"),_=>i.Operand};
  foreach(var h in sm.Body.ExceptionHandlers)body.ExceptionHandlers.Add(new ExceptionHandler(h.HandlerType){TryStart=map[h.TryStart],TryEnd=h.TryEnd==null?null:map[h.TryEnd],HandlerStart=map[h.HandlerStart],HandlerEnd=h.HandlerEnd==null?null:map[h.HandlerEnd],CatchType=MapT(h.CatchType,tm),FilterStart=h.FilterStart==null?null:map[h.FilterStart]});
  tm.Body=body;
}
string Norm(string s)=>Regex.Replace(Norm0(s),@"\$[a-z]{2}\d+","");
string Norm0(string s)=>Regex.Replace(Regex.Replace(Regex.Replace(Regex.Replace(s,@"\|\d+_\d+","|"),@">d__\d+",">d__"),@"DisplayClass\d+_\d+","DisplayClass"),@"(<>9__\d+_\d+|>b__\d+_\d+)",">b__");
string Op(Instruction i){
  if(i.Operand is FieldReference f&&f.DeclaringType.Name=="<PrivateImplementationDetails>")return i.OpCode+" DATA "+Convert.ToHexString(f.Resolve().InitialValue);
  if(i.Operand is Instruction t)return i.OpCode+" ->"+t.Offset; if(i.Operand is Instruction[] ts)return i.OpCode+" switch"+string.Join(",",ts.Select(x=>x.Offset)); return i.OpCode+" "+i.Operand;}
List<string> Text(MethodDefinition m)=>m.HasBody?m.Body.Instructions.Select(i=>Norm(Op(i))).ToList():new List<string>();
// Local functions and iterators count as part of the method that owns them.
List<string> Deep(MethodDefinition m,TypeDefinition owner,HashSet<string> seen){
  var all=Text(m); if(!m.HasBody||!seen.Add(m.FullName))return all;
  foreach(var i in m.Body.Instructions){
    if(i.Operand is MethodReference mr){MethodDefinition md=null;try{md=mr.Resolve();}catch{} if(md!=null&&md.Module==m.Module&&(Generated(md.Name)||Generated(md.DeclaringType.Name)&&md.DeclaringType.Name!="<PrivateImplementationDetails>")){
        all.AddRange(Deep(md,owner,seen)); if(Generated(md.DeclaringType.Name)&&md.DeclaringType.Name.Contains(">d__"))foreach(var x in md.DeclaringType.Methods)all.AddRange(Deep(x,owner,seen)); }} }
  return all; }
foreach(var name in syncNames){
  var s=sTypes[name]; if(!tTypes.TryGetValue(name,out var t)){TDef(s);continue;}
  typeMap[s]=t;
  // Opt-in (Grafik 2026-12-03): field visibility/readonly as in the source, e.g. a field that became internal
  // static in the source but is still private static readonly in the target (FieldAccessException at runtime).
  if(Environment.GetEnvironmentVariable("GRAFT_SYNC_FIELD_ATTRS")=="1")foreach(var f in s.Fields){var d=t.Fields.FirstOrDefault(x=>x.Name==f.Name);
    if(d!=null&&!Generated(f.Name)&&d.Attributes!=f.Attributes&&!d.IsLiteral&&!f.IsLiteral&&d.IsStatic==f.IsStatic){Console.WriteLine("~ field attr "+d.FullName+": "+d.Attributes+" -> "+f.Attributes);d.Attributes=f.Attributes;}}
  foreach(var f in s.Fields)if(!Generated(f.Name)&&!t.Fields.Any(x=>x.Name==f.Name))MapF(f,null);
  foreach(var m in s.Methods.Where(x=>!Generated(x.Name)).ToList()){
    var d=t.Methods.FirstOrDefault(x=>Sig(x)==Sig(m));
    if(d==null){if(!methodMap.ContainsKey(m)){var n=MakeMethod(m,t,m.Name);Console.WriteLine("+ method "+n.FullName);work.Enqueue(()=>CopyBody(m,n));}continue;}
    methodMap[m]=d;
    if(!Deep(m,s,new HashSet<string>()).SequenceEqual(Deep(d,t,new HashSet<string>()))){Console.WriteLine("~ body "+d.FullName);work.Enqueue(()=>CopyBody(m,d));}
  }
  foreach(var m in t.Methods.Where(x=>!Generated(x.Name)&&!s.Methods.Any(y=>Sig(x)==Sig(y))))Console.WriteLine("  (kept, no longer in source) "+m.FullName);
}
while(work.Count>0)work.Dequeue()();
T.Assembly.Write(oPath); Console.WriteLine($"written {oPath}: types +{newTypes}, methods +{newMethods}, fields +{newFields}, bodies {bodies}");

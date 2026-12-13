// Replace the compiled preloader type in a COPY of the existing Mono
// player assembly. All other game methods, fields and attributes are verified
// structurally before and after serialization, except for the exactly validated
// temporary background-state addition in the retained WorldLoading type.
// No engine/world/Shader data is
// rebuilt, repinned, or marked accepted by this tool.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Mono.Cecil;
using Mono.Cecil.Cil;

static class LoadingAssemblyBuild
{
    static readonly string[] RootNames={"NeonStartMenu","NeonSavedPositionRestore","NeonGaragePreloadCheck","NeonLaunchCover"};
    static ModuleDefinition target;
    static readonly Dictionary<string,TypeDefinition> freshTypes=new Dictionary<string,TypeDefinition>();
    static readonly Dictionary<string,FieldDefinition> freshFields=new Dictionary<string,FieldDefinition>();
    static readonly Dictionary<string,MethodDefinition> freshMethods=new Dictionary<string,MethodDefinition>();
    static Dictionary<string,TypeDefinition> originalTypes;
    static bool IsLoading(string name)=>RootNames.Any(root=>name==root||name.StartsWith(root+"/",StringComparison.Ordinal));
    static void Need(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    static string Hash(string text){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","").ToLowerInvariant();}

    static TypeReference Type(TypeReference t)
    {
        if(t==null)return null;
        if(t is GenericParameter)return t;
        if(freshTypes.TryGetValue(t.FullName,out var own))return own;
        if(t is ArrayType a){var x=new ArrayType(Type(a.ElementType),a.Rank);for(int i=0;i<a.Dimensions.Count;i++)x.Dimensions[i]=a.Dimensions[i];return x;}
        if(t is ByReferenceType b)return new ByReferenceType(Type(b.ElementType));
        if(t is PointerType p)return new PointerType(Type(p.ElementType));
        if(t is GenericInstanceType g){var n=new GenericInstanceType(Type(g.ElementType));foreach(var v in g.GenericArguments)n.GenericArguments.Add(Type(v));return n;}
        if(t is OptionalModifierType o)return new OptionalModifierType(Type(o.ModifierType),Type(o.ElementType));
        if(t is RequiredModifierType r)return new RequiredModifierType(Type(r.ModifierType),Type(r.ElementType));
        if(originalTypes.TryGetValue(t.FullName,out var existing))return existing;
        Need(!IsLoading(t.FullName),"Missing new loading type: "+t.FullName);
        return target.ImportReference(t);
    }
    static MethodReference Method(MethodReference m)
    {
        if(freshMethods.TryGetValue(m.FullName,out var own))return own;
        if(m is GenericInstanceMethod g){var n=new GenericInstanceMethod(Method(g.ElementMethod));foreach(var a in g.GenericArguments)n.GenericArguments.Add(Type(a));return n;}
        if(originalTypes.TryGetValue(m.DeclaringType.FullName,out var existing)&&!IsLoading(m.DeclaringType.FullName))
        {var found=existing.Methods.SingleOrDefault(x=>x.FullName==m.FullName);if(found!=null)return found;}
        Need(!IsLoading(m.DeclaringType.FullName),"Missing new loading method: "+m.FullName);
        return target.ImportReference(m);
    }
    static FieldReference Field(FieldReference f)
    {
        if(freshFields.TryGetValue(f.FullName,out var own))return own;
        if(originalTypes.TryGetValue(f.DeclaringType.FullName,out var existing)&&!IsLoading(f.DeclaringType.FullName))
        {var found=existing.Fields.SingleOrDefault(x=>x.FullName==f.FullName);if(found!=null)return found;}
        Need(!IsLoading(f.DeclaringType.FullName),"Missing new loading field: "+f.FullName);
        return target.ImportReference(f);
    }
    static CustomAttributeArgument Argument(CustomAttributeArgument a)
    {
        object value=a.Value;
        if(value is TypeReference t)value=Type(t);
        else if(value is CustomAttributeArgument[] many)value=many.Select(Argument).ToArray();
        else if(value is CustomAttributeArgument one)value=Argument(one);
        return new CustomAttributeArgument(Type(a.Type),value);
    }
    static void Attributes(ICustomAttributeProvider from,ICustomAttributeProvider to)
    {
        foreach(var a in from.CustomAttributes)
        {
            var n=new CustomAttribute(Method(a.Constructor));foreach(var v in a.ConstructorArguments)n.ConstructorArguments.Add(Argument(v));
            foreach(var v in a.Fields)n.Fields.Add(new CustomAttributeNamedArgument(v.Name,Argument(v.Argument)));
            foreach(var v in a.Properties)n.Properties.Add(new CustomAttributeNamedArgument(v.Name,Argument(v.Argument)));
            to.CustomAttributes.Add(n);
        }
    }
    static TypeDefinition Shell(TypeDefinition source)
    {
        Need(!source.HasGenericParameters,"Preloader must not introduce generic type definitions");
        var n=new TypeDefinition(source.Namespace,source.Name,source.Attributes);
        n.ClassSize=source.ClassSize;n.PackingSize=source.PackingSize;freshTypes.Add(source.FullName,n);
        foreach(var t in source.NestedTypes)n.NestedTypes.Add(Shell(t));return n;
    }
    static void Members(TypeDefinition s)
    {
        var n=freshTypes[s.FullName];n.BaseType=Type(s.BaseType);
        foreach(var i in s.Interfaces)n.Interfaces.Add(new InterfaceImplementation(Type(i.InterfaceType)));
        foreach(var f in s.Fields)
        {
            var field=new FieldDefinition(f.Name,f.Attributes,Type(f.FieldType));
            if(f.HasConstant)field.Constant=f.Constant;if(f.InitialValue!=null)field.InitialValue=(byte[])f.InitialValue.Clone();
            if(f.HasLayoutInfo)field.Offset=f.Offset;n.Fields.Add(field);freshFields.Add(f.FullName,field);
        }
        foreach(var m in s.Methods)
        {
            Need(!m.HasGenericParameters&&!m.IsPInvokeImpl,"Unsupported new loading method: "+m.FullName);
            var method=new MethodDefinition(m.Name,m.Attributes,Type(m.ReturnType)){ImplAttributes=m.ImplAttributes,CallingConvention=m.CallingConvention};
            foreach(var p in m.Parameters){var parameter=new ParameterDefinition(p.Name,p.Attributes,Type(p.ParameterType));if(p.HasConstant)parameter.Constant=p.Constant;method.Parameters.Add(parameter);}
            n.Methods.Add(method);freshMethods.Add(m.FullName,method);
        }
        foreach(var t in s.NestedTypes)Members(t);
    }
    static object Operand(object value,Dictionary<Instruction,Instruction> instructions,MethodDefinition source,MethodDefinition dest)
    {
        if(value is Instruction i)return instructions[i];
        if(value is Instruction[] many)return many.Select(x=>instructions[x]).ToArray();
        if(value is VariableDefinition v)return dest.Body.Variables[source.Body.Variables.IndexOf(v)];
        if(value is ParameterDefinition p)return dest.Parameters[p.Index];
        if(value is MethodReference m)return Method(m);
        if(value is FieldReference f)return Field(f);
        if(value is TypeReference t)return Type(t);
        Need(!(value is CallSite),"Unexpected calli in preloader");return value;
    }
    static void Bodies(TypeDefinition s)
    {
        var n=freshTypes[s.FullName];Attributes(s,n);
        for(int f=0;f<s.Fields.Count;f++)Attributes(s.Fields[f],n.Fields[f]);
        foreach(var m in s.Methods)
        {
            var d=freshMethods[m.FullName];Attributes(m,d);Attributes(m.MethodReturnType,d.MethodReturnType);
            for(int i=0;i<m.Parameters.Count;i++)Attributes(m.Parameters[i],d.Parameters[i]);
            foreach(var o in m.Overrides)d.Overrides.Add(Method(o));
            if(!m.HasBody)continue;
            d.Body=new MethodBody(d){InitLocals=m.Body.InitLocals,MaxStackSize=m.Body.MaxStackSize};
            foreach(var v in m.Body.Variables)d.Body.Variables.Add(new VariableDefinition(Type(v.VariableType)));
            var map=new Dictionary<Instruction,Instruction>();
            foreach(var i in m.Body.Instructions){var x=Instruction.Create(OpCodes.Nop);x.OpCode=i.OpCode;d.Body.Instructions.Add(x);map.Add(i,x);}
            foreach(var i in m.Body.Instructions)map[i].Operand=Operand(i.Operand,map,m,d);
            Func<Instruction,Instruction> lookup=i=>i==null?null:map[i];
            foreach(var e in m.Body.ExceptionHandlers)d.Body.ExceptionHandlers.Add(new ExceptionHandler(e.HandlerType){CatchType=Type(e.CatchType),TryStart=lookup(e.TryStart),TryEnd=lookup(e.TryEnd),HandlerStart=lookup(e.HandlerStart),HandlerEnd=lookup(e.HandlerEnd),FilterStart=lookup(e.FilterStart)});
        }
        foreach(var p in s.Properties)
        {var x=new PropertyDefinition(p.Name,p.Attributes,Type(p.PropertyType));if(p.GetMethod!=null)x.GetMethod=(MethodDefinition)Method(p.GetMethod);if(p.SetMethod!=null)x.SetMethod=(MethodDefinition)Method(p.SetMethod);n.Properties.Add(x);Attributes(p,x);}
        Need(!s.HasEvents,"Unexpected loading event definition");
        foreach(var t in s.NestedTypes)Bodies(t);
    }
    static void RedirectExistingCalls(ModuleDefinition module)
    {
        foreach(var t in module.GetTypes().Where(t=>!IsLoading(t.FullName)))
        {
            foreach(var field in t.Fields)field.FieldType=Type(field.FieldType);
            foreach(var method in t.Methods){method.ReturnType=Type(method.ReturnType);foreach(var parameter in method.Parameters)parameter.ParameterType=Type(parameter.ParameterType);if(method.HasBody){foreach(var variable in method.Body.Variables)variable.VariableType=Type(variable.VariableType);foreach(var handler in method.Body.ExceptionHandlers)handler.CatchType=Type(handler.CatchType);}}
            foreach(var property in t.Properties)property.PropertyType=Type(property.PropertyType);
            foreach(var m in t.Methods.Where(m=>m.HasBody))foreach(var i in m.Body.Instructions)
            {
                if(i.Operand is MethodReference method&&(IsLoading(method.DeclaringType.FullName)||method is GenericInstanceMethod))i.Operand=Method(method);
                else if(i.Operand is FieldReference field&&IsLoading(field.DeclaringType.FullName))i.Operand=Field(field);
                else if(i.Operand is TypeReference type&&IsLoading(type.FullName))i.Operand=Type(type);
            }
        }
    }
    static string Value(object value)
    {
        if(value==null)return "null";
        if(value is CustomAttributeArgument arg)return arg.Type.FullName+"="+Value(arg.Value);
        if(value is CustomAttributeArgument[] array)return "["+string.Join(",",array.Select(a=>Value(a)))+ "]";
        if(value is TypeReference type)return type.FullName;
        if(value is byte[] bytes)return Convert.ToBase64String(bytes);
        return Convert.ToString(value,CultureInfo.InvariantCulture);
    }
    // Attribute table order can change during normal Cecil serialization.
    // Compare the complete multiset of constructors/values, retaining repeats.
    static string Attr(ICustomAttributeProvider provider)=>string.Join("|",provider.CustomAttributes.Select(a=>a.Constructor.FullName+":"+string.Join(",",a.ConstructorArguments.Select(v=>Value(v)))+":"+string.Join(",",a.Fields.Select(f=>f.Name+"="+Value(f.Argument)))+":"+string.Join(",",a.Properties.Select(f=>f.Name+"="+Value(f.Argument)))).OrderBy(s=>s,StringComparer.Ordinal));
    static string TypeText(TypeDefinition t)
    {
        var text=new StringBuilder().Append(t.FullName).Append('|').Append(t.Attributes).Append('|').Append(t.BaseType?.FullName).Append('|').Append(t.ClassSize).Append('|').Append(t.PackingSize).Append('|').Append(Attr(t));
        foreach(var p in t.GenericParameters){text.Append("\nTG ").Append(p.Name).Append('|').Append(p.Attributes).Append('|').Append(Attr(p));foreach(var c in p.Constraints)text.Append('|').Append(c.ConstraintType.FullName);}
        foreach(var i in t.Interfaces)text.Append("\nI ").Append(i.InterfaceType.FullName);
        foreach(var f in t.Fields)text.Append("\nF ").Append(f.FullName).Append('|').Append(f.Attributes).Append('|').Append(f.Offset).Append('|').Append(Value(f.Constant)).Append('|').Append(Value(f.InitialValue)).Append('|').Append(Attr(f));
        foreach(var p in t.Properties)text.Append("\nP ").Append(p.FullName).Append('|').Append(p.Attributes).Append('|').Append(p.GetMethod?.FullName).Append('|').Append(p.SetMethod?.FullName).Append('|').Append(Attr(p));
        foreach(var e in t.Events)text.Append("\nE ").Append(e.FullName).Append('|').Append(e.Attributes).Append('|').Append(e.AddMethod?.FullName).Append('|').Append(e.RemoveMethod?.FullName).Append('|').Append(Attr(e));
        foreach(var m in t.Methods)
        {
            text.Append("\nM ").Append(m.FullName).Append('|').Append(m.Attributes).Append('|').Append(m.ImplAttributes).Append('|').Append(Attr(m));
            text.Append('|').Append(m.CallingConvention).Append('|').Append(m.HasThis).Append('|').Append(m.ExplicitThis).Append('|').Append(Attr(m.MethodReturnType));
            foreach(var g in m.GenericParameters){text.Append("\nMG ").Append(g.Name).Append('|').Append(g.Attributes).Append('|').Append(Attr(g));foreach(var c in g.Constraints)text.Append('|').Append(c.ConstraintType.FullName);}
            foreach(var p in m.Parameters)text.Append("\nA ").Append(p.Name).Append('|').Append(p.ParameterType.FullName).Append('|').Append(p.Attributes).Append('|').Append(Value(p.Constant)).Append('|').Append(Attr(p));
            foreach(var o in m.Overrides)text.Append("\nO ").Append(o.FullName);
            if(!m.HasBody)continue;
            text.Append("\nB ").Append(m.Body.InitLocals);
            foreach(var v in m.Body.Variables)text.Append("\nV ").Append(v.VariableType.FullName);
            var indices=m.Body.Instructions.Select((i,index)=>new{i,index}).ToDictionary(x=>x.i,x=>x.index);
            Func<Instruction,int> position=i=>i==null?-1:indices[i];
            foreach(var i in m.Body.Instructions)
            {
                string op;
                if(i.Operand is Instruction branch)op="branch:"+position(branch);
                else if(i.Operand is Instruction[] branches)op="switch:"+string.Join(",",branches.Select(position));
                else if(i.Operand is MemberReference member)op=member.FullName;
                else if(i.Operand is VariableDefinition variable)op="var:"+m.Body.Variables.IndexOf(variable);
                else if(i.Operand is ParameterDefinition parameter)op="arg:"+parameter.Index;
                else op=Value(i.Operand);
                text.Append("\nIL ").Append(i.OpCode.Code).Append(' ').Append(op);
            }
            foreach(var e in m.Body.ExceptionHandlers)text.Append("\nEH ").Append(e.HandlerType).Append('|').Append(e.CatchType?.FullName).Append('|').Append(position(e.TryStart)).Append('|').Append(position(e.TryEnd)).Append('|').Append(position(e.HandlerStart)).Append('|').Append(position(e.HandlerEnd)).Append('|').Append(position(e.FilterStart));
        }
        return text.ToString();
    }
    static string TypeDigest(TypeDefinition t)=>Hash(TypeText(t));
    static bool IsUnchanged(TypeDefinition t)=>!IsLoading(t.FullName)&&t.FullName!="NeonPauseMenu/<LaunchGarage>d__13";
    static Dictionary<string,string> OtherDigests(ModuleDefinition module)=>module.GetTypes().Where(IsUnchanged).ToDictionary(t=>t.FullName,TypeDigest);
    static Instruction StateStore(TypeDefinition world,string method)
    {
        return world.Methods.Single(m=>m.Name==method).Body.Instructions.Single(i=>i.OpCode==OpCodes.Stfld&&i.Operand is FieldReference f&&f.Name=="holdsState");
    }
    static void PatchBackgroundState(ModuleDefinition candidate)
    {
        var world=target.GetType("NeonWorldLoading");
        Need(!world.Fields.Any(f=>f.Name=="previousRunInBackground"),"Background state patch already present");
        var field=new FieldDefinition("previousRunInBackground",FieldAttributes.Private,target.TypeSystem.Boolean);world.Fields.Add(field);
        var application=candidate.GetTypes().SelectMany(t=>t.Methods).Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Select(i=>i.Operand).OfType<MethodReference>().Where(m=>m.DeclaringType.FullName=="UnityEngine.Application").ToArray();
        var get=target.ImportReference(application.First(m=>m.Name=="get_runInBackground"));
        var set=target.ImportReference(application.First(m=>m.Name=="set_runInBackground"));
        Action<string,Instruction[]> insert=(name,items)=>{var method=world.Methods.Single(m=>m.Name==name);var il=method.Body.GetILProcessor();var anchor=StateStore(world,name);foreach(var i in items){il.InsertAfter(anchor,i);anchor=i;}method.Body.MaxStackSize=Math.Max(2,method.Body.MaxStackSize);};
        insert("HoldState",new[]{Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,get),Instruction.Create(OpCodes.Stfld,field),Instruction.Create(OpCodes.Ldc_I4_1),Instruction.Create(OpCodes.Call,set)});
        insert("RestoreState",new[]{Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldfld,field),Instruction.Create(OpCodes.Call,set)});
    }
    // Validate the exact additions, remove only those additions in-memory, then
    // compare the COMPLETE original WorldLoading type including both methods.
    static void ValidateWorldPatch(TypeDefinition world,string originalDigest)
    {
        var field=world.Fields.Single(f=>f.Name=="previousRunInBackground");
        Need(field.IsPrivate&&field.FieldType.FullName=="System.Boolean","Unexpected background field");
        Action<string,string[]> strip=(name,expected)=>{
            var method=world.Methods.Single(m=>m.Name==name);var cursor=StateStore(world,name).Next;
            foreach(var text in expected){Need(cursor!=null&&cursor.OpCode.Code+"|"+(cursor.Operand is MemberReference member?member.FullName:Value(cursor.Operand))==text,"Unexpected background patch in "+name);var next=cursor.Next;method.Body.Instructions.Remove(cursor);cursor=next;}
        };
        strip("HoldState",new[]{"Ldarg_0|null","Call|System.Boolean UnityEngine.Application::get_runInBackground()","Stfld|System.Boolean NeonWorldLoading::previousRunInBackground","Ldc_I4_1|null","Call|System.Void UnityEngine.Application::set_runInBackground(System.Boolean)"});
        strip("RestoreState",new[]{"Ldarg_0|null","Ldfld|System.Boolean NeonWorldLoading::previousRunInBackground","Call|System.Void UnityEngine.Application::set_runInBackground(System.Boolean)"});
        world.Fields.Remove(field);
        Need(TypeDigest(world)==originalDigest,"WorldLoading changed beyond the exact background state ownership patch");
    }
    public static int Main(string[] args)
    {
        Need(args.Length==5,"Usage: original.dll candidate.dll output.dll proof.txt managed-directory");
        Need(!File.Exists(args[2])&&!File.Exists(args[3]),"Never overwrite an existing output/proof");
        var resolver=new DefaultAssemblyResolver();resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[0])));resolver.AddSearchDirectory(args[4]);
        var options=new ReaderParameters{AssemblyResolver=resolver,ReadSymbols=false,ReadingMode=ReadingMode.Immediate};
        using(var original=AssemblyDefinition.ReadAssembly(args[0],options))
        using(var candidate=AssemblyDefinition.ReadAssembly(args[1],options))
        {
            target=original.MainModule;originalTypes=target.GetTypes().ToDictionary(t=>t.FullName);
            var launchType=target.GetTypes().Single(t=>t.FullName=="NeonPauseMenu/<LaunchGarage>d__13");
            var launchDigest=TypeDigest(launchType);
            var launchMethod=launchType.Methods.Single(m=>m.Name=="MoveNext");
            var renderWait=launchMethod.Body.Instructions.Single(i=>i.OpCode==OpCodes.Newobj&&i.Operand is MethodReference ctor&&ctor.DeclaringType.FullName=="UnityEngine.WaitForEndOfFrame");
            int waitIndex=launchMethod.Body.Instructions.IndexOf(renderWait);var waitCtor=(MethodReference)renderWait.Operand;
            renderWait.OpCode=OpCodes.Ldnull;renderWait.Operand=null;
            var beforeText=target.GetTypes().Where(IsUnchanged).ToDictionary(t=>t.FullName,TypeText);
            var originalWorldDigest=TypeDigest(target.GetType("NeonWorldLoading"));
            var before=OtherDigests(target);
            var sourceTypes=RootNames.Select(name=>candidate.MainModule.GetType(name)).ToArray();
            var previousTypes=RootNames.Select(name=>target.GetType(name)).ToArray();
            Need(sourceTypes.All(t=>t!=null)&&previousTypes.All(t=>t!=null),"Expected loading types missing");
            foreach(var source in sourceTypes)target.Types.Add(Shell(source));
            foreach(var source in sourceTypes)Members(source);
            foreach(var source in sourceTypes)Bodies(source);
            var oldSafe=previousTypes.Single(t=>t.Name=="NeonSavedPositionRestore").Methods.Single(m=>m.Name=="SafeSurface");
            var newRestore=freshTypes["NeonSavedPositionRestore"];
            var compiledSafe=newRestore.Methods.Single(m=>m.Name=="SafeSurface");newRestore.Methods.Remove(compiledSafe);
            oldSafe.DeclaringType.Methods.Remove(oldSafe);newRestore.Methods.Add(oldSafe);freshMethods[oldSafe.FullName]=oldSafe;
            foreach(var type in target.GetTypes())foreach(var method in type.Methods.Where(m=>m.HasBody))foreach(var instruction in method.Body.Instructions)if(object.ReferenceEquals(instruction.Operand,compiledSafe))instruction.Operand=oldSafe;
            foreach(var previous in previousTypes)
            {foreach(var m in previous.Methods.Where(m=>m.IsPublic))Need(freshMethods.ContainsKey(m.FullName),"Public loading API changed: "+m.FullName);target.Types.Remove(previous);}
            RedirectExistingCalls(target);

            var after=OtherDigests(target);Need(before.Count==after.Count&&before.All(p=>after.TryGetValue(p.Key,out var h)&&h==p.Value),"Non-loading game IL/metadata changed before serialization");
            // Reject any accidental dependency on the temporary compiler output.
            Need(!target.AssemblyReferences.Any(r=>r.Name==candidate.Name.Name),"Temporary compiler assembly dependency leaked");
            target.Write(args[2],new WriterParameters{WriteSymbols=false});
            using(var verified=AssemblyDefinition.ReadAssembly(args[2],options))
            {
                var written=OtherDigests(verified.MainModule);
                var differences=before.Where(p=>!written.TryGetValue(p.Key,out var h)||h!=p.Value).Select(p=>p.Key).ToArray();
                if(differences.Length>0)
                {
                    File.WriteAllLines(args[3]+".differences.txt",differences);
                    for(int index=0;index<Math.Min(3,differences.Length);index++)
                    {
                        string name=differences[index];Console.WriteLine("Changed type: "+name);
                        File.WriteAllText(args[3]+".before-"+index+".txt",beforeText[name]);
                        File.WriteAllText(args[3]+".after-"+index+".txt",TypeText(verified.MainModule.GetTypes().Single(t=>t.FullName==name)));
                    }
                }
                Need(before.Count==written.Count&&before.All(p=>written.TryGetValue(p.Key,out var h)&&h==p.Value),"Non-loading game IL/metadata changed after serialization");

                var result=verified.MainModule.GetType("NeonMenuPreloader");
                Need(result.Methods.Any(m=>m.Name=="PrepareWorldInBackground")&&result.Methods.Any(m=>m.Name=="ThrowIfWorldFailed"),"Expected compiled optimization missing");
                var verifiedLaunch=verified.MainModule.GetTypes().Single(t=>t.FullName=="NeonPauseMenu/<LaunchGarage>d__13");
                var patched=verifiedLaunch.Methods.Single(m=>m.Name=="MoveNext").Body.Instructions[waitIndex];
                Need(patched.OpCode==OpCodes.Ldnull&&patched.Operand==null,"Unexpected launch wait patch");
                patched.OpCode=OpCodes.Newobj;patched.Operand=waitCtor;
                Need(TypeDigest(verifiedLaunch)==launchDigest,"Launch coroutine changed beyond the single rendered-frame wait substitution");
                File.WriteAllText(args[3],"PASS\nOnly replaced types="+string.Join(",",RootNames)+" (and their nested compiler-generated types)\nSafeSurface=original compiled method retained\nLaunchGarage=only WaitForEndOfFrame replaced by null yield; complete original normalized type graph preserved\nComplete preloader, WorldLoading, shader warmups, save system, world streaming and other game types preserved\nUnchanged other game types="+before.Count+"\nUnchanged other type graph SHA256="+Hash(string.Join("\n",before.OrderBy(p=>p.Key).Select(p=>p.Key+"|"+p.Value)))+"\nCompiler-only public reference never packaged. No engine, shader or world asset export.\n");
                Console.WriteLine(File.ReadAllText(args[3]));
            }
        }
        return 0;
    }
}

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
    static readonly string[] RootNames={"NeonStartupFlow"};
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
    static MethodDefinition Locate(ModuleDefinition module, string type, string name) =>
        module.GetTypes().Single(t => t.FullName == type).Methods.Single(m => m.Name == name);

    static MethodDefinition Iterator(ModuleDefinition module, string type, string iterator) =>
        module.GetType(type).NestedTypes.Single(t => t.Name.StartsWith("<" + iterator + ">d__", StringComparison.Ordinal))
            .Methods.Single(m => m.Name == "MoveNext");

    static void ApplyMenuChanges(ModuleDefinition module, bool revert)
    {
        var flow = module.GetType("NeonStartupFlow");
        var full = flow.Methods.Single(m => m.Name == "get_FullMenuPreparation");
        var ready = flow.Methods.Single(m => m.Name == "get_MenuCanStart");
        var oldReady = Locate(module, "NeonMenuPreloader", "get_Ready");
        foreach (var name in new[] { "BeginGaragePreparation", "DrawGaragePreload" })
        {
            var body = Locate(module, "NeonPauseMenu", name).Body;
            var code = body.Instructions;
            if (revert)
            {
                Need(code[0].OpCode == OpCodes.Call && ((MethodReference)code[0].Operand).FullName == full.FullName &&
                     code[1].OpCode == OpCodes.Brtrue && code[1].Operand == code[3] && code[2].OpCode == OpCodes.Ret,
                     "Unexpected menu guard: " + name);
                for (int i = 0; i < 3; i++) code.RemoveAt(0);
            }
            else
            {
                var first = code[0];
                code.Insert(0, Instruction.Create(OpCodes.Call, full));
                code.Insert(1, Instruction.Create(OpCodes.Brtrue, first));
                code.Insert(2, Instruction.Create(OpCodes.Ret));
            }
        }
        var methods = new[]
        {
            Locate(module, "NeonPauseMenu", "LoadGarageSave"),
            Locate(module, "NeonPauseMenu", "StartGarageNewGame"),
            Iterator(module, "NeonGaragePreloadCheck", "CheckRealStart"),
        };
        var from = revert ? ready : oldReady;
        var to = revert ? oldReady : ready;
        foreach (var method in methods)
        {
            var calls = method.Body.Instructions.Where(i => i.OpCode == OpCodes.Call && i.Operand is MethodReference m && m.FullName == from.FullName).ToArray();
            Need(calls.Length == (method.Name == "MoveNext" ? 2 : 1), "Unexpected ready checks: " + method.FullName);
            foreach (var call in calls) call.Operand = to;
        }
        var wait = Iterator(module, "NeonStartMenu", "Start").Body.Instructions.Single(i =>
            i.OpCode == OpCodes.Ldc_R4 && (float)i.Operand == (revert ? .25f : 1.2f) &&
            i.Next?.Operand is MethodReference ctor && ctor.DeclaringType.FullName == "UnityEngine.WaitForSecondsRealtime");
        wait.Operand = revert ? 1.2f : .25f;
    }

    public static int Main(string[] args)
    {
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(args[4]);
        var options = new ReaderParameters { AssemblyResolver = resolver, ReadingMode = ReadingMode.Immediate };
        using (var original = AssemblyDefinition.ReadAssembly(args[0], options))
        using (var candidate = AssemblyDefinition.ReadAssembly(args[1], options))
        {
            target = original.MainModule;
            originalTypes = target.GetTypes().ToDictionary(t => t.FullName);
            Need(!originalTypes.ContainsKey(RootNames[0]), "Startup flow already installed");
            var before = originalTypes.Values.ToDictionary(t => t.FullName, TypeDigest);
            var source = candidate.MainModule.GetType(RootNames[0]);
            target.Types.Add(Shell(source));
            Members(source);
            Bodies(source);
            ApplyMenuChanges(target, false);
            Need(!target.AssemblyReferences.Any(r => r.Name == candidate.Name.Name), "Compiler-only assembly dependency");
            target.Write(args[2]);
            using (var verified = AssemblyDefinition.ReadAssembly(args[2], options))
            {
                var module = verified.MainModule;
                ApplyMenuChanges(module, true);
                module.Types.Remove(module.GetType(RootNames[0]));
                var after = module.GetTypes().ToDictionary(t => t.FullName, TypeDigest);
                var differences = before.Where(p => !after.TryGetValue(p.Key, out var hash) || hash != p.Value).Select(p => p.Key).ToArray();
                Need(before.Count == after.Count && differences.Length == 0, "Unexpected changes: " + string.Join(", ", differences));
                File.WriteAllText(args[3], "PASS. All " + before.Count + " original type graphs match after reversing only the intended menu changes.");
                Console.WriteLine(File.ReadAllText(args[3]));
            }
        }
        return 0;
    }
}

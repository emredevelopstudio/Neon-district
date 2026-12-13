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
    static readonly string[] RootNames={"NeonLoadingBudget"};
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
    static void PatchLoading(ModuleDefinition module, bool reverse)
    {
        var cover = module.GetType("NeonLaunchCover");
        var budget = module.GetType("NeonLoadingBudget");
        PatchCover(cover, "Show", budget, "Begin", reverse);
        PatchCover(cover, "ReleaseBackground", budget, "End", reverse);

        var warmup = module.GetType("NeonWorldShaderWarmup");
        var prepare = warmup.NestedTypes.Single(t => t.Name.StartsWith("<PrepareCore>d__", StringComparison.Ordinal))
            .Methods.Single(m => m.Name == "MoveNext");
        var previousBatch = reverse ? 32 : 12;
        var batch = prepare.Body.Instructions.Single(i => i.OpCode == OpCodes.Ldc_I4_S && (sbyte)i.Operand == previousBatch &&
            i.Next.OpCode == OpCodes.Add && i.Previous.Operand is FieldReference f && f.Name == "first");
        batch.Operand = (sbyte)(reverse ? 12 : 32);
        var field = warmup.Fields.Single(f => f.Name == "BatchSize");
        Need((int)field.Constant == previousBatch, "Shader batch constant differs from loop");
        field.Constant = reverse ? 12 : 32;

        var setWarmupTarget = budget.Methods.Single(m => m.Name == "SetWarmupTarget");
        var setTargetTexture = setWarmupTarget.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>()
            .Single(m => m.FullName == "System.Void UnityEngine.Camera::set_targetTexture(UnityEngine.RenderTexture)");
        var targetCall = prepare.Body.Instructions.Single(i => i.Operand is MethodReference m &&
            m.FullName == (reverse ? setWarmupTarget : setTargetTexture).FullName);
        Need(targetCall.OpCode == (reverse ? OpCodes.Call : OpCodes.Callvirt), "Unexpected warmup target setup");
        targetCall.OpCode = reverse ? OpCodes.Callvirt : OpCodes.Call;
        targetCall.Operand = reverse ? setTargetTexture : setWarmupTarget;

        var render = warmup.NestedTypes.SelectMany(t => t.Methods).Single(m => m.Name == "<PrepareCore>b__4" &&
            m.HasBody && m.Body.Instructions.Any(i => i.OpCode == OpCodes.Rem));
        var column = render.Body.Instructions.Single(i => i.OpCode == OpCodes.Rem).Previous;
        var row = render.Body.Instructions.Single(i => i.OpCode == OpCodes.Div && i.Previous.OpCode == (reverse ? OpCodes.Ldc_I4_8 : OpCodes.Ldc_I4_4)).Previous;
        var horizontalCenter = column.Next.Next.Next;
        var vertical = row.Next.Next;
        var previousColumns = reverse ? OpCodes.Ldc_I4_8 : OpCodes.Ldc_I4_4;
        var nextColumns = reverse ? OpCodes.Ldc_I4_4 : OpCodes.Ldc_I4_8;
        Need(column.OpCode == previousColumns && horizontalCenter.OpCode == OpCodes.Ldc_R4 &&
            (float)horizontalCenter.Operand == (reverse ? 3.5f : 1.5f), "Unexpected horizontal layout");
        Need(vertical.OpCode == (reverse ? OpCodes.Conv_R4 : OpCodes.Ldc_I4_1) &&
            vertical.Next.OpCode == (reverse ? OpCodes.Ldc_R4 : OpCodes.Sub) &&
            vertical.Next.Next.OpCode == (reverse ? OpCodes.Sub : OpCodes.Conv_R4), "Unexpected vertical layout");
        if (reverse) Need((float)vertical.Next.Operand == 1.5f, "Unexpected vertical center");
        column.OpCode = row.OpCode = nextColumns;
        horizontalCenter.Operand = reverse ? 1.5f : 3.5f;
        vertical.OpCode = reverse ? OpCodes.Ldc_I4_1 : OpCodes.Conv_R4;
        vertical.Next.OpCode = reverse ? OpCodes.Sub : OpCodes.Ldc_R4;
        vertical.Next.Operand = reverse ? null : (object)1.5f;
        vertical.Next.Next.OpCode = reverse ? OpCodes.Conv_R4 : OpCodes.Sub;
    }

    static void PatchCover(TypeDefinition cover, string methodName, TypeDefinition budget, string hookName, bool reverse)
    {
        var method = cover.Methods.Single(m => m.Name == methodName);
        var hook = budget.Methods.Single(m => m.Name == hookName);
        var last = method.Body.Instructions.Last();
        var setter = reverse ? last.Previous.Previous : last.Previous;
        Need(last.OpCode == OpCodes.Ret && setter.OpCode == OpCodes.Call &&
            setter.Operand is MethodReference mref && mref.Name == "set_runInBackground", "Unexpected loading cover lifecycle");
        var il = method.Body.GetILProcessor();
        if (reverse)
        {
            var inserted = last.Previous;
            Need(inserted.OpCode == OpCodes.Call && ((MethodReference)inserted.Operand).FullName == hook.FullName,
                "Unexpected loading budget hook");
            il.Remove(inserted);
        }
        else il.InsertBefore(last, Instruction.Create(OpCodes.Call, hook));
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
            PatchLoading(target, false);
            Need(!target.AssemblyReferences.Any(r => r.Name == candidate.Name.Name), "Compiler-only assembly dependency");
            target.Write(args[2]);
            using (var verified = AssemblyDefinition.ReadAssembly(args[2], options))
            {
                var module = verified.MainModule;
                PatchLoading(module, true);
                module.Types.Remove(module.GetType(RootNames[0]));
                var after = module.GetTypes().ToDictionary(t => t.FullName, TypeDigest);
                var differences = before.Where(p => !after.TryGetValue(p.Key, out var hash) || hash != p.Value).Select(p => p.Key).ToArray();
                Need(before.Count == after.Count && differences.Length == 0, "Unexpected changes: " + string.Join(", ", differences));
                File.WriteAllText(args[3], "PASS. All " + before.Count + " original type graphs match after reversing only the covered loading budget and shader batch changes.");
                Console.WriteLine(File.ReadAllText(args[3]));
            }
        }
        return 0;
    }
}

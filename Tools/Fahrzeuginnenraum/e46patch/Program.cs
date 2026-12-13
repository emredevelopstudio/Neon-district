using Mono.Cecil; using Mono.Cecil.Cil;
// usage: e46patch <in.dll> <out.dll>
// BMW M3 E46 (bmw_m3_e46, loaded at run time by NeonCabinDonors.dll): the game code decides a few things per car in
// fixed switch statements. Each of these methods gets a first line "if (id == "bmw_m3_e46") return <value>;".
// Nothing else changes. Running it twice is refused.
const string Id = "bmw_m3_e46";
var input = args[0]; var output = args[1];
var res = new DefaultAssemblyResolver(); res.AddSearchDirectory(Path.GetDirectoryName(input));
var asm = AssemblyDefinition.ReadAssembly(input, new ReaderParameters { AssemblyResolver = res, ReadingMode = ReadingMode.Immediate });
var mod = asm.MainModule;
void Fail(string m) { Console.Error.WriteLine("FAIL " + m); Environment.Exit(2); }
// The comparison is taken from the game's own code (same reference to its runtime library), never from this tool's .NET.
MethodReference equal = null;
foreach (var i in mod.GetType("VillaVehicleSelection").Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions))
    if (i.OpCode == OpCodes.Call && i.Operand is MethodReference r && r.FullName == "System.Boolean System.String::op_Equality(System.String,System.String)") { equal = r; break; }
if (equal == null) Fail("op_Equality reference");
int refsBefore = mod.AssemblyReferences.Count;
int done = 0;

MethodDefinition Find(string type, string name)
{
    var t = mod.GetType(type); if (t == null) Fail("type " + type);
    var list = t.Methods.Where(m => m.Name == name && m.IsStatic && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "System.String").ToList();
    if (list.Count != 1) Fail(type + "." + name + ": " + list.Count + " candidates");
    // Already patched methods are skipped (26.11.2026: a later full player build needed one more method).
    if (list[0].Body.Instructions.Any(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == Id)) { Console.WriteLine("skip " + type + "." + name + " (already patched)"); return null; }
    return list[0];
}
void Prefix(MethodDefinition m, params Instruction[] value)
{
    if (m == null) return;
    var il = m.Body.GetILProcessor(); var first = m.Body.Instructions[0];
    var head = new List<Instruction> { il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Ldstr, Id), il.Create(OpCodes.Call, equal), il.Create(OpCodes.Brfalse, first) };
    head.AddRange(value); head.Add(il.Create(OpCodes.Ret));
    foreach (var i in head) il.InsertBefore(first, i);
    // Branches and handlers that pointed at the old first instruction keep pointing at it (it is still the same object).
    done++; Console.WriteLine("patched " + m.DeclaringType.Name + "." + m.Name);
}

// 1) PI reference: factory 0-100 km/h 5.2 s (M3 coupe, manual); handling figures as the game's E92 entry.
{
    var m = Find("NeonVehiclePerformance", "ReferenceFor"); if (m == null) goto reference_done; var il = m.Body.Instructions;
    var ctor = (MethodReference)il.First(i => i.OpCode == OpCodes.Newobj).Operand;
    var r4 = il.Where(i => i.OpCode == OpCodes.Ldc_R4).Take(4).Select(i => (float)i.Operand).ToArray();
    if (r4.Length != 4 || ctor.Parameters.Count != 4) Fail("Reference layout");
    Console.WriteLine("  E92 reference: " + string.Join(" ", r4));
    Prefix(m, Instruction.Create(OpCodes.Ldc_R4, 5.2f), Instruction.Create(OpCodes.Ldc_R4, r4[1]), Instruction.Create(OpCodes.Ldc_R4, r4[2]), Instruction.Create(OpCodes.Ldc_R4, r4[3]), Instruction.Create(OpCodes.Newobj, ctor));
    reference_done:;
}
// 2) Names in garage, tablet and menus
Prefix(Find("VillaVehicleSelection", "DisplayName"), Instruction.Create(OpCodes.Ldstr, "BMW M3 E46"));
Prefix(Find("GarageVehicleUI", "DisplayName"), Instruction.Create(OpCodes.Ldstr, "BMW M3 E46"));
// 3) Trade value: between Skyline (8000) and E92 (12000)
Prefix(Find("NeonVehicleTrade", "Price"), Instruction.Create(OpCodes.Ldc_I4, 10000));

// 4) Lamp profile (26.11.2026): after the full player build of 25.11. the profile list has no free place any more
//    (the E46 used the place of the removed S65) and NeonVehicleLightProfile.For threw "No lighting profile for
//    vehicle: bmw_m3_e46" when the car was selected. The E46 takes the profile of the E92 ("bmw"): beam range and
//    angles; its lamps themselves are drawn by NeonE46.
{
    var m = Find("NeonVehicleLightProfile", "For");
    if (m != null) Prefix(m, Instruction.Create(OpCodes.Ldstr, "bmw"), Instruction.Create(OpCodes.Call, m));
}

if (mod.AssemblyReferences.Count != refsBefore) Fail("new assembly reference");
asm.Write(output);
Console.WriteLine("ok, " + done + " methods -> " + output);

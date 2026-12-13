using Mono.Cecil; using Mono.Cecil.Cil;
// usage: ilpatch <in.dll> <out.dll>   (E92 -> M3 GTS stock data, 2026-11-23)
var input = args[0]; var output = args[1];
var res = new DefaultAssemblyResolver(); res.AddSearchDirectory(Path.GetDirectoryName(input));
var asm = AssemblyDefinition.ReadAssembly(input, new ReaderParameters { AssemblyResolver = res, ReadingMode = ReadingMode.Immediate });
var mod = asm.MainModule;
int changes = 0;
void Fail(string m) { Console.Error.WriteLine("FAIL " + m); Environment.Exit(2); }
void R4(Instruction ins, float from, float to) {
  if (ins.OpCode != OpCodes.Ldc_R4 || (float)ins.Operand != from) Fail($"{ins} expected ldc.r4 {from}");
  ins.Operand = to; changes++; }

// 1) NeonVehicleCalibration.Default (first object built in the static constructor)
var cal = mod.GetType("NeonVehicleCalibration"); var cctor = cal.Methods.First(m => m.Name == ".cctor");
var il = cctor.Body.Instructions;
int a = il.IndexOf(il.First(i => i.OpCode == OpCodes.Ldc_R4 && (float)i.Operand == 260f));
if (a != 19) Fail("unexpected layout, 260 at " + a);
R4(il[a], 260, 305); R4(il[a+1], 1655, 1605); R4(il[a+5], 400, 440); R4(il[a+6], 309, 331);
R4(il[a+7], 3900, 3750); R4(il[a+8], 3900, 3750); R4(il[a+12], 1.25f, 1.47f);
var pid = mod.GetType("<PrivateImplementationDetails>");
var tokens = il.Skip(a).Where(i => i.OpCode == OpCodes.Ldtoken).Take(2).ToList();
float[][] want = { new[]{400f,460f,520f,600f}, new[]{309f,345f,390f,450f} };
float[][] repl = { new[]{440f,480f,530f,600f}, new[]{331f,360f,400f,450f} };
for (int k = 0; k < 2; k++) {
  var f = ((FieldReference)tokens[k].Operand).Resolve();
  var cur = Enumerable.Range(0,4).Select(j => BitConverter.ToSingle(f.InitialValue, 4*j)).ToArray();
  if (!cur.SequenceEqual(want[k])) Fail("array " + k + " = " + string.Join(",", cur));
  var nf = new FieldDefinition("NeonE92Gts" + k, FieldAttributes.Assembly | FieldAttributes.Static | FieldAttributes.InitOnly | FieldAttributes.HasFieldRVA, f.FieldType);
  nf.InitialValue = repl[k].SelectMany(BitConverter.GetBytes).ToArray();
  pid.Fields.Add(nf); tokens[k].Operand = nf; changes++;
}

// 2) Showroom series facts
var spec = mod.GetType("NeonVehicleSpecSheet"); var sc = spec.Methods.First(m => m.Name == ".cctor").Body.Instructions;
int s = sc.IndexOf(sc.Single(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == "M3 Coupé (E92)"));
if ((string)sc[s-2].Operand != "bmw" || (string)sc[s-1].Operand != "BMW") Fail("spec prefix");
sc[s].Operand = "M3 GTS (E92)"; changes++;
var cc = sc[s+3]; if (cc.OpCode != OpCodes.Ldc_I4 || (int)cc.Operand != 3999) Fail("cc " + cc); cc.Operand = 4361; changes++;
if ((string)sc[s+6].Operand != "245/40 R18" || (string)sc[s+7].Operand != "265/40 R18") Fail("tyres " + sc[s+6] + " " + sc[s+7]);
sc[s+6].Operand = "255/35 R19"; sc[s+7].Operand = "285/30 R19"; changes += 2;

// 3) PI 0-100 reference for "bmw" (first Reference built in ReferenceFor)
var perf = mod.GetType("NeonVehiclePerformance"); var rf = perf.Methods.Single(m => m.Name == "ReferenceFor").Body.Instructions;
var first = rf.First(i => i.OpCode == OpCodes.Ldc_R4);
if ((float)rf[rf.IndexOf(first)+1].Operand != 1.02f || (float)rf[rf.IndexOf(first)+2].Operand != 1.05f) Fail("reference layout");
R4(first, 4.8f, 4.4f);

asm.Write(output);
Console.WriteLine("patched " + changes + " values -> " + output);

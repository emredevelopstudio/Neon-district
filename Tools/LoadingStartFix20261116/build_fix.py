"""Build narrowly scoped menu/restore code against a compiler-only public reference."""
from pathlib import Path
import hashlib,json,shutil,subprocess
root=Path(__file__).resolve().parents[2];folder=root/'Tools/LoadingStartFix20261116'
prior=root/'Tools/LoadingOptimization20261116';u=Path('C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data')
mono=u/'MonoBleedingEdge/bin/mono.exe';csc=u/'MonoBleedingEdge/lib/mono/4.5/csc.exe';cecil=u/'Managed/Unity.Cecil.dll'
managed=root/'Builds/OpenWorldWindows/NeonDistrictOpenWorld_Data/Managed'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
before=folder/'Before';before.mkdir(exist_ok=True)
base=before/'Assembly-CSharp.dll'
if not base.exists():
    assert sha(managed/base.name)=='204343f523299364bdf2d1c2411615429ba17d3b9886892f9e478de17faf0678'
    shutil.copy2(managed/base.name,base)
assert sha(base)=='204343f523299364bdf2d1c2411615429ba17d3b9886892f9e478de17faf0678'
index=1
while (folder/f'Build{index:02}').exists():index+=1
out=folder/f'Build{index:02}';out.mkdir()
def run(command):
    result=subprocess.run(list(map(str,command)),cwd=root,capture_output=True,text=True)
    print(result.stdout+result.stderr,flush=True)
    assert result.returncode==0,'Build step failed'
shutil.copy2(cecil,out/cecil.name)
run([mono,csc,'/nologo','/out:'+str(out/'PublicizeReference.exe'),'/reference:'+str(cecil),folder/'PublicizeReference.cs'])
reference=out/'CompilerOnly/Assembly-CSharp.dll';reference.parent.mkdir()
run([mono,out/'PublicizeReference.exe',base,reference,managed])
source_names=['NeonStartMenu.cs','NeonSavedPositionRestore.cs','NeonGaragePreloadCheck.cs','NeonWorldLoading.cs']
sources=[root/'Assets/Scripts/OpenWorld'/n for n in source_names]
framework=u/'MonoBleedingEdge/lib/mono/unityjit-win32'
refs=[framework/n for n in ['mscorlib.dll','System.dll','System.Core.dll','Facades/netstandard.dll']]
refs+=list((u/'Managed/UnityEngine').glob('*.dll'))+[reference]
refs+=[p for p in managed.glob('*.dll') if p.name.startswith(('Unity.Render','Unity.ShaderGraph','Unity.Mathematics','Unity.Collections'))]
args=['/nologo','/target:library','/langversion:preview','/nostdlib+','/nowarn:0436,0618','/out:"'+str(out/'LoadingCandidate.dll')+'"']
args+=['/reference:"'+str(p)+'"' for p in refs]+['"'+str(p)+'"' for p in sources]
rsp=out/'LoadingCandidate.rsp';rsp.write_text('\n'.join(args)+'\n')
run([mono,csc,'/noconfig','@'+str(rsp)])
# Reuse the strict structural-preservation implementation, but this update
# starts from V2 and MUST preserve the complete preloader and WorldLoading.
helper=(prior/'LoadingAssemblyBuild.cs').read_text(encoding='utf-8-sig')
helper=helper.replace('RootNames={"NeonMenuPreloader"}', 'RootNames={"NeonStartMenu","NeonSavedPositionRestore","NeonGaragePreloadCheck","NeonLaunchCover"}')
helper=helper.replace('!IsLoading(t.FullName)&&t.FullName!="NeonWorldLoading"','!IsLoading(t.FullName)')
helper=helper.replace('static bool IsUnchanged(TypeDefinition t)=>!IsLoading(t.FullName);','static bool IsUnchanged(TypeDefinition t)=>!IsLoading(t.FullName)&&t.FullName!="NeonPauseMenu/<LaunchGarage>d__13";')
helper=helper.replace('            var beforeText=', '''            var launchType=target.GetTypes().Single(t=>t.FullName=="NeonPauseMenu/<LaunchGarage>d__13");
            var launchDigest=TypeDigest(launchType);
            var launchMethod=launchType.Methods.Single(m=>m.Name=="MoveNext");
            var renderWait=launchMethod.Body.Instructions.Single(i=>i.OpCode==OpCodes.Newobj&&i.Operand is MethodReference ctor&&ctor.DeclaringType.FullName=="UnityEngine.WaitForEndOfFrame");
            int waitIndex=launchMethod.Body.Instructions.IndexOf(renderWait);var waitCtor=(MethodReference)renderWait.Operand;
            renderWait.OpCode=OpCodes.Ldnull;renderWait.Operand=null;
            var beforeText=''')
helper=helper.replace('            PatchBackgroundState(candidate.MainModule);','')
helper=helper.replace('                ValidateWorldPatch(verified.MainModule.GetType("NeonWorldLoading"),originalWorldDigest);','')
helper=helper.replace('            foreach(var m in t.Methods.Where(m=>m.HasBody))foreach(var i in m.Body.Instructions)', '''            foreach(var field in t.Fields)field.FieldType=Type(field.FieldType);
            foreach(var method in t.Methods){method.ReturnType=Type(method.ReturnType);foreach(var parameter in method.Parameters)parameter.ParameterType=Type(parameter.ParameterType);if(method.HasBody){foreach(var variable in method.Body.Variables)variable.VariableType=Type(variable.VariableType);foreach(var handler in method.Body.ExceptionHandlers)handler.CatchType=Type(handler.CatchType);}}
            foreach(var property in t.Properties)property.PropertyType=Type(property.PropertyType);
            foreach(var m in t.Methods.Where(m=>m.HasBody))foreach(var i in m.Body.Instructions)''')
helper=helper.replace('            foreach(var previous in previousTypes)', '''            var oldSafe=previousTypes.Single(t=>t.Name=="NeonSavedPositionRestore").Methods.Single(m=>m.Name=="SafeSurface");
            var newRestore=freshTypes["NeonSavedPositionRestore"];
            var compiledSafe=newRestore.Methods.Single(m=>m.Name=="SafeSurface");newRestore.Methods.Remove(compiledSafe);
            oldSafe.DeclaringType.Methods.Remove(oldSafe);newRestore.Methods.Add(oldSafe);freshMethods[oldSafe.FullName]=oldSafe;
            foreach(var type in target.GetTypes())foreach(var method in type.Methods.Where(m=>m.HasBody))foreach(var instruction in method.Body.Instructions)if(object.ReferenceEquals(instruction.Operand,compiledSafe))instruction.Operand=oldSafe;
            foreach(var previous in previousTypes)''')
start=helper.index('                File.WriteAllText(args[3],"PASS')
end=helper.index('                Console.WriteLine',start)
helper=helper[:start]+'''                var verifiedLaunch=verified.MainModule.GetTypes().Single(t=>t.FullName=="NeonPauseMenu/<LaunchGarage>d__13");
                var patched=verifiedLaunch.Methods.Single(m=>m.Name=="MoveNext").Body.Instructions[waitIndex];
                Need(patched.OpCode==OpCodes.Ldnull&&patched.Operand==null,"Unexpected launch wait patch");
                patched.OpCode=OpCodes.Newobj;patched.Operand=waitCtor;
                Need(TypeDigest(verifiedLaunch)==launchDigest,"Launch coroutine changed beyond the single rendered-frame wait substitution");
                File.WriteAllText(args[3],"PASS\\nOnly replaced types="+string.Join(",",RootNames)+" (and their nested compiler-generated types)\\nSafeSurface=original compiled method retained\\nLaunchGarage=only WaitForEndOfFrame replaced by null yield; complete original normalized type graph preserved\\nComplete preloader, WorldLoading, shader warmups, save system, world streaming and other game types preserved\\nUnchanged other game types="+before.Count+"\\nUnchanged other type graph SHA256="+Hash(string.Join("\\n",before.OrderBy(p=>p.Key).Select(p=>p.Key+"|"+p.Value)))+"\\nCompiler-only public reference never packaged. No engine, shader or world asset export.\\n");
'''+helper[end:]
helper_path=out/'LoadingStartAssembly.cs';helper_path.write_text(helper)
run([mono,csc,'/nologo','/langversion:preview','/out:'+str(out/'LoadingStartAssembly.exe'),'/reference:'+str(cecil),helper_path])
run([mono,out/'LoadingStartAssembly.exe',base,out/'LoadingCandidate.dll',out/'Assembly-CSharp.dll',out/'Code-Preservation.txt',managed])
record=dict(output=str(out/'Assembly-CSharp.dll'),beforeSha256=sha(base),afterSha256=sha(out/'Assembly-CSharp.dll'),sourceHashes={str(p.relative_to(root)):sha(p) for p in sources+[root/'Assets/Scripts/OpenWorld/NeonPauseMenu.Garage.cs']},preservationProof=str(out/'Code-Preservation.txt'),changedTypes=['NeonStartMenu','NeonSavedPositionRestore','NeonGaragePreloadCheck','NeonLaunchCover','NeonPauseMenu/<LaunchGarage>d__13'],compilerPublicReferenceNotForShipping=True)
(out/'Build.json').write_text(json.dumps(record,indent=2)+'\n')
(folder/'Build.json').write_text(json.dumps(record,indent=2)+'\n')
print(json.dumps(record),flush=True)

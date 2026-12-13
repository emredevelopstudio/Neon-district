"use strict";
// Explicit operator deployment. No secrets are written to project files or logs.
const fs=require("node:fs"),path=require("node:path"),zlib=require("node:zlib"),crypto=require("node:crypto"),cp=require("node:child_process");
const project="neondistrict-ef90e",ownerId="tea-db55mfjbc2fs73edv860";
const nativeShell="C:/Users/Student/.cache/codex-runtimes/codex-primary-runtime/dependencies/native/powershell/pwsh.exe";
const protectedPath="C:/Users/Student/.config/neon-ranked-render.dpapi";
function protect(value) {return cp.execFileSync(nativeShell,["-NoProfile","-NonInteractive","-Command","$taskSecret=[Console]::In.ReadToEnd();ConvertTo-SecureString -String $taskSecret -AsPlainText -Force|ConvertFrom-SecureString"],{input:value,encoding:"utf8"}).trim();}
function protectBundle(value) {return cp.execFileSync(nativeShell,["-NoProfile","-NonInteractive","-Command","Add-Type -AssemblyName System.Security.Cryptography.ProtectedData;$taskSecret=[Console]::In.ReadToEnd();[Convert]::ToBase64String([Security.Cryptography.ProtectedData]::Protect([Text.Encoding]::UTF8.GetBytes($taskSecret),$null,[Security.Cryptography.DataProtectionScope]::CurrentUser))"],{input:value,encoding:"utf8",maxBuffer:16*1024*1024}).trim();}
function unprotect(value) {return cp.execFileSync(nativeShell,["-NoProfile","-NonInteractive","-Command","$taskCipher=[Console]::In.ReadToEnd();$taskPtr=[Runtime.InteropServices.Marshal]::SecureStringToBSTR(($taskCipher|ConvertTo-SecureString));try{[Console]::Out.Write([Runtime.InteropServices.Marshal]::PtrToStringBSTR($taskPtr))}finally{[Runtime.InteropServices.Marshal]::ZeroFreeBSTR($taskPtr)}"],{input:value,encoding:"utf8"});}
async function request(url,token,method="GET",body) {
  const r=await fetch(url,{method,headers:{Authorization:"Bearer "+token,"Content-Type":"application/json"},...(body?{body:JSON.stringify(body)}:{}),signal:AbortSignal.timeout(60000)});
  const value=await r.json();if(!r.ok)throw Error("HTTP "+r.status+": "+(value.message??value.error?.message??"Anfrage abgelehnt"));return value;
}
function renderToken() {
  const yaml=fs.readFileSync("C:/Users/Student/.render/cli.yaml","utf8"),match=yaml.match(/^\s+key:\s+(.+)$/m);
  if(!match)throw Error("Render CLI is not logged in");
  const raw=match[1].trim();return raw.startsWith('"')?JSON.parse(raw):raw.startsWith("'")?raw.slice(1,-1):raw;
}
async function provisionCredential() {
  if(fs.existsSync(protectedPath))return JSON.parse(unprotect(fs.readFileSync(protectedPath,"utf8")));
  const token=JSON.parse(fs.readFileSync("C:/Users/Student/.config/configstore/firebase-tools.json","utf8")).tokens.access_token;
  const email="neon-ranked-server@"+project+".iam.gserviceaccount.com";
  const sa="https://iam.googleapis.com/v1/projects/"+project+"/serviceAccounts/"+email;
  let account;
  try{account=await request(sa,token);}catch(error){if(!error.message.startsWith("HTTP 404")&&!error.message.includes("does not exist"))throw error;account=await request("https://iam.googleapis.com/v1/projects/"+project+"/serviceAccounts",token,"POST",{accountId:"neon-ranked-server",serviceAccount:{displayName:"Neon District ranked validator"}});}
  const resource="https://cloudresourcemanager.googleapis.com/v1/projects/"+project;
  const policy=await request(resource+":getIamPolicy",token,"POST",{});
  for(const role of ["roles/firebaseauth.admin","roles/firebasedatabase.admin"]) {
    let binding=policy.bindings.find(b=>b.role===role&&!b.condition);
    if(!binding){binding={role,members:[]};policy.bindings.push(binding);}
    if(!binding.members.includes("serviceAccount:"+email))binding.members.push("serviceAccount:"+email);
  }
  await request(resource+":setIamPolicy",token,"POST",{policy});
  const key=await request(sa+"/keys",token,"POST",{privateKeyType:"TYPE_GOOGLE_CREDENTIALS_FILE",keyAlgorithm:"KEY_ALG_RSA_2048"});
  const credential=JSON.parse(Buffer.from(key.privateKeyData,"base64").toString("utf8"));
  fs.writeFileSync(protectedPath,protect(JSON.stringify(credential)));return credential;
}
(async()=>{
  const metadata=path.join(__dirname,"../Projektmaterial/Rundenwertung/Render-Deployment.json");
  const serviceArg=process.argv.indexOf("--service-id");
  const explicitId=serviceArg>=0?process.argv[serviceArg+1]:null;
  if(explicitId&&!/^srv-[a-z0-9]+$/.test(explicitId))throw Error("Invalid existing service id");
  if((process.argv.includes("--update-only")||explicitId)&&(!fs.existsSync(protectedPath)||(!explicitId&&!fs.existsSync(metadata))))
    throw Error("Existing service metadata and protected credential required; no new service or credential created");
  const render=renderToken();
  const credential=await provisionCredential();
  const files={};
  for(const name of ["index.js","rules.js","boards.js","authority.js","store.js","tracks.json","server.js","package.json","package-lock.json"])
    files[name]=fs.readFileSync(path.join(__dirname,"functions",name),"utf8");
  files["Suzuka-Credits.txt"]=fs.readFileSync(path.join(__dirname,"../Assets/StreamingAssets/Suzuka-Credits.txt"),"utf8");
  const compressed=zlib.gzipSync(Buffer.from(JSON.stringify(files)),{level:9}),encoded=compressed.toString("base64");
  const chunks=encoded.match(/.{1,30000}/g);
  const envVars=[{key:"FIREBASE_SERVICE_ACCOUNT",value:JSON.stringify(credential)},{key:"FIREBASE_DATABASE_URL",value:"https://neondistrict-ef90e-default-rtdb.europe-west1.firebasedatabase.app"},{key:"NEON_BUNDLE_COUNT",value:String(chunks.length)},{key:"NEON_BUNDLE_SHA256",value:crypto.createHash("sha256").update(compressed).digest("hex")},...chunks.map((value,i)=>({key:"NEON_BUNDLE_"+i,value}))];
  const bootstrap=fs.readFileSync(path.join(__dirname,"render-bootstrap.js"),"utf8");
  const dockerCommand="node -e '"+bootstrap.replaceAll("'","'\\''")+"'";
  const body={type:"web_service",name:"neon-district-ranked",ownerId,autoDeployTrigger:"off",image:{ownerId,imagePath:"docker.io/library/node:22-bookworm-slim"},envVars,serviceDetails:{runtime:"image",plan:"free",region:"frankfurt",numInstances:1,healthCheckPath:"/health",envSpecificDetails:{dockerCommand}}};
  let result;
  if(explicitId||fs.existsSync(metadata)) {
    const previous=explicitId?{id:explicitId}:JSON.parse(fs.readFileSync(metadata,"utf8"));
    const existing=await request("https://api.render.com/v1/services/"+previous.id,render);
    if(existing.name!==body.name || existing.ownerId!==ownerId || existing.serviceDetails.plan!=="free")throw Error("Unexpected Render service; update cancelled");
    const current=[];let cursor="";
    for(;;) {
      const page=await request("https://api.render.com/v1/services/"+previous.id+"/env-vars?limit=100"+(cursor?"&cursor="+encodeURIComponent(cursor):""),render);
      if(!Array.isArray(page))throw Error("Unexpected Render environment response");
      current.push(...page.map(row=>row.envVar));if(page.length<100)break;
      const next=page.at(-1).cursor;if(!next||next===cursor)throw Error("Render pagination did not advance");cursor=next;
    }
    const expectedArg=process.argv.indexOf("--expected-source-sha");
    const expected=expectedArg>=0?process.argv[expectedArg+1]:previous.sourceSha256;
    if(!/^[a-f0-9]{64}$/.test(expected??"")||current.find(v=>v.key==="NEON_BUNDLE_SHA256")?.value!==expected)
      throw Error("Existing source changed or expected hash missing; update cancelled");
    fs.writeFileSync("C:/Users/Student/.config/neon-ranked-render-rollback.dpapi",protectBundle(JSON.stringify({id:previous.id,envVars:current,at:new Date().toISOString()})));
    // One complete environment update avoids a partially written source bundle.
    // Preserve every independently configured operator setting and signing key.
    const merged=new Map(current.filter(v=>!/^NEON_BUNDLE_\d+$/.test(v.key)).map(v=>[v.key,v]));
    for(const variable of envVars)merged.set(variable.key,variable);
    await request("https://api.render.com/v1/services/"+previous.id+"/env-vars",render,"PUT",[...merged.values()]);
    const deploy=await request("https://api.render.com/v1/services/"+previous.id+"/deploys",render,"POST",{clearCache:"do_not_clear"});
    result={service:existing,deployId:deploy.id};
  } else result=await request("https://api.render.com/v1/services",render,"POST",body);
  const service=result.service??result;
  const summary={id:service.id,url:service.serviceDetails?.url,plan:service.serviceDetails?.plan,region:service.serviceDetails?.region,sourceSha256:envVars.find(v=>v.key==="NEON_BUNDLE_SHA256").value,sourceBytes:compressed.length,deployId:result.deployId};
  fs.mkdirSync(path.join(__dirname,"../Projektmaterial/Rundenwertung"),{recursive:true});
  fs.writeFileSync(path.join(__dirname,"../Projektmaterial/Rundenwertung/Render-Deployment.json"),JSON.stringify(summary,null,2));
  console.log(JSON.stringify(summary));
})().catch(error=>{console.error(error.message);process.exitCode=1;});

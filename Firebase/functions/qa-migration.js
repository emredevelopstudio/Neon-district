// A dedicated legacy-account fixture: never reads or changes a player's account.
const fs=require('node:fs'),crypto=require('node:crypto'),assert=require('node:assert/strict');
const {execFileSync}=require('node:child_process');
const apiKey='AIzaSyC-aY2VttTe_xs77Z7Fp7qSBou_lc_ksM0';
const endpoint='https://neon-district-ranked.onrender.com/';
async function post(url,body){const r=await fetch(url,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(body),signal:AbortSignal.timeout(90000)});return {status:r.status,value:await r.json()};}
(async()=>{
 const stamp=Date.now().toString().slice(-9),username='MigrationQA_'+stamp;
 const email='legacy-'+crypto.randomUUID()+'@qa.neondistrict.invalid',password=crypto.randomBytes(22).toString('base64url');
 const created=await post('https://identitytoolkit.googleapis.com/v1/accounts:signUp?key='+apiKey,{email,password,displayName:'Legacy_'+stamp,returnSecureToken:true});
 assert.equal(created.status,200,'Dedicated legacy fixture creation failed');const uid=created.value.localId;
 const denied=await post(endpoint,{action:'migrate',username,legacyEmail:email,password:password+'wrong'});
 assert.notEqual(denied.status,200,'Migration accepted a wrong password');
 const migrated=await post(endpoint,{action:'migrate',username,legacyEmail:email,password});
 assert.equal(migrated.status,200,migrated.value.error?.message);assert.equal(migrated.value.localId,uid,'Migration replaced internal identity');
 const login=await post(endpoint,{action:'login',username:username.toLowerCase(),password});
 assert.equal(login.status,200,login.value.error?.message);assert.equal(login.value.localId,uid);
 assert.equal(login.value.displayName,username,'Canonical username was lost');
 const renamed=await post(endpoint,{action:'migrate',username:'OtherQA_'+stamp,legacyEmail:email,password});
 assert.notEqual(renamed.status,200,'A bound account acquired a second username');
 const shell='C:/Users/Student/.cache/codex-runtimes/codex-primary-runtime/dependencies/native/powershell/pwsh.exe';
 const passwordProtected=execFileSync(shell,['-NoProfile','-NonInteractive','-Command','$taskSecret=[Console]::In.ReadToEnd();ConvertTo-SecureString -String $taskSecret -AsPlainText -Force|ConvertFrom-SecureString'],{input:password,encoding:'utf8'}).trim();
 fs.writeFileSync('../../Projektmaterial/Rundenwertung/qa-migration-account.json',JSON.stringify({username,email,uid,passwordProtected}));
 const result={passed:true,checkedUtc:new Date().toISOString(),method:'Dedicated legacy Firebase Auth test account; no existing player account or save modified',wrongPasswordDenied:true,stableUid:true,caseInsensitiveLogin:true,canonicalUsername:true,secondUsernameDenied:true,localCheckpointKeyUnchanged:crypto.createHash('sha256').update(uid).digest('hex')===crypto.createHash('sha256').update(login.value.localId).digest('hex')};
 fs.writeFileSync('../../Projektmaterial/Rundenwertung/Konto-Migration.json',JSON.stringify(result,null,2));console.log(JSON.stringify(result,null,2));
})().catch(error=>{console.error(error.message);process.exitCode=1;});

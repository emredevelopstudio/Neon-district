// Local emulator only. Never creates fabricated global lap records.
const fs=require('node:fs');
const crypto=require('node:crypto');
const {execFileSync}=require('node:child_process');
const publicMode=process.env.NEON_QA_PUBLIC==='1';
const url=publicMode?'https://neon-district-ranked.onrender.com/':'http://127.0.0.1:8081/';
async function call(body,token){const r=await fetch(url,{method:'POST',headers:{'Content-Type':'application/json',...(token?{Authorization:'Bearer '+token}:{})},body:JSON.stringify(body)});return {status:r.status,body:await r.json()};}
(async()=>{
  const stamp=Date.now().toString().slice(-7),password=crypto.randomBytes(18).toString('base64url'),accounts=[];
  for(const name of ['Emre_QA_'+stamp,'Fahrer_QA_'+stamp]) {
    const created=await call({action:'register',username:name,password});if(created.status!==200)throw Error(JSON.stringify(created));
    const login=await call({action:'login',username:name.toLowerCase(),password});if(login.body.localId!==created.body.localId)throw Error('UID changed');
    const duplicate=await call({action:'register',username:name.toUpperCase(),password});if(duplicate.status===200)throw Error('Duplicate accepted');
    const forged=await call({action:'submit',milliseconds:1,uid:'someone-else'},login.body.idToken);if(forged.status===200)throw Error('Client total accepted');
    const database=publicMode?'https://neondistrict-ef90e-default-rtdb.europe-west1.firebasedatabase.app/ranked/v2/forged.json?auth=':'http://127.0.0.1:9000/ranked/v2/forged.json?ns=demo-neon-district-default-rtdb&auth=';
    const denied=await fetch(database+encodeURIComponent(login.body.idToken),{method:'PUT',body:'{"milliseconds":1}'});
    if(denied.ok)throw Error('Direct ranking write accepted');
    const passwordProtected=execFileSync('C:/Users/Student/.cache/codex-runtimes/codex-primary-runtime/dependencies/native/powershell/pwsh.exe',['-NoProfile','-NonInteractive','-Command','$taskSecret=[Console]::In.ReadToEnd();ConvertTo-SecureString -String $taskSecret -AsPlainText -Force|ConvertFrom-SecureString'],{input:password,encoding:'utf8'}).trim();
    accounts.push({username:name,passwordProtected,uid:login.body.localId});
  }
  fs.mkdirSync('../../Projektmaterial/Rundenwertung',{recursive:true});
  fs.writeFileSync('../../Projektmaterial/Rundenwertung/'+(publicMode?'qa-public-accounts.json':'qa-accounts.json'),JSON.stringify(accounts));
  console.log('PASS: two unique username accounts; case-insensitive login; stable UID; duplicate name denied; arbitrary result and direct RTDB write denied.');
})().catch(e=>{console.error(e.message);process.exitCode=1;});

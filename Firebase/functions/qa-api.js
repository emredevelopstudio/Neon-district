// End-to-end storage validation against the local server and Firebase emulators.
const fs=require('node:fs');
const {execFileSync}=require('node:child_process');
const manifest=require('./tracks.json');
const publicMode=process.env.NEON_QA_PUBLIC==='1';
const url=publicMode?'https://neon-district-ranked.onrender.com/':'http://127.0.0.1:8081/';
const accounts=JSON.parse(fs.readFileSync('../../Projektmaterial/Rundenwertung/'+(publicMode?'qa-public-accounts.json':'qa-accounts.json'),'utf8').replace(/^\uFEFF/,''));
function secret(a){return execFileSync('C:/Users/Student/.cache/codex-runtimes/codex-primary-runtime/dependencies/native/powershell/pwsh.exe',['-NoProfile','-NonInteractive','-Command','$taskCipher=[Console]::In.ReadToEnd();$taskPtr=[Runtime.InteropServices.Marshal]::SecureStringToBSTR(($taskCipher|ConvertTo-SecureString));try{[Console]::Out.Write([Runtime.InteropServices.Marshal]::PtrToStringBSTR($taskPtr))}finally{[Runtime.InteropServices.Marshal]::ZeroFreeBSTR($taskPtr)}'],{input:a.passwordProtected,encoding:'utf8'});}
async function call(body,token){const r=await fetch(url,{method:'POST',headers:{'Content-Type':'application/json',...(token?{Authorization:'Bearer '+token}:{})},body:JSON.stringify(body),signal:AbortSignal.timeout(15000)});return {status:r.status,value:await r.json()};}
const sleep=ms=>new Promise(resolve=>setTimeout(resolve,ms));
function check(ok,message){if(!ok)throw Error(message);}
(async()=>{
 const sessions=[];
 for(const a of accounts){const r=await call({action:'login',username:a.username,password:secret(a)});check(r.status===200&&r.value.localId===a.uid,'Login/UID failed');sessions.push(r.value);}
 const g=manifest.tracks.find(t=>t.course==='suzuka.lap').gates[0];
 const pose={x:g.position.x-g.forward.x*3,y:g.position.y+.8,z:g.position.z-g.forward.z*3,yaw:Math.atan2(g.forward.x,g.forward.z)*180/Math.PI};
 const first=await call({action:'begin',course:'suzuka.lap',vehicle:'bmw_m4_f82',mode:'Sport',pose},sessions[0].idToken);check(first.status===200,'Begin failed');
 await sleep(150);
 const foreign=await call({action:'sample',id:first.value.id,sequence:1,pose},sessions[1].idToken);check(foreign.status!==200,'Foreign attempt accepted');
 const sample=await call({action:'sample',id:first.value.id,sequence:1,pose},sessions[0].idToken);check(sample.status===200&&sample.value.sequence===1,'Persisted attempt read/update failed: '+JSON.stringify(sample.value));
 await sleep(100);
 const repeated=await call({action:'sample',id:first.value.id,sequence:1,pose},sessions[0].idToken);check(repeated.status!==200,'Duplicate sample accepted');
 const cancelled=await call({action:'cancel'},sessions[0].idToken);check(cancelled.status===200,'Cancel failed');
 const stale=await call({action:'sample',id:first.value.id,sequence:2,pose},sessions[0].idToken);check(stale.status!==200,'Cancelled attempt resurrected');
 const restart=await call({action:'begin',course:'suzuka.lap',vehicle:'bmw_m4_f82',mode:'Sport',pose},sessions[0].idToken);check(restart.status===200&&restart.value.penalty===0&&restart.value.id!==first.value.id,'Restart failed');
 await sleep(100);
 const teleport=await call({action:'sample',id:restart.value.id,sequence:1,pose:{...pose,x:pose.x+500}},sessions[0].idToken);check(teleport.status!==200,'Teleport accepted');
 await call({action:'cancel'},sessions[0].idToken);
 // Partial rule fixtures never finish a lap or publish a leaderboard entry.
 const penaltyAttempt=await call({action:'begin',course:'suzuka.lap',vehicle:'bmw_m4_f82',mode:'Sport',pose,standing:true},sessions[0].idToken);
 check(penaltyAttempt.status===200,'Penalty attempt failed');await sleep(200);
 const crossed={...pose,x:g.position.x+g.forward.x*2,z:g.position.z+g.forward.z*2};
 const crossedReply=await call({action:'sample',id:penaltyAttempt.value.id,sequence:1,pose:crossed},sessions[0].idToken);
 check(crossedReply.status===200,'Start-line crossing failed');await sleep(600);
 const grass={...crossed,x:crossed.x+g.right.x*10,z:crossed.z+g.right.z*10};
 const short=await call({action:'sample',id:penaltyAttempt.value.id,sequence:2,pose:grass},sessions[0].idToken);
 check(short.status===200&&short.value.penalty===1,'Short excursion must total 1 second');await sleep(1000);
 const longer=await call({action:'sample',id:penaltyAttempt.value.id,sequence:3,pose:grass},sessions[0].idToken);
 check(longer.status===200&&longer.value.penalty===2,'Continuous excursion must total 2 seconds');await sleep(2600);
 const severe=await call({action:'sample',id:penaltyAttempt.value.id,sequence:4,pose:grass},sessions[0].idToken);
 check(severe.status===200&&severe.value.penalty===3,'Continuous excursion must total 3, not 1+2+3 seconds');
 await call({action:'cancel'},sessions[0].idToken);
 const reset=await call({action:'begin',course:'suzuka.lap',vehicle:'bmw_m4_f82',mode:'Sport',pose},sessions[0].idToken);
 check(reset.status===200&&reset.value.penalty===0,'Restart retained excursion penalty');await call({action:'cancel'},sessions[0].idToken);
 const message='PASS: stored attempt advances; foreign UID denied; duplicate sample denied; cancellation cannot resurrect; fresh ID and zero penalties on restart; teleport denied; login retains UID; one partial excursion totals 1, then 2, then 3 seconds and resets. Partial fixtures never finish or publish scores.';
 fs.writeFileSync('../../Projektmaterial/Rundenwertung/'+(publicMode?'Backend-Public-API-Tests.txt':'Backend-API-Tests.txt'),message+'\n');console.log(message);
})().catch(error=>{console.error(error.message);process.exitCode=1;});

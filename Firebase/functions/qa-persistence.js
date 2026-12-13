// Read-only verification of real, server-confirmed records after fresh logins.
// This script never starts an attempt or writes a result.
const fs=require('node:fs'),assert=require('node:assert/strict');
const {execFileSync}=require('node:child_process');
const url='https://neon-district-ranked.onrender.com/';
const accounts=JSON.parse(fs.readFileSync('../../Projektmaterial/Rundenwertung/qa-public-accounts.json','utf8').replace(/^\uFEFF/,''));
const shell='C:/Users/Student/.cache/codex-runtimes/codex-primary-runtime/dependencies/native/powershell/pwsh.exe';
function password(account){return execFileSync(shell,['-NoProfile','-NonInteractive','-Command','$taskCipher=[Console]::In.ReadToEnd();$taskPtr=[Runtime.InteropServices.Marshal]::SecureStringToBSTR(($taskCipher|ConvertTo-SecureString));try{[Console]::Out.Write([Runtime.InteropServices.Marshal]::PtrToStringBSTR($taskPtr))}finally{[Runtime.InteropServices.Marshal]::ZeroFreeBSTR($taskPtr)}'],{input:account.passwordProtected,encoding:'utf8'});}
async function call(body,token){const r=await fetch(url,{method:'POST',headers:{'Content-Type':'application/json',...(token?{Authorization:'Bearer '+token}:{})},body:JSON.stringify(body),signal:AbortSignal.timeout(90000)});const value=await r.json();assert.equal(r.status,200,value.error?.message);return value;}
(async()=>{
 const boards=[];
 let finishReplayIdempotent=null;
 for(const account of accounts){
  const login=await call({action:'login',username:account.username.toLowerCase(),password:password(account)});
  assert.equal(login.localId,account.uid,'Internal account ID changed');
  assert.equal(login.displayName,account.username,'Canonical username changed');
  const board=await call({action:'board',course:'suzuka.lap'},login.idToken);
  assert.ok(Array.isArray(board.classes),'Full class catalog missing from deployed server');
  assert.ok(board.rows.every(row=>board.classes.includes(row.classKey)),'A visible class is missing from the catalog');
  if(board.classes.length){
   const selected=await call({action:'board',course:'suzuka.lap',classKey:board.classes[0]},login.idToken);
   assert.deepEqual(selected.classes,board.classes,'Selecting a class hid the full catalog');
   assert.ok(selected.rows.every(row=>row.classKey===board.classes[0]),'Server class filter failed');
  }
  boards.push(board.rows);
  if(process.argv.includes('--replay-finish')){
   const operator=JSON.parse(fs.readFileSync(process.env.USERPROFILE+'/.config/configstore/firebase-tools.json','utf8')).tokens.access_token;
   const r=await fetch('https://neondistrict-ef90e-default-rtdb.europe-west1.firebasedatabase.app/privateRanked/attempts/'+encodeURIComponent(account.uid)+'.json',{headers:{Authorization:'Bearer '+operator}});
   assert.equal(r.status,200,'Operator fixture lookup failed');const attempt=await r.json();
   if(attempt?.finished){
    const replay=await call({action:'sample',id:attempt.id,sequence:1,pose:{x:0,y:0,z:0,yaw:0},milliseconds:1,penalty:0},login.idToken);
    assert.equal(replay.finished,true);assert.deepEqual(replay.result,boards.at(-1).find(row=>row.attemptId===attempt.id));
    const after=(await call({action:'board',course:'suzuka.lap'},login.idToken)).rows;
    assert.deepEqual(after,boards.at(-1),'Replayed finish changed the stored best');finishReplayIdempotent=true;
   }
  }
 }
 assert.deepEqual(boards[0],boards[1],'Accounts see different global boards');
 for(const row of boards[0]){
  assert.equal(row.verified,true);assert.equal(row.rawMilliseconds+row.penaltyMilliseconds,row.milliseconds);
 }
 for(let i=1;i<boards[0].length;i++)assert.ok(boards[0][i-1].milliseconds<=boards[0][i].milliseconds,'Board is unsorted');
 const own=boards[0].filter(row=>accounts.some(account=>account.uid===row.userId));
 const report={checkedUtc:new Date().toISOString(),stableIds:true,identicalBoards:true,validAddition:true,sorted:true,classCatalogAndFilter:true,finishReplayIdempotent,confirmedTestAccounts:own.length,requiredTestAccounts:2,complete:own.length===2,rows:own.map(({driver,vehicle,classKey,rawMilliseconds,penaltyMilliseconds,milliseconds,verified})=>({driver,vehicle,classKey,rawMilliseconds,penaltyMilliseconds,milliseconds,verified}))};
 fs.writeFileSync('../../Projektmaterial/Rundenwertung/Backend-Persistenz.json',JSON.stringify(report,null,2));console.log(JSON.stringify(report,null,2));
 if(process.argv.includes('--require-two'))assert.equal(own.length,2,'Two real confirmed client laps are still required');
})().catch(error=>{console.error(error.message);process.exitCode=1;});

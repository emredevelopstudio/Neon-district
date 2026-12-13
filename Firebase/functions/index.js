"use strict";
const {onRequest}=require("firebase-functions/v2/https");
const {initializeApp,cert}=require("firebase-admin/app");
const {getAuth}=require("firebase-admin/auth");
const {getDatabase}=require("firebase-admin/database");
const {createHash,randomUUID}=require("node:crypto");
const rules=require("./rules");
const {updateAttempt}=require("./store");
const {selectBoard}=require("./boards");
const authority=require("./authority");
const manifest=require("./tracks.json");
initializeApp(process.env.FIREBASE_SERVICE_ACCOUNT?{
  credential:cert(JSON.parse(process.env.FIREBASE_SERVICE_ACCOUNT)),databaseURL:process.env.FIREBASE_DATABASE_URL
}:undefined);
const key="AIzaSyC-aY2VttTe_xs77Z7Fp7qSBou_lc_ksM0"; // Firebase public project identifier, not an admin secret.
const canonical=name=>String(name??"").trim().toLowerCase();
const validName=name=>/^[A-Za-z0-9_]{3,24}$/.test(name);
const alias=name=>"u_"+createHash("sha256").update(canonical(name)).digest("hex")+"@users.neondistrict.invalid";
const names=()=>getDatabase().ref("privateRanked/names");
async function passwordLogin(email,password) {
  const host=process.env.FIREBASE_AUTH_EMULATOR_HOST?"http://"+process.env.FIREBASE_AUTH_EMULATOR_HOST+"/identitytoolkit.googleapis.com":"https://identitytoolkit.googleapis.com";
  const response=await fetch(host+"/v1/accounts:signInWithPassword?key="+key,{method:"POST",headers:{"Content-Type":"application/json"},body:JSON.stringify({email,password,returnSecureToken:true})});
  const value=await response.json();if(!response.ok)throw Error("Nutzername oder Passwort ist falsch.");return value;
}
async function reserve(name,uid) {
  const result=await names().child(canonical(name)).transaction(old=>old&&old.uid!==uid?undefined:{uid,name});
  if(!result.committed)throw Error("Dieser Nutzername ist bereits vergeben.");
}
async function findAccount(name) {
  const saved=(await names().child(canonical(name)).get()).val();if(saved)return saved;
  // Read-only migration of old display names. Ambiguous duplicates are never
  // silently merged: owners can prove their old password in the migration form.
  let token,found=[];
  do {const page=await getAuth().listUsers(1000,token);found.push(...page.users.filter(u=>canonical(u.displayName)===canonical(name)));token=page.pageToken;}while(token&&found.length<2);
  if(found.length!==1)throw Error("Nutzername unbekannt oder mehrdeutig. Bestehendes Konto einmalig verbinden.");
  await reserve(name,found[0].uid);return {uid:found[0].uid,name};
}
const authCache=new Map();
async function authenticate(req) {
  const token=String(req.headers.authorization??"").replace(/^Bearer /,"");
  const cached=authCache.get(token);if(cached&&cached.until>Date.now())return cached.account;
  const identity=await getAuth().verifyIdToken(token,true);
  const profile=(await getDatabase().ref("privateRanked/profiles/"+identity.uid).get()).val();
  if(!profile || !validName(profile.name))throw Error("Bitte mit Nutzernamen anmelden.");
  const account={uid:identity.uid,name:profile.name};
  if(authCache.size>500)authCache.clear();authCache.set(token,{account,until:Date.now()+60000});return account;
}
exports.ranked=onRequest({region:"europe-west1",maxInstances:4,timeoutSeconds:30,memory:"256MiB",cors:false},async(req,res)=>{
  const receivedAt=Date.now();
  res.set("Cache-Control","no-store");
  if(req.method!=="POST")return res.status(405).json({error:{message:"POST erforderlich"}});
  try {
    if(Number(req.headers["content-length"]??0)>8192)throw Error("Paket zu groß");
    const b=req.body??{},action=b.action;
    if(["login","register","migrate"].includes(action)) {
      const ip=createHash("sha256").update(req.ip??"unknown").digest("hex");
      const bucket=Math.floor(Date.now()/60000);
      const limited=await getDatabase().ref("privateRanked/rate/"+bucket+"/"+ip).transaction(n=>(n??0)>=20?undefined:(n??0)+1);
      if(!limited.committed)return res.status(429).json({error:{message:"Zu viele Versuche. Bitte eine Minute warten."}});
      const name=String(b.username??"").trim();
      if(!validName(name))throw Error("Nutzername: 3–24 Zeichen, Buchstaben, Zahlen und Unterstrich.");
      if(typeof b.password!=="string"||b.password.length<6||b.password.length>4096)throw Error("Passwort benötigt mindestens 6 Zeichen.");
      let account;
      if(action==="register") {
        const uid=randomUUID();await reserve(name,uid);
        try {await getAuth().createUser({uid,email:alias(name),password:b.password,displayName:name});}
        catch(error){await names().child(canonical(name)).transaction(old=>old?.uid===uid?null:undefined);throw error;}
        account={uid,name};
      } else if(action==="migrate") {
        const old=await passwordLogin(String(b.legacyEmail??""),b.password);
        const bound=(await getDatabase().ref("privateRanked/profiles/"+old.localId).get()).val();
        if(bound&&canonical(bound.name)!==canonical(name))throw Error("Dieses Konto hat bereits einen Nutzernamen.");
        await reserve(name,old.localId);
        account={uid:old.localId,name};await getAuth().updateUser(old.localId,{displayName:name});
      } else account=await findAccount(name);
      const user=await getAuth().getUser(account.uid);
      const session=await passwordLogin(user.email,b.password);
      await getDatabase().ref("privateRanked/profiles/"+account.uid).set({name:account.name});
      return res.json({...session,displayName:account.name});
    }
    const account=await authenticate(req),uid=account.uid;
    if(action==="board") {
      if(!manifest.tracks.some(t=>t.course===b.course))throw Error("Strecke unbekannt");
      const snapshot=(await getDatabase().ref("ranked/v2/"+b.course.replaceAll(".","_")).get()).val()??{};
      const authorityKeys=Object.keys(JSON.parse(process.env.NEON_AUTHORITY_PUBLIC_KEYS??"{}"));
      return res.json({...selectBoard(snapshot,b.classKey,authority.hashTrack(manifest.tracks.find(t=>t.course===b.course)),authorityKeys),verification:authority.VERSION,
        authorityAvailable:authorityKeys.length>0});
    }
    const attemptRef=getDatabase().ref("privateRanked/attempts/"+uid);
    if(action==="cancel"){await attemptRef.remove();return res.json({ok:true});}
    if(action==="begin") {
      const track=manifest.tracks.find(t=>t.course===b.course),vehicle=manifest.vehicles.find(v=>v.id===b.vehicle);
      if(!track||!vehicle||!["Arcade","Sport","Simulation","Drag"].includes(b.mode))throw Error("Wertung unbekannt");
      const now=receivedAt,id=randomUUID(),classKey=vehicle.id+"-Open-"+b.mode;
      const state={...rules.begin(track,b.pose,now),id,nonce:randomUUID(),course:track.course,vehicle:vehicle.id,classKey,driver:account.name,maxSpeed:vehicle.maxSpeed,trackHash:authority.hashTrack(track)};
      if(b.standing===true){state.start=state.sectorAt=now;state.startDistance=0;state.gridStart=true;state.standing=true;}
      state.transcriptHash=authority.trajectoryHash(null,b.pose,0,now,state);
      await attemptRef.set(state);return res.json({id,nonce:state.nonce,sequence:0,penalty:0,classKey,trackHash:state.trackHash,transcriptHash:state.transcriptHash,verification:"telemetry-only",tickRate:authority.TICK_RATE});
    }
    if(action==="sample") {
      const outcome=await updateAttempt(uid,b.id,state=>{
        if(state.finished)return {state};
        try {
          rules.step(manifest.tracks.find(t=>t.course===state.course),state,b.pose,receivedAt,b.sequence,state.maxSpeed);
          state.transcriptHash=authority.trajectoryHash(state.transcriptHash,b.pose,b.sequence,receivedAt,state);return {state};
        }
        catch(error){state.invalid=true;state.invalidReason=error.message;state.securityEvent={at:receivedAt,sequence:b.sequence,reason:error.message};
          console.warn(JSON.stringify({event:"ranked_rejected",attempt:state.id,uid,course:state.course,at:receivedAt,reason:error.message}));return {state,error:error.message};}
      });
      if(outcome.finished) {
        // A plausible stream can be fabricated by a modified client. Keep its
        // receipt private; never promote it to a competitive best-time row.
        const result={...outcome.result,userId:uid,driver:outcome.driver,vehicle:outcome.vehicle,course:outcome.course,classKey:outcome.classKey,verified:false,verification:"telemetry-only",attemptId:outcome.id};
        return res.json({finished:true,penalty:outcome.penalty,result,transcriptHash:outcome.transcriptHash});
      }
      return res.json({id:outcome.id,sequence:outcome.sequence,penalty:outcome.penalty,transcriptHash:outcome.transcriptHash});
    }
    if(action==="attest") {
      const outcome=await updateAttempt(uid,b.id,state=>{
        const track=manifest.tracks.find(t=>t.course===state.course);
        const verified=authority.verifyAuthority(b.proof,state,uid,track,receivedAt,JSON.parse(process.env.NEON_AUTHORITY_PUBLIC_KEYS??"{}"));
        state.authoritativeResult={...verified,userId:uid,driver:state.driver,vehicle:state.vehicle,course:state.course,classKey:state.classKey,attemptId:state.id};
        return {state};
      });
      const result=outcome.authoritativeResult;
      await getDatabase().ref("ranked/v2/"+outcome.course.replaceAll(".","_")+"/"+outcome.classKey+"/"+uid).transaction(old=>
        authority.competitiveRow(old)&&old.milliseconds<=result.milliseconds?undefined:result);
      return res.json({finished:true,result});
    }
    throw Error("Unbekannte Anfrage");
  } catch(error) {res.status(400).json({error:{message:error.message?.startsWith("Firebase")?"Anfrage abgelehnt":error.message??"Anfrage abgelehnt"}});}
});

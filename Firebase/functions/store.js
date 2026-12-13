"use strict";
const {getApp,applicationDefault}=require("firebase-admin/app");
const {getDatabase}=require("firebase-admin/database");

// REST conditional writes compare against the actual database version. In
// contrast to a transaction callback's initial empty local cache, this cannot
// mistake a persisted attempt for a missing attempt or resurrect a cancelled one.
async function updateAttempt(uid,id,update) {
  const app=getApp(),emulator=process.env.FIREBASE_DATABASE_EMULATOR_HOST;
  const configured=process.env.FIREBASE_DATABASE_URL??app.options.databaseURL??getDatabase().ref().toString();
  const database=new URL(configured);
  const namespace=database.searchParams.get("ns")??database.hostname.split(".")[0];
  const endpoint=emulator?"http://"+emulator:database.origin;
  const url=endpoint+"/privateRanked/attempts/"+encodeURIComponent(uid)+".json"+(emulator?"?ns="+encodeURIComponent(namespace):"");
  const token=emulator?"owner":(await (app.options.credential??applicationDefault()).getAccessToken()).access_token;
  const headers={Authorization:"Bearer "+token};
  for(let retry=0;retry<4;retry++) {
    const read=await fetch(url,{headers:{...headers,"X-Firebase-ETag":"true"},signal:AbortSignal.timeout(8000)});
    if(!read.ok)throw Error("Versuch konnte nicht geladen werden");
    const state=await read.json();
    if(!state||state.id!==id)throw Error("Versuch nicht verfügbar");
    const outcome=update(state);
    const written=await fetch(url,{method:"PUT",headers:{...headers,"Content-Type":"application/json","If-Match":read.headers.get("etag")},body:JSON.stringify(outcome.state),signal:AbortSignal.timeout(8000)});
    if(written.status===412)continue;
    if(!written.ok)throw Error("Versuch konnte nicht gespeichert werden");
    if(outcome.error)throw Error(outcome.error);
    return outcome.state;
  }
  throw Error("Parallele Anfrage – bitte neuen Versuch starten");
}
module.exports={updateAttempt};

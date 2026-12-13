"use strict";
const test=require("node:test"),assert=require("node:assert/strict"),http=require("node:http");
const {initializeApp,deleteApp}=require("firebase-admin/app");
const {updateAttempt}=require("./store");

// A real local HTTP endpoint exercises conditional REST writes, including an
// interleaving cancel/restart. No production account or database is involved.
test("Attempt CAS never resurrects cancellation or overwrites a restarted attempt",async()=>{
 let state={id:"old",sequence:0},version=1,interleave=null;
 const server=http.createServer(async(req,res)=>{
  if(req.method==="GET") {res.setHeader("ETag",'"'+version+'"');res.end(JSON.stringify(state));return;}
  let body="";for await(const chunk of req)body+=chunk;
  if(interleave){interleave();interleave=null;}
  if(req.headers["if-match"]!=='"'+version+'"'){res.statusCode=412;res.end("null");return;}
  state=JSON.parse(body);version++;res.end(JSON.stringify(state));
 });
 await new Promise(resolve=>server.listen(0,"127.0.0.1",resolve));
 const previous=process.env.FIREBASE_DATABASE_EMULATOR_HOST;
 process.env.FIREBASE_DATABASE_EMULATOR_HOST="127.0.0.1:"+server.address().port;
 const app=initializeApp({projectId:"demo-neon-integrity",databaseURL:"https://demo-neon-integrity.firebaseio.com"});
 try {
  await updateAttempt("driver","old",s=>({state:{...s,sequence:1}}));assert.equal(state.sequence,1);
  interleave=()=>{state=null;version++;};
  await assert.rejects(updateAttempt("driver","old",s=>({state:{...s,sequence:2}})),/nicht verfügbar/);
  assert.equal(state,null);
  state={id:"old",sequence:0};version++;
  interleave=()=>{state={id:"new",sequence:0};version++;};
  await assert.rejects(updateAttempt("driver","old",s=>({state:{...s,sequence:99}})),/nicht verfügbar/);
  assert.deepEqual(state,{id:"new",sequence:0});
  await assert.rejects(updateAttempt("driver","new",s=>({state:{...s,invalid:true},error:"rejected"})),/rejected/);
  assert.equal(state.invalid,true,"A rejection must persist before the HTTP error is returned");
 } finally {
  if(previous===undefined)delete process.env.FIREBASE_DATABASE_EMULATOR_HOST;else process.env.FIREBASE_DATABASE_EMULATOR_HOST=previous;
  await deleteApp(app);await new Promise(resolve=>server.close(resolve));
 }
});

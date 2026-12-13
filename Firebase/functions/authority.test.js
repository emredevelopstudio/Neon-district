"use strict";
const test=require("node:test"),assert=require("node:assert/strict");
const {generateKeyPairSync,sign,randomUUID}=require("node:crypto");
const a=require("./authority"),{selectBoard}=require("./boards"),manifest=require("./tracks.json");
const pair=generateKeyPairSync("ed25519"),keys={simulation:pair.publicKey.export({type:"spki",format:"pem"})};
function fixture() {
 const track=manifest.tracks.find(t=>t.course==="suzuka.lap"),now=100000;
 const attempt={id:randomUUID(),nonce:randomUUID(),finished:true,invalid:false,created:10000,course:track.course,
  vehicle:"bmw_m4_f82",classKey:"bmw_m4_f82-Open-Simulation",maxSpeed:108,transcriptHash:"d".repeat(64),result:{penaltyMilliseconds:3000}};
 const claim={version:a.VERSION,keyId:"simulation",uid:"driver",attemptId:attempt.id,nonce:attempt.nonce,course:attempt.course,
  vehicle:attempt.vehicle,classKey:attempt.classKey,trackHash:a.hashTrack(track),tickRate:100,startTick:200,finishTick:8200,
  sectorTicks:[2800,5500,8200],penaltyMilliseconds:3000,transcriptHash:attempt.transcriptHash,issuedAt:now,expiresAt:now+10000};
 const proof={claim,signature:sign(null,Buffer.from(a.canonical(claim)),pair.privateKey).toString("base64")};
 return {track,now,attempt,proof};
}
test("Only a trusted simulation signature can produce a competitive result",()=>{
 const f=fixture(),r=a.verifyAuthority(f.proof,f.attempt,"driver",f.track,f.now,keys);
 assert.equal(r.verified,true);assert.equal(r.rawMilliseconds,80000);assert.equal(r.milliseconds,83000);
 assert.equal(a.competitiveRow({...r,userId:"driver",classKey:f.attempt.classKey}),true);
});
test("Missing authority configuration fails closed despite finished telemetry",()=>{
 const f=fixture();assert.throws(()=>a.verifyAuthority(f.proof,f.attempt,"driver",f.track,f.now,{}),/Simulationsserver/);
 assert.throws(()=>a.verifyAuthority(null,f.attempt,"driver",f.track,f.now,keys),/Fahrnachweis/);
});
test("Every identity, nonce, geometry, tick and penalty field is bound to the signature",()=>{
 for(const field of ["uid","attemptId","nonce","course","vehicle","classKey","trackHash","transcriptHash","startTick","finishTick","penaltyMilliseconds"]) {
  const f=fixture();f.proof.claim[field]=typeof f.proof.claim[field]==="number"?f.proof.claim[field]+1:f.proof.claim[field]+"x";
  assert.throws(()=>a.verifyAuthority(f.proof,f.attempt,"driver",f.track,f.now,keys),undefined,field);
 }
});
test("Wrong signer, expired proof, missing sectors and cancelled attempts cannot be saved",()=>{
 const f=fixture(),other=generateKeyPairSync("ed25519");
 f.proof.signature=sign(null,Buffer.from(a.canonical(f.proof.claim)),other.privateKey).toString("base64");
 assert.throws(()=>a.verifyAuthority(f.proof,f.attempt,"driver",f.track,f.now,keys),/Signatur/);
 const g=fixture();assert.throws(()=>a.verifyAuthority(g.proof,g.attempt,"driver",g.track,g.now+40000,keys),/Abgelaufen/);
 g.attempt.invalid=true;assert.throws(()=>a.verifyAuthority(g.proof,g.attempt,"driver",g.track,g.now,keys),/Fahrnachweis/);
 const h=fixture();h.proof.claim.sectorTicks=[8200];assert.throws(()=>a.verifyAuthority(h.proof,h.attempt,"driver",h.track,h.now,keys),/Sektoren/);
});
test("Legacy verified booleans and fabricated plausible laps stay out of the competitive board",()=>{
 const row={verified:true,rawMilliseconds:80000,penaltyMilliseconds:0,milliseconds:80000,userId:"fabricated",classKey:"open"};
 assert.deepEqual(selectBoard({group:{row}}),{rows:[],classes:[]});
 assert.equal(a.competitiveRow({...row,verification:"telemetry-only"}),false);
});
test("Transcript digest changes for packet replay, altered geometry and reordered time",()=>{
 const state={next:2,penalty:0,finished:false},pose={x:1,y:2,z:3,yaw:4};
 const first=a.trajectoryHash(null,pose,1,1000,state);
 assert.notEqual(first,a.trajectoryHash(first,pose,1,1000,state));
 assert.notEqual(first,a.trajectoryHash(null,{...pose,x:1.002},1,1000,state));
 assert.notEqual(first,a.trajectoryHash(null,pose,2,1000,state));
});

test("Inverted expiry windows and excessive signed penalty totals fail closed",()=>{
 for(const change of [c=>{c.issuedAt+=500;c.expiresAt=c.issuedAt-1;},c=>{c.penaltyMilliseconds=86400000;}]) {
  const f=fixture();change(f.proof.claim);f.attempt.result.penaltyMilliseconds=f.proof.claim.penaltyMilliseconds;
  f.proof.signature=sign(null,Buffer.from(a.canonical(f.proof.claim)),pair.privateKey).toString("base64");
  assert.throws(()=>a.verifyAuthority(f.proof,f.attempt,"driver",f.track,f.now,keys));
 }
});

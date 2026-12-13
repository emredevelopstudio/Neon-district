"use strict";
const {createHash,createPublicKey,verify}=require("node:crypto");
const VERSION="neon-authority-v1",TICK_RATE=100;
const hashTrack=track=>createHash("sha256").update(JSON.stringify(track)).digest("hex");
const canonical=claim=>JSON.stringify([
  VERSION,claim.keyId,claim.uid,claim.attemptId,claim.nonce,claim.course,claim.vehicle,claim.classKey,
  claim.trackHash,claim.tickRate,claim.startTick,claim.finishTick,claim.sectorTicks,claim.penaltyMilliseconds,claim.transcriptHash,claim.issuedAt,claim.expiresAt
]);
// Only an operator-controlled simulation may own one of these private keys.
// Client telemetry, Firebase authentication and a server-computed elapsed time
// alone are deliberately insufficient to enter the competitive leaderboard.
function verifyAuthority(proof,attempt,uid,track,now,keys={}) {
  if(!proof||typeof proof!=="object"||!attempt.finished||attempt.invalid)throw Error("Autoritativer Fahrnachweis fehlt");
  const c=proof.claim;
  if(!c||c.version!==VERSION||typeof c.keyId!=="string"||!Object.hasOwn(keys,c.keyId))throw Error("Unbekannter Simulationsserver");
  if(c.uid!==uid||c.attemptId!==attempt.id||c.nonce!==attempt.nonce||c.course!==attempt.course||
      c.vehicle!==attempt.vehicle||c.classKey!==attempt.classKey||c.trackHash!==hashTrack(track)||
      c.transcriptHash!==attempt.transcriptHash)throw Error("Fahrnachweis gehört zu einem anderen Versuch oder Streckenstand");
  if(![c.issuedAt,c.expiresAt,c.startTick,c.finishTick].every(Number.isSafeInteger)||c.tickRate!==TICK_RATE||
      c.startTick<0||c.finishTick<=c.startTick||c.issuedAt>now+1000||c.issuedAt<now-30000||
      c.expiresAt<now||c.expiresAt<c.issuedAt||c.expiresAt>c.issuedAt+30000)throw Error("Abgelaufener oder ungültiger Server-Ticknachweis");
  const sectors=track.sprint?1:3*(track.laps??1);
  if(!Array.isArray(c.sectorTicks)||c.sectorTicks.length!==sectors||
      c.sectorTicks.some((tick,i)=>!Number.isSafeInteger(tick)||tick<=(i?c.sectorTicks[i-1]:c.startTick)||tick>c.finishTick)||
      c.sectorTicks.at(-1)!==c.finishTick)throw Error("Server-Sektoren fehlen oder sind ungeordnet");
  const rawMilliseconds=(c.finishTick-c.startTick)*1000/TICK_RATE;
  if(!Number.isSafeInteger(c.penaltyMilliseconds)||c.penaltyMilliseconds<0||c.penaltyMilliseconds!==attempt.result.penaltyMilliseconds)
    throw Error("Server-Strafen stimmen nicht mit dem Fahrnachweis überein");
  if(rawMilliseconds+c.penaltyMilliseconds>86400000||rawMilliseconds>now-attempt.created+1500||
      rawMilliseconds<track.length*(track.laps??1)/attempt.maxSpeed*1000-100)throw Error("Server-Tickdauer unplausibel");
  let key;
  try{key=createPublicKey(keys[c.keyId]);}catch{throw Error("Simulationsschlüssel ungültig");}
  if(key.asymmetricKeyType!=="ed25519"||typeof proof.signature!=="string"||proof.signature.length>128||
      !verify(null,Buffer.from(canonical(c)),key,Buffer.from(proof.signature,"base64")))throw Error("Signatur des Simulationsservers ungültig");
  return {rawMilliseconds,penaltyMilliseconds:c.penaltyMilliseconds,
    milliseconds:rawMilliseconds+c.penaltyMilliseconds,verified:true,
    verification:VERSION,authorityKey:c.keyId,trackHash:c.trackHash,tickRate:TICK_RATE,sectorTicks:c.sectorTicks};
}
function trajectoryHash(previous,pose,sequence,receivedAt,state) {
  return createHash("sha256").update(JSON.stringify([previous??"",sequence,receivedAt,
    Math.round(pose.x*1000),Math.round(pose.y*1000),Math.round(pose.z*1000),Math.round(pose.yaw*1000),
    state.next,state.penalty,Boolean(state.finished)])).digest("hex");
}
function competitiveRow(row) {
  return row?.verified===true&&row.verification===VERSION&&typeof row.authorityKey==="string"&&
    /^[a-f0-9]{64}$/.test(row.trackHash??"")&&row.tickRate===TICK_RATE&&typeof row.userId==="string"&&typeof row.classKey==="string"&&
    Number.isSafeInteger(row.rawMilliseconds)&&row.rawMilliseconds>0&&Number.isSafeInteger(row.penaltyMilliseconds)&&row.penaltyMilliseconds>=0&&
    Number.isSafeInteger(row.milliseconds)&&row.milliseconds<=86400000&&row.rawMilliseconds+row.penaltyMilliseconds===row.milliseconds;
}
module.exports={VERSION,TICK_RATE,hashTrack,canonical,verifyAuthority,trajectoryHash,competitiveRow};

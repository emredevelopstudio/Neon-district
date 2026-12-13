"use strict";
// The server owns elapsed time, checkpoints and penalties. Client clocks,
// claimed totals and claimed off-track counts are deliberately not accepted.
const distance = (a,b) => Math.hypot(a.x-b.x,a.y-b.y,a.z-b.z);
const dot = (a,b) => a.x*b.x+a.y*b.y+a.z*b.z;
const sub = (a,b) => ({x:a.x-b.x,y:a.y-b.y,z:a.z-b.z});
const lerp = (a,b,t) => ({x:a.x+(b.x-a.x)*t,y:a.y+(b.y-a.y)*t,z:a.z+(b.z-a.z)*t});
const wrap = (x,n) => ((x%n)+n)%n;
function nearest(track,p) {
  let best=Infinity, station=0, lateral=0, height=0;
  for(let i=0;i<track.points.length-1;i++) {
    const a=track.points[i],b=track.points[i+1],d=sub(b,a),v=sub(p,a);
    const t=Math.max(0,Math.min(1,dot(v,d)/Math.max(.001,dot(d,d))));
    const q=lerp(a,b,t),sq=distance(p,q)**2;
    if(sq<best){best=sq;station=track.stations[i]+distance(a,b)*t;
      lateral=((p.x-q.x)*(-d.z)+(p.z-q.z)*d.x)/Math.max(.001,Math.hypot(d.x,d.z));height=p.y-q.y;}
  }
  return {station,lateral,height};
}
function begin(track,pose,now) {
  checkPose(pose);
  const gate=track.gates[0],offset=sub(pose,gate.position),along=dot(offset,gate.forward);
  if(along < -55 || along > 5 || Math.abs(offset.y)>3 || Math.abs(dot(offset,gate.right))>track.width+1)
    throw Error("Startposition ungültig");
  return {previous:pose,received:now,created:now,start:0,sectorAt:now,next:0,sequence:0,
    penalty:0,excursion:null,sector:0,finished:false,invalid:false,previousSpeed:0,previousStation:nearest(track,pose).station};
}
function checkPose(p) {
  if(!p || ![p.x,p.y,p.z,p.yaw].every(Number.isFinite) || Math.abs(p.x)>15000 || Math.abs(p.z)>15000 || Math.abs(p.y)>3000 || Math.abs(p.yaw)>360)
    throw Error("Position ungültig");
}
function stepCore(track,state,p,now,sequence,maxSpeed=155) {
  checkPose(p);
  if(state.finished || state.invalid) throw Error("Versuch beendet");
  if(sequence!==state.sequence+1) throw Error("Doppeltes oder fehlendes Paket");
  const dt=(now-state.received)/1000;
  const moved=distance(p,state.previous),speed=moved/Math.max(.001,dt);
  const near=nearest(track,p),progress=wrap(near.station-state.previousStation+track.length/2,track.length)-track.length/2;
  // A loading stall spends real lap time. Permit only a short, slow displacement
  // across such a gap; dense swept gates and all other movement rules still apply.
  const slowGap=dt<=12 && moved<=20 && Math.abs(progress)<=20 && moved<=5*dt+2;
  // Network delivery can coalesce correctly ordered packets. A very short
  // ingress interval is not itself a cheat; the shared rolling distance budget
  // below still limits the entire burst, including packets with the same stamp.
  if(!Number.isSafeInteger(now)||dt<0 || (dt>1.5&&!slowGap) || now-state.created>86400000) throw Error("Netzwerkunterbrechung – neuer Versuch erforderlich");
  // Rolling distance budget: latency tolerance is not re-granted every packet.
  const history=Array.isArray(state.history)?state.history:[];
  // Preserve the oldest distance in each 25 ms bucket. Coalesced ingress or
  // stationary packet spam cannot grow the persisted history without bound.
  if(!history.length||state.received-history.at(-1).at>=25)
    history.push({at:state.received,distance:state.travel??0});
  while(history.length>1 && history[1].at<now-5000)history.shift();
  state.travel=(state.travel??0)+moved;
  const anchor=history[0];
  const shortAnchor=history.findLast(sample=>sample.at<=now-200)??anchor;
  if(state.travel-shortAnchor.distance>maxSpeed*((now-shortAnchor.at)/1000+.15)+3)
    throw Error("Paketstoß außerhalb der erlaubten Tuninggrenze");
  if(state.travel-anchor.distance>maxSpeed*((now-anchor.at)/1000+.15)+3)throw Error("Fahrzeugleistung außerhalb der erlaubten Tuninggrenze");
  if(state.start && state.startDistance!=null && state.travel-state.startDistance>maxSpeed*((now-state.start)/1000+.15)+3)
    throw Error("Fahrzeugleistung außerhalb der erlaubten Tuninggrenze");
  state.history=history;
  // Acceleration uses a rolling window. HTTP jitter and a render frame with
  // several physics steps must not look like an instantaneous power upgrade.
  const span=(now-anchor.at)/1000,checkElapsed=(now-(state.velocityCheckAt??state.created))/1000;
  if(span>=.65 && checkElapsed>=.65) {
    const average=(state.travel-anchor.distance)/span;
    const reference=state.velocityEstimate??(state.standing?0:average);
    if(average>reference+35*checkElapsed+10)throw Error("Beschleunigung außerhalb der erlaubten Tuninggrenze");
    state.velocityEstimate=average;state.velocityCheckAt=now;
  }
  if(moved>maxSpeed*(dt+.15)+3)
    throw Error("Unplausible Fahrzeugbewegung");
  if(Math.abs(progress)>moved*1.8+8 || Math.abs(near.height)>4) throw Error("Streckenabschnitt übersprungen");
  if(state.start) {
    // Trusted footprint; clients cannot choose how many tyres left the road.
    const yaw=p.yaw*Math.PI/180, f={x:Math.sin(yaw),z:Math.cos(yaw)},r={x:f.z,z:-f.x};
    let outside=0;
    for(const side of [-.8,.8])for(const axle of [-1.3,1.3]) {
      const wheel={x:p.x+r.x*side+f.x*axle,y:p.y,z:p.z+r.z*side+f.z*axle};
      if(Math.abs(nearest(track,wheel).lateral)>track.width+.18)outside++;
    }
    if(outside>=2) {
      if(!state.excursion)state.excursion={at:state.received,charged:0,progress:0,travel:0,entrySpeed:Math.max(5,Math.min(10,speed))};
      const e=state.excursion; e.progress+=Math.max(0,progress);e.travel+=moved;const duration=(now-e.at)/1000;
      const charge=duration<.35?0:3;
      state.penalty+=Math.max(0,charge-e.charged);e.charged=Math.max(charge,e.charged);
      if(duration>=.35 && (e.progress-e.travel>4 || duration>=4 && e.progress>50))throw Error("Bewusstes Abkürzen außerhalb der Strecke");
    } else if(state.excursion) {
      const e=state.excursion;
      if((now-e.at)/1000>=.35) {
        e.progress+=Math.max(0,progress);e.travel+=moved;const savedDistance=Math.max(0,e.progress-e.travel-1);
        if(savedDistance>4)throw Error("Bewusstes Abkürzen außerhalb der Strecke");
      }
      state.excursion=null;
    }
  }
  const crossings=[];
  for(let i=0;i<track.gates.length;i++) {
    const g=track.gates[i],a=dot(sub(state.previous,g.position),g.forward),b=dot(sub(p,g.position),g.forward);
    if(!((a<0&&b>=0)||(a>0&&b<=0)))continue;
    const t=a/(a-b),offset=sub(lerp(state.previous,p,t),g.position);
    if(Math.abs(dot(offset,g.right))>track.width+1.2 || Math.abs(offset.y)>3)continue;
    crossings.push({i,t,forward:b>a});
  }
  crossings.sort((a,b)=>a.t-b.t);
  for(const cross of crossings) {
    const timestamp=state.received+(now-state.received)*cross.t;
    // An attempt can approach the line through the last gate. It has not begun
    // its checkpoint sequence until the first forward start-line crossing.
    if(!state.start || state.gridStart) {
      if(cross.i!==0)continue;
      if(!cross.forward)throw Error("Checkpoint fehlt oder falsche Fahrtrichtung");
      if(!state.start){state.start=timestamp;state.startDistance=state.travel-moved*(1-cross.t);state.sectorAt=timestamp;}
      state.gridStart=false;state.next=1;continue;
    }
    if(!cross.forward || cross.i!==state.next)throw Error("Checkpoint fehlt oder falsche Fahrtrichtung");
    // Each sector has a hard distance/speed lower bound independent of client timing.
    if(!track.sprint && (cross.i===Math.floor(track.gates.length/3)||cross.i===Math.floor(2*track.gates.length/3)||cross.i===0)) {
      const station=track.gates[cross.i].station??track.length*cross.i/track.gates.length;
      const sectorDistance=wrap(station-(state.sectorStation??0),track.length);
      if(timestamp-state.sectorAt < sectorDistance/maxSpeed*1000-150)throw Error("Sektorzeit unplausibel");
      (state.sectorMilliseconds??=[]).push(Math.round(timestamp-state.sectorAt));state.sectorStation=station;
      state.sectorAt=timestamp;state.sector++;
    }
    if((!track.sprint && cross.i===0)||(track.sprint&&cross.i===track.gates.length-1)) {
      state.completedLaps=(state.completedLaps??0)+1;
      if(state.completedLaps < (track.laps??1)) {state.next=1;continue;}
      const rawMilliseconds=Math.round(timestamp-state.start),penaltyMilliseconds=Math.round(state.penalty*1000);
      if(rawMilliseconds<track.length*(track.laps??1)/maxSpeed*1000-150)throw Error("Rundenzeit unplausibel");
      state.finished=true;state.result={rawMilliseconds,penaltyMilliseconds,milliseconds:rawMilliseconds+penaltyMilliseconds};
    }
    state.next=(cross.i+1)%track.gates.length;
  }
  state.previous=p;state.received=now;state.sequence=sequence;state.previousSpeed=speed;state.previousStation=near.station;
  return state;
}
function step(track,state,p,now,sequence,maxSpeed=155) {
  try{return stepCore(track,state,p,now,sequence,maxSpeed);}
  catch(error){state.invalid=true;state.invalidReason=error.message;throw error;}
}
module.exports={begin,step,nearest};

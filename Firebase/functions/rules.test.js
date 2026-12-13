const test=require('node:test');
const assert=require('node:assert/strict');
const {begin,step,nearest}=require('./rules');
const manifest=require('./tracks.json');
test('Stationary packet floods keep a bounded telemetry history',()=>{
 const t=manifest.tracks[0],p=poseAt(t,t.length-5),s=begin(t,p,10000);
 for(let sequence=1;sequence<=1000;sequence++)step(t,s,p,10000,sequence);
 assert.equal(s.history.length,1);assert.equal(s.invalid,false);
});
function poseAt(track,d,lateral=0){
  d=((d%track.length)+track.length)%track.length;
  let i=0;while(i<track.points.length-2&&track.stations[i+1]<d)i++;
  const a=track.points[i],b=track.points[i+1],t=(d-track.stations[i])/(track.stations[i+1]-track.stations[i]);
  const dx=b.x-a.x,dz=b.z-a.z,n=Math.hypot(dx,dz);
  return {x:a.x+(b.x-a.x)*t-dz/n*lateral,y:a.y+(b.y-a.y)*t+.8,z:a.z+(b.z-a.z)*t+dx/n*lateral,yaw:Math.atan2(dx,dz)*180/Math.PI};
}
for(const course of ['ring.lap','suzuka.lap','ridge.lap'])test('Full directed geometry: '+course,()=>{
  const track=manifest.tracks.find(t=>t.course===course);let time=10000,sequence=0;
  const state=begin(track,poseAt(track,track.length-5),time);
  for(let d=-2;d<track.length+4&&!state.finished;d+=3)step(track,state,poseAt(track,d),time+=100,++sequence);
  assert.equal(state.finished,true);assert.equal(state.penalty,0);assert.equal(state.result.milliseconds,state.result.rawMilliseconds);
  assert.throws(()=>step(track,state,poseAt(track,10),time+100,sequence+1),/beendet/);
});
test('Teleport, skipped sequence, reverse line, sample delay rejected',()=>{
  const t=manifest.tracks[1],p=poseAt(t,t.length-5);
  assert.throws(()=>step(t,begin(t,p,10000),poseAt(t,500),10100,1),/Unplausible|Tuninggrenze/);
  assert.throws(()=>step(t,begin(t,p,10000),p,10100,2),/Paket/);
  assert.throws(()=>step(t,begin(t,p,10000),p,23000,1),/Netzwerk/);
  const state=begin(t,p,10000);step(t,state,poseAt(t,2),10300,1);
  assert.throws(()=>step(t,state,p,10600,2),/Fahrtrichtung/);
});
test('An ordinary excursion costs three seconds once; re-entry and reset',()=>{
  const t=manifest.tracks[1];let time=10000,seq=0;
  const s=begin(t,poseAt(t,t.length-3),time);
  step(t,s,poseAt(t,1),time+=200,++seq);
  // Move laterally at low speed, then remain on grass: no shortcut advantage.
  for(let i=1;i<=20;i++)step(t,s,poseAt(t,4,i*.5),time+=100,++seq);
  for(let i=0;i<12;i++)step(t,s,poseAt(t,4,10),time+=100,++seq);
  assert.equal(s.penalty,3);
  for(let i=0;i<30;i++)step(t,s,poseAt(t,4,10),time+=100,++seq);
  assert.equal(s.penalty,3);
  for(let i=1;i<=20;i++)step(t,s,poseAt(t,4,10-i*.5),time+=100,++seq);
  assert.equal(s.penalty,3);assert.equal(begin(t,poseAt(t,t.length-3),time).penalty,0);
});
test('Upper and lower Suzuka crossings remain distinct',()=>{
  const t=manifest.tracks[1];
  for(const d of [2320,4650])assert.ok(Math.abs(nearest(t,poseAt(t,d)).station-d)<3);
});
test('Standing departure keeps its clock at the first line; all gates still required',()=>{
  const t=manifest.tracks.find(x=>x.course==='suzuka.lap');let time=10000,seq=0;
  const s=begin(t,poseAt(t,t.length-5),time);s.start=s.sectorAt=time;s.gridStart=true;
  step(t,s,poseAt(t,2),time+=300,++seq);
  assert.equal(s.start,10000);assert.equal(s.next,1);assert.equal(s.finished,false);
  assert.throws(()=>step(t,s,poseAt(t,t.length-2),time+100,++seq),/Fahrtrichtung|Tuninggrenze|Unplausible/);
});
test('Rolling acceleration rejects impossible standing performance',()=>{
  const t=manifest.tracks.find(x=>x.course==='suzuka.lap');let time=10000,seq=0;
  const s=begin(t,poseAt(t,t.length-5),time);s.start=s.sectorAt=time;s.gridStart=s.standing=true;
  assert.throws(()=>{for(let d=5;d<95;d+=10)step(t,s,poseAt(t,d),time+=100,++seq,108);},/Beschleunigung/);
});
test('Legitimate acceleration survives uneven physics-frame delivery',()=>{
  const t=manifest.tracks.find(x=>x.course==='suzuka.lap');let time=10000,seq=0;
  const s=begin(t,poseAt(t,t.length-5),time);s.start=s.sectorAt=time;s.gridStart=s.standing=true;
  for(let i=1;i<=80;i++) {
    const physicalTime=Math.floor(i*.1/.25)*.25;
    const travelled=physicalTime<2?6*physicalTime*physicalTime:24+24*(physicalTime-2);
    step(t,s,poseAt(t,-5+travelled),time+=100,++seq,108);
  }
  assert.equal(s.invalid,false);assert.equal(s.sequence,80);
});
test('A missed mandatory gate is rejected even at plausible movement speed',()=>{
  const t=manifest.tracks.find(x=>x.course==='suzuka.lap');let time=10000,seq=0;
  const s=begin(t,poseAt(t,t.length-5),time);
  assert.throws(()=>{
    for(let d=-3;d<100;d+=2){
      const lateral=d<15?0:d<30?(d-15)*.8:d<45?12:d<60?12-(d-45)*.8:0;
      step(t,s,poseAt(t,d,lateral),time+=100,++seq,108);
    }
  },/Checkpoint/);
});
module.exports={poseAt};

test('Ordered delivery jitter is tolerated without granting a fresh speed budget per packet',()=>{
 const t=manifest.tracks.find(x=>x.course==='suzuka.lap');let now=10000,seq=0;
 const s=begin(t,poseAt(t,-5),now);
 for(let i=1;i<=80;i++)step(t,s,poseAt(t,-5+i*3),now+=(i%2?195:5),++seq,108);
 assert.equal(s.invalid,false);
 assert.throws(()=>{for(let i=81;i<100;i++)step(t,s,poseAt(t,-5+i*3),now,++seq,108);},/Tuninggrenze/);
 assert.equal(s.invalid,true);
});

test('Loading stalls spend wall time and allow only bounded slow movement',()=>{
  const t=manifest.tracks.find(x=>x.course==='suzuka.lap'),p=poseAt(t,-5);
  const s=begin(t,p,10000);s.start=s.sectorAt=10000;s.gridStart=true;
  step(t,s,poseAt(t,2),15000,1);
  assert.equal(s.start,10000);assert.equal(s.received,15000);assert.equal(s.next,1);
  assert.throws(()=>step(t,s,poseAt(t,60),20000,2),/Netzwerk/);
});

test('A flying attempt may pass the last gate before its initial start line',()=>{
  const t=manifest.tracks.find(x=>x.course==='suzuka.lap');let time=10000,seq=0;
  const s=begin(t,poseAt(t,-50),time);
  for(let d=-47;d<=4;d+=3)step(t,s,poseAt(t,d),time+=100,++seq);
  assert.equal(s.next,1);assert.ok(s.start>10000);assert.equal(s.finished,false);
  assert.throws(()=>step(t,s,poseAt(t,-2),time+300,++seq),/Fahrtrichtung/);
});

for(const laps of [1,3,5,10])test('Ridge race finishes only after all '+laps+' ordered laps',()=>{
  const t=manifest.tracks.find(x=>x.course==='ridge.race.'+laps);let time=10000,seq=0;
  const s=begin(t,poseAt(t,-5),time);
  for(let d=-2;d<t.length*laps+5&&!s.finished;d+=3)step(t,s,poseAt(t,d),time+=100,++seq,108);
  assert.equal(s.finished,true);assert.equal(s.completedLaps,laps);
  assert.ok(s.result.rawMilliseconds>t.length*laps/31*1000);
});

test('The short sprint requires every gate and finishes at its end line',()=>{
  const t=manifest.tracks.find(x=>x.course==='trial'),g=t.gates[0];let time=10000,seq=0;
  const p=d=>({x:g.position.x+g.forward.x*d,y:g.position.y+.8,z:g.position.z+g.forward.z*d,yaw:Math.atan2(g.forward.x,g.forward.z)*180/Math.PI});
  const s=begin(t,p(-3),time);
  for(let d=-1;d<=t.length+3&&!s.finished;d+=2)step(t,s,p(d),time+=100,++seq);
  assert.equal(s.finished,true);assert.equal(s.result.penaltyMilliseconds,0);
});

test('A complete penalized lap stores raw plus the one continuous excursion',()=>{
  const t=manifest.tracks.find(x=>x.course==='suzuka.lap');let time=10000,seq=0;
  const s=begin(t,poseAt(t,-5),time);
  for(let d=-2;d<t.length+5&&!s.finished;d+=3){
    const lateral=d<90?0:d<100?(d-90)/10*8.6:d<115?8.6:d<125?(125-d)/10*8.6:0;
    step(t,s,poseAt(t,d,lateral),time+=100,++seq,108);
  }
  assert.equal(s.finished,true);assert.equal(s.penalty,3);
  assert.equal(s.result.penaltyMilliseconds,3000);
  assert.equal(s.result.milliseconds,s.result.rawMilliseconds+3000);
});

test('A long high-progress excursion cannot be bought with a three-second penalty',()=>{
  const t=manifest.tracks.find(x=>x.course==='suzuka.lap');let now=10000,seq=0;
  const s=begin(t,poseAt(t,-5),now);
  assert.throws(()=>{for(let d=-2;d<400;d+=3){
    const lateral=d<90?0:d<150?(d-90)/60*8.6:d<300?8.6:0;
    step(t,s,poseAt(t,d,lateral),now+=100,++seq,108);
  }},/Abkürzen/);
  assert.equal(s.invalid,true);
  assert.throws(()=>step(t,s,poseAt(t,10),now+100,++seq),/beendet/);
});

test('A rejected movement permanently invalidates the attempt, including later legal packets',()=>{
  const t=manifest.tracks[0],p=poseAt(t,-5),s=begin(t,p,10000);
  assert.throws(()=>step(t,s,poseAt(t,400),10100,1));
  assert.equal(s.invalid,true);assert.throws(()=>step(t,s,p,10200,1),/beendet/);
});

test('Legal curb driving and a sub-grace tyre excursion do not accumulate a penalty',()=>{
  const t=manifest.tracks.find(x=>x.course==='suzuka.lap');let time=10000,seq=0;
  const s=begin(t,poseAt(t,-5),time);
  step(t,s,poseAt(t,1),time+=200,++seq);
  for(let i=1;i<=20;i++)step(t,s,poseAt(t,3,i*.35),time+=100,++seq);
  for(let i=0;i<8;i++)step(t,s,poseAt(t,3,7),time+=100,++seq);
  assert.equal(s.penalty,0);
  step(t,s,poseAt(t,3,8.6),time+=100,++seq);
  step(t,s,poseAt(t,3,7),time+=100,++seq);
  assert.equal(s.penalty,0);
});

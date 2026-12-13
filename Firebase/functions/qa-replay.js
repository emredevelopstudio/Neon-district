// Offline-only replay of engine-recorded telemetry. Never publishes results.
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto');
const {begin,step}=require('./rules');
const track=require('./tracks.json').tracks.find(t=>t.course==='suzuka.lap');
const file=process.argv[2];if(!file)throw Error('Pass an existing F82 Telemetry.csv');
const text=fs.readFileSync(file,'utf8').trim().split(/\r?\n/),headers=text.shift().split(',');
const rows=text.map(line=>{const values=line.split(',').map(Number);return Object.fromEntries(headers.map((h,i)=>[h,values[i]]));});
function pose(row,previous){const dx=row.x-previous.x,dz=row.z-previous.z;return {x:row.x,y:row.y,z:row.z,yaw:Math.hypot(dx,dz)>.005?Math.atan2(dx,dz)*180/Math.PI-row.beta_deg:0};}
const base=100000,first=rows[0];let sequence=0;
const state=begin(track,pose(first,first),base);state.start=state.sectorAt=base;state.gridStart=state.standing=true;state.startDistance=0;
for(let i=10;i<rows.length&&!state.finished;i+=10){
 const jitter=[20,70,35,55,15][sequence%5];
 step(track,state,pose(rows[i],rows[Math.max(0,i-2)]),base+Math.round((rows[i].seconds-first.seconds)*1000)+jitter,++sequence,108.34);
}
if(!state.finished)throw Error('Recorded route did not complete a validated lap');
const report={passed:true,method:'Offline server-validator replay of engine-recorded F82 positions with bounded arrival jitter; no result uploaded',file:path.resolve(file),sha256:crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex'),samples:sequence,result:state.result};
console.log(JSON.stringify(report,null,2));

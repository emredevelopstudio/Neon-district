const test=require('node:test'),assert=require('node:assert/strict');
const {selectBoard}=require('./boards');
const proof={verification:'neon-authority-v1',authorityKey:'simulation',trackHash:'a'.repeat(64),tickRate:100};

test('Training disables even shaped legacy rows; revoked simulation keys stay excluded',()=>{
 const row={...proof,userId:'driver',classKey:'open',verified:true,rawMilliseconds:100000,penaltyMilliseconds:0,milliseconds:100000};
 const snapshot={open:{driver:row}};
 assert.equal(selectBoard(snapshot,'',proof.trackHash,[]).rows.length,0);
 assert.equal(selectBoard(snapshot,'',proof.trackHash,['another-simulation']).rows.length,0);
 assert.equal(selectBoard(snapshot,'',proof.trackHash,['simulation']).rows.length,1);
 assert.equal(selectBoard(snapshot,'','b'.repeat(64),['simulation']).rows.length,0);
});
test('Every class remains selectable beyond the combined top 100',()=>{
 const a={};for(let i=0;i<150;i++)a['a'+i]={userId:'a'+i,classKey:'model-A-Sport',verified:true,rawMilliseconds:10000+i,penaltyMilliseconds:1000,milliseconds:11000+i};
 const b={b:{userId:'b',classKey:'model-B-Sport',verified:true,rawMilliseconds:20000,penaltyMilliseconds:2000,milliseconds:22000}};
 for(const group of [a,b])for(const row of Object.values(group))Object.assign(row,proof);
 const snapshot={a,b},overview=selectBoard(snapshot);
 assert.equal(overview.rows.length,100);assert.ok(overview.rows.every(row=>row.classKey==='model-A-Sport'));
 assert.deepEqual(overview.classes,['model-A-Sport','model-B-Sport']);
 const selected=selectBoard(snapshot,'model-B-Sport');
 assert.equal(selected.rows.length,1);assert.equal(selected.rows[0].milliseconds,22000);
 assert.deepEqual(selected.classes,overview.classes);assert.equal(Object.keys(a).length,150);
});
test('Boards reject unverified or inconsistent rows and use a stable tie order',()=>{
 const result=selectBoard({group:{
  invalid:{userId:'bad',classKey:'bad',verified:true,rawMilliseconds:100,penaltyMilliseconds:2,milliseconds:100},
  local:{userId:'local',classKey:'local',verified:false,rawMilliseconds:100,penaltyMilliseconds:0,milliseconds:100},
  z:{...proof,userId:'z',classKey:'open',verified:true,rawMilliseconds:100,penaltyMilliseconds:0,milliseconds:100},
  a:{...proof,userId:'a',classKey:'open',verified:true,rawMilliseconds:100,penaltyMilliseconds:0,milliseconds:100}
 }});
 assert.deepEqual(result.classes,['open']);assert.deepEqual(result.rows.map(row=>row.userId),['a','z']);
});

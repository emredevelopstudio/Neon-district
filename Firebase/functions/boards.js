"use strict";
const {competitiveRow}=require("./authority");
function selectBoard(snapshot,classKey,trackHash,authorityKeys=null) {
  const all=Object.values(snapshot??{}).flatMap(group=>Object.values(group)).filter(row=>competitiveRow(row)&&(!trackHash||row.trackHash===trackHash)&&
    (authorityKeys===null||authorityKeys.includes(row.authorityKey)));
  const classes=[...new Set(all.map(row=>row.classKey))].sort();
  const rows=all.filter(row=>!classKey||row.classKey===classKey);
  rows.sort((a,b)=>a.milliseconds-b.milliseconds||a.userId.localeCompare(b.userId));
  return {rows:rows.slice(0,100),classes};
}
module.exports={selectBoard};

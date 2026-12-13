// Used as the start command of an official Node image on Render Free.
// Source is a private, versioned bundle in Render's encrypted environment.
const fs=require("node:fs"),zlib=require("node:zlib"),crypto=require("node:crypto"),cp=require("node:child_process");
let encoded="";
for(let i=0;i<Number(process.env.NEON_BUNDLE_COUNT);i++)encoded+=process.env["NEON_BUNDLE_"+i]??"";
const compressed=Buffer.from(encoded,"base64");
if(crypto.createHash("sha256").update(compressed).digest("hex")!==process.env.NEON_BUNDLE_SHA256)throw Error("Backend bundle checksum mismatch");
const files=JSON.parse(zlib.gunzipSync(compressed));
const root="/tmp/neon-ranked";fs.mkdirSync(root,{recursive:true});process.chdir(root);
for(const [name,value]of Object.entries(files)) {
  if(!/^[A-Za-z0-9_.-]+$/.test(name))throw Error("Invalid bundle path");
  fs.writeFileSync(root+"/"+name,value);
}
cp.execFileSync("npm",["ci","--omit=dev","--no-audit","--no-fund"],{stdio:"inherit"});
require(root+"/server.js");

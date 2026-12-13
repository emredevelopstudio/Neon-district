"use strict";
// The same reviewed validator can run on an operator-controlled Node server,
// including Render Free. Firebase Cloud Functions and Blaze are optional.
const express=require("express");
const {ranked}=require("./index");
const authority=require("./authority");
const app=express();
app.disable("x-powered-by");app.set("trust proxy",1);
app.use(express.json({limit:"8kb"}));
app.get("/health",(_,res)=>res.json({ok:true,service:"Neon District ranked v2",verification:authority.VERSION,tickRate:authority.TICK_RATE,
  competitive:"requires-authoritative-simulation",sourceSha256:process.env.NEON_BUNDLE_SHA256??"local"}));
app.post("/",ranked);
app.listen(Number(process.env.PORT??8080),"0.0.0.0");

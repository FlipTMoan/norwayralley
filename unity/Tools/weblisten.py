#!/usr/bin/env python3
"""weblisten.py URL OUTDIR SECONDS PORT: headless Chrome; starts the game (Enter), when it drives stops the engine (Shift), records the web audio's own output to OUT/game.wav, console to OUT/log.txt, stills."""
import asyncio,base64,json,os,subprocess,sys,tempfile,time,urllib.request,shutil,re
import numpy as np,scipy.io.wavfile as W,websockets
url,out,secs,port=sys.argv[1],sys.argv[2],float(sys.argv[3]),int(sys.argv[4]); os.makedirs(out,exist_ok=True); prof=tempfile.mkdtemp(prefix="chr",dir=out)
HOOK="""(()=>{const o=AudioNode.prototype.connect,taps=new Map();window.__pcm=[];window.__rec=false;
AudioNode.prototype.connect=function(d,...a){const c=this.context;if(d instanceof AudioDestinationNode&&taps.get(c)!==this){let t=taps.get(c);if(!t){t=c.createScriptProcessor(4096,2,2);taps.set(c,t);const id=taps.size;
t.onaudioprocess=e=>{if(!window.__rec||id!==taps.size)return;window.__rate=c.sampleRate;const l=e.inputBuffer.getChannelData(0),r=e.inputBuffer.getChannelData(1),b=new Int16Array(8192);for(let i=0;i<4096;i++){b[2*i]=Math.max(-1,Math.min(1,l[i]))*32767;b[2*i+1]=Math.max(-1,Math.min(1,r[i]))*32767}window.__pcm.push(b)};o.call(t,c.destination)}o.call(this,t)}return o.call(this,d,...a)};const st=AudioBufferSourceNode.prototype.start;AudioBufferSourceNode.prototype.start=function(...a){const b=this.buffer;console.log(`SRC rate ${b&&b.sampleRate} length ${b&&b.length} ${b&&b.duration.toFixed(2)} s playbackRate ${this.playbackRate.value} loop ${this.loop} args ${a}`);if(b&&b.length>4000)for(const w of [200,4000,9000])setTimeout(()=>console.log(`SRC later ${b.length} rate ${b.sampleRate} loop ${this.loop} after ${w} ms playbackRate ${this.playbackRate.value.toFixed(3)}`),w);return st.apply(this,a)}})()"""
ch=subprocess.Popen(["google-chrome","--headless=new","--use-angle=vulkan","--enable-features=Vulkan","--ignore-gpu-blocklist",f"--remote-debugging-port={port}",f"--user-data-dir={prof}","--window-size=1280,720","--no-first-run","--mute-audio","--autoplay-policy=no-user-gesture-required","about:blank"],stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
async def main():
    for _ in range(80):
        try: tabs=json.load(urllib.request.urlopen(f"http://127.0.0.1:{port}/json")); break
        except Exception: await asyncio.sleep(.5)
    ws=await websockets.connect([t for t in tabs if t["type"]=="page"][0]["webSocketDebuggerUrl"],max_size=2**29); n=0; wait={}; log=open(out+"/log.txt","w"); seen=[]; t0=time.time()
    async def send(m,**p):
        nonlocal n; n+=1; f=asyncio.get_event_loop().create_future(); wait[n]=f; await ws.send(json.dumps({"id":n,"method":m,"params":p})); return await f
    async def ev(x): r=await send("Runtime.evaluate",expression=x,returnByValue=True); return r.get("result",{}).get("value")
    async def shot(k): r=await send("Page.captureScreenshot",format="png"); open(f"{out}/{k}.png","wb").write(base64.b64decode(r["data"]))
    async def key(k,code,vk):
        for t in ("keyDown","keyUp"): await send("Input.dispatchKeyEvent",type=t,key=k,code=code,windowsVirtualKeyCode=vk); await asyncio.sleep(.25)
    async def pump():
        async for m in ws:
            d=json.loads(m)
            if "id" in d: wait.pop(d["id"]).set_result(d.get("result",d))
            elif d["method"]=="Runtime.consoleAPICalled": t=" ".join(str(x.get("value",x.get("description",""))) for x in d["params"]["args"]); seen.append(t); log.write(f"{time.time()-t0:7.1f} {t.strip()}\n"); log.flush()
            elif d["method"]=="Runtime.exceptionThrown": log.write("EXCEPTION "+json.dumps(d["params"])[:600]+"\n")
    asyncio.ensure_future(pump())
    async def until(rx,lim):
        a=time.time()
        while time.time()-a<lim:
            if any(re.search(rx,t) for t in seen): return True
            await asyncio.sleep(1)
        log.write(f"NOT SEEN {rx}\n"); return False
    await send("Runtime.enable"); await send("Page.enable"); await send("Emulation.setFocusEmulationEnabled",enabled=True); await send("Page.addScriptToEvaluateOnNewDocument",source=HOOK); await send("Page.navigate",url=url)
    await asyncio.sleep(40); await shot("a_start"); await key("Enter","Enter",13); await asyncio.sleep(3); await until(r"start: |engine",60); await asyncio.sleep(35); await shot("b_drive")
    await ev("window.__rec=true"); await asyncio.sleep(10); 
    for _ in range(6):
        await key("Shift","ShiftLeft",16)
        if await until("engine: stopped",5): break
    await asyncio.sleep(2); await shot("c_off"); await asyncio.sleep(secs); await shot("d_end")
    await key("Shift","ShiftLeft",16); await asyncio.sleep(8); await ev("window.__rec=false"); rate=await ev("window.__rate"); k=await ev("window.__pcm.length") or 0; buf=[]
    for i in range(0,k,40): buf.append(base64.b64decode(await ev(f"(()=>{{let s='';for(const b of window.__pcm.slice({i},{i+40})){{const u=new Uint8Array(b.buffer);for(let j=0;j<u.length;j+=8192)s+=String.fromCharCode.apply(null,u.subarray(j,j+8192))}}return btoa(s)}})()")))
    x=np.frombuffer(b"".join(buf),"<i2").reshape(-1,2); W.write(out+"/game.wav",int(rate or 48000),x); print("rate",rate,"seconds",len(x)/(rate or 1),"peak",np.abs(x).max()/32768 if len(x) else None,"exceptions",sum("EXCEPTION" in l for l in open(out+"/log.txt")))
try: asyncio.run(main())
finally: ch.terminate(); ch.wait(20); shutil.rmtree(prof,ignore_errors=True)

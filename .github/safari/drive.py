import json,urllib.request,urllib.error,time,subprocess,sys,array,math
B='http://localhost:4555'
def c(m,p,b=None):
    r=urllib.request.Request(B+p,method=m,data=json.dumps(b).encode() if b is not None else None,headers={'Content-Type':'application/json'})
    try: return json.load(urllib.request.urlopen(r,timeout=60))['value']
    except urllib.error.HTTPError as e: print(e.read().decode()[:600]); raise
def level(t=3):
    subprocess.run(['ffmpeg','-hide_banner','-loglevel','error','-y','-f','avfoundation','-i',':BlackHole 2ch','-t',str(t),'-ac','1','-ar','44100','-f','s16le','/tmp/r.raw'],timeout=40)
    d=open('/tmp/r.raw','rb').read(); a=array.array('h',d[:len(d)//2*2])
    return dict(seconds=round(len(a)/44100,2),peak=max(map(abs,a),default=0),rms=round(math.sqrt(sum(x*x for x in a)/max(1,len(a))),1))
GRID={"Engines":[{"Q":0,"R":0,"Kind":"Emitter","Ways":[{"Dir":"E","Weight":1}],"Every":4,"Offset":0,"Life":8}],"Sounds":[{"Q":0,"R":0,"Sound":"tone","Pitch":0,"Beats":2,"Wave":"Sine"},{"Q":2,"R":0,"Sound":"tone","Pitch":5,"Beats":2,"Wave":"Saw"}],"Effects":[],"Cells":[]}
HOOK="window.log=[];const A=window.AudioContext;window.AudioContext=class extends A{constructor(o){super(o);window.actx=this;log.push('new '+this.state);this.addEventListener('statechange',()=>log.push('state '+this.state))}};const P=HTMLMediaElement.prototype.play;HTMLMediaElement.prototype.play=function(){window.el=this;const r=P.call(this);r.then(()=>log.push('play ok'),e=>log.push('play '+e.name+' '+e.message));return r};for(const t of ['pointerdown','pointerup','click'])document.addEventListener(t,()=>log.push(t+' '+navigator.userActivation?.isActive),true)"
if subprocess.run(['true']).returncode==0: print('quiet',level(2))
for name,url in [a.split('=',1) for a in sys.argv[1:]]:
    s=c('POST','/session',{"capabilities":{"alwaysMatch":{"browserName":"safari"}}}); S='/session/'+s['sessionId']
    print('=====',name,s['capabilities'].get('browserVersion'),s['capabilities'].get('platformVersion'))
    js=lambda x,*a: c('POST',S+'/execute/sync',{"script":x,"args":list(a)})
    try:
        c('POST',S+'/url',{"url":url}); js("localStorage.setItem('hexabeat.grid',arguments[0])",json.dumps(GRID)); c('POST',S+'/refresh',{})
        for _ in range(60):
            time.sleep(.5)
            if js("return !!document.getElementById('board')"): break
        if '-noses' in name: js("Object.defineProperty(navigator,'audioSession',{value:undefined})")
        js(HOOK)
        c('POST',S+'/actions',{"actions":[{"type":"pointer","id":"m","parameters":{"pointerType":"mouse"},"actions":[{"type":"pointerMove","duration":0,"x":10,"y":300},{"type":"pointerDown","button":0},{"type":"pause","duration":80},{"type":"pointerUp","button":0}]}]})
        time.sleep(1.5)
        Q="return [hexabeat.now(),window.actx?.state,actx?.sampleRate,actx?.outputLatency,navigator.audioSession?.type,window.el&&[el.paused,el.currentTime,el.muted,el.volume],log]"
        print(js(Q)); print(level(5))
        for rate in ('44100','96000','48000'):
            print(subprocess.run(['/tmp/rate',rate],capture_output=True,text=True).stdout.strip()); time.sleep(2); print(level(4),js(Q)[:4])
    except Exception as e: print('ERR',repr(e))
    finally: c('DELETE',S)

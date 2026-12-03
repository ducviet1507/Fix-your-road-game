# Synthesises the soft SFX in Assets/RoadPuzzle/Audio/sfx_*.wav (numpy only). Run: python Tools/sfx_generate.py <outdir>
import sys
OUT=(sys.argv[1] if len(sys.argv)>1 else '.').rstrip('/')+'/'
import numpy as np, wave, os
SR=44100
rng=np.random.default_rng(7)
def t(d): return np.arange(int(SR*d))/SR
def env(n,a=0.004,d=0.3,sustain=0):
    x=np.arange(n)/SR
    e=np.minimum(1,x/max(a,1e-4))*np.exp(-x/d)
    return e
def lp(x,fc):
    a=np.exp(-2*np.pi*fc/SR); y=np.zeros_like(x); s=0.0
    for i,v in enumerate(x): s=(1-a)*v+a*s; y[i]=s
    return y
def lpv(x,fcs):
    y=np.zeros_like(x); s=0.0
    for i,v in enumerate(x):
        a=np.exp(-2*np.pi*fcs[i]/SR); s=(1-a)*v+a*s; y[i]=s
    return y
def hp(x,fc): return x-lp(x,fc)
def pad(x,d):
    out=np.zeros(int(SR*d)); out[:len(x)]=x[:len(out)]; return out
def mix(*parts,dur=None):
    L=max(int(SR*o)+len(p) for o,p in parts) if dur is None else int(SR*dur)
    y=np.zeros(L)
    for o,p in parts:
        s=int(SR*o); e=min(L,s+len(p)); y[s:e]+=p[:e-s]
    return y
def marimba(f,d=0.45,vol=1.0,bright=0.25):
    n=int(SR*(d+0.05)); x=np.arange(n)/SR
    s=np.sin(2*np.pi*f*x)*np.exp(-x/(d*0.45))
    s+=bright*np.sin(2*np.pi*f*3.93*x)*np.exp(-x/0.035)
    s+=0.35*np.sin(2*np.pi*f*2*x)*np.exp(-x/(d*0.18))
    s*=np.minimum(1,x/0.003)
    return s*vol
def woodtap(f=420,d=0.06,vol=1.0):
    n=int(SR*0.12); x=np.arange(n)/SR
    nz=rng.standard_normal(n); nz=lp(hp(nz,f*0.7),f*2.2)*np.exp(-x/0.012)*1.6
    tone=np.sin(2*np.pi*f*x)*np.exp(-x/d)
    return (tone+nz)*np.minimum(1,x/0.0015)*vol
def thump(f0=120,f1=55,d=0.16,vol=1.0):
    n=int(SR*(d*3)); x=np.arange(n)/SR
    f=f1+(f0-f1)*np.exp(-x/0.05); ph=2*np.pi*np.cumsum(f)/SR
    return np.sin(ph)*np.exp(-x/d)*np.minimum(1,x/0.002)*vol
def swoosh(d=0.32,lo=250,hi=1300,vol=1.0,rise=True):
    n=int(SR*d); x=np.linspace(0,1,n)
    bell=np.sin(np.pi*x)**1.6
    fc=lo+(hi-lo)*(x if rise else 1-x)
    nz=rng.standard_normal(n)
    return lpv(lpv(nz,fc),fc*1.2)*bell*vol*3
def sweep(f0,f1,d,vol=1.0,shape=0.0):
    n=int(SR*d); x=np.arange(n)/SR; k=x/d
    f=f0*(f1/f0)**k; ph=2*np.pi*np.cumsum(f)/SR
    s=np.sin(ph)+shape*np.sin(2*ph)
    e=np.minimum(1,x/0.01)*np.exp(-x/(d*0.55))
    return s*e*vol
def finish(y,peak=0.7,fc=3800,tail=0.02):
    y=lp(y,fc)
    n=int(SR*tail); 
    if n>0: y[-n:]*=np.linspace(1,0,n)
    y=y/ (np.max(np.abs(y))+1e-9)*peak
    return y
def save(name,y):
    d=(np.clip(y,-1,1)*32767).astype(np.int16)
    with wave.open(OUT+name+'.wav','wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(d.tobytes())
    # spectral centroid
    sp=np.abs(np.fft.rfft(y)); fr=np.fft.rfftfreq(len(y),1/SR)
    print(name, '%.2fs'%(len(y)/SR), 'centroid %d Hz'%(np.sum(sp*fr)/np.sum(sp)))

# COPY: a soft wooden tap, then two warm low marimba notes (a "duplicate" echo: same note, then a fifth above, softer)
for i,(a,b) in enumerate([(196,294),(220,330)]):
    y=mix((0,woodtap(380,0.05,0.5)),(0.0,marimba(a,0.5,1.0,0.15)),(0.11,marimba(b,0.55,0.7,0.12)),(0.11,thump(110,70,0.08,0.25)))
    save('sfx_copy_%02d'%i,finish(y,0.72,3000))
# SWAP: two knocks with a low swoosh between them
for i in range(2):
    y=mix((0,woodtap(330+20*i,0.05,0.8)),(0.03,swoosh(0.28,200,900,0.5)),(0.24,woodtap(290+20*i,0.06,0.9)),(0.24,thump(130,70,0.09,0.5)))
    save('sfx_swap_%02d'%i,finish(y,0.7,3200))
# RAISE: rope tug (low rising sweep) + soft thump as it settles
y=mix((0,sweep(90,190,0.32,0.8,0.25)),(0,swoosh(0.3,180,800,0.35)),(0.26,thump(140,80,0.1,0.8)),(0.26,woodtap(360,0.05,0.4)))
save('sfx_raise_00',finish(y,0.72,2800))
# LOWER: falling sweep + heavier thump
y=mix((0,sweep(200,95,0.26,0.7,0.25)),(0,swoosh(0.25,700,200,0.3,False)),(0.2,thump(110,48,0.16,1.0)),(0.2,woodtap(240,0.06,0.4)))
save('sfx_lower_00',finish(y,0.72,2600))
# ROTATE: low ratchet: three wooden clicks then a soft tok
for i in range(2):
    base=300+30*i
    y=mix((0,woodtap(base,0.03,0.6)),(0.06,woodtap(base*1.05,0.03,0.6)),(0.12,woodtap(base*1.1,0.03,0.6)),(0.2,woodtap(base*0.8,0.07,1.0)),(0.2,thump(120,70,0.07,0.4)))
    save('sfx_rotate_%02d'%i,finish(y,0.65,3000))
# UI BUTTON: soft low wood tap
for i,f in enumerate([360,400]):
    save('sfx_ui_%02d'%i,finish(mix((0,woodtap(f,0.04,1.0)),dur=0.1),0.6,2600))
# TOOL SELECT: soft pluck + tap
y=mix((0,woodtap(420,0.04,0.6)),(0.02,marimba(262,0.35,0.8,0.1)))
save('sfx_toolselect_00',finish(y,0.62,2800))
# TOOL DONE: gentle low two-note chord (warm, not a chime)
for i,(a,b) in enumerate([(262,330),(294,370)]):
    y=mix((0,marimba(a,0.6,0.8,0.08)),(0.05,marimba(b,0.6,0.6,0.08)),(0,marimba(a/2,0.5,0.5,0.0)))
    save('sfx_done_%02d'%i,finish(y,0.6,2600))
# INVALID: soft muted descending "bonk bonk"
y=mix((0,marimba(233,0.18,1.0,0.05)),(0.12,marimba(185,0.25,1.0,0.05)),(0,thump(100,60,0.06,0.3)))
save('sfx_invalid_00',finish(y,0.6,2200))
# UNDO: reverse-ish low swoosh + tap
y=mix((0,swoosh(0.18,600,200,0.5,False)),(0.12,woodtap(300,0.05,0.7)))
save('sfx_undo_00',finish(y,0.6,2600))

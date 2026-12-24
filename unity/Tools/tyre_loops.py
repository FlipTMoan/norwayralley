# tyre_loops.py: the tyre screech's two seamless loops (Runtime/Vehicle/Resources/Tyres/*.bytes, 22,050 Hz mono 16 bit) and a preview,
# from "Chrysler LHS tire squeal 04" by audible-edge (freesound.org/s/71739, CC0) as src/71739.wav (44,100 Hz mono) in the current folder.
import numpy as np,scipy.io.wavfile as W,scipy.signal as S,sys
r,x=W.read('src/71739.wav'); x=x/32768
x=S.sosfiltfilt(S.butter(4,420,'high',fs=r,output='sos'),x); x=S.resample_poly(x,1,2); r//=2
def level(y,win=.35,part=.8):   # even out the slow swell, so the loop does not pump
    e=np.sqrt(S.fftconvolve(y*y,np.hanning(int(win*r))/np.hanning(int(win*r)).sum(),'same')+1e-9); return y/(e**part*np.mean(e)**(1-part))
def loop(a,b,fade=.30):
    y=level(x[int((a-.5)*r):int((b+1)*r)])[int(.5*r):]; f=int(fade*r); n0=int((b-a)*r); best=None
    for d in range(-int(.25*r),int(.25*r),3):   # where the end sounds most like the start
        n=n0+d; p,q=y[:f],y[n:n+f]; c=np.dot(p,q)/np.sqrt(np.dot(p,p)*np.dot(q,q)); best=max(best or (-9,0),(c,n))
    c,n=best; w=np.linspace(0,1,f); g=1/np.sqrt(w*w+(1-w)**2+2*w*(1-w)*max(c,0)); z=y[:n].copy(); z[:f]=(y[:f]*w+y[n:n+f]*(1-w))*g
    z=z/np.sqrt(np.mean(z*z))*.2; print(f'{a}-{b} s: loop {n/r:.2f} s, match {c:.2f}, peak {abs(z).max():.2f}, seam {abs(z[0]-z[-1]):.3f} (usual step {np.abs(np.diff(z)).mean():.3f})'); return np.clip(z,-1,1)
A=loop(10.9,13.7); B=loop(2.9,5.1)
for n,z in (('squeal_brake',A),('squeal_limit',B)):
    (z*32767).astype('<i2').tofile(n+'.bytes'); print(n,len(z)*2//1024,'KB')
sm=lambda a,b,v:(lambda t:t*t*(3-2*t))(np.clip((v-a)/(b-a),0,1))
def play(z,pitch,vol): ph=np.cumsum(pitch)%len(z); return np.interp(ph,np.arange(len(z)+1),np.append(z,z[0]))*vol
def smooth(v,up=.04,dn=.09):
    o=np.zeros_like(v); l=0
    for i,t in enumerate(v): l+=(t-l)*(1-np.exp(-1/(r*(up if t>l else dn)))); o[i]=l
    return o
def brake(kmh,hold):
    t=np.arange(int((hold+.7)*r))/r; v=np.clip(kmh/3.6-np.minimum(t,hold)*8.6,0,None); on=(t<hold)*sm(3,10,v); return play(A,.92+.12*np.clip(v/40,0,1),smooth(on))
def bend():
    t=np.arange(int(4*r))/r; lim=.7+1.6*np.exp(-((t-2)/.75)**2); a=.45*sm(.8,1.05,lim); b=.8*sm(1.1,2.1,lim); return play(B,1+.05*(lim-1),smooth(a))+play(A,.95+.04*(lim-1),smooth(b))
gap=np.zeros(int(.6*r)); out=np.concatenate([brake(120,4),gap,brake(120,1.1),gap,bend()]); W.write('tyre_real_preview.wav',r,(np.clip(out*1.9,-1,1)*32000).astype('<i2'))
print('preview',len(out)/r,'s')

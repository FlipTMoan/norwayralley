import numpy as np
from numba import njit
@njit(cache=True)
def zbuf(P,F,W,H,zb,ib,mask):
    # P: screen x,y,depth (smaller nearer); nearest non-masked triangle id per pixel
    for t in range(len(F)):
        if not mask[t]: continue
        a,b,c=P[F[t,0]],P[F[t,1]],P[F[t,2]]
        if a[2]<=0 or b[2]<=0 or c[2]<=0: continue
        x0=max(0,int(np.floor(min(a[0],b[0],c[0])))); x1=min(W-1,int(np.ceil(max(a[0],b[0],c[0]))))
        y0=max(0,int(np.floor(min(a[1],b[1],c[1])))); y1=min(H-1,int(np.ceil(max(a[1],b[1],c[1]))))
        d=(b[1]-c[1])*(a[0]-c[0])+(c[0]-b[0])*(a[1]-c[1])
        if abs(d)<1e-12: continue
        for y in range(y0,y1+1):
            for x in range(x0,x1+1):
                u=((b[1]-c[1])*(x-c[0])+(c[0]-b[0])*(y-c[1]))/d
                v=((c[1]-a[1])*(x-c[0])+(a[0]-c[0])*(y-c[1]))/d
                w=1-u-v
                if u<-1e-9 or v<-1e-9 or w<-1e-9: continue
                z=u*a[2]+v*b[2]+w*c[2]
                if z<zb[y,x]: zb[y,x]=z; ib[y,x]=t
def view(V,eye,target,fov,W,H,ortho=None,up=(0,1,0)):
    eye=np.array(eye,float); f=np.array(target,float)-eye; f/=np.linalg.norm(f); r=np.cross(np.array(up,float),f); r/=np.linalg.norm(r); u=np.cross(f,r)
    d=V-eye; x=d@r; y=d@u; z=d@f    # left-handed car space: x right, y up, z forward
    if ortho: s=W/ortho; return np.stack([W/2+x*s,H/2-y*s,z],1),f
    s=W/2/np.tan(np.radians(fov/2)); zz=np.maximum(z,1e-6); P=np.stack([W/2+x/zz*s,H/2-y/zz*s,z],1); P[z<0.02,2]=-1; return P,f
def render(V,F,col,alpha,eye,target,fov=30,W=960,H=540,ortho=None,up=(0,1,0),N=None,ss=2):
    W*=ss;H*=ss
    P,f=view(V,eye,target,fov,W,H,ortho,up)
    if N is None:
        fn=np.cross(V[F[:,1]]-V[F[:,0]],V[F[:,2]]-V[F[:,0]]); fn/=np.linalg.norm(fn,axis=1)[:,None]+1e-12
    else: fn=N
    zb=np.full((H,W),1e9); ib=np.full((H,W),-1,np.int64); zbuf(P,F,W,H,zb,ib,alpha>=0.99)
    L=np.array([.4,.8,.45]); L/=np.linalg.norm(L)
    sh=0.35+0.65*np.abs(fn@L)
    img=np.full((H,W,3),(0.55,0.62,0.7)); m=ib>=0; img[m]=np.clip(col[ib[m]]*sh[ib[m],None]+0.03,0,1)
    z2=zb.copy(); i2=np.full((H,W),-1,np.int64); zbuf(P,F,W,H,z2,i2,alpha<0.99)
    m=i2>=0; a=alpha[i2[m]][:,None]; img[m]=img[m]*(1-a)+a*np.clip(col[i2[m]]*sh[i2[m],None]+.05,0,1)
    img=img.reshape(H//ss,ss,W//ss,ss,3).mean((1,3))
    return (np.clip(img,0,1)**(1/2.2)*255).astype('u1')

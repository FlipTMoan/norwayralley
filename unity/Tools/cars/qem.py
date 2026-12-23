import numpy as np, heapq
from numba import njit
def weld(v,eps=1e-4):
    k=np.round(v/eps).astype(np.int64); u,ix,inv=np.unique(k,axis=0,return_index=True,return_inverse=True); return v[ix],inv.ravel()
@njit(cache=True)
def _addplane(Q,i,n,d,w):
    a,b,c=n[0],n[1],n[2]
    q=Q[i]; q[0]+=w*a*a;q[1]+=w*a*b;q[2]+=w*a*c;q[3]+=w*a*d;q[4]+=w*b*b;q[5]+=w*b*c;q[6]+=w*b*d;q[7]+=w*c*c;q[8]+=w*c*d;q[9]+=w*d*d
@njit(cache=True)
def _ev(q,p):
    x,y,z=p[0],p[1],p[2]; return q[0]*x*x+2*q[1]*x*y+2*q[2]*x*z+2*q[3]*x+q[4]*y*y+2*q[5]*y*z+2*q[6]*y+q[7]*z*z+2*q[8]*z+q[9]
@njit(cache=True)
def _nrm(a,b,c):
    u=b-a; v=c-a; return np.array([u[1]*v[2]-u[2]*v[1],u[2]*v[0]-u[0]*v[2],u[0]*v[1]-u[1]*v[0]])
@njit(cache=True)
def simplify(V,F0,E,Ecnt,Esharp,Ef,T,bw,lock):
    F=F0.copy(); nv=len(V); nf=len(F); Q=np.zeros((nv,10)); alive=np.ones(nf,np.bool_)
    fn=np.zeros((nf,3))
    for t in range(nf):
        n=_nrm(V[F[t,0]],V[F[t,1]],V[F[t,2]]); l=np.sqrt((n*n).sum())
        if l<1e-14: alive[t]=False; continue
        n/=l; fn[t]=n; d=-(n*V[F[t,0]]).sum()
        for k in range(3): _addplane(Q,F[t,k],n,d,l/2)
    for e in range(len(E)):
        if Ecnt[e]==1 or Esharp[e]:
            a=V[E[e,0]]; b=V[E[e,1]]; ev=b-a; L2=(ev*ev).sum()
            if L2<1e-14: continue
            n0=fn[Ef[e]]; m=np.array([ev[1]*n0[2]-ev[2]*n0[1],ev[2]*n0[0]-ev[0]*n0[2],ev[0]*n0[1]-ev[1]*n0[0]]); l=np.sqrt((m*m).sum())
            if l<1e-12: continue
            m/=l; d=-(m*a).sum(); w=(bw if Ecnt[e]==1 else bw*0.3)*L2
            _addplane(Q,E[e,0],m,d,w); _addplane(Q,E[e,1],m,d,w)
    head=np.full(nv,-1); tail=np.full(nv,-1); nxt=np.full(3*nf,-1)
    for t in range(nf):
        if not alive[t]: continue
        for k in range(3):
            c=3*t+k; v=F[t,k]; nxt[c]=head[v]; head[v]=c
            if tail[v]<0: tail[v]=c
    ver=np.zeros(nv,np.int64); dead=np.zeros(nv,np.bool_)
    h=[(0.0,0,0,0,0)]; h.pop()
    for e in range(len(E)):
        a,b=E[e,0],E[e,1]; q=Q[a]+Q[b]; ca=_ev(q,V[a]); cb=_ev(q,V[b])
        if ca<cb: heapq.heappush(h,(max(ca,0.0),b,a,0,0))
        else: heapq.heappush(h,(max(cb,0.0),a,b,0,0))
    # a locked vertex (texture seam) never moves; an unlocked one may still collapse onto it
    while h:
        c,u,v,x,y=heapq.heappop(h)
        if c>T: break
        if dead[u] or dead[v] or ver[u]!=x or ver[v]!=y: continue
        ok=False
        for swap in range(2):
            if swap==1:
                u,v=v,u
                if lock[u]: break
                if max(_ev(Q[u]+Q[v],V[v]),0.0)>T: break
            if lock[u]: continue
            ok=True; k=head[u]
            while k>=0:
                t=k//3
                if alive[t] and F[t,0]!=v and F[t,1]!=v and F[t,2]!=v:
                    p0=V[F[t,0]];p1=V[F[t,1]];p2=V[F[t,2]]; n0=_nrm(p0,p1,p2)
                    n1=_nrm(V[v] if F[t,0]==u else p0,V[v] if F[t,1]==u else p1,V[v] if F[t,2]==u else p2)
                    l0=np.sqrt((n0*n0).sum()); l1=np.sqrt((n1*n1).sum())
                    if l1<1e-10 or (n0*n1).sum()<0.35*l0*l1 or (fn[t]*n1).sum()<0.5*l1: ok=False; break
                k=nxt[k]
            if ok: break
        if not ok: continue
        k=head[u]
        while k>=0:
            t=k//3
            if alive[t]:
                if F[t,0]==v or F[t,1]==v or F[t,2]==v: alive[t]=False
                else: F[t,k%3]=v
            k=nxt[k]
        if head[u]>=0:
            if head[v]<0: head[v]=head[u]; tail[v]=tail[u]
            else: nxt[tail[v]]=head[u]; tail[v]=tail[u]
        dead[u]=True; Q[v]+=Q[u]; ver[v]+=1
        k=head[v]; last=-1
        while k>=0:
            t=k//3
            if alive[t]:
                for j in range(3):
                    w=F[t,j]
                    if w!=v and w!=last:
                        last=w; q=Q[w]+Q[v]; cw=max(_ev(q,V[v]),0.0); cv=max(_ev(q,V[w]),0.0)
                        if cw<=cv: heapq.heappush(h,(cw,w,v,ver[w],ver[v]))
                        else: heapq.heappush(h,(cv,v,w,ver[v],ver[w]))
            k=nxt[k]
    # duplicate faces
    return F[alive],alive
def edges(V,F):
    e=np.sort(np.concatenate([F[:,[0,1]],F[:,[1,2]],F[:,[2,0]]]),1); fi=np.tile(np.arange(len(F)),3)
    E,ix,inv,cnt=np.unique(e,axis=0,return_index=True,return_inverse=True,return_counts=True); inv=inv.ravel()
    n=np.cross(V[F[:,1]]-V[F[:,0]],V[F[:,2]]-V[F[:,0]]); n/=np.linalg.norm(n,axis=1)[:,None]+1e-15
    s=np.zeros((len(E),3)); np.add.at(s,inv,n[fi]); sharp=np.linalg.norm(s,axis=1)<cnt*np.cos(np.radians(20))
    return E,cnt,sharp,fi[ix]
def run(V,F,T,bw=1.0,lock=None):
    F=F[(F[:,0]!=F[:,1])&(F[:,1]!=F[:,2])&(F[:,2]!=F[:,0])]
    if len(F)==0: return F
    G,_=simplify(V,F,*edges(V,F),T,bw,np.zeros(len(V),bool) if lock is None else lock)
    if len(G)==0: return G
    _,ix=np.unique(np.sort(G,1),axis=0,return_index=True)   # back-to-back duplicates are kept once (two-sided materials)
    return G[np.sort(ix)]
def run_locked(V,F,T,lock):
    """also says which original triangle each kept one is (its texture island)"""
    i=np.nonzero((F[:,0]!=F[:,1])&(F[:,1]!=F[:,2])&(F[:,2]!=F[:,0]))[0]; F=F[i]
    if len(F)==0: return F,i
    G,al=simplify(V,F,*edges(V,F),T,1.0,lock); i=i[al]
    if len(G)==0: return G,i
    _,ix=np.unique(np.sort(G,1),axis=0,return_index=True); ix=np.sort(ix); return G[ix],i[ix]

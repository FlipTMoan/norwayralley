"""Shared by the prepare_*.py scripts: parts in car space (x right, y up, z to the nose, left-handed), what is seen, edge collapse
that keeps texture seams, an inner lining and a plain cabin for models that have none, and the OBJ writer (Unity mirrors x back)."""
import sys,os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
import numpy as np, ras, qem
from collections import defaultdict
def tri_normals(v,f):
    n=np.cross(v[f[:,1]]-v[f[:,0]],v[f[:,2]]-v[f[:,0]]); a=np.linalg.norm(n,axis=1); return n/(a[:,None]+1e-15),a/2
def part(v,f,m,grp='car',n=None,uv=None):
    v=np.asarray(v,float); f=np.asarray(f,int)
    if n is None: v=v[f].reshape(-1,3); uv=None if uv is None else uv[f].reshape(-1,2); f=np.arange(len(v)).reshape(-1,3); n=np.repeat(tri_normals(v,f)[0],3,0)
    return dict(v=v,n=np.asarray(n,float),uv=np.zeros((len(v),2)) if uv is None else np.asarray(uv,float),f=f,m=m,grp=grp)
def components(v,f):
    """connected parts by welded position: component id per triangle"""
    from scipy.sparse import coo_matrix; from scipy.sparse.csgraph import connected_components
    _,w=qem.weld(v); g=w[f]; a=np.concatenate([g[:,0],g[:,1]]); b=np.concatenate([g[:,1],g[:,2]]); n=w.max()+1
    return connected_components(coo_matrix((np.ones(len(a)),(a,b)),shape=(n,n)),directed=False)[1][g[:,0]]
def visible(P,eyes,centre,length,see_through=('glass','lens'),wheels_off=True):
    """drops what no camera sees (all round outside, arches with the wheels off, from the seat) and turns triangles to face their viewers"""
    V=np.concatenate([p['v'] for p in P]); off=np.cumsum([0]+[len(p['v']) for p in P]); F=np.concatenate([p['f']+o for p,o in zip(P,off)]); pid=np.repeat(np.arange(len(P)),[len(p['f']) for p in P])
    op=np.array([p['m'] not in see_through for p in P])[pid]; whl=np.array([p['grp']!='car' for p in P])[pid]; fn=np.cross(V[F[:,1]]-V[F[:,0]],V[F[:,2]]-V[F[:,0]]); front=np.zeros(len(F)); back=np.zeros(len(F))
    def see(eye,tgt,fov,res,ortho,mask):
        d=np.array(tgt,float)-eye; H=res if ortho is None else int(res*.5); Q,_=ras.view(V,eye,tgt,fov,res,H,ortho,(0,1,0) if abs(d[1])<.98*np.linalg.norm(d) else (0,0,1))
        zb=np.full((H,res),1e9); ib=np.full((H,res),-1,np.int64); ras.zbuf(Q,F,res,H,zb,ib,mask&op); z2=zb.copy(); i2=np.full_like(ib,-1); ras.zbuf(Q,F,res,H,z2,i2,mask&~op)
        for a in(ib,i2):
            t,c=np.unique(a[a>=0],return_counts=True); s=(fn[t]*(V[F[t,0]]-np.array(eye) if ortho is None else d)).sum(1)>0; np.add.at(back,t[s],c[s]); np.add.at(front,t[~s],c[~s])
    ev=np.ones(len(F),bool); c0=np.array(centre,float)
    for el in(-14,-3,8,22,38,58,85):
        for az in range(0,360,15 if el<60 else 90):
            a,e=np.radians(az+el),np.radians(el); d=np.array([np.sin(a)*np.cos(e),np.sin(e),np.cos(a)*np.cos(e)]); see(c0+d*9,c0,0,2200,length*1.12,ev)
            if wheels_off and -10<el<25: see(c0+d*9,c0,0,2200,length*1.12,~whl)
    for e in eyes:
        for d in((0,0,1),(1,0,.01),(-1,0,.01),(0,-1,.05),(0,1,.05),(.7,-.2,.7),(-.7,-.2,.7),(0,-.6,.8)): see(np.array(e,float),np.array(e)+np.array(d,float),95,1400,None,ev)
    seen=front+back>0; out=[]
    for i,p in enumerate(P):
        m=pid==i; k=seen[m]|(p['m'] in see_through)      # glass stays whole: a second layer behind the first is never `nearest`
        if not k.any(): continue
        w,inv=qem.weld(p['v']); f=inv[p['f']]; near=np.zeros(len(w),bool); near[f[k].ravel()]=True; k=k|(near[f].any(1)&(tri_normals(p['v'],p['f'])[1]<1.5e-4)); nf=p['f'].copy(); fl=back[m]>front[m]*1.5
        if p['m']=='glass': fl=(fn[m]*(V[F[m]].mean(1)-(centre+np.array((0,.2,0))))).sum(1)<0      # panes face out: tinted from outside, clear from the seat
        nf[fl]=nf[fl][:,::-1]
        nf=nf[k]; fn_,_=tri_normals(p['v'],nf); wrong=(fn_[:,None]*p['n'][nf]).sum(2).mean(1)<0; q=dict(p,f=nf)
        if wrong.any(): o=len(p['v']); q=dict(p,v=np.concatenate([p['v']]*2),n=np.concatenate([p['n'],-p['n']]),uv=np.concatenate([p['uv']]*2),f=np.where(wrong[:,None],nf+o,nf))   # normals follow the turned triangles
        out.append(q)
    print('seen %d of %d triangles'%(sum(len(p['f']) for p in out),len(F))); return out
def merge(P):
    g=defaultdict(list)
    for p in P: g[(p['grp'],p['m'])].append(p)
    out=[]
    for (grp,m),L in g.items():
        o=np.cumsum([0]+[len(p['v']) for p in L]); out.append(dict(grp=grp,m=m,v=np.concatenate([p['v'] for p in L]),n=np.concatenate([p['n'] for p in L]),uv=np.concatenate([p['uv'] for p in L]),f=np.concatenate([p['f']+a for p,a in zip(L,o)])))
    return out
def reduce(P,target,weight):
    """one error limit over all parts (weight: how much more error a material may take) until the car has `target` triangles; seams stay"""
    W=[]
    for p in P:
        w,inv=qem.weld(p['v']); q=np.round(p['uv']*2048).astype(np.int64); f=inv[p['f']]
        a=np.unique(np.column_stack([inv,q])[p['f'].ravel()],axis=0); u,c=np.unique(a[:,0],return_counts=True); lock=np.zeros(len(w),bool)
        if p['uv'].any(): lock[u[c>1]]=True
        W.append((w,inv,f,lock))
    def cut(T): return [qem.run_locked(w,f,T*weight(p),lock) for p,(w,inv,f,lock) in zip(P,W)]
    n0=sum(len(p['f']) for p in P); lo,hi=1e-13,1e-3
    if n0<=target: R=cut(1e-13); print('no collapse needed:',n0)
    else:
        for _ in range(24):
            T=(lo*hi)**.5; R=cut(T); n=sum(len(r[0]) for r in R)
            if n>target: lo=T
            else: hi=T
            if abs(n-target)<120: break
        print('error limit %.1e: %d -> %d triangles'%(T,n0,n))
    out=[]
    for p,(w,inv,f0,lock),(f,src) in zip(P,W,R):
        if not len(f): continue
        # corners: of the original's normals and texture points there, those that fit the face
        fn,_=tri_normals(w,f); by=defaultdict(list)
        for c in np.unique(p['f'].ravel()): by[inv[c]].append(c)
        isl=components(np.column_stack([p['uv'],np.zeros(len(p['v']))]),p['f']) if p['uv'].any() else None; ci=np.zeros(len(p['v']),int)
        if isl is not None: ci[p['f'].ravel()]=np.repeat(isl,3)
        N=np.zeros((len(f),3,3)); U=np.zeros((len(f),3,2))
        for t in range(len(f)):
            C=[by[x] for x in f[t]]; pick=C
            if isl is not None:
                best=isl[src[t]]; own=[[c for c in L if ci[c]==best] for L in C]; pick=[a or b for a,b in zip(own,C)]
            for k in range(3):
                d=p['n'][pick[k]]@fn[t]; j=np.argmax(d); c=pick[k][j]; U[t,k]=p['uv'][c]; dd=p['n'][C[k]]@fn[t]; q=np.argmax(np.abs(dd)); N[t,k]=p['n'][C[k][q]]*np.sign(dd[q]) if abs(dd[q])>.6 else fn[t]
        out.append(dict(p,v=w[f].reshape(-1,3),n=N.reshape(-1,3),uv=U.reshape(-1,2),f=np.arange(3*len(f)).reshape(-1,3)))
    return out
def panel(a,b,k=1,m='cabin'):
    """a smooth panel between two rows of points, cut k times across, facing the middle of the cabin"""
    a=np.asarray(a,float); b=np.asarray(b,float); n=len(a); v=np.concatenate([a+(b-a)*t for t in np.linspace(0,1,k+1)]); f=np.array([t for r in range(k) for i in range(n-1) for t in((r*n+i,r*n+i+1,r*n+n+i+1),(r*n+i,r*n+n+i+1,r*n+n+i))])
    fn,ar=tri_normals(v,f); f=f[ar>1e-8]; fn,ar=tri_normals(v,f); away=((np.array((0,.75,-.1))-v[f].mean(1))*fn).sum(1)<0; f[away]=f[away][:,::-1]; fn[away]*=-1; vn=np.zeros_like(v)
    for q in range(3): np.add.at(vn,f[:,q],fn*ar[:,None])
    return part(v,f,m,n=vn/(np.linalg.norm(vn,axis=1)[:,None]+1e-12))
def along(line,k):
    """k points spread evenly along a polyline"""
    line=np.asarray(line,float); d=np.r_[0,np.cumsum(np.linalg.norm(np.diff(line,axis=0),axis=1))]; t=np.linspace(0,d[-1],k); return np.stack([np.interp(t,d,line[:,q]) for q in range(line.shape[1])],1)
def lining(P,door,quarter,screen,rear,roof_x,floor,ends,gap=.02,k=9):
    """
    The shell's inside in panels with straight edges, laid `gap` inside the bodywork. door / quarter: the window openings as (front edge, rear
    edge), each a (z, y) line from the top down; screen: the windscreen's side as (x, y) from the top down, its first y is the header's; rear: the
    rear screen's side as (x, z) from the top down; roof_x: half the flat of the roof; ends: (front, rear) of the door panel, z.
    """
    up=lambda x,z,g=gap:(x,.8+hit(P,(x,.8,z),(0,1,0))-g,z); ahead=lambda x,y,g=0.:np.array((x,y,hit(P,(x,y,0),(0,0,1))))+g*np.array((0,-.5,-.85)); L=[]
    side=lambda s,line,g=gap:np.array([(s*(.25+hit(P,(s*.25,y,z),(s,0,0))-g),y,z) for z,y in line])
    xs=np.linspace(-screen[0][0],screen[0][0],k); head=[ahead(x,screen[0][1],gap) for x in xs]; zr=rear[0][1]; back=[up(x*rear[0][0]/screen[0][0],zr) for x in xs]
    rows=[head]+[[up(x/screen[0][0]*(roof_x if t<1 else rear[0][0]),head[0][2]+(zr-head[0][2])*t) for x in xs] for t in(.12,.35,.6,.85,1)]
    for r in rows[1:]:
        for q in(0,-1): r[q]=(r[q][0],r[q][1]-.028,r[q][2])                                # under the rain gutter
    L+=[panel(a,b) for a,b in zip(rows,rows[1:])]+[panel(head,[ahead(x,screen[0][1]) for x in xs]),panel(back,[up(x*rear[0][0]/screen[0][0],zr,0) for x in xs])]
    xs=np.linspace(-screen[-1][0],screen[-1][0],k); base=[ahead(x,screen[-1][1],gap) for x in xs]; L+=[panel(base,[(x,y-.14,z) for x,y,z in base]),panel(base,[ahead(x,screen[-1][1]) for x in xs])]         # from the foot of the windscreen down behind the dashboard
    zs=np.linspace(ends[0],ends[1],14); carpet=[[(x,max(floor+.012,.7-hit(P,(x,.7,z),(0,-1,0))+.015),z) for z in zs] for x in np.linspace(-.66,.66,9)]; L+=[panel(a,b) for a,b in zip(carpet,carpet[1:])]
    for s in(-1,1):
        edges=[along(e,k) for e in(*door,*quarter)]; df,dr,qf,qr=[side(s,e) for e in edges]; pillar=np.array([ahead(s*x,y,gap) for x,y in along(screen,k)]); tail=np.array([up(s*x,z) for x,z in along(rear,k)])
        L+=[panel(df,pillar,2),panel(pillar,[ahead(s*x,y) for x,y in along(screen,k)]),panel(dr,qf,2),panel(qr,tail,2),panel(tail,[up(s*x,z,0) for x,z in along(rear,k)])]
        top=np.array([rows[r][-1 if s>0 else 0] for r in range(len(rows))]); top=np.concatenate([np.stack([top[:-1],(top[:-1]+top[1:])/2],1).reshape(-1,3),top[-1:]]); L.append(panel(side(s,along([edges[0][0],edges[3][0]],len(top))),top,2))          # over the windows
        for f,r in((0,1),(2,3)):
            loop=np.concatenate([edges[f],along([edges[f][-1],edges[r][-1]],k)[1:-1],edges[r][::-1],along([edges[r][0],edges[f][0]],k)[1:]]); L.append(panel(side(s,loop),side(s,loop,-.004)))     # the opening's edge, out to the glass
        belt=edges[0][-1][1]; zs=np.linspace(ends[0],ends[1],14); rows_=[side(s,[(z,y) for z in zs]) for y in np.linspace(belt,floor,8)]; 
        for a,b in zip(rows_,rows_[1:]):                                             # below the door's middle the wall goes straight down: the sill outside steps out
            if b[0,1]<.6: b[:,0]=s*np.minimum(abs(b[:,0]),abs(a[:,0]))
        L+=[panel(a,b) for a,b in zip(rows_,rows_[1:])]+[panel(rows_[-1],[(s*.4,floor,z) for z in zs])]
        front=np.array([q[1] for q in rows_]); L.append(panel(front,front*(.6,1,1)))                                                                 # the corner to the bulkhead
        foot=pillar[-1]; L.append(panel(side(s,[(z,belt) for z in np.linspace(edges[0][-1][0],ends[0],k)]),along([foot,foot-(0,.14,0)],k),2))       # and between the pillar's foot and the door
        zs=np.linspace(ends[1],edges[3][-1][0]-.02,6); L.append(panel(side(s,[(z,belt) for z in zs]),side(s,[(z,belt-.2) for z in zs]),3))
    return L
def box(c,s,m,rx=0.,taper=1.):
    """a box (centre, size), turned about x by rx degrees, its top narrowed by taper"""
    q=np.array([[x,y,z] for x in(-1,1) for y in(-1,1) for z in(-1,1)],float)*np.array(s)/2; q[q[:,1]>0]*=[taper,1,taper]; a=np.radians(rx); q=np.stack([q[:,0],q[:,1]*np.cos(a)-q[:,2]*np.sin(a),q[:,1]*np.sin(a)+q[:,2]*np.cos(a)],1)+c
    f=np.array([[0,1,3],[0,3,2],[4,6,7],[4,7,5],[0,4,5],[0,5,1],[2,3,7],[2,7,6],[0,2,6],[0,6,4],[1,5,7],[1,7,3]]); n,_=tri_normals(q,f); out=((q[f].mean(1)-np.array(c))*n).sum(1)<0; f[out]=f[out][:,::-1]; return part(q,f,m)
def extrude(profile,x0,x1,m):
    """a (z,y) outline run across the car"""
    k=len(profile); v=np.array([[x,y,z] for x in(x0,x1) for z,y in profile]); f=[]
    for i in range(k): j=(i+1)%k; f+=[[i,j,k+j],[i,k+j,k+i]]
    for i in range(1,k-1): f+=[[0,i,i+1],[k,k+i+1,k+i]]
    f=np.array(f); n,_=tri_normals(v,f); 
    side=(n*(v[f].mean(1)-v.mean(0))).sum(1)<0; f[side]=f[side][:,::-1]; return part(v,f,m)
def wheel(c,r,tilt,m,tube=.016,seg=24,ring=6):
    a=np.linspace(0,2*np.pi,seg,endpoint=False); b=np.linspace(0,2*np.pi,ring,endpoint=False); t=np.radians(tilt)
    def place(q): return np.stack([q[:,0],q[:,1]*np.cos(t)-q[:,2]*np.sin(t),q[:,1]*np.sin(t)+q[:,2]*np.cos(t)],1)+c
    v=np.array([[(r+tube*np.cos(y))*np.cos(x),(r+tube*np.cos(y))*np.sin(x),tube*np.sin(y)] for x in a for y in b]); n=np.array([[np.cos(y)*np.cos(x),np.cos(y)*np.sin(x),np.sin(y)] for x in a for y in b])
    f=[]
    for i in range(seg):
        for k in range(ring): p,q,s,u=i*ring+k,((i+1)%seg)*ring+k,((i+1)%seg)*ring+(k+1)%ring,i*ring+(k+1)%ring; f+=[[p,q,s],[p,s,u]]
    f=np.array(f); fn,_=tri_normals(v,f); w=(fn*n[f[:,0]]).sum(1)<0; f[w]=f[w][:,::-1]; o=np.array(c); L=[part(place(v),f,m,n=place(n)-o)]
    for g in(0,180,270): 
        x,y=np.cos(np.radians(g)),np.sin(np.radians(g)); s=np.array([-y,x,0])*.017; e=np.array([x,y,0])*r; h=np.array([0,0,.02]); L.append(part(place(np.array([-s-h,s-h,e+s,e-s])),np.array([[0,1,2],[0,2,3]]),m)); L.append(part(place(np.array([-s-h,s-h,e+s,e-s])),np.array([[0,2,1],[0,3,2]]),m))
    return L
def cabin(eye,half,floor,dash_z,dash_y,back_z,seat_m='cabin2',deep=.5,shell=None):
    """floor, tunnel, dashboard with a dial panel, steering wheel, two seats: enough for the view from the seat and through the glass"""
    # the bulkhead reaches up to just under the bonnet, so nothing shows between the dashboard and the windscreen
    xs=np.linspace(-half-.1,half+.1,15); ys=[dash_y-.03 if shell is None else min(1.3*dash_y,3-hit(shell,(a,3,dash_z+deep),(0,-1,0)))-.015 for a in xs]; top=min(ys[4:11])-.02
    x=abs(eye[0]); L=[box((0,floor,(dash_z+back_z)/2),(2*half,.02,dash_z-back_z+.5),'cabin'),box((0,floor+.1,(dash_z+back_z)/2),(.24,.2,dash_z-back_z+.3),'cabin'),box((0,(floor+dash_y)/2,back_z),(2*half,dash_y-floor-.05,.03),'cabin'),part([(a,y,dash_z+deep) for a,b in zip(xs,ys) for y in(floor,b)],[t for i in range(14) for t in((2*i,2*i+1,2*i+3),(2*i,2*i+3,2*i+2),(2*i,2*i+3,2*i+1),(2*i,2*i+2,2*i+3))],'cabin')]
    L.append(extrude([(dash_z+deep,top),(dash_z+.06,dash_y),(dash_z,dash_y-.03),(dash_z+.03,dash_y-.2),(dash_z+.12,dash_y-.3),(dash_z+deep,dash_y-.3)],-half,half,'cabin'))
    ex=eye[0]; L.append(extrude([(dash_z+.2,dash_y+.045),(dash_z-.05,dash_y+.05),(dash_z-.03,dash_y-.02),(dash_z+.2,dash_y-.02)],ex-.19,ex+.19,'cabin'))
    q=np.array([[ex-.17,dash_y-.12,dash_z-.004],[ex+.17,dash_y-.12,dash_z-.004],[ex+.17,dash_y+.035,dash_z-.012],[ex-.17,dash_y+.035,dash_z-.012]]); f=np.array([[0,2,1],[0,3,2]]); n,_=tri_normals(q,f)
    if n[0,2]>0: f=f[:,::-1]
    L.append(part(q,f,'print',uv=np.array([[0,0],[1,0],[1,.5],[0,.5]])))
    L+=wheel((ex,dash_y-.075,dash_z-.17),.18,22,'cabin'); L.append(box((ex,dash_y-.09,dash_z-.05),(.06,.06,.22),'cabin',rx=22))
    for s in(-1,1): L+=[box((s*x,floor+.17,eye[2]+.1),(.46,.16,.5),seat_m,rx=-8,taper=.94),box((s*x,floor+.48,eye[2]-.24),(.46,.62,.12),seat_m,rx=-14,taper=.85),box((s*x,floor+.86,eye[2]-.34),(.24,.16,.08),seat_m,rx=-12,taper=.9)]
    return L
NAMES=dict(paint='Paint',tail='BrakeLights',glass='Glass',lens='Glass',cabin='Cabin',cabin2='Cabin',print='Print')
def write(P,path,head,names=NAMES):
    parts=defaultdict(list)
    for p in merge(P): parts[p['grp'] if p['grp']!='car' else names.get(p['m'],'Trim')].append(p)
    base=os.path.basename(path); L=['# '+head,'mtllib %s.mtl'%base]; a=b=c=0; mats=[]; tris=0
    for name in sorted(parts):
        L+=['o '+name,'g '+name]
        for p in sorted(parts[name],key=lambda p:p['m']):
            if p['m'] not in mats: mats.append(p['m'])
            i=p['f'].ravel(); tris+=len(p['f'])
            v,vi=np.unique(np.round(p['v'][i],4),axis=0,return_inverse=True); n,ni=np.unique(np.round(p['n'][i]*50).astype(int),axis=0,return_inverse=True); t,ti=np.unique(np.round(p['uv'][i],4),axis=0,return_inverse=True)
            L+=['v %.4f %.4f %.4f'%(-q[0],q[1],q[2]) for q in v]+['vt %.4f %.4f'%tuple(q) for q in t]+['vn %.2f %.2f %.2f'%(-q[0]/50,q[1]/50,q[2]/50) for q in n]+['usemtl '+p['m']]
            k=np.stack([vi.ravel()+a+1,ti.ravel()+b+1,ni.ravel()+c+1],1).reshape(-1,3,3); L+=['f '+' '.join('%d/%d/%d'%tuple(x) for x in y[::-1]) for y in k]; a+=len(v); b+=len(t); c+=len(n)
    open(path+'.obj','w').write('\n'.join(L)+'\n'); open(path+'.mtl','w').write(''.join('newmtl %s\nKd .5 .5 .5\n'%m for m in mats)); print('wrote',path,tris,'triangles',a,'vertices',mats); return tris
def hit(P,o,d):
    """distance from o along d to the nearest triangle (inf: none)"""
    best=np.inf; o=np.array(o,float); d=np.array(d,float)
    for p in P:
        a,b,c=(p['v'][p['f'][:,k]] for k in range(3)); e1,e2=b-a,c-a; h=np.cross(d,e2); det=(e1*h).sum(1); ok=np.abs(det)>1e-12; i=1/np.where(ok,det,1); s=o-a; u=(s*h).sum(1)*i; q=np.cross(s,e1); w=(q*d).sum(1)*i; t=(e2*q).sum(1)*i
        k=ok&(u>=0)&(w>=0)&(u+w<=1)&(t>1e-6); best=min(best,t[k].min() if k.any() else np.inf)
    return best
def plate(P,y,nose,tilt=0.,w=.52,h=.11,x=0.):
    """our own number plate on the bodywork at height y, at the nose or the tail; it stands off just enough to clear what is behind it"""
    s=1 if nose else -1; z=max(5-hit(P,(x+a*w/2*.95,y+b*h/2*.9,5*s),(0,0,-s)) for a in np.linspace(-1,1,27) for b in(-1,0,1))+.006; t=np.radians(tilt)
    q=np.array([[x-w/2,y-h/2,s*z],[x+w/2,y-h/2,s*z],[x+w/2,y+h/2,s*(z-h*np.tan(t))],[x-w/2,y+h/2,s*(z-h*np.tan(t))]]); f=np.array([[0,1,2],[0,2,3]]); n,_=tri_normals(q,f)
    if n[0,2]*s<0: f=f[:,::-1]
    # seen from outside: at the nose the viewer's left is the car's +x
    u=[1,0,0,1] if nose else [0,1,1,0]; return part(q,f,'print',uv=np.array([[a,b] for a,b in zip(u,(.752,.752,.998,.998))]))
def print_png(path,number,redline):
    from PIL import Image,ImageDraw,ImageFont; import matplotlib,math; font=os.path.join(matplotlib.get_data_path(),'fonts/ttf/DejaVuSans-Bold.ttf'); F=lambda s:ImageFont.truetype(font,s)
    im=Image.new('RGB',(512,512),(8,8,10)); d=ImageDraw.Draw(im); d.rounded_rectangle((3,3,508,124),10,fill=(236,236,232),outline=(20,20,20),width=4); d.rectangle((8,8,56,119),fill=(20,50,140)); d.text((32,98),'N',font=F(26),fill='white',anchor='mm'); d.text((284,64),number,font=F(82),fill=(12,12,12),anchor='mm')
    def dial(cx,cy,r,n,red,to,size):
        d.ellipse((cx-r,cy-r,cx+r,cy+r),outline=(190,190,195),width=4)
        for i in range(n+1):
            a=math.radians(220-i*260/n); p=lambda q:(cx+q*math.cos(a),cy-q*math.sin(a)); d.line((*p(r-4),*p(r-16)),fill=(230,60,30) if i>=red else (230,230,230),width=4); d.text(p(r-28),str(i*to),font=F(size),fill='white',anchor='mm')
        a=math.radians(212); d.line((cx,cy,cx+.75*r*math.cos(a),cy-.75*r*math.sin(a)),fill=(255,150,20),width=6); d.ellipse((cx-9,cy-9,cx+9,cy+9),fill=(180,180,185))
    dial(140,392,112,9,redline,1,20); dial(384,392,112,6,99,40,17); im.save(path,optimize=True)
def dials(P,x,y,z0,w=.3,h=.15):
    """our dials on the dashboard's face ahead of the steering wheel (hub z0)"""
    z=z0+min(hit(P,(x+a*w/2,y+b*h/2,z0+.05),(0,0,1)) for a in(-1,0,1) for b in(-1,0,1))+.05-.006
    q=np.array([[x-w/2,y-h/2,z],[x+w/2,y-h/2,z],[x+w/2,y+h/2,z],[x-w/2,y+h/2,z]]); return part(q,[[0,2,1],[0,3,2]] if tri_normals(q,np.array([[0,2,1]]))[0][0,2]<0 else [[0,1,2],[0,2,3]],'print',uv=np.array([[0,0],[1,0],[1,.5],[0,.5]]))

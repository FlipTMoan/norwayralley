#!/usr/bin/env python3
"""Lamborghini Aventador SVJ LowPoly (Nieve5677, CC BY 4.0) -> the garage's source file.
usage: python3 -I simplify_aventador.py MODEL.glb OUTDIR [target triangles]
Drops badges and lettering, removes what no camera sees (outside, driver's seat, wheel arches with the wheels off), collapses
edges by quadric error over all parts with one error limit (interior and grilles coarser), keeps the original's normals, and
writes aventador_svj.obj/.mtl in car space with few parts by material, plus print.png (invented number plate, dials)."""
import sys,os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
import numpy as np, glb, ras, qem
from collections import defaultdict
S=4.94/1244.22; FRONT=1.55; EYE=np.array([-.49,.95,.33]); R=.35
DROP=('logo_','silver_12','green_','red_04','chrome_01','decals','red_12','chrome_06','silver_02','gum_08','glass_01','glass_02','orange_01','orange_02','orange_03','orange_04')
MAT=dict(body='paint',glass='glass',d_glass='glass',r_glass='tail',material='tail',o_glass='amber',silver='metal',chrome='metal',chrome_tex='metal',chrome_bump='metal',
 bronze_texo='metal',brakes3='metal',tex_brakeclip='red',red_bump='tail',orange_bump='amber',orange='amber',carbon='carbon',black='gloss',black_m='trim',material_8='trim',gum_tex='trim',tex_engine='trim',
 tire_mat4='tyre',interior='cabin',tex_dash1='cabin',tex_dash2='cabin2',tex_door='cabin2',tex_stwheel='cabin',tex_dash3='print',plate='print')
LENS=('d_glass_02','glass_03','glass_04','glass_05','glass_07')        # lamp covers, not windows
def part(p):
    n=p['name']; m=MAT[p['mat']]
    if n.startswith(('gum_02','gum_06','gum_07','gum_01','gum_03')): m='cabin'
    if n.startswith(LENS): m='lens'
    if n.startswith('red_') and p['grp']!='car': m='red'
    return m
def main(src,out,target):
    P=[p for p in glb.load(src) if not p['name'].startswith(DROP)]
    for p in P: p['v']=p['v']*S*[-1,1,1]; p['n']=p['n']*[-1,1,1]; p['f']=p['f'][:,::-1]      # left-handed car space: x right, z to the nose
    lo=min(p['v'][:,1].min() for p in P)
    zf=317.79*S
    for p in P: p['v'][:,2]+=FRONT-zf; p['v'][:,1]-=0
    tyres=[p for p in P if p['mat']=='tire_mat4']; wc=[]
    for p in tyres: c=(p['v'].min(0)+p['v'].max(0))/2; wc.append((c,(p['v'][:,1].max()-p['v'][:,1].min())/2))
    for p in P:
        c=(p['v'].min(0)+p['v'].max(0))/2; s=p['v'].max(0)-p['v'].min(0); p['grp']='car'
        for (w,r) in wc:
            if c[0]*w[0]>0 and abs(c[0])>.75 and np.hypot(*(c-w)[1:])<.3 and s[1]<.75 and s[2]<.75:
                end=('F' if w[2]>0 else 'R')+('L' if w[0]<0 else 'R')
                p['grp']=('Caliper_' if p['mat']=='tex_brakeclip' or p['name'].startswith(('gum_04','gum_05','gum_10','gum_11')) else 'Wheel_')+end
                p['v'][:,1]=(p['v'][:,1]-w[1])*R/r+R; p['v'][:,2]=(p['v'][:,2]-w[2])*R/r+w[2]
        p['m']=part(p)
    print('kept after drop',sum(len(p['f']) for p in P))
    # --- what can be seen
    V=np.concatenate([p['v'] for p in P]); off=np.cumsum([0]+[len(p['v']) for p in P]); F=np.concatenate([p['f']+o for p,o in zip(P,off)]); pid=np.repeat(np.arange(len(P)),[len(p['f']) for p in P])
    op=np.array([p['m'] not in('glass','lens') for p in P])[pid]; whl=np.array([p['grp']!='car' for p in P])[pid]
    front=np.zeros(len(F)); back=np.zeros(len(F))
    N=np.concatenate([p['n'] for p in P]); fn=np.cross(V[F[:,1]]-V[F[:,0]],V[F[:,2]]-V[F[:,0]])
    def see(eye,tgt,fov,res,ortho,mask,lone):
        Pp,f=ras.view(V,eye,tgt,fov,res,res if ortho is None else int(res*.45),ortho,(0,1,0) if abs(np.array(tgt,float)-eye)[1]<.98*np.linalg.norm(np.array(tgt,float)-eye) else (0,0,1)); H=res if ortho is None else int(res*.45)
        zb=np.full((H,res),1e9); ib=np.full((H,res),-1,np.int64); ras.zbuf(Pp,F,res,H,zb,ib,mask&op)
        z2=zb.copy(); i2=np.full_like(ib,-1); ras.zbuf(Pp,F,res,H,z2,i2,mask&~op)     # glass is seen but hides nothing
        for a in(ib,i2):
            t,c=np.unique(a[a>=0],return_counts=True); d=V[F[t,0]]-np.array(eye) if ortho is None else np.array(tgt,float)-eye
            s=(fn[t]*d).sum(1)>0; np.add.at(back,t[s],c[s]); np.add.at(front,t[~s],c[~s])
    c0=np.array([0,.55,FRONT-zf])
    for el in(-14,-3,8,22,38,58,85):
        for az in range(0,360,15 if el<60 else 90):
            a,e=np.radians(az+el),np.radians(el); d=np.array([np.sin(a)*np.cos(e),np.sin(e),np.cos(a)*np.cos(e)])
            see(c0+d*9,c0,0,2200,5.4,np.ones(len(F),bool),0)
            if -10<el<25: see(c0+d*9,c0,0,2200,5.4,~whl,0)
    car=np.ones(len(F),bool)
    for e in(EYE,EYE+[0,.05,-.12],EYE+[.06,-.04,.05]):
        for d in((0,0,1),(1,0,.01),(-1,0,.01),(0,-1,.05),(0,1,.05),(.7,-.2,.7),(-.7,-.2,.7),(0,-.6,.8)): see(e,e+np.array(d,float),95,1400,None,car,0)
    seen=front+back>0
    print('seen',seen.sum(),'of',len(F))
    # neighbours of seen triangles that are small stay too (missed by the pixel grid)
    area=np.linalg.norm(fn,axis=1)/2
    groups=defaultdict(list)
    for i,p in enumerate(P):
        m=pid==i; k=seen[m]
        if not k.any(): continue
        v,inv=qem.weld(p['v']); f=inv[p['f']]; near=np.zeros(len(v),bool); near[f[k].ravel()]=True
        k|=near[f].any(1)&(area[m]<(3e-3 if p['m'] in('paint','gloss') else 1.5e-4))
        flip=(back[m]>front[m]*1.5)&(p['m']!='paint')      # the paint is wound right in the file (and drawn from one side); the rest is turned to who sees it
        if p['m']=='glass': flip=(fn[m]*(V[F[m]].mean(1)-(0,.72,.4))).sum(1)<0      # panes face out: tinted from outside, clear from the seat
        nf=p['f'].copy(); nf[flip]=nf[flip][:,::-1]
        groups[(p['grp'],p['m'])].append((p['v'],p['n'],nf[k],flip[k],p['name']))
    G={}
    for key,L in groups.items():
        o=0;v=[];n=[];f=[]
        for a in L: v.append(a[0]);n.append(a[1]);f.append(a[2]+o);o+=len(a[0])
        G[key]=(np.concatenate(v),np.concatenate(n),np.concatenate(f))
    WT=dict(cabin=2.5,cabin2=3.,paint=.18,glass=.5,trim=3.,gloss=1.2,carbon=1.2,metal=2,tyre=.25,lens=2,tail=1.5)
    wheelw=dict(trim=.9,tyre=.3)
    W={k:qem.weld(g[0]) for k,g in G.items()}
    def cut(T):
        return {k:qem.run(W[k][0],W[k][1][G[k][2]],T*((wheelw.get(k[1],1.) if k[0]!='car' else WT.get(k[1],1.)))) for k in G}
    lo,hi=1e-12,1e-4
    for _ in range(22):
        T=(lo*hi)**.5; r=cut(T); n=sum(map(len,r.values()))
        if n>target: lo=T
        else: hi=T
        if abs(n-target)<150: break
    print('limit %.2e triangles %d'%(T,n)); 
    for k in sorted(r): print('  %-12s %-7s %6d -> %5d'%(*k,len(G[k][2]),len(r[k])))
    for m in('cabin','cabin2','trim'):      # the coarse headliner stays under the roof and inside the pillars
        w,inv=W[('car',m)]; w=w.copy(); k=(w[:,1]>.93)&(np.abs(w[:,2]-FRONT+1.0)<1.0)&(np.abs(w[:,0])<.85) if m!='trim' else np.zeros(len(w),bool); w[k]*=[.98,1,1]; w[k,1]-=.018; W[('car',m)]=(w,inv)
    # dark panels behind the front intakes and the pedals: the source is open there and the road would show through
    for z,y0,y1,x in((FRONT+.42,.16,.52,.72),(FRONT-.3,.14,.62,.74)):
        v=np.array([[-x,y0,z],[x,y0,z],[x,y1,z],[-x,y1,z]]); k=('car','trim'); w,inv=W[k]; o=len(w); W[k]=(np.concatenate([w,v]),np.concatenate([inv,np.arange(o,o+4)])); g=G[k]; G[k]=(g[0],np.concatenate([g[1],np.tile([[0,0,1.]],(4,1))]),g[2]); r[k]=np.concatenate([r[k],[[o,o+1,o+2],[o,o+2,o+3]]])
    write(out,r,W,G)
def normals(v,f,wv,inv,on,least=.6):
    """per corner: the original normal at that point that fits the face best, else the face's own"""
    fn=np.cross(v[f[:,1]]-v[f[:,0]],v[f[:,2]]-v[f[:,0]]); fn/=np.linalg.norm(fn,axis=1)[:,None]+1e-15
    byv=defaultdict(list)
    for i,w in enumerate(inv): byv[w].append(on[i])
    out=np.zeros((len(f),3,3))
    for t in range(len(f)):
        for k in range(3):
            c=np.array(byv[f[t,k]]); d=c@fn[t]; j=np.argmax(np.abs(d)); out[t,k]=c[j]*np.sign(d[j]) if abs(d[j])>least else fn[t]
    return out
def write(out,r,W,G):
    os.makedirs(out,exist_ok=True); parts=defaultdict(dict)
    for (g,m),f in r.items():
        if not len(f): continue
        name=g if g!='car' else {'paint':'Paint','tail':'BrakeLights','glass':'Glass','lens':'Glass','cabin':'Cabin','cabin2':'Cabin','print':'Print'}.get(m,'Trim')
        parts[name][m]=(W[(g,m)][0],f,normals(W[(g,m)][0],f,None,W[(g,m)][1],G[(g,m)][1],.2 if m=='tyre' else .6))
    L=['# Lamborghini Aventador SVJ LowPoly by Nieve5677, CC BY 4.0, modified (simplified, badges removed)','mtllib aventador_svj.mtl']; nv=nt=nn=0; mats=[]
    for name in sorted(parts):
        L.append('o '+name); L.append('g '+name)
        for m,(v,f,n) in sorted(parts[name].items()):
            if m not in mats: mats.append(m)
            u,inv=np.unique(f,return_inverse=True); inv=inv.reshape(f.shape); q=np.round(n.reshape(-1,3)*50).astype(int); qn,qi=np.unique(q,axis=0,return_inverse=True); qi=qi.reshape(-1,3)
            for p in v[u]: L.append('v %.4f %.4f %.4f'%(-p[0],p[1],p[2]))
            for a in qn/50.: L.append('vn %.2f %.2f %.2f'%(-a[0],a[1],a[2]))
            L.append('usemtl '+m)
            if m=='print':
                for p in v[u]:
                    x,y=p[0],p[1]
                    if p[2]>2.5: t=(.5+x/.55,(y-(73.14*S-.0628))/.1256,0)            # seen from the front: mirrored back
                    elif p[2]<-1.5: t=(.5-x/.55,(y-(92.64*S-.062))/.124,0)
                    else: t=(.5+(x+.4725)/.386,(y-(176.73*S-.069))/.138,1)
                    uu=t[0] if t[2] or p[2]<0 else 1-t[0]
                    uu=1-uu if p[2]<-1.5 else uu
                    L.append('vt %.4f %.4f'%(uu,(.75+.25*t[1]) if not t[2] else .5*t[1]))
                for a,b in zip(inv,qi): L.append('f '+' '.join('%d/%d/%d'%(a[k]+nv+1,a[k]+nt+1,b[k]+nn+1) for k in(2,1,0)))
                nt+=len(u)
            else:
                for a,b in zip(inv,qi): L.append('f '+' '.join('%d//%d'%(a[k]+nv+1,b[k]+nn+1) for k in(2,1,0)))
            nv+=len(u); nn+=len(qn)
    open(out+'/aventador_svj.obj','w').write('\n'.join(L)+'\n')
    C=dict(paint='.98 .645 .056',tail='.45 .0 .0',amber='.8 .25 0',print='1 1 1',metal='.6 .6 .6',red='.6 .06 .01',cabin='.05 .05 .055',cabin2='.09 .085 .085')
    open(out+'/aventador_svj.mtl','w').write(''.join('newmtl %s\nKd %s\n%s\n'%(m,C.get(m,'.02 .02 .02'),'d 0.4\n' if m in('glass','lens') else '') for m in mats))
    texture(out+'/print.png'); print('vertices',nv,'normals',nn)
def texture(path):
    from PIL import Image,ImageDraw,ImageFont
    import matplotlib; font=os.path.join(matplotlib.get_data_path(),'fonts/ttf/DejaVuSans-Bold.ttf')
    im=Image.new('RGB',(512,512),(8,8,10)); d=ImageDraw.Draw(im)
    d.rounded_rectangle((3,3,508,124),10,fill=(236,236,232),outline=(20,20,20),width=4); d.rectangle((8,8,56,119),fill=(20,50,140)); d.text((32,98),'N',font=ImageFont.truetype(font,26),fill='white',anchor='mm')
    d.text((284,64),'SV 00770',font=ImageFont.truetype(font,82),fill=(12,12,12),anchor='mm')      # series start at 10000: never issued
    f=ImageFont.truetype(font,22); cx,cy,r=256,404,128
    import math
    d.ellipse((cx-r,cy-r,cx+r,cy+r),outline=(200,200,205),width=4)
    for i in range(0,10):
        a=math.radians(215-i*27.7); p=lambda q:(cx+q*math.cos(a),cy-q*math.sin(a)); d.line((*p(r-4),*p(r-20)),fill=(230,60,30) if i>8 else (230,230,230),width=5); d.text(p(r-36),str(i),font=f,fill='white',anchor='mm')
    a=math.radians(190); d.line((cx,cy,cx+92*math.cos(a),cy-92*math.sin(a)),fill=(255,150,20),width=6); d.ellipse((cx-12,cy-12,cx+12,cy+12),fill=(200,200,205))
    for x,t,l in((66,'88','°C'),(446,'98','OIL')): d.text((x,390),t,font=ImageFont.truetype(font,40),fill=(235,235,235),anchor='mm'); d.text((x,430),l,font=f,fill=(150,150,160),anchor='mm'); d.arc((x-54,340,x+54,460),150,390,fill=(255,150,20),width=6)
    im.save(path,optimize=True)
if __name__=='__main__': main(sys.argv[1],sys.argv[2],int(sys.argv[3]) if len(sys.argv)>3 else 39500)

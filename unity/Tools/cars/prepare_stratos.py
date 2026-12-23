#!/usr/bin/env python3
"""Lancia Stratos HF - Rally - Alitalia Livery (James Slater, CC BY 4.0) -> the garage's source file: python3 -I prepare_stratos.py MODEL.glb OUTDIR [TRIANGLES]
Four meshes by material: the wheels are taken off by connected parts, what no camera sees goes first, then edges are collapsed.
Airline, sponsor, maker, event and driver names are painted over; the green, white and red and the number 10 stay."""
import sys,os,json,struct,io; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
import numpy as np, glb, carmesh as C
from PIL import Image
LENGTH=3.71; SHIFT=.146; EYE=(-.33,.93,.096); W=(243,245,247); G=(0,115,48); R=(248,48,48)
WIPE=[((205,62,292,84),G),((85,110,114,146),W),((388,110,416,146),W),((98,153,131,246),W),((368,160,399,256),W),((217,125,287,146),R),((231,146,272,159),R),((218,574,290,598),R),((232,561,272,574),R),
 ((185,328,206,388),W),((303,328,323,388),W),((620,312,794,344),W),((132,636,153,697),W),((360,640,384,697),W),((152,696,197,713),W),((316,696,360,713),W),((220,698,292,715),W),
 ((430,567,528,582),G),((438,583,494,597),W),((437,598,480,620),W),((488,648,574,665),W),((468,863,568,876),G),((478,877,530,893),W),((473,896,514,916),W),((522,940,608,960),W),((110,982,204,1008),W)]
MECH=[((203,728,232,775),None),((526,658,554,702),None),((984,124,1024,146),None)]
def load(src):
    b=open(src,'rb').read(); n=struct.unpack('<I',b[12:16])[0]; j=json.loads(b[20:20+n]); o=28+n; L=glb.load(src)
    for p,m in zip(L,j['meshes']):
        a=j['accessors'][m['primitives'][0]['attributes']['TEXCOORD_0']]; v=j['bufferViews'][a['bufferView']]; off=o+v.get('byteOffset',0)+a.get('byteOffset',0); st=v.get('byteStride',8); q=np.frombuffer(b,'u1',(a['count']-1)*st+8,off)
        uv=q[(np.arange(a['count'])[:,None]*st+np.arange(8))].copy().view('<f4').astype(float); p['uv']=np.column_stack([uv[:,0],1-uv[:,1]])
    im=lambda i:Image.open(io.BytesIO(b[o+j['bufferViews'][j['images'][i]['bufferView']]['byteOffset']:][:j['bufferViews'][j['images'][i]['bufferView']]['byteLength']])).convert('RGB')
    return L,im(0),im(2)
def paint(im,boxes):
    a=np.array(im)
    for (x0,y0,x1,y1),c in boxes:
        if c is None: b=a[y0:y1,x0:x1].reshape(-1,3); e=np.concatenate([a[y0,x0:x1],a[y1-1,x0:x1],a[y0:y1,x0],a[y0:y1,x1-1]]); c=np.median(e,0)
        else:      # the colour that is there already, not the nominal one
            b=a[y0:y1,x0:x1].astype(int); near=np.abs(b-c).sum(2)<30; c=np.median(b[near],0) if near.sum()>20 else c
        a[y0:y1,x0:x1]=c
    if boxes is WIPE: b=a[714:723,222:290]; b[(b[:,:,0]>150)&(b[:,:,1]<150)]=G      # the last of the name over the front lip
    return Image.fromarray(a)
def main(src,out,target):
    L,body,mech=load(src); print('before',sum(len(p['f']) for p in L),'triangles'); A=np.concatenate([p['v'] for p in L]); s=LENGTH/np.ptp(A[:,0]); mx=(A[:,0].max()+A[:,0].min())/2
    for p in L:
        v=p['v']-[mx,A[:,1].min(),0]; n=p['n']      # the file's nose is at -x: right-handed (x,y,z) -> car (right, up, forward), left-handed
        p['v']=np.column_stack([-v[:,2],v[:,1],-v[:,0]])*s+[0,0,SHIFT]; p['n']=np.column_stack([-n[:,2],n[:,1],-n[:,0]])
        if C.tri_normals(p['v'],p['f'])[0].__mul__(p['n'][p['f'][:,0]]).sum()<0: p['f']=p['f'][:,::-1]
    ty=next(p for p in L if p['mat']=='tyre'); comp=C.components(ty['v'],ty['f']); cen=np.array([ty['v'][ty['f'][comp==i].ravel()].mean(0) for i in range(comp.max()+1)]); wc=[]
    for a in(-1,1):
        for b in(1,-1): k=(np.sign(cen[:,0])==a)&(np.sign(cen[:,2]-SHIFT)==b); q=np.concatenate([ty['v'][ty['f'][comp==i].ravel()] for i in np.nonzero(k)[0]]); wc.append((('F' if b>0 else 'R')+('L' if a<0 else 'R'),(q.min(0)+q.max(0))/2,q.max(0)-q.min(0)))
    print('wheels',[(n,np.round(c,3),np.round(z,3)) for n,c,z in wc]); P=[]
    for p in L:
        m=dict(bodywork='body',mechanical='mech',tyre='tyre',glass='glass')[p['mat']]; comp=C.components(p['v'],p['f']); grp=np.full(len(p['f']),'car',dtype=object); mid=[]
        for i in range(comp.max()+1):
            k=comp==i; q=p['v'][p['f'][k].ravel()]; c=(q.min(0)+q.max(0))/2; z=q.max(0)-q.min(0)
            for n,w,_ in wc:
                d=np.hypot(*(c-w)[1:])
                if m=='tyre' and d<.1 and c[0]*w[0]>0: grp[k]='Wheel_'+n
                if m=='mech' and c[0]*w[0]>0 and abs(c[0])>abs(w[0])-.12 and d<.16 and z.max()<.5: grp[k]=('Wheel_' if d<.02 or z.max()<.04 else 'Caliper_')+n
        for g in set(grp): P.append(dict(v=p['v'],n=p['n'],uv=p['uv'] if m in('body','mech') else np.zeros_like(p['uv']),f=p['f'][grp==g],m=m,grp=g))
    tex=np.array(mech).astype(int)
    for p in list(P):       # tail lamps: red glass at the tail
        if p['m']!='mech' or p['grp']!='car': continue
        c=p['v'][p['f']].mean(1); t=p['uv'][p['f']].mean(1); px=tex[np.clip(((1-t[:,1]%1)*1024).astype(int),0,1023),np.clip((t[:,0]%1*1024).astype(int),0,1023)]; k=(c[:,2]<-1.0)&(c[:,1]>.5)&(px[:,0]>130)&(px[:,1]<70)&(np.abs(c[:,0])>.4); print('tail lamps',k.sum()); P.append(dict(p,f=p['f'][k],m='tail')); p['f']=p['f'][~k]
    P=[p for p in P if len(p['f'])]
    P=C.visible(P,[EYE,np.add(EYE,(0,.04,-.1)),np.add(EYE,(.05,-.03,.05))],(0,.55,SHIFT),LENGTH); P=C.reduce(P,target,lambda p:.01 if p['m']=='glass' else .5 if p['m'] in('body','tyre') else .7 if p['grp'].startswith('Wheel') else 2.5)
    P+=[C.plate(P,.36,True),C.plate(P,.62,False)]
    os.makedirs(out,exist_ok=True); C.write(P,out+'/lancia_stratos','Lancia Stratos HF - Rally - Alitalia Livery by James Slater, CC BY 4.0, modified (wheels separated, simplified, names and logos removed, number plates added)',dict(C.NAMES,body='Paint')); C.print_png(out+'/print.png','SV 00010',8)
    paint(body,WIPE).quantize(255).convert('RGB').save(out+'/body.png',optimize=True); paint(mech,MECH).save(out+'/mech.png',optimize=True)
main(sys.argv[1],sys.argv[2],int(sys.argv[3]) if len(sys.argv)>3 else 38000)

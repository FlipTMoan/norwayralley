#!/usr/bin/env python3
"""Audi Quattro S1 (TonyWony, CC BY 4.0) -> the garage's source file: python3 -I prepare_quattro.py MODEL.glb OUTDIR
One mesh with one texture: the wheels are taken off by connected parts, the rings on the grille are left out, sponsor and maker
lettering is painted over in the texture (the white, yellow and red stay), the black windows become glass before a plain cabin."""
import sys,os,json,struct,io; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
import numpy as np, glb, carmesh as C
from PIL import Image,ImageDraw
LENGTH=4.24; SHIFT=.0; EYE=(-.35,1.05,-.22)
# lettering in the 1024 texture: (box, how) — "white"/"yellow" fills, or the colour just left ("l") / above ("u") of each line
WIPE=[((606,2,652,58),'white'),((606,88,655,142),'white'),((655,88,662,142),'yellow'),((688,2,714,140),'yellow'),((788,66,822,90),'white'),((706,218,752,270),'white'),((752,226,762,272),'yellow'),((708,284,752,352),'white'),((686,284,702,344),'yellow'),((774,224,828,300),'white'),
 ((514,300,538,368),'yellow'),((546,220,582,262),'white'),((544,344,592,398),'white'),((394,260,414,326),'yellow'),((426,244,466,288),'white'),((418,366,462,410),'white'),((294,436,304,480),'yellow'),((293,552,305,580),'yellow'),
 ((352,458,382,488),'white'),((352,558,382,586),'white'),((320,508,342,536),'white'),((370,490,398,552),'white'),((340,640,360,722),'yellow'),((352,724,370,768),'yellow'),((330,778,388,800),'white'),((404,776,430,802),'white'),
 ((746,494,780,528),'white'),((746,648,782,676),'white'),((816,602,884,672),'yellow'),((900,536,920,622),'white'),((632,780,660,808),'white'),((100,272,164,294),'white'),((112,528,178,552),'white')]
COL=dict(white=(250,250,250),yellow=(255,190,38))
def livery(im):
    a=np.array(im).astype(int); d=im.copy()
    for (x0,y0,x1,y1),how in WIPE:
        b=a[y0:y1,x0:x1]; base=np.array(COL[how]); far=np.abs(b-base).sum(2)>18
        if how=='white' and 340<x0<400 and 440<y0<600: far&=np.abs(b-(255,36,36)).sum(2)>45     # the bonnet's red stripe
        # only what is lettering: other areas of the picture inside the box (black windows, dirt) are cut out of the boxes above
        b[far]=np.median(b[~far],0) if (~far).sum()>20 else base
        a[y0:y1,x0:x1]=b
    return Image.fromarray(a.astype('u1'))
def load(src):
    p=glb.load(src)[0]; b=open(src,'rb').read(); n=struct.unpack('<I',b[12:16])[0]; j=json.loads(b[20:20+n]); o=28+n
    pr=next(m for m in j['meshes'])['primitives'][0]; a=j['accessors'][pr['attributes']['TEXCOORD_0']]; v=j['bufferViews'][a['bufferView']]; off=o+v.get('byteOffset',0)+a.get('byteOffset',0); st=v.get('byteStride',8)
    uv=np.stack([np.frombuffer(b,'<f4',2,off+i*st) for i in range(a['count'])]).astype(float); uv[:,1]=1-uv[:,1]
    im=[Image.open(io.BytesIO(b[o+j['bufferViews'][i['bufferView']]['byteOffset']:][:j['bufferViews'][i['bufferView']]['byteLength']])) for i in j['images']]
    return p,uv,im
def main(src,out):
    p,uv,im=load(src); v=p['v']*[-1,1,1]; f=p['f'][:,::-1]; v=v*[-1,1,-1]; s=LENGTH/np.ptp(v[:,2]); v=(v-[0,v[:,1].min(),(v[:,2].max()+v[:,2].min())/2])*s+[0,0,SHIFT]; n=p['n']*[1,1,-1]
    print('before',len(f),'triangles'); comp=C.components(v,f); tex=np.array(im[0].convert('RGB')).astype(int); groups={}
    for i in range(comp.max()+1):
        k=comp==i; q=v[f[k].ravel()]; a,b=q.min(0),q.max(0); c=(a+b)/2; z=b-a; g='car'
        if c[2]>1.8 and abs(c[0])<.13 and z[0]<.12 and z[1]<.12 and k.sum()==792: continue                       # the maker's rings
        if abs(c[0])>.6 and z[1]<.66 and z[2]<.66 and any(np.hypot(c[2]-w,c[1]-.31)<.14 for w in WZ): g='Wheel_'+('F' if c[2]>0 else 'R')+('L' if c[0]<0 else 'R')
        groups.setdefault(g,[]).append(np.nonzero(k)[0])
    P=[]
    for g,L in groups.items():
        t=np.concatenate(L); P.append(dict(v=v,n=n,uv=uv,f=f[t],cid=t,m='body',grp=g))
    # windows: black in the texture, in the upper half, facing out of the glasshouse
    car=next(q for q in P if q['grp']=='car'); c=v[car['f']].mean(1); t=uv[car['f']].mean(1); fn,ar=C.tri_normals(v,car['f']); px=tex[np.clip(((1-t[:,1])*1024).astype(int),0,1023),np.clip((t[:,0]*1024).astype(int),0,1023)]
    shell=np.bincount(comp[car['cid']]).argmax()==comp[car['cid']]
    win=(px.sum(1)<150)&(c[:,1]>.86)&(c[:,2]<.75)&(c[:,2]>-1.0)&(ar>4e-4)
    win|=shell&(np.abs(c[:,0])<.5)&(c[:,2]<-.99)&(c[:,2]>-1.62)&(c[:,1]>.88)&(fn[:,1]>.25)&(px.sum(1)<600)
    lamp=(np.abs(c[:,0])>.6)&(c[:,1]>.58)&(c[:,1]<.92)&(fn[:,2]<-.5)&(c[:,2]<-1.7)&(px.sum(1)<420)&(np.ptp(px,1)<60); print('windows',win.sum(),'tail lamps',lamp.sum())
    P+=[dict(car,f=car['f'][win],m='glass'),dict(car,f=car['f'][lamp],m='tail')]; car['f']=car['f'][~win&~lamp]
    P=C.visible(P,[],(0,.6,0),LENGTH); P=C.reduce(P,int(sys.argv[3]) if len(sys.argv)>3 else 36500,lambda p:.02 if p['m']=='glass' else 1. if p['grp']=='car' else .5)
    P+=C.lining(P,door=([(.07,1.165),(.575,.885)],[(-.425,1.165),(-.395,.885)]),quarter=([(-.60,1.155),(-.53,.885)],[(-.855,1.155),(-.975,.885)]),
        screen=[(.455,1.165),(.52,1.04),(.585,.9)],rear=[(.45,-1.0),(.49,-1.2),(.52,-1.42)],roof_x=.46,floor=.25,ends=(.77,-.75))
    P+=C.cabin(EYE,.62,.25,.42,.88,-1.0,deep=.35,shell=P); 
    P+=[C.plate(P,.4,True),C.plate(P,.52,False)]
    os.makedirs(out,exist_ok=True); C.write(P,out+'/audi_quattro_s1','Audi Quattro S1 by TonyWony, CC BY 4.0, modified (wheels separated, simplified, sponsor and maker lettering removed; glass, cabin and number plates added)',dict(C.NAMES,body='Paint'))
    C.print_png(out+'/print.png','SV 00485',8); livery(im[0].convert('RGB')).save(out+'/body.png',optimize=True)
WZ=(1.13,-1.098)
main(*sys.argv[1:3])

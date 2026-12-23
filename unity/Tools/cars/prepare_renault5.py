#!/usr/bin/env python3
"""Renault 5 Turbo Low Poly (Cosmo, CC BY 4.0) -> the garage's source file: python3 -I prepare_renault5.py MODEL.glb OUTDIR
The logo is left out; the black windows become glass with a lining, a plain cabin, number plates and dials of our own behind it."""
import sys,os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
import numpy as np, glb, carmesh as C
MAT=dict(paint='shell',bumpers='bumper',black_parts='trim',head_lights='lamp',windows='glass',blinkers='amber',fog_lights='foglamp',Tail_lights='tail',exhaust='metal',tires='tyre',rims='rim',door_handle='metal',mirros='metal')
SHIFT=.035; EYE=(-.34,1.07,-.13)
def main(src,out):
    P=[p for p in glb.load(src) if p['mat']!='logo']; print('before',sum(len(p['f']) for p in glb.load(src)),'triangles')
    A=np.concatenate([p['v'] for p in P]); s=3.66/np.ptp(A[:,2]); mid=(A[:,2].max()+A[:,2].min())/2; Q=[]
    for p in P:
        v=(p['v']-[0,A[:,1].min(),mid])*s*[-1,1,1]+[0,0,SHIFT]; g='car'
        if 'wheel' in p['name']: c=v.mean(0); g='Wheel_'+('F' if c[2]>0 else 'R')+('L' if c[0]<0 else 'R')
        Q.append(C.part(v,p['f'][:,::-1],MAT[p['mat']],g,n=p['n']*[-1,1,1]))
    Q=C.visible(Q,[],(0,.6,0),3.66)
    Q+=C.lining(Q,door=([(.12,1.2),(.23,1.145),(.41,.97),(.41,.85)],[(-.35,1.2),(-.345,.85)]),quarter=([(-.43,1.2),(-.425,.85)],[(-.88,1.2),(-.95,1.16),(-1.17,.88),(-1.17,.85)]),
        screen=[(.5,1.21),(.55,1.04),(.575,.92)],rear=[(.43,-1.13),(.45,-1.3),(.47,-1.42)],roof_x=.48,floor=.23,ends=(.75,-.6))
    Q+=C.cabin(EYE,.6,.22,.45,.84,-.62,deep=.3,shell=Q)
    Q+=[C.plate(Q,.33,True),C.plate(Q,.74,False)]
    os.makedirs(out,exist_ok=True); C.write(Q,out+'/renault_5_turbo','Renault 5 Turbo Low Poly by Cosmo (Cosmo_312), CC BY 4.0, modified (logo removed; glass, cabin and number plates added)',dict(C.NAMES,shell='Paint')); C.print_png(out+'/print.png','SV 00160',7)
main(*sys.argv[1:3])

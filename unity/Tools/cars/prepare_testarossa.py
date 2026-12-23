#!/usr/bin/env python3
"""Ferrari Testarossa 84 Low Poly (kekomag / kekis69, CC BY 4.0) -> the garage's source file: python3 -I prepare_testarossa.py MODEL.glb OUTDIR
Badge, horse and lettering are left out, number plates and dials of our own put on."""
import sys,os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
import numpy as np, glb, carmesh as C
MAT=dict(Black_main='trim',Glass='glass',material='paint',White_interior='cabin2',metal='metal',Orange_lights='amber',Blackest_black='gloss',Lights='lamp',mirror='metal',Tires='tyre',rims='rim',Red_light='tail')
LENGTH=4.485; SHIFT=.25; EYE=(-.43,.94,.13)
def main(src,out):
    L=glb.load(src); print('before',sum(len(p['f']) for p in L),'triangles'); A=np.concatenate([p['v'] for p in L if 'whip' not in p['name']]); s=LENGTH/np.ptp(A[:,2]); mid=(A[:,2].max()+A[:,2].min())/2; Q=[]
    for p in L:
        if p['mat']=='Yellow': continue
        v=(p['v']-[0,A[:,1].min(),mid])*s*[-1,1,1]+[0,0,SHIFT]; f=p['f'][:,::-1]; n=p['n']*[-1,1,1]; g='car'; nm=p['name']; m=MAT[p['mat']]
        comp=C.components(v,f); keep=np.ones(len(f),bool); size=np.array([np.ptp(v[f[comp==i].ravel()],axis=0) for i in range(comp.max()+1)]); mid_=np.array([v[f[comp==i].ravel()].mean(0) for i in range(comp.max()+1)])
        if '-v' in sys.argv and p['mat'] in('metal','Black_main','Blackest_black') and ('hood' in nm or 'bumper' in nm or 'body' in nm):
            for i in range(comp.max()+1):
                if size[i].max()<.2: print(nm,p['mat'],i,(comp==i).sum(),np.round(mid_[i],3),np.round(size[i],3))
        for i in range(comp.max()+1):
            c,z=mid_[i],size[i]
            if nm.startswith('hood') and z.max()<.12 and abs(c[0])<.08 and c[2]>1.6+SHIFT: keep[comp==i]=False                     # the badge on the nose
            if nm.startswith(('rear_hood','body')) and p['mat']=='metal': keep[comp==i]=False                                # lettering and side badges
        if 'tire' in nm or ('wheel_' in nm and nm!='wheel_28' and ('left' in nm or 'right' in nm)): c=v.mean(0); g='Wheel_'+('F' if c[2]>0 else 'R')+('L' if c[0]<0 else 'R')
        if keep.any(): Q.append(C.part(v,f[keep],m,g,n=n))
    Q=C.visible(Q,[EYE,(EYE[0],EYE[1]+.05,EYE[2]-.1)],(0,.55,SHIFT),LENGTH); print('after',sum(len(p['f']) for p in Q))
    Q+=[C.plate(Q,.36,True),C.plate(Q,.47,False),C.dials(Q,-.44,.685,.25,w=.2,h=.1)]
    os.makedirs(out,exist_ok=True); C.write(Q,out+'/testarossa','Ferrari Testarossa 84 Low Poly by kekomag, CC BY 4.0, modified (badges and lettering removed, number plates added)'); C.print_png(out+'/print.png','SV 00512',7)
main(*sys.argv[1:3])

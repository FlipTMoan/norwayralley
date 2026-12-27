"""newbreaks.py NEW OLD LIST: Break faults of NEW with none of OLD within 30 m: by place, class, and whether a Clearance place of OLD lies within 100 m"""
import sys,glob,collections,numpy as np
from scipy.spatial import cKDTree
n,o,l=sys.argv[1:4]; R={tuple(map(int,x.split())) for x in open(l)}
F=lambda t,k:[v for f in glob.glob('out/%s/[0-9].txt'%t) for v in (x.split() for x in open(f)) if v[0]==k and (int(float(v[5])//6144),int(float(v[6])//6144)) in R]
P=lambda L:np.array([[float(v[5]),float(v[6])] for v in L]); A,B,C=F(n,'Break'),F(o,'Break'),F(o,'Clearance'); d=cKDTree(P(B)).query(P(A))[0]; c=cKDTree(P(C)).query(P(A))[0]
N=[(v,x) for v,y,x in zip(A,d,c) if y>30]; print('new',len(N),collections.Counter((v[1],v[2],'near a low bridge' if x<100 else 'elsewhere') for v,x in N).most_common(12))
g=cKDTree(P(A)).query(P(B))[0]; print('gone',int((g>30).sum()))

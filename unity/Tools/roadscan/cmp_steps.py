import sys,math; import numpy as np; from scipy.spatial import cKDTree; import glob,collections
F=lambda t:[v for f in glob.glob('out/%s/[0-9].txt'%t) for v in (l.split() for l in open(f)) if v[0] in('Step','Ramp')]
a,b=F(sys.argv[1]),F(sys.argv[2]); P=lambda L:np.array([[float(v[5]),float(v[6])] for v in L]); 
for k in('Step','Ramp'):
    A=[v for v in a if v[0]==k]; B=[v for v in b if v[0]==k]; TA,TB=cKDTree(P(a)),cKDTree(P(b)); n=[v for v,d in zip(B,TA.query(P(B))[0]) if d>1.5]; g=[v for v,d in zip(A,TB.query(P(A))[0]) if d>1.5]
    print(k,len(A),'->',len(B),'new',len(n),collections.Counter(v[8] for v in n).most_common(4),'gone',len(g),'| crossing',sum('crossing' in v[8] for v in A),'->',sum('crossing' in v[8] for v in B),'| over 10 cm',sum(abs(float(v[7]))>.1 for v in A),'->',sum(abs(float(v[7]))>.1 for v in B))
    for v in sorted(n,key=lambda v:-abs(float(v[7])))[:6]: print('    ',v[1],v[3],v[4],'%.1f,%.1f'%(float(v[5]),float(v[6])),v[7],v[8])

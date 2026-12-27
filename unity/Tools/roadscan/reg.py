"""reg.py: the register's road heights (NVDB 825, 640) as points at most 8 m apart -> reg.npy (E, N, z less offsets as float32; category). Elements steeper than 25 % in any piece are left out as the register's own errors."""
import glob,gzip,json,math,os,re,multiprocessing as mp,numpy as np
RAW=os.path.expanduser('~/rally-bake/raw/nvdb')
def one(fn):
    out=[]
    try: d=json.loads(gzip.open(fn).read())
    except Exception: return np.zeros((0,4),'f4')
    for o in d.get('objekter',[]):
        w=o.get('geometri',{}).get('wkt','')
        if not w.startswith('LINESTRING Z'): continue
        P=np.array([p.split()[:3] for p in w[w.index('(')+1:-1].split(',')],float)
        ref=(o.get('lokasjon',{}).get('vegsystemreferanser') or [{}])[0]; vs=ref.get('vegsystem',{}); cat=vs.get('vegkategori','?')
        if vs.get('fase')!='V' or (ref.get('strekning') or {}).get('trafikantgruppe')=='G' or cat not in 'ERFK': continue
        d2=np.hypot(*(P[1:,:2]-P[:-1,:2]).T); ok=d2>0.5
        if len(P)<2 or (np.abs(P[1:,2]-P[:-1,2])[ok]>0.25*d2[ok]).any() or (P[:,2]<-400).any() or (P[:,2]==0).any(): continue
        for a,b,l in zip(P,P[1:],d2):
            n=max(1,int(math.ceil(l/8)))
            for k in range(n): out.append((*(a+(b-a)*k/n),'ERFK'.index(cat)))
        out.append((*P[-1],'ERFK'.index(cat)))
    if not out: return np.zeros((0,4),'f4')
    a=np.array(out); a[:,0]-=500000; a[:,1]-=7000000; return a.astype('f4')
if __name__=='__main__':
    F=sorted(glob.glob(RAW+'/825/*.gz')+glob.glob(RAW+'/640/*.gz'))
    with mp.Pool(4) as p: A=np.concatenate(list(p.imap_unordered(one,F,8)))
    A=np.unique(np.round(A,1),axis=0); np.save('reg.npy',A.astype('f4')); print(len(A))

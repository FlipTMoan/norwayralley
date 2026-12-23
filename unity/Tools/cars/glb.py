import json,struct,numpy as np
CT={5120:'i1',5121:'u1',5122:'<i2',5123:'<u2',5125:'<u4',5126:'<f4'}; NC={'SCALAR':1,'VEC2':2,'VEC3':3,'VEC4':4}
def load(path):
    b=open(path,'rb').read(); n=struct.unpack('<I',b[12:16])[0]; j=json.loads(b[20:20+n]); o=20+n; bl=struct.unpack('<I',b[o:o+4])[0]; bin=b[o+8:o+8+bl]
    def acc(i):
        a=j['accessors'][i]; v=j['bufferViews'][a['bufferView']]; dt=np.dtype(CT[a['componentType']]); c=NC[a['type']]; st=v.get('byteStride',dt.itemsize*c); off=v.get('byteOffset',0)+a.get('byteOffset',0)
        if st==dt.itemsize*c: return np.frombuffer(bin,dt,a['count']*c,off).reshape(-1,c)
        r=np.zeros((a['count'],c),dt)
        raw=np.frombuffer(bin,'u1',(a['count']-1)*st+dt.itemsize*c,off)
        ix=np.arange(a['count'])[:,None]*st+np.arange(dt.itemsize*c)[None]
        return raw[ix].copy().view(dt).reshape(-1,c)
    parts=[]
    def mat(n):
        if 'matrix' in n: return np.array(n['matrix'],float).reshape(4,4).T
        x,y,z,w=n.get('rotation',(0,0,0,1)); M=np.eye(4); M[:3,:3]=np.array([[1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w)],[2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w)],[2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)]])*np.array(n.get('scale',(1,1,1)),float); M[:3,3]=n.get('translation',(0,0,0)); return M
    def walk(i,M,nm):
        n=j['nodes'][i]; M=M@mat(n)
        nm=nm if n.get('name','').startswith('Object_') else n.get('name',nm)
        if 'mesh' in n:
            for p in j['meshes'][n['mesh']]['primitives']:
                v=acc(p['attributes']['POSITION']).astype(float); nn=acc(p['attributes']['NORMAL']).astype(float); f=acc(p['indices']).reshape(-1,3).astype(int)
                R=M[:3,:3]; v=v@R.T+M[:3,3]; nn=nn@np.linalg.inv(R); nn/=np.linalg.norm(nn,axis=1)[:,None]+1e-12
                if np.linalg.det(R)<0: f=f[:,::-1]
                parts.append(dict(name=nm,mat=j['materials'][p['material']]['name'],v=v,n=nn,f=f))
        for c in n.get('children',[]): walk(c,M,nm)
    for r in j['scenes'][0]['nodes']: walk(r,np.eye(4),'')
    return parts

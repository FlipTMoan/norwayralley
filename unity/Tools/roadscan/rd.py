import struct,glob,numpy as np
def pieces(tag):
    dt=np.dtype([('x','<f4'),('y','<f4'),('h','<f4'),('f','u1')])
    for f in sorted(glob.glob('out/%s/*.bin'%tag)):
        b=open(f,'rb').read(); i=0
        while i+14<=len(b):
            way,rank,tun,n=struct.unpack_from('<qBBi',b,i); i+=14; yield way,rank,tun,np.frombuffer(b,dt,n,i); i+=n*13

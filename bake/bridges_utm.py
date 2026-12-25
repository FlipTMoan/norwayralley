import math
# ETRS89 lon/lat -> EPSG:25833 (Krueger n-series, GRS80; mm)
a=6378137.0; f=1/298.257222101; n=f/(2-f); A=a/(1+n)*(1+n*n/4+n**4/64); k0=0.9996
al=[n/2-2*n*n/3+5*n**3/16, 13*n*n/48-3*n**3/5, 61*n**3/240]
def utm33(lon,lat,l0=15.0):
    p=math.radians(lat); l=math.radians(lon-l0); e=2*math.sqrt(n)/(1+n)
    t=math.sinh(math.atanh(math.sin(p))-e*math.atanh(e*math.sin(p)))
    xi=math.atan2(t,math.cos(l)); et=math.atanh(math.sin(l)/math.sqrt(1+t*t))
    E=et+sum(al[j-1]*math.cos(2*j*xi)*math.sinh(2*j*et) for j in (1,2,3))
    N=xi+sum(al[j-1]*math.sin(2*j*xi)*math.cosh(2*j*et) for j in (1,2,3))
    return 500000+k0*A*E, k0*A*N
be=[n/2-2*n*n/3+37*n**3/96, n*n/48+n**3/15, 17*n**3/480]; de=[2*n-2*n*n/3-2*n**3, 7*n*n/3-8*n**3/5, 56*n**3/15]
def lonlat(E,N,l0=15.0):
    x=N/(k0*A); y=(E-500000)/(k0*A)
    xi=x-sum(be[j-1]*math.sin(2*j*x)*math.cosh(2*j*y) for j in (1,2,3)); et=y-sum(be[j-1]*math.cos(2*j*x)*math.sinh(2*j*y) for j in (1,2,3))
    ch=math.asin(math.sin(xi)/math.cosh(et)); p=ch+sum(de[j-1]*math.sin(2*j*ch) for j in (1,2,3))
    return l0+math.degrees(math.atan2(math.sinh(et),math.cos(xi))), math.degrees(p)

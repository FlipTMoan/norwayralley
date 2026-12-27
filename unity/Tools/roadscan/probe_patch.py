"""Only in the scan's copy: RibbonMesh hands its triangles to Probe instead of making a Unity mesh."""
import sys
f=sys.argv[1]+'/Roads/RibbonMesh.cs'; s=open(f,encoding='utf-8').read()
a='            var mesh = new Mesh { name = "RoadRibbon" };'; assert s.count(a)==1
s=s.replace(a,'            if (Probe != null) { Probe(nv, i => (verts[i].Pos, verts[i].UV1.y, verts[i].UV1.y < 0 && verts[i].UV3.y == 0 ? (verts[i].UV2.x < -98f ? 1f : 2f) : verts[i].UV1.y < 0 ? verts[i].UV3.y : 0f), tarmac.N + gravel.N, i => (int)(i < tarmac.N ? tarmac.At(i) : gravel.At(i - tarmac.N))); result.Value = null; yield break; }\n'+a)
a='        sealed class IndexBuffer\n        {\n'; assert s.count(a)==1
s=s.replace(a,a+'            public uint At(int i) => blocks[i >> Bits][i & (Size - 1)];\n')
a='        static readonly List<Station> scratchStations'; assert s.count(a)==1
s=s.replace(a,'        public static System.Action<int, System.Func<int, (float3 p, float jn, float tag)>, int, System.Func<int, int>> Probe;\n'+a)
i=s.index('            var mesh = new Mesh { name = "RoadRibbon" };'); j=s.index('            result.Value = mesh;',i); s=s[:i]+s[j:].replace('            result.Value = mesh;\n','            result.Value = null;\n',1)   # the upload: Unity only
s=s.replace('UnityEngine.Time.frameCount','0'); open(f,'w',encoding='utf-8').write(s)

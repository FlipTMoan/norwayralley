#!/bin/bash
# build.sh TAG TREE : the runtime of a checkout (its _Rally folder), without Unity's own calls, with RoadLaws and the scan -> bin/TAG
S=/media/pc/SSD2/rally-build/bridges1-runs/scan; O=$S/bin/$1; T=$S/src/$1; E=/home/pc/Unity/Hub/Editor/6000.6.9f1/Editor/Data; L=/home/pc/rally-bake/work/tun1/unity/Library
mkdir -p $O $T; rsync -a --delete $2/Runtime/ $T/Runtime/; cp ${LAWS:-/media/pc/SSD2/rally-build/bridges1t/unity/Assets/_Rally/Runtime/Roads/RoadLaws.cs} $T/Runtime/Roads/RoadLaws.cs
[ -f $T/Runtime/Roads/DeckRails.cs ] || cp /media/pc/SSD2/rally-build/bridges1t/unity/Assets/_Rally/Runtime/Roads/DeckRails.cs $T/Runtime/Roads/
python3 - $T/Runtime <<'P'
import re,sys,os
R=sys.argv[1]
def ed(f,*subs):
    p=os.path.join(R,f); s=open(p,encoding='utf-8-sig').read()
    for a,b in subs:
        n=len(re.findall(a,s)); assert n>0 or 'tubes' in a,(f,a); s=re.sub(a,b,s)   # (a tree without the tunnel table)
    open(p,'w',encoding='utf-8').write(s)
ed('Core/RallyLog.cs',(r'UnityEngine\.Debug\.Log(Warning|Error)?\([^;]*\);',''))
ed('Core/HeightGrid.cs',(r'public NativeArray<float> Heights;','public GridMem Heights;'),(r'Heights = new NativeArray<float>\([^;]*\);','Heights = new GridMem(n * n);'),(r'(?s)\}\s*$','''    public sealed class GridMem
    {
        readonly float[] a; public GridMem(int n) { a = new float[n]; }
        public float this[int i] { get => a[i]; set => a[i] = value; }
        public int Length => a.Length; public bool IsCreated => true; public void Dispose() { }
        public void CopyFrom(float[] b) => System.Array.Copy(b, a, a.Length);
        public static implicit operator NativeArray<float>(GridMem m) => throw new NotSupportedException();
    }
}
'''))
ed('Geo/Http/ParseBudget.cs',(r'if \(!Application\.isPlaying\) return;',''),(r'int f = Time\.frameCount;','int f = 0; if (f == 0) return;'))
ed('Roads/BridgePiers.cs',(r'if \(byWay == null\) \{[^\n]*\}\n','if (byWay == null) byWay = Read(System.IO.File.ReadAllBytes("'+R+'/Roads/Resources/Bridges/Piers.bytes"));\n'))
if os.path.exists(R+'/Roads/BridgeHeights.cs'): ed('Roads/BridgeHeights.cs',(r'if \(byWay == null\) \{[^\n]*\}\n','if (byWay == null) byWay = Read(System.IO.File.ReadAllBytes("'+R+'/Roads/Resources/Bridges/Heights.bytes"));\n'),(r'if \(tubes == null\) \{[^\n]*\}\n','if (tubes == null) tubes = Read(System.IO.File.ReadAllBytes("'+R+'/Roads/Resources/Bridges/Tubes.bytes"));\n'))
if os.path.exists(R+'/Roads/MouthHeights.cs'): ed('Roads/MouthHeights.cs',(r'var t = Resources\.Load[^\n]*Read\(t\.bytes, out tubes, out roads\); Resources\.UnloadAsset\(t\);','Read(System.IO.File.ReadAllBytes("'+R+'/Roads/Resources/Bridges/Mouths.bytes"), out tubes, out roads);'))
ed('World/TerrainTile.cs',(r'UploadSlice\(Atlas\.Heights, Grid\.Heights','UploadSlice<float>(Atlas.Heights, Grid.Heights'))
for d,_,fs in os.walk(R):
    for f in fs:
        if f.endswith('.cs'):
            p=os.path.join(d,f); s=open(p,encoding='utf-8-sig').read(); t=re.sub(r'UnityEngine\.Application\.isEditor|(?<![\w.])Application\.isEditor','true',s)
            if f=='BundleSource.cs': t=t.replace('unusable ({e.Message})','unusable ({e})')
            if f=='Unpacker.cs': t=re.sub(r'public static bool On => [^;]*;','public static bool On => false;',t)
            if t!=s: open(p,'w',encoding='utf-8').write(t)
P
[ -n "$PATCH" ] && python3 "$PATCH" $T/Runtime   # a trial change, only in this copy
BASE="-r:$E/NetStandard/ref/2.1.0/netstandard.dll -r:$E/NetStandard/compat/2.1.0/shims/netfx/mscorlib.dll"; for d in $E/Managed/UnityEngine/*.dll; do BASE="$BASE -r:$d"; done; for d in $L/ScriptAssemblies/*.dll; do case $(basename $d) in Rally.*) ;; *) BASE="$BASE -r:$d";; esac; done
CSC="nice $E/NetCoreRuntime/dotnet $E/DotNetSdk/sdk/8.0.318/Roslyn/bincore/csc.dll -nologo -noconfig -nostdlib -optimize+ -t:library -langversion:9 -unsafe -nowarn:1591,0649,0414,0169,0618,0067,0219,0162,0168,8632 -define:UNITY_EDITOR;UNITY_2021_3_OR_NEWER"
$CSC -out:$O/RallyRuntime.dll $BASE $(find $T/Runtime -name '*.cs') 2>&1 | grep error | head -20
$CSC -out:$O/Scan.dll $BASE -r:$O/RallyRuntime.dll $S/Scan.cs 2>&1 | grep error | head -20
git -C $2 rev-parse --short HEAD > $O/sha; ls -la $O | tail -3

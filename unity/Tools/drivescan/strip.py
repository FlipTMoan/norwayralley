# strip.py RUNTIME OUT : the copy of the runtime that build.sh compiles, without Unity's own calls; LEARNER's questions to the world, cut out of GameController.Learner.cs, into OUT
import re, sys, os
R = sys.argv[1]
def ed(f, *subs):
    p = os.path.join(R, f); s = open(p, encoding='utf-8-sig').read()
    for a, b in subs:
        assert re.search(a, s), (f, a); s = re.sub(a, lambda m: b, s)
    open(p, 'w', encoding='utf-8').write(s)
ed('Core/RallyLog.cs', (r'UnityEngine\.Debug\.Log(Warning|Error)?\([^;]*\);', ''))
ed('Core/HeightGrid.cs', (r'public NativeArray<float> Heights;', 'public GridMem Heights;'), (r'Heights = new NativeArray<float>\([^;]*\);', 'Heights = new GridMem(n * n);'), (r'(?s)\}\s*$', '''    public sealed class GridMem
    {
        readonly float[] a; public GridMem(int n) { a = new float[n]; }
        public float this[int i] { get => a[i]; set => a[i] = value; }
        public int Length => a.Length; public bool IsCreated => true; public void Dispose() { }
        public void CopyFrom(float[] b) => System.Array.Copy(b, a, a.Length);
        public static implicit operator NativeArray<float>(GridMem m) => throw new NotSupportedException();
    }
}
'''))
ed('Geo/Http/ParseBudget.cs', (r'if \(!Application\.isPlaying\) return;', ''), (r'int f = Time\.frameCount;', 'int f = 0; if (f == 0) return;'))
for n in ('Piers', 'Heights'):
    ed('Roads/Bridge%s.cs' % n, (r'if \(byWay == null\) \{[^\n]*\}\n', 'if (byWay == null) byWay = Read(System.IO.File.ReadAllBytes("%s/Roads/Resources/Bridges/%s.bytes"));\n' % (R, n)))
ed('World/TerrainTile.cs', (r'UploadSlice\(Atlas\.Heights, Grid\.Heights', 'UploadSlice<float>(Atlas.Heights, Grid.Heights'))
ed('Roads/RibbonMesh.cs', (r'UnityEngine\.Time\.frameCount', '0'), (r'(?s)var mesh = new Mesh \{ name = "RoadRibbon" \};.*?result\.Value = mesh;', 'result.Value = null; yield break;'))   # the junction surfaces are done by then
# the world: the natural ground of the survey under its real roads, no tiles, no sea
ed('World/TileWorld.cs', (r'public float CarvedHeightAt\(Utm33 p\) => [^;]*;', 'public static Func<Utm33, float> Bare; public float CarvedHeightAt(Utm33 p) => Bare(p);'), (r'public float BaseHeightAt\(Utm33 p\) => [^;]*;', 'public float BaseHeightAt(Utm33 p) => Bare(p);'),
   (r'public bool IsLoaded\(float2 xz\) => [^;]*;', 'public bool IsLoaded(float2 xz) => true;'), (r'return Water\.WaterAt\(WaterNear\(p\), p, CarvedHeightAt\(p\)\);', 'return WaterSample.Dry;'), (r'if \(OffTheGround\(u\)\) return false;', 'if (Tiles == null) return false;'))
for d, _, fs in os.walk(R):
    for f in fs:
        if f.endswith('.cs'):
            p = os.path.join(d, f); s = open(p, encoding='utf-8-sig').read(); t = re.sub(r'UnityEngine\.Application\.isEditor|(?<![\w.])Application\.isEditor', 'true', s)
            t = re.sub(r'(?<![\w.])(UnityEngine\.)?Shader\.PropertyToID\([^()]*\)', '0', t)
            if f == 'Unpacker.cs': t = re.sub(r'public static bool On => [^;]*;', 'public static bool On => false;', t)
            if t != s: open(p, 'w', encoding='utf-8').write(t)
out = []
for file, sig in [('Opponents', 'float RoadLevel('), ('Opponents', 'public static void TakeLevel(')] + [('Learner', x) for x in ('LearnerGround LearnerProbe(', 'const float LearnerClimb', 'bool MayDrive(', 'bool GoesOn(', 'bool CarRoadUnder(', 'bool LearnerRoad(', 'bool FollowRoad(', 'bool LearnerMayLeave(', 'float BendCap(', 'float TrafficCapAhead(', 'void ReadRoadAhead(', 'bool ReadRouteAhead(', 'float2 ringFrom', 'int Sense(', 'bool RingExit(')]:
    s = open(os.path.join(R, 'Gameplay/GameController.%s.cs' % file), encoding='utf-8-sig').read()
    if '        ' + sig not in s and not os.path.exists(R + '/Core/LearnerBends.cs'): continue
    i = s.index('        ' + sig); j = i; depth = 0; brace = False
    while True:
        c = s[j]
        if c == '{': depth += 1; brace = True
        elif c == '}':
            depth -= 1
            if depth == 0 and brace: j += 1; break
        elif c == ';' and depth == 0: j += 1; break
        j += 1
    out.append(s[i:j].replace(sig, 'public ' + sig.replace('public ', ''), 1))
bends = 'public StageRoute stage; public Rally.Traffic.TrafficSim trafficSim; public readonly LearnerBends roadAhead = new LearnerBends(); public float bendCap = float.PositiveInfinity, nextBendLook, bendsLost, bendPull;' if os.path.exists(R + '/Core/LearnerBends.cs') else 'public Rally.Traffic.TrafficSim trafficSim;'
open(sys.argv[2], 'w').write('''using System; using Rally; using Rally.Core; using Rally.Geo; using Rally.World; using Rally.Roads; using Rally.Vehicle; using Rally.Track; using Unity.Mathematics;
/// The game's own LEARNER questions (GameController.Learner.cs), cut out by strip.py.
namespace Rally {
public sealed class LearnerRules
{
    public sealed class TheCar { public CarState State; public CarSpec Spec; public WinterRoad Winter; public Tyres Tyres; public LearnerGuide Guide; public CarInput LastInput; }
    public TheCar car = new TheCar(); public TileWorld world; public RoadGraph roads;
    const bool learner = true; ''' + bends + '''
    static bool InClosedLane(float2 xz) => false;
    static bool UnderParkedCar(float2 xz) => false;
    static bool TileReady(TileKey k) => true;
''' + '\n'.join(out) + '\n}\n}\n')

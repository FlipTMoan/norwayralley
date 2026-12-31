#!/bin/bash
# build.sh TAG [TREE] : a checkout's runtime (default: this one) without Unity's own calls, with the survey (Drive.cs) -> $RUNS/bin/TAG
here=$(cd "$(dirname "$0")" && pwd); TREE=${2:-$(cd "$here/../../.." && pwd)}
S=${RUNS:-/media/pc/SSD2/rally-build/drive1-runs}; O=$S/bin/$1; T=$S/src/$1; E=${EDITOR_DATA:-/home/pc/Unity/Hub/Editor/6000.6.9f1/Editor/Data}; L=${LIBRARY:-/home/pc/rally-bake/work/tun1/unity/Library}
mkdir -p $O $T; rsync -a --delete $TREE/unity/Assets/_Rally/Runtime/ $T/Runtime/
python3 $here/strip.py $T/Runtime $T/LearnerRules.cs || exit 1
BASE="-r:$E/NetStandard/ref/2.1.0/netstandard.dll -r:$E/NetStandard/compat/2.1.0/shims/netfx/mscorlib.dll"; for d in $E/Managed/UnityEngine/*.dll; do BASE="$BASE -r:$d"; done; for d in $L/ScriptAssemblies/*.dll; do case $(basename $d) in Rally.*) ;; *) BASE="$BASE -r:$d";; esac; done
CSC="nice $E/NetCoreRuntime/dotnet $E/DotNetSdk/sdk/8.0.318/Roslyn/bincore/csc.dll -nologo -noconfig -nostdlib -optimize+ -t:library -langversion:9 -unsafe -nowarn:1591,0649,0414,0169,0618,0067,0219,0162,0168,8632 -define:UNITY_EDITOR;UNITY_2021_3_OR_NEWER"
$CSC -out:$O/RallyRuntime.dll $BASE $(find $T/Runtime -name '*.cs') 2>&1 | grep error | head -20
[ -f $T/Runtime/Core/LearnerBends.cs ] && CSC="$CSC -define:BENDS"   # (not in the game before 27 Dec 2026)
grep -q LearnerFalls $T/Runtime/Gameplay/GameController.Learner.cs && CSC="$CSC -define:FALLS"   # (nor this before 31 Dec 2026)
$CSC -out:$O/Drive.dll $BASE -r:$O/RallyRuntime.dll $here/Drive.cs $here/Over.cs $T/LearnerRules.cs 2>&1 | grep error | head -30
ls -la $O | tail -2

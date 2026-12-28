#!/bin/bash
# over.sh TAG OUT [N] : Over.cs with the build TAG on N processes (2) -> $RUNS/out/OUT_*.txt, joined in OUT.txt
here=$(cd "$(dirname "$0")" && pwd); S=${RUNS:-/media/pc/SSD2/rally-build/drive1-runs}; E=${EDITOR_DATA:-/home/pc/Unity/Hub/Editor/6000.6.9f1/Editor/Data}; L=${LIBRARY:-/home/pc/rally-bake/work/tun1/unity/Library}; N=${3:-2}
export OVER_LIST=${OVER_LIST:-$here/../roadscan/all.txt} OVER_DATA=${DRIVE_DATA:-/home/pc/rally-bake/work/rel11-data} DOTNET_gcServer=0
for i in $(seq 0 $((N-1))); do OVER_SHARD=$i/$N OVER_OUT=$S/out/$2_$i.txt nice -n 10 $E/NetCoreRuntime/dotnet /media/pc/SSD2/rally-build/bridges1-runs/run/Run.dll $S/bin/$1:$E/Managed/UnityEngine:$L/ScriptAssemblies $S/bin/$1/Drive.dll Over & done; wait
cat $S/out/$2_*.txt > $S/out/$2.txt; grep -c OVER $S/out/$2.txt

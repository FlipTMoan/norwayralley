#!/bin/bash
# run.sh TAG LIST [N] : the scan on N processes (4 at most) -> out/TAG/*.txt
S=/media/pc/SSD2/rally-build/bridges1-runs/scan; E=/home/pc/Unity/Hub/Editor/6000.6.9f1/Editor/Data; L=/home/pc/rally-bake/work/tun1/unity/Library; N=${3:-4}; mkdir -p $S/out/$1
export SCAN_LIST=$2 SCAN_DATA=${DATA:-/home/pc/rally-bake/work/rel11-data} DOTNET_gcServer=0 DOTNET_TieredPGO=1
for i in $(seq 0 $((N-1))); do SCAN_SHARD=$i/$N SCAN_OUT=$S/out/$1/$i nice -n 10 $E/NetCoreRuntime/dotnet $S/../run/Run.dll $S/bin/$1:$E/Managed/UnityEngine:$L/ScriptAssemblies $S/bin/$1/Scan.dll Scan > $S/out/$1/$i.log 2>&1 & done; wait

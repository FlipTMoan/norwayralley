#!/bin/bash
# run.sh TAG OUT [name,name] : drives places.txt with the build TAG -> $RUNS/out/OUT.txt (DRIVE_WHO, DRIVE_FPS, DRIVE_M, DRIVE_S, DRIVE_TRACE as in Drive.cs)
here=$(cd "$(dirname "$0")" && pwd); S=${RUNS:-/media/pc/SSD2/rally-build/drive1-runs}; E=${EDITOR_DATA:-/home/pc/Unity/Hub/Editor/6000.6.9f1/Editor/Data}; L=${LIBRARY:-/home/pc/rally-bake/work/tun1/unity/Library}; mkdir -p $S/out
[ -n "$3" ] && export DRIVE_ONLY=$3
export DRIVE_LIST=${DRIVE_LIST:-$here/places.txt} DRIVE_DATA=${DRIVE_DATA:-/home/pc/rally-bake/work/rel11-data} DRIVE_OUT=$S/out/$2.txt DOTNET_gcServer=0 DOTNET_TieredPGO=1
nice -n 10 $E/NetCoreRuntime/dotnet /media/pc/SSD2/rally-build/bridges1-runs/run/Run.dll $S/bin/$1:$E/Managed/UnityEngine:$L/ScriptAssemblies $S/bin/$1/Drive.dll Drive

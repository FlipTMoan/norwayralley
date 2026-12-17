#!/bin/bash
# surveys.sh [AREA|LAT,LON|areas|spots|all]...: the rule surveys (PreviewShots -previewAll, unity/Assets/_Rally/Editor/PreviewAll.cs)
# per area, one Unity run each under flock ~/rally-bake/unity.lock with timeout -k 60, then the counts of every area side by side.
#   AREA   one of the 13 standard areas (tasks/plan_20261214_tunnels_audit.md §2): nyg trd oslo bergen bergs aal granvin laerdal
#          lofoten stav osloW krs drammen (and lill, Lillehammer)
#   areas  all 13;  spots  every lat,lon in the first column of tasks/test_spots.md;  all  both
# Env: RALLY_PROJECT (Unity project, default this checkout's unity/; use your own clone when others build), UNITY (editor),
#      OUT (default ~/rally-bake/surveys/<UTC time>), SURVEY_T (game clock, default 2026-08-20T13:00), TIMEOUT (s, default 1800).
# Road duplicates dropped while building (RoadNetwork.DuplicateWays) are counted from each run's editor.log.
set -u
here=$(cd "$(dirname "$0")" && pwd); repo=$(cd "$here/../.." && pwd)
P=${RALLY_PROJECT:-$repo/unity}
U=${UNITY:-/home/pc/Unity/Hub/Editor/6000.6.9f1/Editor/Unity}
OUT=${OUT:-$HOME/rally-bake/surveys/$(date -u +%Y%m%dT%H%M%SZ)}
T=${SURVEY_T:-2026-08-20T13:00}; TO=${TIMEOUT:-1800}
declare -A AREA=([nyg]=58.88529,9.22207 [trd]=63.42808,10.36625 [oslo]=59.9070,10.7560 [bergen]=60.3880,5.3300
  [bergs]=60.2930,5.3000 [aal]=62.4700,6.1600 [granvin]=60.5330,6.7350 [laerdal]=61.0990,7.4800 [lofoten]=67.9300,13.0900
  [stav]=58.9200,5.7300 [osloW]=59.9071,10.6166 [krs]=58.0935,7.6228 [drammen]=59.7479,10.1905
  [lill]=61.1150,10.4660)   # lill: Lillehammer, not one of the 13
ORDER="nyg trd oslo bergen bergs aal granvin laerdal lofoten stav osloW krs drammen"
spots() { grep -oE '^\| *[0-9]{2}\.[0-9]+, *[0-9]{1,2}\.[0-9]+' "$repo/tasks/test_spots.md" | tr -d '| ' | sort -u; }
[ $# -eq 0 ] && { sed -n '2,10p' "$0"; exit 2; }
runs=()
for a in "$@"; do
  case $a in
    areas) for n in $ORDER; do runs+=("$n=${AREA[$n]}"); done ;;
    spots) for s in $(spots); do runs+=("spot_${s/,/_}=$s"); done ;;
    all) for n in $ORDER; do runs+=("$n=${AREA[$n]}"); done; for s in $(spots); do runs+=("spot_${s/,/_}=$s"); done ;;
    *,*) runs+=("spot_${a/,/_}=$a") ;;
    *) [ -n "${AREA[$a]:-}" ] || { echo "unknown area $a"; exit 2; }; runs+=("$a=${AREA[$a]}") ;;
  esac
done
mkdir -p "$OUT"; echo "surveys: ${#runs[@]} runs, project $P, reports in $OUT"
for r in "${runs[@]}"; do
  name=${r%%=*}; ll=${r#*=}; o=$OUT/$name; mkdir -p "$o"
  flock "$HOME/rally-bake/unity.lock" timeout -k 60 "$TO" "$U" -batchmode -projectPath "$P" -executeMethod Rally.Editor.PreviewShots.Run \
    -previewLive -previewAll -previewQuery "?drive=$ll&t=$T&w=clear" -previewOut "$o" -logFile "$o/editor.log"
  rc=$?
  dups=$(grep -c 'mapped twice in OSM' "$o/editor.log" 2>/dev/null); echo "| road | duplicate ways dropped | ${dups:--} |" >> "$o/summary.txt"
  echo "$(date -u +%H:%M:%SZ) $name ($ll) exit $rc"
done
# One table: a row per count, a column per run.
python3 - "$OUT" "${runs[@]%%=*}" <<'PY'
import sys, os, collections
out, names = sys.argv[1], sys.argv[2:]
rows = collections.OrderedDict(); cols = {}
for n in names:
    p = os.path.join(out, n, 'summary.txt'); cols[n] = {}
    if not os.path.exists(p): continue
    for line in open(p):
        c = [x.strip() for x in line.strip().strip('|').split('|')]
        if len(c) != 3 or c[0] in ('survey', '---'): continue
        k = c[0] + ' / ' + c[1]; rows.setdefault(k, None); cols[n][k] = c[2]
text = '| count | ' + ' | '.join(names) + ' |\n|---|' + '---|' * len(names) + '\n'
for k in rows: text += f'| {k} | ' + ' | '.join(cols[n].get(k, 'n/a') for n in names) + ' |\n'
open(os.path.join(out, 'surveys.md'), 'w').write(text); print(text)
PY

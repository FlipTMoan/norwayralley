cd /media/pc/SSD2/rally-build/bridges1-runs/scan; t=$1
./build.sh $t ../../bridges1/unity/Assets/_Rally 2>&1 | grep "error\|assert"; ls bin/$t/RallyRuntime.dll || exit 1
./run.sh $t $PWD/clr.txt 4; tail -qn2 out/$t/*.log | grep min; grep -h RAILS out/$t/*.txt | grep -o "blocked.*" | sort | uniq -c
python3 sub.py $t live clr.txt; python3 sub.py $t r1 clr.txt; python3 lost.py $t | cut -c1-170; python3 list33.py $t r1

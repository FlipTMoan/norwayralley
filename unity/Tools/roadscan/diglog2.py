import sys
f=sys.argv[1]+'/Roads/RoadNetwork.cs'; s=open(f,encoding='utf-8').read()
a='if (dig >= 0.05) digs.Add('; assert s.count(a)==1; s=s.replace(a,'if (dig >= 0.05) Console.WriteLine(FormattableString.Invariant($"CROSS {digs.Count} road {pc.Way} deck {deck.Id} at {a.x + (deck.Nodes[on + 1].E - a.x) * dv:0} {a.y + (deck.Nodes[on + 1].N - a.y) * dv:0} top {top:0.00} need {need:0.00} wish {dig:0.00}"));\n                        '+a)
a='run = math.min(room, math.max(30, dig * DigRun));'; assert s.count(a)==1; s=s.replace(a,a+' Console.WriteLine(FormattableString.Invariant($"  DIG {dig:0.00} of {most:0.00} must {must:0.00} fixed at {math.min(room, 9999):0} m run {run:0} m"));')
open(f,'w',encoding='utf-8').write(s)

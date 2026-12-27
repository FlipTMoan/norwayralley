import sys,os
def rep(f,*s):
    p=sys.argv[1]+f; t=open(p,encoding='utf-8').read()
    for a,b in s: assert a in t,a; t=t.replace(a,b)
    open(p,'w',encoding='utf-8').write(t)
if 'EASE' in os.environ: rep('/Roads/Tunnels.cs',('RegisterFloors = false','RegisterFloors = true'),('PortalEase = 0.09','PortalEase = '+os.environ['EASE']))
if 'DECKS' in os.environ: rep('/Roads/BridgeHeights.cs',('On = false','On = true'))
if 'MOUTHS' in os.environ: rep('/Roads/MouthHeights.cs',('On = false','On = true'))
if 'HOLD' in os.environ: rep('/Roads/RoadNetwork.cs',('HoldUnder = false','HoldUnder = true'))
if 'NOLIST' in os.environ: rep('/Roads/DeckShadows.cs',('w.Nodes.Count < 2 || !Bridges.IsBridgeTag(w.Tags) || AsBefore.Contains(w.Id)','w.Nodes.Count < 2 || !Bridges.IsBridgeTag(w.Tags)')); rep('/Roads/RoadNetwork.cs',('DeckShadows.AsBefore.Contains(deck.Id) ? null : LineUnder','LineUnder'),('DeckShadows.AsBefore.Contains(way.Id)','false'))

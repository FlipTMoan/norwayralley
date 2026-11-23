using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>
    /// What an NVDB Signalhode (type 91) is, from its "Type" (the code in brackets): a main 3-light head (1080), an arrow head
    /// (1082.1 left / .2 straight / .3 right), pedestrian (1086), bicycle (1084), the red stop-flash of tunnels, bridges and
    /// level crossings (1094), the amber warning flash (1098), a lane signal over a lane (1090), anything else (bus 1088, 2-light 1092).
    /// </summary>
    public enum SignalHeadKind : byte { Main, ArrowLeft, ArrowStraight, ArrowRight, Pedestrian, Bicycle, RedFlash, AmberFlash, Lane, Other }

    /// <summary>One NVDB Signalhode: a lamp housing on its Signalpunkt (they share the point's coordinates).</summary>
    public sealed class SignalHead
    {
        public long Id;
        public SignalHeadKind Kind;
        /// <summary>"Antall lamper"; the kind's usual count when absent.</summary>
        public int Lamps;
    }

    /// <summary>One NVDB Signalpunkt (type 90): where a pole (or gantry, wall, light mast) carries signal heads.</summary>
    public sealed class SignalPoint
    {
        public long Id;
        /// <summary>The Signalanlegg it belongs to (relasjoner.foreldre), 0 when NVDB names none.</summary>
        public long PlantId;
        public Utm33 Position;
        /// <summary>"Oppsettingsutstyr": Egen stolpe, Helportal, Halvportal, Lysmast, Skiltpunkt, Vegg, Henger i tak/kabelbro …</summary>
        public string Mount;
        public List<SignalHead> Heads = new List<SignalHead>();
    }

    /// <summary>One NVDB Signalanlegg (type 89): the plant that runs a junction's, a crossing's or a tunnel's signals.</summary>
    public sealed class SignalPlant
    {
        public long Id;
        /// <summary>"Bruksområde": Vegkryss, Gangfelt, Tunnel, Kjørefeltsignal, Gult blinksignal, Jernbane, Utrykningsstasjon …</summary>
        public string Use;
        public string Name;
        /// <summary>The plant's own geometry (a point or a short line on the road), empty when NVDB gives none we read.</summary>
        public List<Utm33> Geometry = new List<Utm33>();
        /// <summary>Its Signalpunkt children (relasjoner.barn).</summary>
        public List<long> PointIds = new List<long>();
    }

    public sealed class SignalSet
    {
        public List<SignalPlant> Plants = new List<SignalPlant>();
        public List<SignalPoint> Points = new List<SignalPoint>();
        public static readonly SignalSet Empty = new SignalSet();
    }

    public interface ISignalSource
    {
        Task<SignalSet> FetchSignals(Bounds25833 bounds, CancellationToken ct);
    }
}

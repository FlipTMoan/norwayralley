using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;

namespace Rally.Net
{
    /// <summary>
    /// The route top 10 as JSON (plan_20261213_route_top10 §2, §4): the save in localStorage <c>rally.top10</c>
    /// (<c>{ v, routes: { key: { name, last, entries[], learner } } }</c>) and the room message <c>{ t: 'top10', key, name, entries }</c>.
    /// The message carries normal runs only (learner runs stay on their own device); at most ten entries are read from one.
    /// </summary>
    public static class TopTenCodec
    {
        public const string MessageType = "top10";

        static Dictionary<string, object> Entry(in TopTenEntry e)
        {
            var d = new Dictionary<string, object>
            {
                { "name", e.Name }, { "id", e.Player }, { "ms", e.TimeMs }, { "car", e.Car ?? "" }, { "tyres", e.Tyres ?? "" },
                { "date", e.Date }, { "ver", e.Version ?? "" },
            };
            if (e.Splits != null && e.Splits.Length > 0) d["sp"] = new List<object>(Array.ConvertAll(e.Splits, t => (object)t));
            return d;
        }

        /// <summary>Split times in order and under the finish time, else null.</summary>
        static double[] Splits(List<object> l, double ms)
        {
            if (l == null || l.Count == 0 || l.Count > StageRecord.Most) return null;
            var r = new double[l.Count];
            for (int i = 0; i < r.Length; i++)
            {
                if (!(l[i] is double t) || !(t > (i > 0 ? r[i - 1] : 0)) || !(t < ms)) return null;
                r[i] = t;
            }
            return r;
        }

        static TopTenEntry? ReadEntry(object o, bool learner)
        {
            if (!(o is Dictionary<string, object> d)) return null;
            return new TopTenEntry
            {
                Name = d.Str("name"), Player = d.Str("id"), TimeMs = d.Num("ms", 0), Car = d.Str("car"), Tyres = d.Str("tyres"),
                Date = d.Num("date", 0), Version = d.Str("ver"), Learner = learner,
                Splits = Splits(d.Arr("sp"), d.Num("ms", 0)),
            };
        }

        static List<TopTenEntry> ReadEntries(List<object> list)
        {
            var r = new List<TopTenEntry>();
            if (list == null) return r;
            for (int i = 0; i < list.Count && i < TopTen.Max; i++)
                if (ReadEntry(list[i], false) is TopTenEntry e) r.Add(e);
            return r;
        }

        static List<object> WriteEntries(List<TopTenEntry> entries)
        {
            var l = new List<object>();
            foreach (var e in entries) if (!e.Learner) l.Add(Entry(e));
            return l;
        }

        public static string Save(TopTenStore store)
        {
            var routes = new Dictionary<string, object>();
            foreach (var kv in store.Routes)
            {
                var r = new Dictionary<string, object> { { "name", kv.Value.Name ?? "" }, { "last", kv.Value.Last }, { "entries", WriteEntries(kv.Value.Entries) } };
                if (kv.Value.Learner is TopTenEntry l) r["learner"] = Entry(l);
                routes[kv.Key] = r;
            }
            return Json.Stringify(new Dictionary<string, object> { { "v", (double)TopTenStore.Version }, { "routes", routes } });
        }

        /// <summary>The save read back; an empty store for nothing or junk; a newer version's save comes back read-only and empty.</summary>
        public static TopTenStore Load(string text)
        {
            var store = new TopTenStore();
            Dictionary<string, object> o = null;
            try { if (!string.IsNullOrEmpty(text)) o = Json.ParseObject(text); } catch { o = null; }
            if (o == null) return store;
            if (o.Num("v", 1) > TopTenStore.Version) { store.ReadOnly = true; return store; }
            var routes = o.Obj("routes");
            if (routes == null) return store;
            foreach (var kv in routes)
            {
                if (!(kv.Value is Dictionary<string, object> r)) continue;
                var route = new TopTenRoute { Name = r.Str("name"), Last = r.Num("last", 0) };
                route.Entries.AddRange(TopTen.Merge(ReadEntries(r.Arr("entries")), null));
                if (ReadEntry(r.Get("learner"), true) is TopTenEntry l && TopTen.Valid(l)) route.Learner = l;
                store.Routes[kv.Key] = route;
            }
            return store;
        }

        /// <summary>The room message for one route: its normal entries only.</summary>
        public static Dictionary<string, object> Message(string key, TopTenRoute route) => new Dictionary<string, object>
        {
            { "t", MessageType }, { "key", key }, { "name", route.Name ?? "" }, { "entries", WriteEntries(route.Entries) },
        };

        /// <summary>A received message: its key, route name and at most ten entries (all taken as normal runs; a stray learner flag is ignored). Null when it has no key.</summary>
        public static (string Key, string Name, List<TopTenEntry> Entries)? Read(Dictionary<string, object> msg)
        {
            string key = msg.Str("key");
            if (string.IsNullOrEmpty(key) || key.Length > 80) return null;
            string name = msg.Str("name")?.Replace('<', ' ').Replace('>', ' ').Trim();   // no tags: labels read them
            if (name != null && name.Length > 80) name = name.Substring(0, 80);
            return (key, name, ReadEntries(msg.Arr("entries")));
        }
    }
}

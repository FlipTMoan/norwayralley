using System;
using System.Collections.Generic;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The colours of the known chains' signs (owner 2026-12-22: "use the known brands", then "Names in brand colours"): the name comes
    /// from OpenStreetMap, the lettering is the game's own; only the colours are the chain's. No logo is copied or shipped: the names and
    /// logos are their owners' trademarks (credits). Colours read off the chains' own web sites and logos, 2026-12-22. A chain that is not
    /// here, or whose colours could not be confirmed (Driv, Best, Fretex, Byggtorget, Coop Byggmix ...), keeps the neutral plate.
    /// </summary>
    public sealed class ShopBrand
    {
        public string Key;
        public Color Plate, Letters;
        /// <summary>A stripe along the sign's foot, and on a petrol station's canopy; null: none.</summary>
        public Color? Accent;
    }

    public static class ShopBrands
    {
        const int None = -1;
        static readonly Dictionary<string, ShopBrand> byName = new Dictionary<string, ShopBrand>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Names that mean the chain on their own; an everyday word ("Extra", "Normal", "Power") counts only as an OSM brand.</summary>
        static readonly List<(string name, ShopBrand brand)> distinct = new List<(string, ShopBrand)>();
        public static readonly List<ShopBrand> All = new List<ShopBrand>();

        static Color Hex(int rgb) => new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f);

        /// <summary>One chain: its names, comma separated (* = an everyday word), plate, letters, accent.</summary>
        static ShopBrand B(string names, int plate, int letters, int accent)
        {
            var b = new ShopBrand { Plate = Hex(plate), Letters = Hex(letters), Accent = accent == None ? (Color?)null : Hex(accent) };
            foreach (var raw in names.Split(','))
            {
                bool word = raw.EndsWith("*"); string n = raw.TrimEnd('*');
                b.Key ??= n;
                byName.Add(n, b);
                if (!word) distinct.Add((n, b));
            }
            All.Add(b);
            return b;
        }

        static ShopBrands()
        {
            _ = new[]
            {
                B("Kiwi", 0x6DB52C, 0x111111, None),
                B("Rema 1000", 0xFFFFFF, 0x2456A4, 0xE3051B),
                B("Extra*,Coop Extra", 0xFFFFFF, 0xE4002B, 0xFFD200),
                B("Circle K", 0xEE3124, 0xFFFFFF, 0xF7941D),
                B("Joker*", 0x009A4E, 0xFFFFFF, 0xFFD100),
                B("Uno-X", 0xFDB913, 0x111111, 0xDC0032),
                B("Vinmonopolet", 0xFFFFFF, 0x111111, None),
                B("Spar*,Eurospar", 0xE4032E, 0xFFFFFF, 0x00703C),
                B("St1", 0xE30613, 0xFFFFFF, 0xFFC20E),
                B("YX", 0x1B2A5C, 0xFFFFFF, 0xE4002B),
                B("Europris,Eurorpris", 0xFFFFFF, 0x00743F, 0xE4032E),
                B("Coop Prix", 0xFFC423, 0x00387D, None),
                B("Narvesen", 0xFFFFFF, 0x14305F, None),
                B("Bunnpris", 0xFFE600, 0x111111, None),
                B("Esso", 0xFFFFFF, 0xE2001A, 0x0C4DA2),
                B("Normal*", 0x1D1D1B, 0xFFFFFF, None),
                B("Meny*", 0xD71920, 0xFFFFFF, None),
                B("Elkjøp", 0xFFFFFF, 0x1F1A5B, 0x4FA83D),
                B("Jernia", 0xFFFFFF, 0x1B63A9, 0xF39200),
                B("Nærbutikken", 0xE2E2E2, 0x111111, 0xE4032E),
                B("7-Eleven", 0xFFFFFF, 0x00704A, 0xF4811F),
                B("Felleskjøpet", 0xFFFFFF, 0x008A3E, 0xFFE100),
                B("Clas Ohlson", 0xFFFFFF, 0x2FA9DC, None),
                B("Jysk", 0x00468E, 0xFFFFFF, None),
                B("Toyota", 0xFFFFFF, 0x111111, 0xEB0A1E),
                B("Fargerike", 0xFFFFFF, 0x4A4A49, 0xE6007E),
                B("Telenorbutikken,Telenor", 0xFFFFFF, 0x4A4A49, 0x1AA7FF),
                B("Coop Marked", 0xC8102E, 0xFFFFFF, None),
                B("XL-Bygg", 0xBE9C58, 0xFFFFFF, None),
                B("Matkroken", 0xFFFFFF, 0xE30613, None),
                B("Plantasjen", 0xFFFFFF, 0xE4032E, 0x2E9E48),
                B("Biltema", 0xFFFFFF, 0x0A63AE, None),
                B("Obs Bygg", 0x003A78, 0xFFFFFF, None),
                B("Obs*,Coop Obs", 0x003A78, 0xFFFFFF, None),
                B("Mix*", 0xFFFFFF, 0x1A7FBB, 0xF08A00),
                B("Coop Mega", 0x2F5424, 0xFFFFFF, None),
                B("Telia", 0xFFFFFF, 0x990AE3, None),
                B("Würth", 0xFFFFFF, 0x111111, 0xCC0000),
                B("Power*", 0xFFFFFF, 0x3F4447, 0xF26A2E),
                B("Dressmann", 0xFFFFFF, 0xE4032E, None),
                B("Ford*", 0x00095B, 0xFFFFFF, None),
                B("Intersport", 0xFFFFFF, 0x004B93, 0xE3000F),
                B("Rusta*", 0xFFE000, 0x111111, None),
                B("Volkswagen", 0x001E50, 0xFFFFFF, None),
                B("H&M", 0xFFFFFF, 0xCC071E, None),
                B("Jula*", 0xFFFFFF, 0xD0202E, None),
                B("Mester grønn", 0xFFFFFF, 0x3D6B5C, 0xF4C20D),
                B("Specsavers", 0x1E8E50, 0xFFFFFF, None),
                B("Volvo*", 0xFFFFFF, 0x111111, None),
                B("Lindex", 0xFFFFFF, 0xD9293A, None),
                B("KappAhl", 0xFFFFFF, 0x111111, None),
                B("Ramirent", 0xFFFFFF, 0x2E3474, 0xC8102E),
                B("Tesla*", 0xFFFFFF, 0xE82127, None),
                B("Nissan", 0xFFFFFF, 0x111111, None),
                B("Isuzu", 0xFFFFFF, 0xE60012, None),
                B("HiFi Klubben", 0x111111, 0xFFFFFF, None),
                B("XXL*", 0x111111, 0x8FFB00, None),
                B("Interflora", 0xFFFFFF, 0xB08A35, None),
                B("Kia*", 0xFFFFFF, 0x05141F, None),
                B("Jack & Jones", 0xFFFFFF, 0x1B2F8F, None),
                B("Rituals", 0x4A423B, 0xFFFFFF, None),
                B("Hyundai", 0xFFFFFF, 0x0A4595, None),
                B("Mazda", 0xFFFFFF, 0x111111, None),
                B("Mekonomen", 0xFFF200, 0x111111, None),
                B("Meca*", 0x153A8A, 0xFFFFFF, 0xFFCC00),
                B("Princess*", 0xC4122F, 0xFFFFFF, None),
                B("Kid*,Kid interiør", 0x111111, 0xFFFFFF, None),
                B("Vianor", 0xFFFFFF, 0xF26A13, None),
                B("Montér,Monter", 0xFADF8F, 0x111111, 0xE4322B),
                B("Hageland", 0x548F2C, 0xFFFFFF, None),
                B("Bygger'n", 0x1A1A1A, 0xFFE000, 0xE4032E),
                B("Snarkjøp", 0x8F1239, 0xFFFFFF, None),
                B("Møbelringen", 0xFFFFFF, 0x111111, 0xF0524A),
                B("Maxbo", 0x004976, 0xFFFFFF, None),
                B("Bohus", 0x353539, 0xFFFFFF, None),
                B("Fagmøbler", 0xFFFFFF, 0x16302B, None),
                B("Byggmakker", 0xFFFFFF, 0xB81921, None),
                B("Norli", 0xD5E2F3, 0x1D4F91, None),
                B("Bilxtra", 0xFFFFFF, 0x1F5FAE, 0xE4032E),
                B("Nille", 0xFFF100, 0x111111, None),
                B("Skeidar", 0xFFFFFF, 0x111111, None),
                B("Eiksenteret", 0xFFFFFF, 0xE2231A, 0x8A8C8E),
                B("BestDrive", 0x111111, 0xF7A600, None),
                B("LPG Norge", 0xFFFFFF, 0x2B2B2B, 0x3C9BD0),
                B("Sport 1", 0xFFFFFF, 0x2B2F6B, 0xE4032E),
                B("Synsam", 0xF04A00, 0xFFFFFF, None),
                B("Byggmax", 0xFFE81A, 0xD9001A, None),
                B("Mobit", 0xFFFFFF, 0x2A5DB0, None),
                B("Automat1", 0xFFB612, 0xD0001B, None),
                B("Eurosko", 0xFFFFFF, 0x111111, None),
                B("Sparkjøp", 0x1B4FA0, 0xFFFFFF, None),
                B("Megaflis", 0x2C3A47, 0xFFFFFF, 0xF9B233),
                B("Cutters", 0xFFFFFF, 0x111111, None),
                B("Kitch'n", 0x111111, 0xFFFFFF, None),
                B("Vero Moda", 0xFFFFFF, 0x111111, None),
                B("Sport Outlet", 0xFFFFFF, 0x111111, 0x009B4C),
                B("thansen,T. Hansen", 0x0063A8, 0xFFFFFF, None),
                B("Trønder Oil", 0xFFFFFF, 0x1F2A6B, None),
                B("Haltbakk Express,Haltbakk", 0x2C2C2C, 0xFFFFFF, 0x4DB748),
                B("Skoda,Škoda", 0x0E3A2F, 0x78FAAE, None),
                B("Peugeot", 0x111111, 0xFFFFFF, None),
                B("Deli de Luca", 0x8E1127, 0xFFFFFF, None),
                B("Zavanna", 0xFFFFFF, 0x111111, None),
                B("Sunkost", 0xFFFFFF, 0x0F7A3D, None),
                B("Kicks*", 0xFFFFFF, 0x111111, None),
                B("Interoptik", 0xFFFFFF, 0xD9540F, None),
                B("Brilleland", 0xFFFFFF, 0x0B7A4B, 0xF0A000),
                B("Musti*", 0x4E9A2C, 0xFFFFFF, None),
                B("Baker Hansen", 0xFFFFFF, 0x111111, 0xE4322B),
                B("Ark bokhandel,Ark*", 0xFFFFFF, 0xDE6400, None),
                B("Cubus", 0xFFFFFF, 0x111111, None),
                B("Carlings", 0xFFFFFF, 0x111111, None),
            };
            distinct.Sort((a, b) => b.name.Length.CompareTo(a.name.Length));   // "Obs Bygg" before a shorter name it starts with
        }

        /// <summary>
        /// The chain of a shop: its OSM <c>brand</c> (the first of several, "Volkswagen;Skoda"), else its name when that starts with a name
        /// only the chain has ("Circle K Bjerke", not "Extra leker"); null: not a known chain.
        /// </summary>
        public static ShopBrand Of(string brand, string name)
        {
            if (!string.IsNullOrWhiteSpace(brand) && byName.TryGetValue(brand.Split(';')[0].Trim(), out var b)) return b;
            if (string.IsNullOrWhiteSpace(name)) return null;
            name = name.Trim();
            foreach (var (n, d) in distinct)
                if (name.StartsWith(n, StringComparison.OrdinalIgnoreCase) && (name.Length == n.Length || !char.IsLetterOrDigit(name[n.Length]))) return d;
            return null;
        }
    }
}

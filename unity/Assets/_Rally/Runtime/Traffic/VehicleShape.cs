using Unity.Mathematics;
using UnityEngine;

namespace Rally.Traffic
{
    /// <summary>The surface of one traffic body as formulas of its <see cref="VehicleSheet"/> row; <see cref="VehicleMesh"/> samples it at each
    /// level's stations and <see cref="VehicleSkin"/> places windows and lamps by it. Metres, +Y up, +Z to the nose; x ≥ 0 (the other half is the
    /// mirror image).</summary>
    public sealed class VehicleShape
    {
        public readonly VehicleType T;
        public readonly bool Box, SaloonDeck;
        /// <summary>Half width, sill height, wheel centre height and the wheel arch's radius.</summary>
        public readonly float W, Sill, WheelY, ArchR;
        /// <summary>Windscreen base on the centre line, the roof's front end, its rear end, and the rear screen's or tailgate's base.</summary>
        public readonly float CowlZ, RoofFrontZ, TailRoofZ, TailBaseZ;
        /// <summary>How far the windscreen's base bows back at the pillars.</summary>
        public readonly float ScreenBow;
        /// <summary>How far the shoulder's top edge draws in to the cabin.</summary>
        public float Rim;
        /// <summary>Metres nose and tail move out at a level that leaves the bumper's row out (the length stays the sheet's).</summary>
        public float NoseOut, TailOut;
        readonly float zf, zr, cornerF, cornerR, exponent, tumble;
        readonly float[] arcF = new float[Arcs + 1], arcR = new float[Arcs + 1];
        const int Arcs = 32;

        // By the height between sill (0) and body edge (1): the section (m inside the half width; a shoulder crease at 0.90), and how far nose
        // and tail stand back from the bumper.
        static readonly float2[] Section = { new float2(0, 0.065f), new float2(0.10f, 0.018f), new float2(0.35f, 0.036f), new float2(0.62f, 0.024f), new float2(0.90f, 0f), new float2(1, 0.024f) };
        static readonly float2[] Nose = { new float2(0, 0.07f), new float2(0.10f, 0.02f), new float2(0.35f, 0f), new float2(0.62f, 0.02f), new float2(0.85f, 0.055f), new float2(1, 0.12f) };
        static readonly float2[] Tail = { new float2(0, 0.08f), new float2(0.10f, 0.03f), new float2(0.35f, 0f), new float2(0.62f, 0.035f), new float2(0.85f, 0.04f), new float2(1, 0.055f) };
        static readonly float2[] VanSection = { new float2(0, 0.050f), new float2(0.10f, 0.012f), new float2(0.35f, 0.006f), new float2(0.62f, 0f), new float2(0.85f, 0.004f), new float2(1, 0.010f) };
        static readonly float2[] VanTail = { new float2(0, 0.05f), new float2(0.10f, 0.01f), new float2(0.35f, 0f), new float2(0.62f, 0.020f), new float2(0.85f, 0.024f), new float2(1, 0.028f) };
        const float NoseBack = 0.12f, Flare = 0.008f;

        public VehicleShape(VehicleType t)
        {
            T = t;
            Box = t.Tail == TailKind.Box; SaloonDeck = t.Tail == TailKind.Notch || t.Tail == TailKind.Bed || t.Tail == TailKind.Fastback;
            W = t.Width * 0.5f; Sill = t.Clearance + 0.05f; WheelY = t.WheelRadius; ArchR = t.WheelRadius + 0.05f;
            zf = t.Length * 0.5f; zr = -zf;
            CowlZ = zf - t.BonnetLength; RoofFrontZ = CowlZ - t.ScreenRun; TailRoofZ = RoofFrontZ - t.RoofLength;
            TailBaseZ = t.Tail switch { TailKind.Hatch => zr + 0.10f, TailKind.Estate => zr + 0.09f, TailKind.Fastback => zr + 0.30f, TailKind.Notch => zr + 0.95f, TailKind.Bed => TailRoofZ - 0.10f, _ => zr + 0.036f };
            if (Box) TailRoofZ = zr + 0.075f;
            ScreenBow = 0.17f * (Box ? 0.8f : 1f);
            exponent = t.Square; Rim = Box ? 0.008f : 0.042f; tumble = Box ? 0.07f : t.Height > 1.6f ? 0.17f : 0.19f;
            cornerF = math.min(0.46f, t.FrontOverhang - ArchR - NoseBack - 0.02f);
            cornerR = Box ? 0.08f : t.Tail == TailKind.Bed ? 0.14f : math.min(0.34f, t.RearOverhang - ArchR - 0.09f);
            Table(arcF, true); Table(arcR, false);
        }

        void Table(float[] a, bool front)
        {
            var was = Body(front ? 0 : 2, 0, 0, 0.62f, Sill);
            for (int i = 1; i <= Arcs; i++) { var p = Body(front ? 0 : 2, i / (float)Arcs, 0, 0.62f, Sill); a[i] = a[i - 1] + Vector3.Distance(p, was); was = p; }
        }

        /// <summary>Metres round the nose (or tail) from the centre line to the share <paramref name="xf"/> of the half width.</summary>
        public float Arc(float xf, bool front)
        {
            var a = front ? arcF : arcR; float u = math.saturate(xf) * Arcs; int i = math.min((int)u, Arcs - 1);
            return math.lerp(a[i], a[i + 1], u - i);
        }

        float[] rows = { 0f, 0.10f, 0.35f, 0.62f, 0.90f, 1f };
        float flare = Flare, wide;

        /// <summary>For a coarse level that has these rows only: length and width stay the sheet's, no shoulder rim, no flared arches.</summary>
        public void Coarse(float[] rows)
        {
            this.rows = rows; Rim = 0f; flare = 0f; wide = 1f;
            foreach (float f in rows) wide = math.min(wide, Of(Box ? VanSection : Section, f) + Flare);
            NoseOut = TailOut = 1f;
            foreach (float f in rows) { NoseOut = math.min(NoseOut, Of(Nose, f)); TailOut = math.min(TailOut, Of(Box ? VanTail : Tail, f)); }
        }

        static float Of(float2[] t, float x)
        {
            for (int i = 1; i < t.Length; i++) if (x <= t[i].x) return math.lerp(t[i - 1].y, t[i].y, math.saturate((x - t[i - 1].x) / (t[i].x - t[i - 1].x)));
            return t[t.Length - 1].y;
        }

        /// <summary>The body edge's height at <paramref name="z"/>: the bonnet line rising to the screen, then the belt line.</summary>
        public float DeckY(float z)
        {
            float b = T.BonnetHeight;
            if (z > CowlZ) { float u = math.saturate((zf - z) / T.BonnetLength); return b - T.NoseDrop * math.pow(1f - u, 2.6f); }
            float v = math.saturate((CowlZ - z) / (CowlZ - zr));
            return b + (Box || T.Tail == TailKind.Bed || T.Square > 4.5f ? 0f : 0.05f) * v;
        }

        /// <summary>Bonnet and boot lid: the edge line with a crown across, none at the very nose and tail.</summary>
        public float DeckAt(float x, float z)
        {
            float f = math.saturate(math.min(zf - NoseBack - z, z - zr - 0.05f) / 0.30f), xf = x / W;
            return DeckY(z) + 0.014f + 0.045f * (1f - xf * xf) * f * (2f - f);
        }

        public float EdgeY(int part) => DeckY(part == 0 ? zf : zr);

        /// <summary>The half width at a share of the height between sill and edge.</summary>
        public float HalfWidthAt(float f)
        {
            var t = Box ? VanSection : Section;
            for (int i = 1; i < rows.Length; i++)   // straight between the level's rows, as its triangles are
                if (f <= rows[i]) return W + wide - Flare - math.lerp(Of(t, rows[i - 1]), Of(t, rows[i]), (f - rows[i - 1]) / (rows[i] - rows[i - 1]));
            return W - Flare - Of(t, 1f);
        }

        /// <summary>A point of the lower body: on the nose (part 0) or tail (2) at the share <paramref name="xf"/> of the half width, or on the side
        /// (1) at <paramref name="z"/>; at the share <paramref name="f"/> of the height, never under <paramref name="low"/> (the wheel arch).</summary>
        public Vector3 Body(int part, float xf, float z, float f, float low)
        {
            float back = 0, corner = 0;
            if (part != 1)
            {
                back = Of(part == 0 ? Nose : Box ? VanTail : Tail, f) - (part == 0 ? NoseOut : TailOut);
                corner = part == 0 ? cornerF : cornerR;
                float r = math.pow(math.max(0f, 1f - math.pow(xf, exponent)), 1f / exponent);
                z = part == 0 ? zf - back - corner + corner * r : zr + back + corner - corner * r;
            }
            float top = DeckY(z), y = math.max(math.lerp(Sill, top, f), low);
            f = math.saturate((y - Sill) / (top - Sill));
            float x = HalfWidthAt(f);
            // Overhangs draw in a little; the arches stand out a little.
            float over = math.max(z - T.FrontAxleZ, T.RearAxleZ - z);
            if (over > ArchR && !(Box && z < 0)) x *= 1f - 0.03f * math.saturate((over - ArchR) / 0.4f);
            float zc = z > (T.FrontAxleZ + T.RearAxleZ) * 0.5f ? T.FrontAxleZ : T.RearAxleZ;
            float away = math.length(new float2(z - zc, y - WheelY)) - ArchR;
            x += flare * (1f - math.smoothstep(0.03f, 0.16f, math.abs(away)));
            return new Vector3(part == 1 ? x : x * xf, y, z);
        }

        // ---- The cabin ----

        /// <summary>The roof: arched along the car, crowned across; the sheet's height at its top.</summary>
        public float RoofAt(float x, float z)
        {
            float mid = math.lerp(RoofFrontZ, TailRoofZ, 0.40f), half = z > mid ? RoofFrontZ - mid : mid - TailRoofZ, u = (z - mid) / half;
            float drop = Box ? 0.02f : z > mid ? 0.055f : T.Tail == TailKind.Fastback ? 0.09f : 0.055f;
            float xf = x / CabinHalf(1f);
            return T.Height - drop * u * u - 0.035f * xf * xf;
        }

        /// <summary>The cabin's half width from its base (0) to the roof (1): leaning in, bent more towards the top.</summary>
        public float CabinHalf(float g) => HalfWidthAt(1f) - Rim - (tumble - (Box ? 0.01f : 0.09f)) * math.pow(g, 1.35f);

        float ScreenZ(float g) => math.lerp(CowlZ, RoofFrontZ, g) + 0.10f * g * (1f - g);
        float BackZ(float g) => math.lerp(TailBaseZ, TailRoofZ, Box ? g : math.pow(g, T.Tail == TailKind.Hatch || T.Tail == TailKind.Estate ? 1.5f : 1.15f)) - (T.Tail == TailKind.Fastback ? 0.24f : 0.05f) * g * (1f - g);

        float Y(float x, float z, float g)
        {
            float base_ = DeckY(z), roof = RoofAt(CabinHalf(1f), math.clamp(z, TailRoofZ, RoofFrontZ)) - 0.03f;
            return math.lerp(base_, roof, g);
        }

        Vector3 End(bool front, float xf, float g)
        {
            float x = CabinHalf(g) * xf, bow = (front ? math.lerp(ScreenBow, 0.09f, g) : math.lerp(Box ? 0.02f : 0.12f, Box ? 0.02f : 0.07f, g)) * math.pow(xf, 2.2f);
            float z = front ? ScreenZ(g) - bow : BackZ(g) + bow;
            return new Vector3(x, Y(x, z, g), z);
        }

        /// <summary>A point of the windscreen (or the back) at the share <paramref name="xf"/> of the half width and <paramref name="g"/> of the
        /// height; <paramref name="inset"/> metres in on to the roof.</summary>
        public Vector3 Cabin(bool front, float xf, float g, float inset)
        {
            var p = End(front, xf, g);
            return inset > 0 ? Roof(p, inset * (Box ? 1f : 1.8f), new Vector2(-xf * 0.3f, front ? -1f : 1f)) : p;
        }

        /// <summary>A point of the cabin's side at the share <paramref name="u"/> of the way from the windscreen pillar to the rear one.</summary>
        public Vector3 CabinSide(float u, float g, float inset)
        {
            float z = math.lerp(SideFrontZ(g), SideBackZ(g), u), x = CabinHalf(g);
            var p = new Vector3(x, Y(x, z, g), z);
            return inset > 0 ? Roof(p, inset, new Vector2(-1f, u <= 0 ? -0.5f : u >= 1 ? 0.5f : 0f)) : p;
        }

        public float SideFrontZ(float g) => End(true, 1f, g).z - 0.08f;
        public float SideBackZ(float g) => End(false, 1f, g).z + (Box ? 0.05f : 0.08f);

        /// <summary>The height of the cabin's side at <paramref name="g"/>.</summary>
        public float SideY(float z, float g) => Y(CabinHalf(g), z, g);

        Vector3 Roof(Vector3 p, float inset, Vector2 dir)
        {
            dir.Normalize();
            float x = math.max(0f, p.x + dir.x * inset), z = p.z + dir.y * inset;
            return new Vector3(x, RoofAt(x, z) - (inset < 0.1f ? 0.010f : 0f), z);
        }

        /// <summary>The rear screen lies flat enough to be mapped from above (saloons), else from behind.</summary>
        public bool GlassOnTop => T.Tail == TailKind.Fastback || T.Tail == TailKind.Notch;

        /// <summary>A van with a raised roof: its windscreen and door windows end at <see cref="ScreenTop"/> of the cabin's height.</summary>
        public bool HighRoof => Box && T.Height > 2.2f;
        public float ScreenTop => HighRoof ? 0.58f : 0.95f;

        public float PlateFrontY => Sill + 0.22f;
        public float PlateRearY => Box || T.Tail == TailKind.Bed ? Sill + 0.30f : math.lerp(Sill, EdgeY(2), T.Tail == TailKind.Notch ? 0.60f : 0.66f);
    }
}

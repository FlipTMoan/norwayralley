using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The models of all birds (tasks/plan_20261223_seasonal_birds.md, plan_20261223_common_birds.md), original and built in code: a six-sided body and
    /// a head with its neck, both rounded and painted ring by ring, a bill with its own depth and curve, a tail that is square, forked
    /// or wedged, wings in three panels, and the few marks that name the bird from a car: the bullfinch's red breast under a black
    /// cap, the waxwing's crest and yellow tail band, the puffin's bill, the lapwing's crest and round wings, the curlew's bill, the
    /// swift's sickle, the pin tail of the long-tailed duck. Under 200 vertices each; the same object space as <see cref="BirdMesh"/>.
    /// </summary>
    public static partial class BirdModels
    {
        /// <summary>Paint of a ring or a head: top, upper side, lower side, underneath.</summary>
        readonly struct Coat
        {
            public readonly Color Top, Up, Low, Under;
            public Coat(Color top, Color up, Color low, Color under) { Top = top; Up = up; Low = low; Under = under; }
            public Coat(Color all) : this(all, all, all, all) { }
        }

        /// <summary>A species' build: lengths in body lengths (bill tip to tail tip = 1), wing chords in spans.</summary>
        sealed class Form
        {
            /// <summary>Half length, half width and half height of the body, and where its middle is along z.</summary>
            public float B = 0.27f, W = 0.13f, H = 0.13f, Z = -0.02f;
            /// <summary>How far the breast is lifted when it stands or perches (degrees).</summary>
            public float Pitch = 12f;
            /// <summary>Head: radius, and its centre from the front of the body, standing and in flight (forward, up); neck radius.</summary>
            public float Head = 0.085f, Neck = 0.06f;
            public float2 HeadAt = new float2(0.04f, 0.09f), HeadFly = new float2(0.06f, 0.03f);
            /// <summary>Bill: length, half depth and half width at the base, how far it curves down.</summary>
            public float Bill = 0.07f, BillDeep = 0.02f, BillWide = 0.015f, BillDown = 0.005f;
            public int BillSteps = 1;
            /// <summary>Tail: tip along z, half width at the tip, the middle's extra length (&gt; 0 a wedge, &lt; 0 a fork); a band's length.</summary>
            public float TailZ = -0.5f, TailW = 0.07f, TailMid = 0f, TailBand;
            /// <summary>How far the middle of a long neck is bent forward, and how far the legs trail behind the tail in flight.</summary>
            public float NeckBow, Trail;
            /// <summary>How far the tail is cocked (rise of its tip).</summary>
            public float TailUp;
            /// <summary>Two long thin tail feathers: their extra length.</summary>
            public float Streamer;
            public float Legs = 0.12f;
            /// <summary>Wing: chord at the body, wrist and tip (spans), wrist's place (0..1 of the half span), tip panel's start (0..1), sweep of the tip (spans).</summary>
            public float Chord = 0.24f, Wrist = 0.22f, Tip = 0.06f, WristAt = 0.42f, TipAt = 0.72f, Sweep = 0.1f;
            /// <summary>Crest: length backward and rise.</summary>
            public float CrestBack, CrestUp;
            /// <summary>Two ear tufts: how far they rise over the crown (0: none), in the crest's colour.</summary>
            public float Ears;
            /// <summary>An owl's facial disc: its radius in head radii (0: none) and its bands from the middle out (each to a share of the radius); <see cref="Square"/>: how much its corners stand out;
            /// <see cref="SideBars"/>: the last band only on the sides. With a disc the <see cref="Mark"/> is the eye, on the disc, <see cref="EyeX"/> from its middle, in a ring of <see cref="Shade"/> (alpha 0: none).</summary>
            public float Disc, Square, EyeX = 0.4f;
            public (float to, Color c)[] Bands;
            public bool SideBars;
            public Color Shade;
            /// <summary>Two pale crescents between the eyes, back to back (alpha 0: none), and the black chin with a white bow tie under the disc of the great grey owl.</summary>
            public Color Brow;
            public bool BowTie;
            public Coat Rump, Back, Breast, Front, NeckCoat, Crown, Face;
            public Color BillBase, BillTip, Leg = C(0.2f, 0.17f, 0.15f), Tail, TailEnd, Crest;
            /// <summary>Wing paint: coverts (inner), flight feathers (outer), tip; a bar across the spread wing before the wrist (alpha 0: none); the under side (alpha 0: as above).</summary>
            public Color Inner, Outer, WingTip, Band, Below, BelowTip;
            /// <summary>The closed wing: a bar across it (alpha 0: none).</summary>
            public Color Bar;
            /// <summary>The spread hand of an eagle, a hawk or a crow: how many finger feathers a side (0: none) and how long they are (share of the half span); the wing itself ends before
            /// them, <see cref="Tip"/> wide. <see cref="Round"/>: a rounded end without fingers (owls), as long as this.</summary>
            public int Fingers;
            public float FingerLong = 0.22f, Round;
            /// <summary>Small flecks, pointed forward, and on the wing squares (both sides alike): on what, at which ring and point of it (0 the top, 3 underneath; on the closed wing 0 its upper edge, 2 its lower), half length and half height.</summary>
            public (Part on, float ring, float point, float along, float high)[] Flecks;
            public Color Fleck;
            /// <summary>Two colour bands on the bill before its tip (alpha 0: none).</summary>
            public Color BillBand;
            /// <summary>A mark on the cheek (alpha 0: none): its place from the head's middle (forward, up) and half size, in head radii.</summary>
            public Color Mark;
            public float2 MarkAt;
            public float MarkSize = 0.3f;
        }

        /// <summary>What a fleck sits on.</summary>
        enum Part : byte { Body, Neck, Wing }

        /// <summary>A colour as seen on the screen (sRGB): the shader takes vertex colours as linear light.</summary>
        static Color C(float r, float g, float b) => new Color(math.pow(r, 2.2f), math.pow(g, 2.2f), math.pow(b, 2.2f));

        /// <summary>The dark streaks down an owl's breast.</summary>
        static readonly (Part, float, float, float, float)[] OwlStreaks =
        {
            (Part.Body, 4.3f, 2.3f, 0.028f, 0.009f), (Part.Body, 3.9f, 1.9f, 0.03f, 0.009f), (Part.Body, 3.7f, 2.65f, 0.03f, 0.009f), (Part.Body, 3.2f, 2.2f, 0.03f, 0.009f), (Part.Body, 2.6f, 2.45f, 0.03f, 0.008f),
        };
        static readonly (Part, float, float, float, float)[] ThrushSpots =
        {
            (Part.Body, 4.35f, 2.2f, 0.013f, 0.013f), (Part.Body, 4.3f, 2.75f, 0.013f, 0.013f), (Part.Body, 3.75f, 1.75f, 0.014f, 0.012f), (Part.Body, 3.8f, 2.5f, 0.014f, 0.012f), (Part.Body, 3.3f, 2.05f, 0.014f, 0.012f),
            (Part.Body, 3.2f, 2.65f, 0.014f, 0.012f), (Part.Body, 2.75f, 2.35f, 0.014f, 0.012f), (Part.Body, 2.35f, 2.05f, 0.014f, 0.011f), (Part.Neck, 0.75f, 2.4f, 0.011f, 0.011f),
        };
        /// <summary>The summer divers' white squares in rows over the closed wing and the back, and the white lines on the side of the neck.</summary>
        static readonly (Part, float, float, float, float)[] DiverSquares =
        {
            (Part.Wing, 0.25f, 0.35f, 0.02f, 0.012f), (Part.Wing, 0.55f, 0.35f, 0.02f, 0.012f), (Part.Wing, 0.85f, 0.35f, 0.02f, 0.012f), (Part.Wing, 0.4f, 1.05f, 0.02f, 0.012f), (Part.Wing, 0.7f, 1.05f, 0.02f, 0.012f),
            (Part.Wing, 2.2f, 0.4f, 0.02f, 0.011f), (Part.Wing, 2.45f, 0.4f, 0.018f, 0.01f), (Part.Wing, 2.3f, 1.1f, 0.018f, 0.01f),
            (Part.Neck, 0.85f, 1.3f, 0.045f, 0.008f), (Part.Neck, 0.85f, 1.75f, 0.045f, 0.008f), (Part.Neck, 0.85f, 2.2f, 0.045f, 0.008f),
        };

        static Form Of(BirdSpecies s)
        {
            if (BirdRules.Hen(s) && s != BirdSpecies.MallardHen && s != BirdSpecies.EiderHen) return HenOf(s);   // BirdModels.Hens.cs
            Color black = C(0.05f, 0.05f, 0.06f), white = C(0.93f, 0.93f, 0.92f), dark = C(0.13f, 0.12f, 0.12f);
            switch (s)
            {
                case BirdSpecies.Raven:
                {
                    var gloss = C(0.06f, 0.06f, 0.09f);
                    return new Form
                    {
                        B = 0.25f, W = 0.115f, H = 0.115f, Pitch = 14f, Head = 0.085f, Neck = 0.075f, HeadAt = new float2(0.06f, 0.08f), HeadFly = new float2(0.09f, 0.03f),
                        Bill = 0.12f, BillDeep = 0.035f, BillWide = 0.02f, BillDown = 0.02f, TailZ = -0.44f, TailW = 0.1f, TailMid = 0.09f, Legs = 0.13f,
                        Chord = 0.21f, Wrist = 0.2f, Tip = 0.13f, WristAt = 0.45f, TipAt = 0.64f, Sweep = 0.09f, Fingers = 5, FingerLong = 0.17f,
                        Rump = new Coat(gloss), Back = new Coat(gloss), Breast = new Coat(gloss), Front = new Coat(gloss), NeckCoat = new Coat(black), Crown = new Coat(gloss), Face = new Coat(black),
                        BillBase = C(0.03f, 0.03f, 0.04f), BillTip = C(0.05f, 0.05f, 0.06f), Leg = black, Tail = black, Inner = gloss, Outer = black, WingTip = black,
                    };
                }
                case BirdSpecies.Bullfinch:
                {
                    Color red = C(0.86f, 0.20f, 0.15f), grey = C(0.44f, 0.48f, 0.55f), blueBlack = C(0.04f, 0.04f, 0.07f);
                    return new Form
                    {
                        B = 0.29f, W = 0.18f, H = 0.18f, Pitch = 24f, Head = 0.135f, Neck = 0.13f, HeadAt = new float2(-0.02f, 0.09f), HeadFly = new float2(0.03f, 0.03f),
                        Bill = 0.055f, BillDeep = 0.05f, BillWide = 0.045f, BillDown = 0.02f, TailZ = -0.52f, TailW = 0.07f, TailMid = -0.02f, Legs = 0.1f,
                        Chord = 0.27f, Wrist = 0.24f, Tip = 0.1f, Sweep = 0.1f,
                        Rump = new Coat(white, white, white, white), Back = new Coat(grey, grey, red, red), Breast = new Coat(grey, grey, red, red), Front = new Coat(grey, red, red, red),
                        NeckCoat = new Coat(grey, red, red, red), Crown = new Coat(blueBlack, blueBlack, red, red), Face = new Coat(blueBlack, blueBlack, red, blueBlack),
                        BillBase = blueBlack, BillTip = blueBlack, Tail = blueBlack, Inner = grey, Outer = blueBlack, WingTip = blueBlack, Bar = C(0.85f, 0.85f, 0.86f),
                    };
                }
                case BirdSpecies.Waxwing:
                {
                    Color fawn = C(0.68f, 0.50f, 0.42f), pale = C(0.76f, 0.60f, 0.52f), grey = C(0.50f, 0.47f, 0.47f), rust = C(0.55f, 0.24f, 0.12f), yellow = C(0.98f, 0.82f, 0.10f);
                    return new Form
                    {
                        B = 0.27f, W = 0.145f, H = 0.15f, Pitch = 28f, Head = 0.1f, Neck = 0.095f, HeadAt = new float2(0f, 0.1f), HeadFly = new float2(0.05f, 0.03f),
                        Bill = 0.05f, BillDeep = 0.022f, BillWide = 0.022f, TailZ = -0.5f, TailW = 0.075f, TailBand = 0.07f, Legs = 0.09f, CrestBack = 0.13f, CrestUp = 0.1f, Crest = C(0.72f, 0.46f, 0.36f),
                        Chord = 0.25f, Wrist = 0.2f, Tip = 0.05f, Sweep = 0.14f,
                        Rump = new Coat(grey, grey, rust, rust), Back = new Coat(fawn, fawn, pale, pale), Breast = new Coat(fawn, fawn, pale, pale), Front = new Coat(fawn, pale, pale, pale),
                        NeckCoat = new Coat(fawn, fawn, pale, pale), Crown = new Coat(C(0.72f, 0.46f, 0.36f), C(0.70f, 0.42f, 0.32f), pale, black), Face = new Coat(rust, black, black, black),
                        BillBase = black, BillTip = black, Tail = C(0.2f, 0.19f, 0.2f), TailEnd = yellow, Inner = grey, Outer = C(0.14f, 0.13f, 0.14f), WingTip = C(0.14f, 0.13f, 0.14f), Bar = yellow,
                    };
                }
                case BirdSpecies.SnowBunting:
                {
                    Color buff = C(0.74f, 0.56f, 0.38f), streak = C(0.42f, 0.33f, 0.25f), snow = C(0.95f, 0.94f, 0.92f);
                    return new Form
                    {
                        B = 0.28f, W = 0.155f, H = 0.15f, Pitch = 8f, Head = 0.11f, Neck = 0.105f, HeadAt = new float2(0.01f, 0.08f), HeadFly = new float2(0.04f, 0.02f),
                        Bill = 0.055f, BillDeep = 0.03f, BillWide = 0.026f, BillDown = 0.01f, TailZ = -0.52f, TailW = 0.07f, TailMid = -0.03f, Legs = 0.12f,
                        Chord = 0.24f, Wrist = 0.21f, Tip = 0.08f, WristAt = 0.45f, TipAt = 0.6f, Sweep = 0.12f,
                        Rump = new Coat(streak, snow, snow, snow), Back = new Coat(streak, buff, snow, snow), Breast = new Coat(streak, buff, snow, snow), Front = new Coat(buff, buff, buff, snow),
                        NeckCoat = new Coat(buff, snow, snow, snow), Crown = new Coat(buff, snow, buff, snow), Face = new Coat(buff, snow, snow, snow),
                        BillBase = C(0.9f, 0.66f, 0.2f), BillTip = C(0.6f, 0.42f, 0.14f), Leg = black, Tail = black, Inner = snow, Outer = snow, WingTip = black, Bar = black,
                    };
                }
                case BirdSpecies.LongTailedDuck:
                {
                    Color brown = C(0.12f, 0.09f, 0.08f), pearl = C(0.82f, 0.82f, 0.82f);
                    return new Form
                    {
                        B = 0.24f, W = 0.13f, H = 0.115f, Z = 0.08f, Pitch = 0f, Head = 0.075f, Neck = 0.06f, HeadAt = new float2(-0.03f, 0.14f), HeadFly = new float2(0.06f, 0.03f),
                        Bill = 0.06f, BillDeep = 0.024f, BillWide = 0.022f, TailZ = -0.24f, TailW = 0.045f, Streamer = 0.28f, Legs = 0.1f,
                        Chord = 0.19f, Wrist = 0.16f, Tip = 0.05f, Sweep = 0.12f,
                        Rump = new Coat(brown, brown, white, white), Back = new Coat(brown, pearl, pearl, white), Breast = new Coat(brown, pearl, white, white), Front = new Coat(brown, brown, brown, brown),
                        NeckCoat = new Coat(white), Crown = new Coat(white, white, C(0.35f, 0.24f, 0.2f), white), Face = new Coat(white, pearl, pearl, white),
                        BillBase = brown, BillTip = C(0.88f, 0.5f, 0.5f), Mark = C(0.25f, 0.17f, 0.14f), MarkAt = new float2(-0.3f, -0.2f), MarkSize = 0.5f, Tail = brown, Inner = brown, Outer = brown, WingTip = brown, Bar = pearl,
                    };
                }
                case BirdSpecies.Goldeneye:
                {
                    Color green = C(0.03f, 0.12f, 0.08f);
                    return new Form
                    {
                        B = 0.32f, W = 0.18f, H = 0.15f, Z = -0.05f, Pitch = 0f, Head = 0.115f, Neck = 0.07f, HeadAt = new float2(-0.04f, 0.17f), HeadFly = new float2(0.07f, 0.04f),
                        Bill = 0.075f, BillDeep = 0.03f, BillWide = 0.025f, BillDown = 0.01f, TailZ = -0.5f, TailW = 0.07f, Legs = 0.1f, CrestBack = 0.01f, CrestUp = 0.05f, Crest = green,
                        Chord = 0.18f, Wrist = 0.16f, Tip = 0.05f, Sweep = 0.12f,
                        Rump = new Coat(black, black, C(0.5f, 0.5f, 0.5f), white), Back = new Coat(black, white, white, white), Breast = new Coat(black, white, white, white), Front = new Coat(white),
                        NeckCoat = new Coat(white), Crown = new Coat(green), Face = new Coat(green), Mark = white, MarkAt = new float2(0.62f, -0.12f), MarkSize = 0.36f,
                        BillBase = black, BillTip = black, Leg = C(0.8f, 0.5f, 0.2f), Tail = C(0.25f, 0.25f, 0.27f), Inner = white, Outer = black, WingTip = black, Bar = black,
                    };
                }
                case BirdSpecies.ArcticTern:
                {
                    Color pearl = C(0.72f, 0.74f, 0.77f), blood = C(0.75f, 0.08f, 0.06f);
                    return new Form
                    {
                        B = 0.22f, W = 0.085f, H = 0.085f, Z = 0.1f, Pitch = 0f, Head = 0.065f, Neck = 0.055f, HeadAt = new float2(0f, 0.05f), HeadFly = new float2(0.05f, 0.015f),
                        Bill = 0.1f, BillDeep = 0.015f, BillWide = 0.012f, BillDown = 0.01f, TailZ = -0.3f, TailW = 0.09f, TailMid = -0.16f, Streamer = 0.2f, Legs = 0.05f,
                        Chord = 0.135f, Wrist = 0.12f, Tip = 0.02f, WristAt = 0.42f, TipAt = 0.72f, Sweep = 0.17f,
                        Rump = new Coat(white), Back = new Coat(pearl, pearl, white, white), Breast = new Coat(pearl, pearl, pearl, pearl), Front = new Coat(pearl, white, white, pearl),
                        NeckCoat = new Coat(black, white, white, white), Crown = new Coat(black, black, white, white), Face = new Coat(black, black, white, white),
                        BillBase = blood, BillTip = blood, Leg = blood, Tail = white, Inner = pearl, Outer = C(0.8f, 0.81f, 0.83f), WingTip = C(0.62f, 0.63f, 0.66f), Below = white, BelowTip = C(0.6f, 0.6f, 0.62f),
                    };
                }
                case BirdSpecies.Puffin:
                {
                    Color orange = C(0.95f, 0.38f, 0.08f), slate = C(0.3f, 0.34f, 0.42f), ash = C(0.80f, 0.80f, 0.80f);
                    return new Form
                    {
                        B = 0.32f, W = 0.18f, H = 0.17f, Z = -0.06f, Pitch = 4f, Head = 0.14f, Neck = 0.12f, HeadAt = new float2(-0.05f, 0.17f), HeadFly = new float2(0.04f, 0.03f),
                        Bill = 0.14f, BillDeep = 0.1f, BillWide = 0.03f, BillDown = 0.05f, BillSteps = 2, TailZ = -0.46f, TailW = 0.07f, Legs = 0.1f,
                        Chord = 0.17f, Wrist = 0.15f, Tip = 0.06f, Sweep = 0.1f,
                        Rump = new Coat(black, black, white, white), Back = new Coat(black, black, white, white), Breast = new Coat(black, black, white, white), Front = new Coat(black, black, black, white),
                        NeckCoat = new Coat(black), Crown = new Coat(black, ash, ash, black), Face = new Coat(black, ash, ash, black),
                        BillBase = slate, BillBand = C(0.97f, 0.85f, 0.35f), BillTip = C(0.93f, 0.30f, 0.08f), Mark = C(0.98f, 0.66f, 0.12f), MarkAt = new float2(0.8f, -0.42f), MarkSize = 0.2f, Leg = orange, Tail = black, Inner = black, Outer = black, WingTip = black, Below = C(0.45f, 0.44f, 0.44f), BelowTip = C(0.3f, 0.3f, 0.3f),
                    };
                }
                case BirdSpecies.Kittiwake:
                {
                    Color grey = C(0.56f, 0.60f, 0.66f);
                    return new Form
                    {
                        B = 0.28f, W = 0.12f, H = 0.12f, Z = 0f, Pitch = 2f, Head = 0.09f, Neck = 0.08f, HeadAt = new float2(0f, 0.09f), HeadFly = new float2(0.06f, 0.02f),
                        Bill = 0.085f, BillDeep = 0.018f, BillWide = 0.014f, BillDown = 0.015f, TailZ = -0.5f, TailW = 0.1f, TailMid = -0.05f, Legs = 0.08f,
                        Chord = 0.15f, Wrist = 0.135f, Tip = 0.035f, WristAt = 0.42f, TipAt = 0.8f, Sweep = 0.14f,
                        Rump = new Coat(white), Back = new Coat(grey, grey, white, white), Breast = new Coat(grey, grey, white, white), Front = new Coat(white), NeckCoat = new Coat(white), Crown = new Coat(white), Face = new Coat(white),
                        BillBase = C(0.88f, 0.82f, 0.25f), BillTip = C(0.88f, 0.82f, 0.25f), Leg = black, Tail = white, Inner = grey, Outer = C(0.72f, 0.75f, 0.79f), WingTip = black, Below = white, BelowTip = black, Bar = default,
                    };
                }
                case BirdSpecies.Starling:
                {
                    Color oil = C(0.07f, 0.08f, 0.11f), sheen = C(0.09f, 0.14f, 0.12f), violet = C(0.12f, 0.07f, 0.15f);
                    return new Form
                    {
                        B = 0.28f, W = 0.13f, H = 0.14f, Pitch = 16f, Head = 0.09f, Neck = 0.09f, HeadAt = new float2(0.02f, 0.08f), HeadFly = new float2(0.06f, 0.02f),
                        Bill = 0.12f, BillDeep = 0.018f, BillWide = 0.016f, BillDown = 0.01f, TailZ = -0.44f, TailW = 0.065f, Legs = 0.14f,
                        Chord = 0.26f, Wrist = 0.2f, Tip = 0.03f, WristAt = 0.36f, TipAt = 0.7f, Sweep = 0.14f,
                        Rump = new Coat(oil), Back = new Coat(oil, sheen, sheen, oil), Breast = new Coat(oil, sheen, violet, oil), Front = new Coat(violet), NeckCoat = new Coat(violet), Crown = new Coat(oil), Face = new Coat(oil),
                        BillBase = C(0.55f, 0.52f, 0.4f), BillTip = C(0.96f, 0.82f, 0.2f), Leg = C(0.6f, 0.3f, 0.22f), Tail = C(0.12f, 0.1f, 0.09f), Inner = oil, Outer = C(0.15f, 0.12f, 0.1f), WingTip = C(0.12f, 0.1f, 0.09f),
                    };
                }
                case BirdSpecies.Lapwing:
                {
                    Color green = C(0.09f, 0.20f, 0.15f), plum = C(0.22f, 0.12f, 0.18f), rust = C(0.78f, 0.42f, 0.18f);
                    return new Form
                    {
                        B = 0.3f, W = 0.135f, H = 0.135f, Pitch = 6f, Head = 0.095f, Neck = 0.075f, HeadAt = new float2(0.01f, 0.11f), HeadFly = new float2(0.06f, 0.03f),
                        Bill = 0.075f, BillDeep = 0.014f, BillWide = 0.012f, TailZ = -0.48f, TailW = 0.1f, TailBand = 0.08f, Legs = 0.24f, CrestBack = 0.24f, CrestUp = 0.15f, Crest = black,
                        Chord = 0.26f, Wrist = 0.27f, Tip = 0.19f, WristAt = 0.42f, TipAt = 0.86f, Sweep = 0.03f,
                        Rump = new Coat(white, white, rust, rust), Back = new Coat(green, green, white, white), Breast = new Coat(green, green, white, white), Front = new Coat(plum, black, black, black),
                        NeckCoat = new Coat(black, white, black, black), Crown = new Coat(black, white, white, black), Face = new Coat(black, black, white, black),
                        BillBase = black, BillTip = black, Leg = C(0.6f, 0.3f, 0.28f), Tail = white, TailEnd = black, Inner = green, Outer = black, WingTip = white, Below = white, BelowTip = black, Bar = plum,
                    };
                }
                case BirdSpecies.Curlew:
                {
                    Color brown = C(0.45f, 0.35f, 0.24f), buff = C(0.66f, 0.55f, 0.40f), mottle = C(0.33f, 0.25f, 0.17f);
                    return new Form
                    {
                        B = 0.23f, W = 0.1f, H = 0.105f, Z = -0.07f, Pitch = 8f, Head = 0.055f, Neck = 0.035f, HeadAt = new float2(0.04f, 0.17f), HeadFly = new float2(0.07f, 0.03f),
                        Bill = 0.25f, BillDeep = 0.013f, BillWide = 0.01f, BillDown = 0.1f, BillSteps = 4, TailZ = -0.42f, TailW = 0.06f, Legs = 0.26f,
                        Chord = 0.19f, Wrist = 0.17f, Tip = 0.05f, Sweep = 0.12f,
                        Rump = new Coat(white, white, buff, white), Back = new Coat(mottle, brown, buff, white), Breast = new Coat(mottle, brown, buff, buff), Front = new Coat(brown, buff, buff, buff),
                        NeckCoat = new Coat(brown, buff, buff, buff), Crown = new Coat(mottle, brown, buff, white), Face = new Coat(mottle, buff, buff, white),
                        BillBase = C(0.6f, 0.4f, 0.34f), BillTip = C(0.14f, 0.11f, 0.1f), Leg = C(0.45f, 0.48f, 0.5f), Tail = C(0.62f, 0.55f, 0.44f), Inner = brown, Outer = dark, WingTip = dark, Below = C(0.82f, 0.78f, 0.7f), BelowTip = C(0.5f, 0.46f, 0.4f), Bar = mottle,
                    };
                }
                case BirdSpecies.Redwing:
                {
                    Color brown = C(0.33f, 0.24f, 0.16f), cream = C(0.90f, 0.84f, 0.68f), rust = C(0.72f, 0.26f, 0.12f), spot = C(0.66f, 0.56f, 0.42f);
                    return new Form
                    {
                        B = 0.28f, W = 0.13f, H = 0.135f, Pitch = 18f, Head = 0.09f, Neck = 0.085f, HeadAt = new float2(0.02f, 0.08f), HeadFly = new float2(0.05f, 0.02f),
                        Bill = 0.075f, BillDeep = 0.018f, BillWide = 0.015f, TailZ = -0.52f, TailW = 0.07f, Legs = 0.15f,
                        Chord = 0.25f, Wrist = 0.21f, Tip = 0.07f, Sweep = 0.11f,
                        Rump = new Coat(brown, brown, white, white), Back = new Coat(brown, brown, rust, white), Breast = new Coat(brown, brown, rust, spot), Front = new Coat(brown, spot, spot, spot),
                        NeckCoat = new Coat(brown, brown, spot, cream), Crown = new Coat(brown, cream, brown, cream), Face = new Coat(brown, cream, brown, cream),
                        BillBase = C(0.85f, 0.7f, 0.25f), BillTip = dark, Leg = C(0.6f, 0.45f, 0.35f), Tail = brown, Inner = brown, Outer = C(0.28f, 0.2f, 0.14f), WingTip = C(0.24f, 0.18f, 0.13f), Below = rust, BelowTip = C(0.55f, 0.48f, 0.4f),
                    };
                }
                case BirdSpecies.Swift:
                {
                    Color soot = C(0.10f, 0.085f, 0.075f), throat = C(0.55f, 0.53f, 0.5f);
                    return new Form
                    {
                        B = 0.27f, W = 0.1f, H = 0.095f, Z = 0.06f, Pitch = 0f, Head = 0.085f, Neck = 0.09f, HeadAt = new float2(0.03f, 0.01f), HeadFly = new float2(0.03f, 0.01f),
                        Bill = 0.03f, BillDeep = 0.012f, BillWide = 0.02f, TailZ = -0.5f, TailW = 0.075f, TailMid = -0.12f, Legs = 0.05f,
                        Chord = 0.13f, Wrist = 0.12f, Tip = 0.015f, WristAt = 0.3f, TipAt = 0.65f, Sweep = 0.27f,
                        Rump = new Coat(soot), Back = new Coat(soot), Breast = new Coat(soot), Front = new Coat(soot), NeckCoat = new Coat(soot, soot, soot, throat), Crown = new Coat(soot, soot, soot, throat), Face = new Coat(soot),
                        BillBase = black, BillTip = black, Tail = soot, Inner = soot, Outer = C(0.08f, 0.07f, 0.065f), WingTip = C(0.07f, 0.06f, 0.055f),
                    };
                }
                case BirdSpecies.BlackThroatedDiver:
                {
                    Color ash = C(0.66f, 0.68f, 0.71f);
                    return new Form
                    {
                        B = 0.34f, W = 0.125f, H = 0.09f, Z = -0.12f, Pitch = 0f, Head = 0.062f, Neck = 0.05f, HeadAt = new float2(-0.02f, 0.17f), HeadFly = new float2(0.13f, 0.0f),
                        Bill = 0.115f, BillDeep = 0.018f, BillWide = 0.012f, BillDown = 0.01f, TailZ = -0.49f, TailW = 0.04f, Legs = 0.12f,
                        Chord = 0.14f, Wrist = 0.13f, Tip = 0.04f, Sweep = 0.12f,
                        Rump = new Coat(black, black, white, white), Back = new Coat(black, black, black, white), Breast = new Coat(black, black, white, white), Front = new Coat(black, white, white, white),
                        NeckCoat = new Coat(ash, black, black, black), Crown = new Coat(ash, ash, ash, black), Face = new Coat(ash, ash, ash, black),
                        BillBase = black, BillTip = black, Tail = black, Inner = black, Outer = black, WingTip = black, Below = white, BelowTip = C(0.4f, 0.4f, 0.4f), Fleck = white, Flecks = DiverSquares,
                    };
                }
                case BirdSpecies.Mallard:
                case BirdSpecies.MallardHen:
                {
                    bool hen = s == BirdSpecies.MallardHen;
                    Color bottle = C(0.04f, 0.27f, 0.13f), chest = C(0.30f, 0.15f, 0.10f), pearl = C(0.66f, 0.66f, 0.64f), back = C(0.42f, 0.38f, 0.34f), straw = C(0.55f, 0.43f, 0.28f), umber = C(0.33f, 0.24f, 0.15f), blue = C(0.12f, 0.18f, 0.52f);
                    return new Form
                    {
                        B = 0.32f, W = 0.15f, H = 0.13f, Z = -0.06f, Pitch = 3f, Head = 0.083f, Neck = 0.058f, HeadAt = new float2(-0.01f, 0.17f), HeadFly = new float2(0.12f, 0.03f),
                        Bill = 0.095f, BillDeep = 0.022f, BillWide = 0.028f, BillDown = 0.012f, TailZ = -0.48f, TailW = 0.07f, Legs = 0.1f,
                        Chord = 0.18f, Wrist = 0.16f, Tip = 0.05f, Sweep = 0.12f,
                        Rump = hen ? new Coat(umber, straw, straw, straw) : new Coat(black), Back = hen ? new Coat(umber, umber, straw, straw) : new Coat(back, pearl, pearl, pearl), Breast = hen ? new Coat(umber, straw, straw, straw) : new Coat(back, pearl, pearl, pearl),
                        Front = hen ? new Coat(straw) : new Coat(chest), NeckCoat = hen ? new Coat(umber, straw, straw, straw) : new Coat(white, white, chest, chest), Crown = hen ? new Coat(umber, umber, straw, straw) : new Coat(bottle), Face = hen ? new Coat(umber, straw, straw, straw) : new Coat(bottle),
                        BillBase = hen ? C(0.70f, 0.45f, 0.2f) : C(0.85f, 0.78f, 0.2f), BillTip = hen ? C(0.45f, 0.32f, 0.2f) : C(0.8f, 0.75f, 0.25f), Leg = C(0.9f, 0.45f, 0.15f), Tail = hen ? straw : white,
                        Inner = hen ? umber : back, Outer = hen ? umber : back, WingTip = hen ? umber : back, Bar = blue, Below = C(0.8f, 0.8f, 0.78f), BelowTip = C(0.55f, 0.53f, 0.5f),
                    };
                }
                case BirdSpecies.Eider:
                case BirdSpecies.EiderHen:
                {
                    bool hen = s == BirdSpecies.EiderHen;
                    Color umber = C(0.32f, 0.22f, 0.14f), bark = C(0.23f, 0.16f, 0.10f), moss = C(0.62f, 0.76f, 0.58f), blush = C(0.93f, 0.87f, 0.80f), olive = C(0.52f, 0.56f, 0.42f);
                    return new Form
                    {
                        B = 0.33f, W = 0.18f, H = 0.145f, Z = -0.06f, Pitch = 2f, Head = 0.088f, Neck = 0.075f, HeadAt = new float2(-0.02f, 0.15f), HeadFly = new float2(0.1f, 0.02f),
                        Bill = 0.105f, BillDeep = 0.042f, BillWide = 0.026f, BillDown = 0.03f, TailZ = -0.48f, TailW = 0.07f, Legs = 0.1f,
                        Chord = 0.17f, Wrist = 0.15f, Tip = 0.05f, Sweep = 0.11f,
                        Rump = hen ? new Coat(bark, umber, umber, umber) : new Coat(black), Back = hen ? new Coat(bark, umber, umber, bark) : new Coat(white, white, black, black), Breast = hen ? new Coat(bark, umber, umber, bark) : new Coat(white, white, black, black),
                        Front = hen ? new Coat(umber) : new Coat(blush), NeckCoat = hen ? new Coat(umber) : new Coat(moss, white, white, white), Crown = hen ? new Coat(bark, umber, umber, umber) : new Coat(black, black, white, white), Face = hen ? new Coat(bark, umber, umber, umber) : new Coat(black, black, white, white),
                        BillBase = hen ? C(0.36f, 0.38f, 0.32f) : olive, BillTip = hen ? C(0.3f, 0.32f, 0.28f) : olive, Tail = hen ? bark : black,
                        Inner = hen ? umber : white, Outer = hen ? bark : black, WingTip = hen ? bark : black, Bar = hen ? C(0.62f, 0.58f, 0.52f) : default,
                    };
                }
                case BirdSpecies.WillowWarbler:
                    return Small(C(0.42f, 0.45f, 0.28f), C(0.8f, 0.78f, 0.52f), C(0.84f, 0.8f, 0.5f), C(0.92f, 0.9f, 0.78f), C(0.42f, 0.45f, 0.28f), C(0.78f, 0.74f, 0.46f), C(0.36f, 0.37f, 0.25f), C(0.36f, 0.37f, 0.25f), C(0.45f, 0.36f, 0.26f), f => { f.W = 0.115f; f.H = 0.12f; f.Head = 0.095f; f.Bill = 0.075f; });
                case BirdSpecies.Brambling:
                    return Small(C(0.16f, 0.14f, 0.13f), C(0.9f, 0.55f, 0.28f), C(0.93f, 0.5f, 0.18f), white, C(0.09f, 0.08f, 0.09f), C(0.09f, 0.08f, 0.09f), C(0.12f, 0.11f, 0.11f), black, C(0.92f, 0.75f, 0.25f), f => { f.Inner = C(0.93f, 0.50f, 0.18f); f.Bar = white; f.Band = white; f.Rump = new Coat(white); f.BillDeep = 0.035f; f.TailMid = -0.03f; });
                case BirdSpecies.MeadowPipit:
                    return Small(C(0.42f, 0.37f, 0.24f), C(0.76f, 0.68f, 0.48f), C(0.8f, 0.71f, 0.5f), C(0.9f, 0.87f, 0.76f), C(0.38f, 0.33f, 0.22f), C(0.7f, 0.62f, 0.44f), C(0.32f, 0.27f, 0.18f), C(0.24f, 0.2f, 0.15f), C(0.4f, 0.3f, 0.22f), f => { f.W = 0.115f; f.H = 0.12f; f.Pitch = 11f; f.Legs = 0.14f; f.Leg = C(0.8f, 0.55f, 0.45f); f.TailZ = -0.54f; });
                case BirdSpecies.Robin:
                    return Small(C(0.42f, 0.36f, 0.25f), C(0.68f, 0.62f, 0.52f), C(0.9f, 0.4f, 0.12f), C(0.9f, 0.87f, 0.8f), C(0.42f, 0.36f, 0.25f), C(0.9f, 0.4f, 0.12f), C(0.38f, 0.32f, 0.22f), C(0.38f, 0.31f, 0.21f), C(0.16f, 0.13f, 0.11f), f => { f.W = 0.165f; f.H = 0.17f; f.Head = 0.13f; f.Legs = 0.17f; f.Pitch = 22f; f.TailZ = -0.48f; });
                case BirdSpecies.Blackbird:
                    return Small(C(0.07f, 0.07f, 0.08f), C(0.07f, 0.07f, 0.08f), C(0.07f, 0.07f, 0.08f), C(0.07f, 0.07f, 0.08f), C(0.06f, 0.06f, 0.07f), C(0.06f, 0.06f, 0.07f), C(0.08f, 0.07f, 0.07f), C(0.06f, 0.06f, 0.06f), C(0.96f, 0.62f, 0.1f), f => { f.Head = 0.085f; f.Neck = 0.075f; f.Bill = 0.095f; f.Pitch = 12f; f.TailZ = -0.56f; f.Legs = 0.13f; f.W = 0.125f; f.H = 0.13f; });
                case BirdSpecies.Siskin:
                    return Small(C(0.46f, 0.52f, 0.2f), C(0.82f, 0.84f, 0.42f), C(0.84f, 0.82f, 0.16f), white, C(0.07f, 0.07f, 0.07f), C(0.8f, 0.79f, 0.18f), C(0.1f, 0.11f, 0.09f), C(0.12f, 0.13f, 0.1f), C(0.62f, 0.55f, 0.45f), f => { f.Bar = C(0.92f, 0.85f, 0.15f); f.Band = C(0.92f, 0.85f, 0.15f); f.Rump = new Coat(C(0.84f, 0.82f, 0.16f), C(0.84f, 0.82f, 0.16f), white, white); f.TailMid = -0.04f; });
                case BirdSpecies.Redpoll:
                    return Small(C(0.48f, 0.4f, 0.31f), C(0.78f, 0.7f, 0.62f), C(0.88f, 0.52f, 0.5f), C(0.93f, 0.91f, 0.88f), C(0.82f, 0.1f, 0.13f), C(0.62f, 0.52f, 0.42f), C(0.3f, 0.25f, 0.2f), C(0.24f, 0.2f, 0.17f), C(0.85f, 0.72f, 0.3f), f => { f.Face = new Coat(C(0.82f, 0.10f, 0.13f), C(0.62f, 0.52f, 0.42f), C(0.62f, 0.52f, 0.42f), black); f.Bar = C(0.85f, 0.78f, 0.70f); f.TailMid = -0.05f; });
                case BirdSpecies.SongThrush:
                    return Small(C(0.45f, 0.35f, 0.23f), C(0.8f, 0.64f, 0.38f), C(0.74f, 0.6f, 0.36f), C(0.93f, 0.9f, 0.82f), C(0.45f, 0.35f, 0.23f), C(0.66f, 0.54f, 0.36f), C(0.42f, 0.32f, 0.21f), C(0.42f, 0.32f, 0.21f), C(0.55f, 0.42f, 0.25f), f => { f.Head = 0.09f; f.Neck = 0.08f; f.Bill = 0.085f; f.Pitch = 20f; f.TailZ = -0.5f; f.Legs = 0.15f; f.Leg = C(0.8f, 0.6f, 0.5f); f.W = 0.135f; f.H = 0.14f; f.Fleck = C(0.2f, 0.13f, 0.08f); f.Flecks = ThrushSpots; f.Below = C(0.85f, 0.62f, 0.32f); f.BelowTip = C(0.6f, 0.52f, 0.42f); });
                case BirdSpecies.Goldcrest:
                    return Small(C(0.46f, 0.5f, 0.3f), C(0.74f, 0.72f, 0.58f), C(0.78f, 0.76f, 0.64f), C(0.84f, 0.82f, 0.72f), C(0.98f, 0.72f, 0.08f), C(0.72f, 0.72f, 0.62f), C(0.24f, 0.25f, 0.18f), C(0.32f, 0.34f, 0.22f), C(0.1f, 0.09f, 0.08f), f => { f.Crown = new Coat(C(0.98f, 0.72f, 0.08f), C(0.10f, 0.10f, 0.08f), C(0.72f, 0.72f, 0.62f), C(0.78f, 0.76f, 0.64f)); f.W = 0.175f; f.H = 0.175f; f.Head = 0.14f; f.B = 0.29f; f.TailZ = -0.46f; f.Bar = white; f.Bill = 0.06f; f.Legs = 0.15f; });
                case BirdSpecies.WillowTit:
                    return Small(C(0.52f, 0.46f, 0.39f), C(0.8f, 0.71f, 0.6f), C(0.86f, 0.82f, 0.76f), C(0.9f, 0.87f, 0.82f), C(0.06f, 0.05f, 0.05f), C(0.93f, 0.92f, 0.9f), C(0.42f, 0.39f, 0.36f), C(0.38f, 0.35f, 0.33f), black, f => { f.Face = new Coat(black, black, white, black); f.Crown = new Coat(black, black, white, black); f.NeckCoat = new Coat(black, white, white, C(0.86f, 0.82f, 0.76f)); f.W = 0.155f; f.H = 0.155f; f.Head = 0.125f; f.TailZ = -0.53f; });
                case BirdSpecies.BlueTit:
                    return Small(C(0.46f, 0.56f, 0.34f), C(0.92f, 0.82f, 0.24f), C(0.94f, 0.84f, 0.22f), C(0.92f, 0.85f, 0.4f), C(0.2f, 0.42f, 0.8f), white, C(0.24f, 0.42f, 0.7f), C(0.26f, 0.44f, 0.72f), C(0.12f, 0.12f, 0.14f), f => { f.Face = new Coat(C(0.20f, 0.42f, 0.80f), white, white, C(0.10f, 0.14f, 0.30f)); f.Crown = new Coat(C(0.20f, 0.42f, 0.80f), C(0.20f, 0.42f, 0.80f), white, C(0.10f, 0.14f, 0.30f)); f.W = 0.16f; f.H = 0.16f; f.Head = 0.13f; f.Bar = white; f.Bill = 0.045f; });
                case BirdSpecies.Dunnock:
                    return Small(C(0.4f, 0.27f, 0.16f), C(0.56f, 0.42f, 0.3f), C(0.44f, 0.46f, 0.5f), C(0.66f, 0.64f, 0.62f), C(0.42f, 0.4f, 0.38f), C(0.44f, 0.46f, 0.5f), C(0.34f, 0.22f, 0.13f), C(0.3f, 0.22f, 0.16f), C(0.14f, 0.12f, 0.11f), f => { f.Pitch = 8f; f.Bill = 0.07f; f.Leg = C(0.75f, 0.45f, 0.35f); });
                case BirdSpecies.Wren:
                    return Small(C(0.44f, 0.28f, 0.15f), C(0.62f, 0.44f, 0.28f), C(0.68f, 0.52f, 0.36f), C(0.6f, 0.44f, 0.3f), C(0.4f, 0.26f, 0.14f), C(0.72f, 0.58f, 0.42f), C(0.38f, 0.23f, 0.12f), C(0.4f, 0.25f, 0.13f), C(0.35f, 0.24f, 0.16f), f => { f.W = 0.19f; f.H = 0.18f; f.B = 0.3f; f.Head = 0.14f; f.Neck = 0.14f; f.Pitch = 2f; f.TailZ = -0.4f; f.TailUp = 0.26f; f.Bill = 0.11f; f.Legs = 0.17f; f.Leg = C(0.7f, 0.5f, 0.38f); });
                case BirdSpecies.PiedFlycatcher:
                    return Small(black, white, white, white, black, black, black, black, black, f => { f.Bar = white; f.Band = white; f.Crown = new Coat(black, black, black, white); f.Face = new Coat(black, black, white, white); f.Pitch = 30f; f.Bill = 0.055f; });
                case BirdSpecies.Redstart:
                    return Small(C(0.46f, 0.49f, 0.54f), C(0.9f, 0.42f, 0.12f), C(0.92f, 0.42f, 0.1f), C(0.92f, 0.8f, 0.62f), C(0.62f, 0.65f, 0.7f), black, C(0.36f, 0.3f, 0.25f), C(0.84f, 0.34f, 0.08f), black, f => { f.Crown = new Coat(C(0.62f, 0.65f, 0.70f), black, black, black); f.Face = new Coat(white, black, black, black); f.Rump = new Coat(C(0.84f, 0.34f, 0.08f)); f.Pitch = 28f; f.TailZ = -0.54f; f.Legs = 0.15f; });
                case BirdSpecies.Wheatear:
                    return Small(C(0.58f, 0.62f, 0.68f), C(0.92f, 0.76f, 0.54f), C(0.92f, 0.72f, 0.46f), C(0.94f, 0.9f, 0.84f), C(0.58f, 0.62f, 0.68f), black, black, white, black, f => { f.Face = new Coat(C(0.58f, 0.62f, 0.68f), black, C(0.92f, 0.76f, 0.54f), C(0.92f, 0.72f, 0.46f)); f.Rump = new Coat(white); f.TailEnd = black; f.TailBand = 0.09f; f.TailZ = -0.47f; f.Pitch = 30f; f.Legs = 0.22f; f.Bill = 0.09f; });
                case BirdSpecies.Bluethroat:
                    return Small(C(0.42f, 0.36f, 0.28f), C(0.7f, 0.64f, 0.54f), C(0.1f, 0.3f, 0.82f), C(0.92f, 0.89f, 0.82f), C(0.4f, 0.34f, 0.26f), C(0.8f, 0.74f, 0.62f), C(0.36f, 0.3f, 0.23f), C(0.24f, 0.18f, 0.14f), C(0.16f, 0.13f, 0.11f), f => { f.Front = new Coat(C(0.42f, 0.36f, 0.28f), C(0.10f, 0.30f, 0.82f), C(0.10f, 0.30f, 0.82f), C(0.10f, 0.30f, 0.82f)); f.Breast = new Coat(C(0.42f, 0.36f, 0.28f), C(0.42f, 0.36f, 0.28f), C(0.82f, 0.36f, 0.12f), C(0.82f, 0.36f, 0.12f)); f.NeckCoat = new Coat(C(0.42f, 0.36f, 0.28f), C(0.10f, 0.30f, 0.82f), C(0.10f, 0.30f, 0.82f), C(0.10f, 0.30f, 0.82f)); f.Rump = new Coat(C(0.42f, 0.36f, 0.28f), C(0.78f, 0.36f, 0.14f), white, white); f.Pitch = 28f; f.Legs = 0.2f; });
                case BirdSpecies.Greenfinch:
                    return Small(C(0.48f, 0.54f, 0.24f), C(0.62f, 0.66f, 0.3f), C(0.62f, 0.66f, 0.24f), C(0.76f, 0.76f, 0.4f), C(0.5f, 0.55f, 0.26f), C(0.55f, 0.6f, 0.3f), C(0.36f, 0.38f, 0.3f), C(0.26f, 0.27f, 0.2f), C(0.9f, 0.78f, 0.68f), f => { f.W = 0.165f; f.H = 0.165f; f.Head = 0.13f; f.BillDeep = 0.048f; f.BillWide = 0.042f; f.Bill = 0.075f; f.Bar = C(0.95f, 0.84f, 0.15f); f.Band = C(0.95f, 0.84f, 0.15f); f.TailMid = -0.04f; });
                case BirdSpecies.Yellowhammer:
                    return Small(C(0.5f, 0.33f, 0.18f), C(0.8f, 0.66f, 0.24f), C(0.92f, 0.8f, 0.16f), C(0.93f, 0.84f, 0.3f), C(0.95f, 0.85f, 0.18f), C(0.95f, 0.85f, 0.18f), C(0.36f, 0.24f, 0.14f), C(0.26f, 0.19f, 0.14f), C(0.5f, 0.52f, 0.58f), f => { f.Rump = new Coat(C(0.66f, 0.34f, 0.15f), C(0.66f, 0.34f, 0.15f), C(0.93f, 0.84f, 0.30f), C(0.93f, 0.84f, 0.30f)); f.TailZ = -0.56f; f.TailMid = -0.05f; f.W = 0.13f; f.BillDeep = 0.03f; f.Pitch = 18f; });
                case BirdSpecies.HouseMartin:
                    return Small(C(0.07f, 0.09f, 0.24f), white, white, white, C(0.07f, 0.09f, 0.24f), C(0.07f, 0.09f, 0.24f), C(0.09f, 0.09f, 0.13f), C(0.07f, 0.08f, 0.16f), black, f => { f.Face = new Coat(C(0.07f, 0.09f, 0.24f), C(0.07f, 0.09f, 0.24f), white, white); f.Rump = new Coat(white); f.W = 0.12f; f.H = 0.12f; f.Head = 0.105f; f.Bill = 0.035f; f.BillWide = 0.02f; f.Pitch = 0f; f.TailMid = -0.09f; f.TailZ = -0.5f; f.Legs = 0.06f; f.Leg = white; f.Chord = 0.17f; f.Wrist = 0.14f; f.Tip = 0.025f; f.WristAt = 0.34f; f.Sweep = 0.2f; f.Below = C(0.55f, 0.53f, 0.52f); f.BelowTip = C(0.25f, 0.24f, 0.25f); });
                case BirdSpecies.CommonSandpiper:
                {
                    Color brown = C(0.42f, 0.36f, 0.25f);
                    return new Form
                    {
                        B = 0.26f, W = 0.105f, H = 0.105f, Z = -0.03f, Pitch = 4f, Head = 0.075f, Neck = 0.055f, HeadAt = new float2(0.03f, 0.09f), HeadFly = new float2(0.07f, 0.02f),
                        Bill = 0.125f, BillDeep = 0.012f, BillWide = 0.01f, TailZ = -0.5f, TailW = 0.05f, TailMid = 0.03f, Legs = 0.19f,
                        Chord = 0.2f, Wrist = 0.18f, Tip = 0.05f, Sweep = 0.13f,
                        Rump = new Coat(brown, brown, white, white), Back = new Coat(brown, brown, white, white), Breast = new Coat(brown, white, white, white), Front = new Coat(brown, C(0.6f, 0.54f, 0.44f), C(0.66f, 0.6f, 0.5f), white),
                        NeckCoat = new Coat(brown, C(0.6f, 0.54f, 0.44f), C(0.7f, 0.65f, 0.56f), white), Crown = new Coat(brown, brown, C(0.7f, 0.65f, 0.56f), white), Face = new Coat(brown, white, C(0.6f, 0.54f, 0.44f), white),
                        BillBase = C(0.4f, 0.36f, 0.28f), BillTip = dark, Leg = C(0.55f, 0.56f, 0.38f), Tail = brown, Inner = brown, Outer = C(0.3f, 0.25f, 0.18f), WingTip = C(0.26f, 0.22f, 0.16f), Band = white, Below = white, BelowTip = C(0.45f, 0.42f, 0.36f),
                    };
                }
                case BirdSpecies.WoodPigeon:
                {
                    Color blue = C(0.53f, 0.57f, 0.64f), rose = C(0.68f, 0.52f, 0.54f), slate = C(0.45f, 0.48f, 0.54f);
                    return new Form
                    {
                        B = 0.3f, W = 0.155f, H = 0.15f, Z = -0.02f, Pitch = 12f, Head = 0.07f, Neck = 0.065f, HeadAt = new float2(0.0f, 0.11f), HeadFly = new float2(0.07f, 0.02f),
                        Bill = 0.05f, BillDeep = 0.016f, BillWide = 0.014f, TailZ = -0.5f, TailW = 0.1f, TailBand = 0.09f, Legs = 0.08f, Leg = C(0.8f, 0.35f, 0.38f),
                        Chord = 0.23f, Wrist = 0.2f, Tip = 0.07f, WristAt = 0.46f, Sweep = 0.13f,
                        Rump = new Coat(blue), Back = new Coat(slate, slate, blue, blue), Breast = new Coat(slate, rose, rose, rose), Front = new Coat(rose), NeckCoat = new Coat(blue, C(0.35f, 0.5f, 0.45f), rose, rose), Crown = new Coat(blue), Face = new Coat(blue),
                        BillBase = C(0.85f, 0.4f, 0.4f), BillTip = C(0.92f, 0.75f, 0.3f), Tail = blue, TailEnd = C(0.16f, 0.16f, 0.18f), Inner = slate, Outer = C(0.2f, 0.2f, 0.23f), WingTip = C(0.16f, 0.16f, 0.18f), Band = white, Bar = white,
                        Mark = white, MarkAt = new float2(-0.75f, -1.05f), MarkSize = 0.5f,
                    };
                }
                case BirdSpecies.Jackdaw:
                {
                    Color coal = C(0.08f, 0.08f, 0.10f), ash = C(0.46f, 0.48f, 0.52f), soot = C(0.17f, 0.17f, 0.19f);
                    return new Form
                    {
                        B = 0.28f, W = 0.14f, H = 0.14f, Pitch = 14f, Head = 0.1f, Neck = 0.095f, HeadAt = new float2(0.01f, 0.1f), HeadFly = new float2(0.06f, 0.02f),
                        Bill = 0.075f, BillDeep = 0.024f, BillWide = 0.018f, BillDown = 0.01f, TailZ = -0.48f, TailW = 0.08f, Legs = 0.15f,
                        Chord = 0.24f, Wrist = 0.22f, Tip = 0.13f, WristAt = 0.44f, TipAt = 0.66f, Fingers = 5, FingerLong = 0.13f, Sweep = 0.09f,
                        Rump = new Coat(coal), Back = new Coat(coal, coal, soot, soot), Breast = new Coat(coal, coal, soot, soot), Front = new Coat(soot), NeckCoat = new Coat(ash, ash, ash, soot), Crown = new Coat(coal, ash, ash, soot), Face = new Coat(coal, coal, soot, coal),
                        BillBase = coal, BillTip = coal, Leg = coal, Tail = coal, Inner = coal, Outer = soot, WingTip = coal, Mark = C(0.85f, 0.88f, 0.92f), MarkAt = new float2(0.5f, 0.12f), MarkSize = 0.14f,
                    };
                }
                case BirdSpecies.Gull: return GullForm(C(0.62f, 0.66f, 0.71f), C(0.9f, 0.62f, 0.6f), 1f);
                case BirdSpecies.GreatBlackBackedGull: return GullForm(C(0.13f, 0.13f, 0.15f), C(0.88f, 0.66f, 0.62f), 1.15f);
                case BirdSpecies.CommonGull: return GullForm(C(0.53f, 0.58f, 0.65f), C(0.72f, 0.72f, 0.42f), 0.6f);
                case BirdSpecies.Sparrow:
                    return Small(C(0.46f, 0.31f, 0.18f), C(0.66f, 0.63f, 0.58f), C(0.7f, 0.67f, 0.62f), C(0.78f, 0.75f, 0.7f), C(0.45f, 0.44f, 0.44f), C(0.62f, 0.60f, 0.57f), C(0.42f, 0.26f, 0.14f), C(0.3f, 0.23f, 0.16f), C(0.12f, 0.11f, 0.1f), f => { f.NeckCoat = new Coat(C(0.42f, 0.22f, 0.12f), C(0.42f, 0.22f, 0.12f), black, black); f.Front = new Coat(C(0.46f, 0.31f, 0.18f), C(0.68f, 0.65f, 0.60f), C(0.68f, 0.65f, 0.60f), black); f.Face = new Coat(C(0.45f, 0.44f, 0.44f), C(0.62f, 0.60f, 0.57f), C(0.62f, 0.60f, 0.57f), black); f.Bar = white; f.BillDeep = 0.036f; f.BillWide = 0.03f; f.W = 0.155f; f.H = 0.155f; f.Leg = C(0.7f, 0.5f, 0.4f); });
                case BirdSpecies.Tit:
                    return Small(C(0.4f, 0.46f, 0.24f), C(0.92f, 0.82f, 0.2f), C(0.94f, 0.84f, 0.18f), C(0.1f, 0.1f, 0.1f), black, white, C(0.36f, 0.44f, 0.54f), C(0.32f, 0.38f, 0.46f), black, f => { f.Crown = new Coat(black, black, white, black); f.Face = new Coat(black, black, white, black); f.NeckCoat = new Coat(C(0.40f, 0.46f, 0.24f), black, black, black); f.Front = new Coat(C(0.40f, 0.46f, 0.24f), C(0.94f, 0.84f, 0.18f), C(0.94f, 0.84f, 0.18f), black); f.Breast = new Coat(C(0.40f, 0.46f, 0.24f), C(0.40f, 0.46f, 0.24f), C(0.94f, 0.84f, 0.18f), black); f.Rump = new Coat(C(0.36f, 0.44f, 0.54f), C(0.36f, 0.44f, 0.54f), C(0.92f, 0.82f, 0.20f), white); f.Bar = white; f.Head = 0.12f; f.W = 0.15f; f.H = 0.15f; });
                case BirdSpecies.Chaffinch:
                    return Small(C(0.46f, 0.3f, 0.22f), C(0.8f, 0.5f, 0.42f), C(0.8f, 0.46f, 0.38f), C(0.88f, 0.8f, 0.76f), C(0.38f, 0.46f, 0.58f), C(0.76f, 0.42f, 0.34f), C(0.14f, 0.13f, 0.13f), C(0.18f, 0.18f, 0.2f), C(0.48f, 0.54f, 0.62f), f => { f.Bar = white; f.Band = white; f.Rump = new Coat(C(0.42f, 0.50f, 0.32f), C(0.42f, 0.50f, 0.32f), C(0.88f, 0.80f, 0.76f), white); f.NeckCoat = new Coat(C(0.38f, 0.46f, 0.58f), C(0.38f, 0.46f, 0.58f), C(0.76f, 0.42f, 0.34f), C(0.76f, 0.42f, 0.34f)); f.TailZ = -0.54f; f.BillDeep = 0.03f; });
                case BirdSpecies.Fieldfare:
                    return Small(C(0.42f, 0.25f, 0.17f), C(0.78f, 0.6f, 0.36f), C(0.8f, 0.6f, 0.32f), C(0.94f, 0.92f, 0.88f), C(0.52f, 0.55f, 0.6f), C(0.52f, 0.55f, 0.6f), C(0.34f, 0.24f, 0.17f), C(0.09f, 0.09f, 0.09f), C(0.92f, 0.72f, 0.18f), f => { f.Head = 0.09f; f.Neck = 0.08f; f.Bill = 0.08f; f.W = 0.13f; f.H = 0.135f; f.Pitch = 22f; f.TailZ = -0.53f; f.Rump = new Coat(C(0.58f, 0.61f, 0.65f), C(0.58f, 0.61f, 0.65f), white, white); f.NeckCoat = new Coat(C(0.52f, 0.55f, 0.60f), C(0.52f, 0.55f, 0.60f), C(0.80f, 0.60f, 0.32f), C(0.80f, 0.60f, 0.32f)); f.Below = white; f.BelowTip = C(0.55f, 0.52f, 0.48f); f.Legs = 0.14f; });
                case BirdSpecies.Wagtail:
                    return Small(C(0.52f, 0.55f, 0.59f), C(0.8f, 0.81f, 0.82f), black, white, black, white, C(0.24f, 0.25f, 0.27f), black, black, f => { f.B = 0.23f; f.Z = 0.06f; f.W = 0.11f; f.H = 0.115f; f.Pitch = 6f; f.Head = 0.095f; f.Neck = 0.075f; f.TailZ = -0.54f; f.TailW = 0.05f; f.Legs = 0.17f; f.Bar = white; f.Band = white; f.Crown = new Coat(black, white, white, black); f.Face = new Coat(white, white, white, black); f.Front = new Coat(C(0.52f, 0.55f, 0.59f), black, black, black); f.NeckCoat = new Coat(black, black, black, black); });
                case BirdSpecies.Swallow:
                    return Small(C(0.08f, 0.12f, 0.34f), C(0.92f, 0.84f, 0.72f), C(0.08f, 0.12f, 0.34f), C(0.93f, 0.87f, 0.77f), C(0.08f, 0.12f, 0.34f), C(0.58f, 0.16f, 0.08f), C(0.07f, 0.09f, 0.22f), C(0.07f, 0.09f, 0.22f), black, f => { f.Front = new Coat(C(0.08f, 0.12f, 0.34f)); f.Face = new Coat(C(0.58f, 0.16f, 0.08f), C(0.08f, 0.12f, 0.34f), C(0.58f, 0.16f, 0.08f), C(0.58f, 0.16f, 0.08f)); f.Z = 0.12f; f.B = 0.21f; f.W = 0.1f; f.H = 0.095f; f.Head = 0.08f; f.Neck = 0.075f; f.Bill = 0.035f; f.Pitch = 4f; f.TailZ = -0.22f; f.TailW = 0.07f; f.TailMid = -0.09f; f.Streamer = 0.3f; f.Legs = 0.06f; f.Chord = 0.17f; f.Wrist = 0.15f; f.Tip = 0.025f; f.WristAt = 0.34f; f.Sweep = 0.22f; f.Below = C(0.9f, 0.82f, 0.7f); f.BelowTip = C(0.16f, 0.16f, 0.2f); });
                case BirdSpecies.HoodedCrow:
                {
                    Color hood = C(0.06f, 0.06f, 0.07f), ash = C(0.58f, 0.58f, 0.59f);
                    return new Form
                    {
                        B = 0.28f, W = 0.13f, H = 0.13f, Pitch = 14f, Head = 0.095f, Neck = 0.085f, HeadAt = new float2(0.03f, 0.09f), HeadFly = new float2(0.07f, 0.02f),
                        Bill = 0.105f, BillDeep = 0.03f, BillWide = 0.02f, BillDown = 0.018f, TailZ = -0.47f, TailW = 0.09f, TailMid = 0.02f, Legs = 0.14f, Leg = hood,
                        Chord = 0.23f, Wrist = 0.22f, Tip = 0.14f, WristAt = 0.45f, TipAt = 0.64f, Sweep = 0.08f, Fingers = 5, FingerLong = 0.17f,
                        Rump = new Coat(ash), Back = new Coat(ash), Breast = new Coat(ash), Front = new Coat(hood), NeckCoat = new Coat(hood), Crown = new Coat(hood), Face = new Coat(hood),
                        BillBase = hood, BillTip = hood, Tail = hood, Inner = hood, Outer = hood, WingTip = hood,
                    };
                }
                case BirdSpecies.Magpie:
                {
                    Color coal = C(0.05f, 0.05f, 0.06f), blue = C(0.08f, 0.14f, 0.34f), sheen = C(0.05f, 0.18f, 0.15f);
                    return new Form
                    {
                        B = 0.2f, W = 0.09f, H = 0.095f, Z = 0.18f, Pitch = 10f, Head = 0.07f, Neck = 0.065f, HeadAt = new float2(0.0f, 0.075f), HeadFly = new float2(0.05f, 0.02f),
                        Bill = 0.065f, BillDeep = 0.018f, BillWide = 0.014f, BillDown = 0.01f, TailZ = -0.5f, TailW = 0.06f, TailMid = 0.12f, Legs = 0.12f, Leg = coal,
                        Chord = 0.24f, Wrist = 0.24f, Tip = 0.12f, WristAt = 0.42f, Sweep = 0.05f,
                        Rump = new Coat(coal, coal, white, coal), Back = new Coat(coal, white, white, white), Breast = new Coat(coal, white, white, white), Front = new Coat(coal, coal, coal, coal),
                        NeckCoat = new Coat(coal), Crown = new Coat(coal), Face = new Coat(coal), BillBase = coal, BillTip = coal, Tail = sheen, Inner = blue, Outer = white, WingTip = coal, Below = coal, BelowTip = white, Bar = white,
                    };
                }
                case BirdSpecies.Pigeon:
                {
                    Color slate = C(0.45f, 0.48f, 0.54f), pale = C(0.62f, 0.65f, 0.70f), bar = C(0.12f, 0.12f, 0.14f);
                    return new Form
                    {
                        B = 0.3f, W = 0.165f, H = 0.16f, Pitch = 16f, Head = 0.085f, Neck = 0.08f, HeadAt = new float2(0.0f, 0.13f), HeadFly = new float2(0.07f, 0.02f),
                        Bill = 0.06f, BillDeep = 0.018f, BillWide = 0.015f, TailZ = -0.48f, TailW = 0.1f, TailBand = 0.08f, Legs = 0.1f, Leg = C(0.82f, 0.36f, 0.34f),
                        Chord = 0.24f, Wrist = 0.21f, Tip = 0.06f, WristAt = 0.42f, Sweep = 0.14f,
                        Rump = new Coat(white, slate, slate, slate), Back = new Coat(pale, pale, slate, slate), Breast = new Coat(slate, slate, slate, slate), Front = new Coat(C(0.36f, 0.30f, 0.44f)), NeckCoat = new Coat(C(0.20f, 0.40f, 0.34f), C(0.24f, 0.42f, 0.36f), C(0.42f, 0.26f, 0.42f), C(0.40f, 0.30f, 0.42f)),
                        Crown = new Coat(C(0.34f, 0.37f, 0.43f)), Face = new Coat(C(0.34f, 0.37f, 0.43f)), BillBase = C(0.75f, 0.73f, 0.72f), BillTip = C(0.2f, 0.18f, 0.18f), Tail = slate, TailEnd = bar,
                        Inner = pale, Outer = slate, WingTip = bar, Band = bar, Bar = bar, Below = C(0.86f, 0.87f, 0.89f), BelowTip = C(0.5f, 0.52f, 0.56f),
                    };
                }
                case BirdSpecies.Kestrel:
                {
                    Color rust = C(0.62f, 0.33f, 0.18f), buff = C(0.88f, 0.76f, 0.58f), grey = C(0.52f, 0.55f, 0.61f), quill = C(0.17f, 0.13f, 0.11f);
                    return new Form
                    {
                        B = 0.25f, W = 0.115f, H = 0.12f, Z = 0.06f, Pitch = 22f, Head = 0.09f, Neck = 0.085f, HeadAt = new float2(-0.05f, 0.08f), HeadFly = new float2(0.03f, 0.02f),
                        Bill = 0.045f, BillDeep = 0.028f, BillWide = 0.018f, BillDown = 0.025f, TailZ = -0.52f, TailW = 0.06f, TailMid = 0.02f, TailBand = 0.07f, Legs = 0.13f, Leg = C(0.9f, 0.75f, 0.2f),
                        Chord = 0.17f, Wrist = 0.16f, Tip = 0.03f, WristAt = 0.38f, Sweep = 0.14f,
                        Rump = new Coat(grey, grey, buff, buff), Back = new Coat(rust, rust, buff, buff), Breast = new Coat(rust, rust, buff, buff), Front = new Coat(rust, buff, buff, buff), NeckCoat = new Coat(grey, grey, buff, buff), Crown = new Coat(grey, grey, grey, buff), Face = new Coat(grey, grey, quill, buff),
                        BillBase = C(0.85f, 0.72f, 0.25f), BillTip = quill, Tail = grey, TailEnd = quill, Inner = rust, Outer = quill, WingTip = quill, Below = C(0.86f, 0.80f, 0.70f), BelowTip = C(0.5f, 0.46f, 0.42f),
                    };
                }
                case BirdSpecies.GoldenEagle:
                {
                    Color umber = C(0.30f, 0.20f, 0.12f), dusk = C(0.19f, 0.13f, 0.09f), gold = C(0.66f, 0.48f, 0.22f), pale = C(0.48f, 0.37f, 0.25f);
                    return new Form
                    {
                        B = 0.27f, W = 0.125f, H = 0.12f, Pitch = 24f, Head = 0.075f, Neck = 0.075f, HeadAt = new float2(0.0f, 0.09f), HeadFly = new float2(0.08f, 0.02f),
                        Bill = 0.07f, BillDeep = 0.028f, BillWide = 0.018f, BillDown = 0.035f, TailZ = -0.48f, TailW = 0.11f, TailBand = 0.08f, Legs = 0.08f, Leg = C(0.9f, 0.72f, 0.2f),
                        Chord = 0.2f, Wrist = 0.22f, Tip = 0.16f, WristAt = 0.45f, TipAt = 0.6f, Sweep = 0.04f, Fingers = 6, FingerLong = 0.24f,
                        Rump = new Coat(umber), Back = new Coat(umber), Breast = new Coat(umber), Front = new Coat(umber), NeckCoat = new Coat(gold, gold, umber, umber), Crown = new Coat(gold, gold, umber, umber), Face = new Coat(gold, umber, umber, umber),
                        BillBase = C(0.85f, 0.7f, 0.25f), BillTip = dusk, Tail = C(0.36f, 0.27f, 0.19f), TailEnd = dusk, Inner = pale, Outer = umber, WingTip = dusk, Below = umber, BelowTip = dusk,
                    };
                }
                case BirdSpecies.WhiteTailedEagle:
                {
                    Color brown = C(0.40f, 0.30f, 0.20f), dusk = C(0.20f, 0.15f, 0.11f), straw = C(0.74f, 0.66f, 0.52f), yellow = C(0.95f, 0.80f, 0.22f);
                    return new Form
                    {
                        B = 0.3f, W = 0.14f, H = 0.135f, Pitch = 24f, Head = 0.085f, Neck = 0.085f, HeadAt = new float2(0.01f, 0.09f), HeadFly = new float2(0.1f, 0.02f),
                        Bill = 0.1f, BillDeep = 0.042f, BillWide = 0.024f, BillDown = 0.04f, TailZ = -0.42f, TailW = 0.1f, TailMid = 0.05f, Legs = 0.08f, Leg = yellow,
                        Chord = 0.22f, Wrist = 0.23f, Tip = 0.2f, WristAt = 0.45f, TipAt = 0.6f, Sweep = 0.02f, Fingers = 7, FingerLong = 0.23f,
                        Rump = new Coat(brown), Back = new Coat(brown), Breast = new Coat(brown), Front = new Coat(C(0.56f, 0.46f, 0.34f)), NeckCoat = new Coat(straw, straw, straw, C(0.56f, 0.46f, 0.34f)), Crown = new Coat(straw), Face = new Coat(straw),
                        BillBase = yellow, BillTip = yellow, Tail = white, Inner = brown, Outer = dusk, WingTip = dusk, Below = C(0.32f, 0.24f, 0.17f), BelowTip = dusk,
                    };
                }
                case BirdSpecies.GreylagGoose:
                {
                    Color taupe = C(0.50f, 0.45f, 0.39f), pale = C(0.68f, 0.64f, 0.58f), silver = C(0.68f, 0.70f, 0.72f), quill = C(0.24f, 0.22f, 0.21f), orange = C(0.93f, 0.55f, 0.28f);
                    return new Form
                    {
                        B = 0.31f, W = 0.165f, H = 0.155f, Z = -0.08f, Pitch = 6f, Head = 0.068f, Neck = 0.056f, HeadAt = new float2(0.03f, 0.24f), HeadFly = new float2(0.17f, 0.02f),
                        Bill = 0.075f, BillDeep = 0.03f, BillWide = 0.022f, BillDown = 0.012f, TailZ = -0.48f, TailW = 0.09f, TailBand = 0.05f, Legs = 0.13f, Leg = C(0.88f, 0.52f, 0.5f),
                        Chord = 0.18f, Wrist = 0.16f, Tip = 0.05f, Sweep = 0.13f,
                        Rump = new Coat(silver, white, white, white), Back = new Coat(taupe, taupe, pale, pale), Breast = new Coat(taupe, taupe, pale, pale), Front = new Coat(taupe, pale, pale, pale), NeckCoat = new Coat(taupe, taupe, C(0.58f, 0.53f, 0.47f), pale), Crown = new Coat(taupe), Face = new Coat(taupe),
                        BillBase = orange, BillTip = orange, Tail = taupe, TailEnd = white, Inner = silver, Outer = quill, WingTip = quill, Bar = pale,
                    };
                }
                case BirdSpecies.WhooperSwan:
                {
                    Color yellow = C(0.95f, 0.80f, 0.15f), shade = C(0.86f, 0.87f, 0.89f);
                    return new Form
                    {
                        B = 0.28f, W = 0.15f, H = 0.145f, Z = -0.18f, Pitch = 2f, Head = 0.045f, Neck = 0.034f, HeadAt = new float2(0.08f, 0.36f), HeadFly = new float2(0.42f, 0.03f), NeckBow = -0.05f,
                        Bill = 0.068f, BillDeep = 0.02f, BillWide = 0.016f, BillDown = 0.012f, TailZ = -0.5f, TailW = 0.05f, TailMid = 0.03f, Legs = 0.12f, Leg = black,
                        Chord = 0.17f, Wrist = 0.16f, Tip = 0.05f, Sweep = 0.12f,
                        Rump = new Coat(white), Back = new Coat(white, white, white, shade), Breast = new Coat(white, white, white, shade), Front = new Coat(white), NeckCoat = new Coat(white), Crown = new Coat(white), Face = new Coat(white),
                        BillBase = yellow, BillTip = black, Tail = white, Inner = white, Outer = white, WingTip = shade,
                    };
                }
                case BirdSpecies.GreyHeron:
                {
                    Color grey = C(0.56f, 0.59f, 0.64f), slate = C(0.17f, 0.18f, 0.22f), pearl = C(0.84f, 0.84f, 0.85f);
                    return new Form
                    {
                        B = 0.2f, W = 0.08f, H = 0.09f, Z = -0.18f, Pitch = 16f, Head = 0.042f, Neck = 0.028f, HeadAt = new float2(0.13f, 0.3f), HeadFly = new float2(0.1f, 0.05f), NeckBow = 0.05f,
                        Bill = 0.135f, BillDeep = 0.017f, BillWide = 0.011f, TailZ = -0.5f, TailW = 0.05f, Legs = 0.36f, Leg = C(0.5f, 0.45f, 0.36f), Trail = 0.2f, CrestBack = 0.09f, CrestUp = 0.004f, Crest = slate,
                        Chord = 0.24f, Wrist = 0.24f, Tip = 0.16f, WristAt = 0.45f, TipAt = 0.64f, Fingers = 5, FingerLong = 0.14f, Sweep = 0.05f,
                        Rump = new Coat(grey, grey, pearl, pearl), Back = new Coat(grey, grey, pearl, pearl), Breast = new Coat(grey, grey, slate, pearl), Front = new Coat(pearl), NeckCoat = new Coat(pearl), Crown = new Coat(white, slate, white, white), Face = new Coat(white, slate, white, white),
                        BillBase = C(0.92f, 0.74f, 0.28f), BillTip = C(0.88f, 0.66f, 0.25f), Tail = grey, Inner = grey, Outer = slate, WingTip = slate,
                    };
                }
                case BirdSpecies.Crane:
                {
                    Color grey = C(0.60f, 0.61f, 0.63f), slate = C(0.20f, 0.20f, 0.22f), coal = C(0.09f, 0.09f, 0.10f);
                    return new Form
                    {
                        B = 0.22f, W = 0.1f, H = 0.105f, Z = -0.14f, Pitch = 10f, Head = 0.04f, Neck = 0.026f, HeadAt = new float2(0.15f, 0.34f), HeadFly = new float2(0.32f, 0.03f), NeckBow = 0.02f,
                        Bill = 0.09f, BillDeep = 0.013f, BillWide = 0.009f, TailZ = -0.47f, TailW = 0.09f, TailUp = -0.09f, Legs = 0.4f, Leg = coal, Trail = 0.2f,
                        Chord = 0.2f, Wrist = 0.21f, Tip = 0.15f, WristAt = 0.45f, TipAt = 0.62f, Sweep = 0.05f, Fingers = 6, FingerLong = 0.2f,
                        Rump = new Coat(grey), Back = new Coat(grey), Breast = new Coat(grey), Front = new Coat(grey), NeckCoat = new Coat(C(0.75f, 0.76f, 0.78f), C(0.85f, 0.85f, 0.86f), coal, coal), Crown = new Coat(C(0.70f, 0.14f, 0.12f), white, coal, coal), Face = new Coat(coal, coal, coal, coal),
                        BillBase = C(0.5f, 0.48f, 0.4f), BillTip = C(0.6f, 0.56f, 0.45f), Tail = slate, Inner = grey, Outer = slate, WingTip = coal,
                    };
                }
                case BirdSpecies.Oystercatcher:
                {
                    Color coal = C(0.07f, 0.07f, 0.08f), red = C(0.95f, 0.32f, 0.08f);
                    return new Form
                    {
                        B = 0.27f, W = 0.12f, H = 0.12f, Z = -0.08f, Pitch = 4f, Head = 0.075f, Neck = 0.06f, HeadAt = new float2(0.03f, 0.1f), HeadFly = new float2(0.06f, 0.02f),
                        Bill = 0.17f, BillDeep = 0.018f, BillWide = 0.01f, TailZ = -0.48f, TailW = 0.07f, TailBand = 0.09f, Legs = 0.17f, Leg = C(0.9f, 0.5f, 0.5f),
                        Chord = 0.17f, Wrist = 0.155f, Tip = 0.04f, Sweep = 0.13f,
                        Rump = new Coat(white), Back = new Coat(coal, coal, white, white), Breast = new Coat(coal, coal, white, white), Front = new Coat(coal), NeckCoat = new Coat(coal), Crown = new Coat(coal), Face = new Coat(coal),
                        BillBase = red, BillTip = red, Tail = white, TailEnd = coal, Inner = coal, Outer = coal, WingTip = coal, Band = white, Bar = white, Below = white, BelowTip = C(0.5f, 0.5f, 0.5f), Mark = red, MarkAt = new float2(0.35f, 0.25f), MarkSize = 0.16f,
                    };
                }
                case BirdSpecies.Cormorant:
                {
                    Color coal = C(0.08f, 0.09f, 0.11f), bronze = C(0.22f, 0.19f, 0.14f);
                    return new Form
                    {
                        B = 0.3f, W = 0.115f, H = 0.1f, Z = -0.12f, Pitch = 10f, Head = 0.052f, Neck = 0.042f, HeadAt = new float2(0.03f, 0.25f), HeadFly = new float2(0.19f, 0.03f), NeckBow = 0.03f,
                        Bill = 0.095f, BillDeep = 0.02f, BillWide = 0.014f, BillDown = 0.018f, TailZ = -0.5f, TailW = 0.06f, TailMid = 0.03f, Legs = 0.11f, Leg = coal,
                        Chord = 0.18f, Wrist = 0.17f, Tip = 0.07f, Sweep = 0.1f,
                        Rump = new Coat(coal), Back = new Coat(bronze, bronze, coal, coal), Breast = new Coat(bronze, bronze, coal, coal), Front = new Coat(coal), NeckCoat = new Coat(coal), Crown = new Coat(coal, coal, coal, white), Face = new Coat(coal, coal, white, white),
                        BillBase = C(0.92f, 0.78f, 0.3f), BillTip = C(0.5f, 0.48f, 0.42f), Tail = coal, Inner = bronze, Outer = coal, WingTip = coal,
                    };
                }
                case BirdSpecies.BlackGrouse:
                {
                    Color ink = C(0.07f, 0.08f, 0.14f), brown = C(0.20f, 0.16f, 0.14f), red = C(0.85f, 0.10f, 0.08f);
                    return new Form
                    {
                        B = 0.29f, W = 0.17f, H = 0.17f, Z = 0.02f, Pitch = 8f, Head = 0.075f, Neck = 0.07f, HeadAt = new float2(0.0f, 0.15f), HeadFly = new float2(0.09f, 0.02f),
                        Bill = 0.04f, BillDeep = 0.024f, BillWide = 0.02f, BillDown = 0.012f, TailZ = -0.46f, TailW = 0.19f, TailMid = -0.17f, TailUp = 0.05f, Legs = 0.1f, Leg = brown,
                        Chord = 0.24f, Wrist = 0.23f, Tip = 0.1f, Sweep = 0.07f,
                        Rump = new Coat(ink, ink, white, white), Back = new Coat(ink), Breast = new Coat(ink), Front = new Coat(ink), NeckCoat = new Coat(ink), Crown = new Coat(ink), Face = new Coat(ink),
                        BillBase = black, BillTip = black, Tail = black, Inner = brown, Outer = brown, WingTip = ink, Band = white, Bar = white, Below = white, BelowTip = C(0.4f, 0.38f, 0.38f), Mark = red, MarkAt = new float2(0.25f, 0.6f), MarkSize = 0.27f,
                    };
                }
                case BirdSpecies.Capercaillie:
                {
                    Color slate = C(0.24f, 0.25f, 0.28f), brown = C(0.36f, 0.24f, 0.15f), green = C(0.06f, 0.26f, 0.20f), coal = C(0.11f, 0.11f, 0.12f), red = C(0.85f, 0.12f, 0.08f);
                    return new Form
                    {
                        B = 0.28f, W = 0.165f, H = 0.17f, Z = 0.02f, Pitch = 16f, Head = 0.07f, Neck = 0.07f, HeadAt = new float2(0.02f, 0.19f), HeadFly = new float2(0.12f, 0.03f),
                        Bill = 0.055f, BillDeep = 0.032f, BillWide = 0.022f, BillDown = 0.02f, TailZ = -0.48f, TailW = 0.17f, TailMid = 0.05f, TailUp = 0.04f, Legs = 0.1f, Leg = brown,
                        Chord = 0.24f, Wrist = 0.23f, Tip = 0.12f, Sweep = 0.05f,
                        Rump = new Coat(slate, slate, coal, white), Back = new Coat(slate, slate, coal, coal), Breast = new Coat(slate, slate, coal, coal), Front = new Coat(slate, green, green, green), NeckCoat = new Coat(slate, slate, slate, coal), Crown = new Coat(slate, slate, slate, coal), Face = new Coat(slate, slate, coal, coal),
                        BillBase = C(0.88f, 0.86f, 0.74f), BillTip = C(0.88f, 0.86f, 0.74f), Tail = coal, Inner = brown, Outer = brown, WingTip = C(0.26f, 0.19f, 0.13f), Below = C(0.7f, 0.68f, 0.64f), BelowTip = C(0.4f, 0.36f, 0.32f), Mark = red, MarkAt = new float2(0.3f, 0.5f), MarkSize = 0.3f,
                    };
                }
                case BirdSpecies.Ptarmigan:
                case BirdSpecies.PtarmiganWhite:
                {
                    bool snow = s == BirdSpecies.PtarmiganWhite;
                    Color rust = snow ? white : C(0.52f, 0.28f, 0.14f), mottle = snow ? white : C(0.42f, 0.27f, 0.15f), red = C(0.85f, 0.14f, 0.10f);
                    return new Form
                    {
                        B = 0.31f, W = 0.185f, H = 0.18f, Pitch = 10f, Head = 0.095f, Neck = 0.09f, HeadAt = new float2(-0.01f, 0.14f), HeadFly = new float2(0.07f, 0.02f),
                        Bill = 0.045f, BillDeep = 0.028f, BillWide = 0.024f, BillDown = 0.012f, TailZ = -0.48f, TailW = 0.11f, Legs = 0.1f, Leg = white,
                        Chord = 0.25f, Wrist = 0.24f, Tip = 0.1f, Sweep = 0.08f,
                        Rump = new Coat(mottle, mottle, white, white), Back = new Coat(mottle, mottle, mottle, white), Breast = new Coat(mottle, mottle, rust, white), Front = new Coat(rust), NeckCoat = new Coat(rust), Crown = new Coat(rust), Face = new Coat(rust),
                        BillBase = black, BillTip = black, Tail = black, Inner = snow ? white : mottle, Outer = white, WingTip = white, Mark = snow ? default : red, MarkAt = new float2(0.25f, 0.55f), MarkSize = 0.28f,
                    };
                }
                case BirdSpecies.GoldenPlover:
                {
                    Color gold = C(0.62f, 0.52f, 0.20f), coal = C(0.08f, 0.08f, 0.08f), pale = C(0.90f, 0.88f, 0.80f), quill = C(0.36f, 0.30f, 0.18f);
                    return new Form
                    {
                        B = 0.3f, W = 0.145f, H = 0.145f, Pitch = 14f, Head = 0.1f, Neck = 0.075f, HeadAt = new float2(0.0f, 0.12f), HeadFly = new float2(0.06f, 0.03f),
                        Bill = 0.075f, BillDeep = 0.016f, BillWide = 0.013f, TailZ = -0.47f, TailW = 0.07f, Legs = 0.22f, Leg = C(0.3f, 0.32f, 0.34f),
                        Chord = 0.17f, Wrist = 0.155f, Tip = 0.04f, Sweep = 0.14f,
                        Rump = new Coat(gold, gold, pale, pale), Back = new Coat(gold, gold, coal, coal), Breast = new Coat(gold, pale, coal, coal), Front = new Coat(gold, pale, coal, coal), NeckCoat = new Coat(gold, pale, coal, coal), Crown = new Coat(gold, pale, coal, coal), Face = new Coat(gold, coal, coal, coal),
                        BillBase = coal, BillTip = coal, Tail = gold, Inner = gold, Outer = quill, WingTip = quill, Below = C(0.88f, 0.87f, 0.83f), BelowTip = C(0.62f, 0.6f, 0.56f),
                    };
                }
                case BirdSpecies.Guillemot:
                {
                    Color soot = C(0.17f, 0.13f, 0.12f);
                    return new Form
                    {
                        B = 0.32f, W = 0.15f, H = 0.14f, Z = -0.07f, Pitch = 2f, Head = 0.085f, Neck = 0.075f, HeadAt = new float2(0f, 0.14f), HeadFly = new float2(0.1f, 0.02f),
                        Bill = 0.11f, BillDeep = 0.02f, BillWide = 0.012f, TailZ = -0.47f, TailW = 0.05f, Legs = 0.1f, Chord = 0.15f, Wrist = 0.13f, Tip = 0.05f,
                        Sweep = 0.1f, Rump = new Coat(soot, soot, white, white), Back = new Coat(soot, soot, white, white), Breast = new Coat(soot, soot, white, white), Front = new Coat(soot, soot, white, white), NeckCoat = new Coat(soot), Crown = new Coat(soot), Face = new Coat(soot), BillBase = black,
                        BillTip = black, Tail = soot, Inner = soot, Outer = soot, WingTip = soot, Below = white, BelowTip = C(0.5f, 0.48f, 0.47f), Bar = white,
                    };
                }
                case BirdSpecies.BlackGuillemot:
                {
                    Color ink = C(0.06f, 0.06f, 0.07f);
                    return new Form
                    {
                        B = 0.32f, W = 0.165f, H = 0.15f, Z = -0.07f, Pitch = 2f, Head = 0.095f, Neck = 0.08f, HeadAt = new float2(-0.01f, 0.14f), HeadFly = new float2(0.09f, 0.02f),
                        Bill = 0.095f, BillDeep = 0.017f, BillWide = 0.012f, TailZ = -0.47f, TailW = 0.06f, Legs = 0.1f, Chord = 0.17f, Wrist = 0.15f, Tip = 0.06f,
                        Sweep = 0.09f, Rump = new Coat(ink), Back = new Coat(ink), Breast = new Coat(ink), Front = new Coat(ink), NeckCoat = new Coat(ink), Crown = new Coat(ink), Face = new Coat(ink), BillBase = black,
                        BillTip = black, Tail = ink, Inner = white, Outer = ink, WingTip = ink, Below = white, BelowTip = ink, Bar = white,
                    };
                }
                case BirdSpecies.Gannet:
                {
                    Color cream = C(0.93f, 0.82f, 0.56f), steel = C(0.68f, 0.76f, 0.84f);
                    return new Form
                    {
                        B = 0.27f, W = 0.095f, H = 0.095f, Z = 0f, Pitch = 4f, Head = 0.06f, Neck = 0.058f, HeadAt = new float2(0.06f, 0.1f), HeadFly = new float2(0.09f, 0.01f),
                        Bill = 0.11f, BillDeep = 0.026f, BillWide = 0.017f, BillDown = 0.01f, TailZ = -0.49f, TailW = 0.045f, TailMid = 0.07f, Legs = 0.08f, Leg = black,
                        Chord = 0.13f, Wrist = 0.125f, Tip = 0.03f, WristAt = 0.45f, TipAt = 0.7f, Sweep = 0.12f, Rump = new Coat(white), Back = new Coat(white), Breast = new Coat(white),
                        Front = new Coat(white), NeckCoat = new Coat(cream, cream, cream, white), Crown = new Coat(cream), Face = new Coat(cream), BillBase = steel, BillTip = steel, Tail = white, Inner = white, Outer = white,
                        WingTip = black,
                    };
                }
                case BirdSpecies.PurpleSandpiper:
                {
                    Color slate = C(0.33f, 0.32f, 0.36f), ash = C(0.52f, 0.51f, 0.54f);
                    return new Form
                    {
                        B = 0.28f, W = 0.13f, H = 0.13f, Pitch = 6f, Head = 0.085f, Neck = 0.07f, HeadAt = new float2(0.02f, 0.08f), HeadFly = new float2(0.05f, 0.02f), Bill = 0.13f,
                        BillDeep = 0.013f, BillWide = 0.01f, BillDown = 0.02f, BillSteps = 1, TailZ = -0.46f, TailW = 0.05f, Legs = 0.13f, Leg = C(0.9f, 0.62f, 0.2f), Chord = 0.19f,
                        Wrist = 0.17f, Tip = 0.05f, Sweep = 0.12f, Rump = new Coat(slate, slate, white, white), Back = new Coat(slate, slate, ash, white), Breast = new Coat(slate, slate, ash, white), Front = new Coat(ash), NeckCoat = new Coat(slate), Crown = new Coat(slate),
                        Face = new Coat(slate), BillBase = C(0.9f, 0.62f, 0.2f), BillTip = black, Tail = slate, Inner = slate, Outer = slate, WingTip = slate, Band = white, Below = white,
                        BelowTip = ash,
                    };
                }
                case BirdSpecies.Turnstone:
                {
                    Color rust = C(0.7f, 0.36f, 0.15f);
                    return new Form
                    {
                        B = 0.28f, W = 0.13f, H = 0.13f, Pitch = 6f, Head = 0.085f, Neck = 0.07f, HeadAt = new float2(0.02f, 0.09f), HeadFly = new float2(0.05f, 0.02f), Bill = 0.075f,
                        BillDeep = 0.015f, BillWide = 0.012f, TailZ = -0.47f, TailW = 0.06f, TailBand = 0.07f, TailEnd = black, Legs = 0.13f, Leg = C(0.95f, 0.45f, 0.12f), Chord = 0.18f,
                        Wrist = 0.165f, Tip = 0.05f, Sweep = 0.12f, Rump = new Coat(white), Back = new Coat(rust, rust, white, white), Breast = new Coat(black, rust, white, white), Front = new Coat(black, black, black, black), NeckCoat = new Coat(white, black, black, black), Crown = new Coat(white, white, black, white),
                        Face = new Coat(white, black, white, black), BillBase = black, BillTip = black, Tail = white, Inner = rust, Outer = black, WingTip = black, Band = white, Bar = black,
                        Below = white, BelowTip = C(0.4f, 0.38f, 0.37f),
                    };
                }
                case BirdSpecies.Merganser:
                {
                    Color green = C(0.05f, 0.2f, 0.14f), rust = C(0.62f, 0.38f, 0.24f), red = C(0.86f, 0.22f, 0.12f);
                    return new Form
                    {
                        B = 0.31f, W = 0.125f, H = 0.11f, Z = -0.08f, Pitch = 2f, Head = 0.066f, Neck = 0.045f, HeadAt = new float2(0.02f, 0.17f), HeadFly = new float2(0.14f, 0.02f),
                        Bill = 0.12f, BillDeep = 0.014f, BillWide = 0.011f, TailZ = -0.49f, TailW = 0.05f, Legs = 0.1f, CrestBack = 0.08f, CrestUp = 0.02f, Crest = green,
                        Chord = 0.18f, Wrist = 0.16f, Tip = 0.05f, Sweep = 0.12f, Rump = new Coat(C(0.5f, 0.5f, 0.51f), C(0.6f, 0.6f, 0.61f), C(0.7f, 0.7f, 0.7f), white), Back = new Coat(black, C(0.65f, 0.65f, 0.66f), C(0.7f, 0.7f, 0.7f), white), Breast = new Coat(black, black, C(0.7f, 0.7f, 0.7f), white), Front = new Coat(rust), NeckCoat = new Coat(white),
                        Crown = new Coat(green), Face = new Coat(green), BillBase = red, BillTip = red, Tail = C(0.4f, 0.4f, 0.41f), Inner = white, Outer = black, WingTip = black, Bar = white,
                    };
                }
                case BirdSpecies.Goosander:
                {
                    Color green = C(0.04f, 0.17f, 0.12f), salmon = C(0.95f, 0.84f, 0.76f), red = C(0.8f, 0.12f, 0.08f);
                    return new Form
                    {
                        B = 0.32f, W = 0.135f, H = 0.12f, Z = -0.08f, Pitch = 2f, Head = 0.075f, Neck = 0.055f, HeadAt = new float2(0.01f, 0.155f), HeadFly = new float2(0.14f, 0.02f),
                        Bill = 0.095f, BillDeep = 0.018f, BillWide = 0.013f, BillDown = 0.012f, TailZ = -0.49f, TailW = 0.055f, Legs = 0.1f, CrestBack = 0.02f, CrestUp = 0.015f,
                        Crest = green, Chord = 0.18f, Wrist = 0.16f, Tip = 0.05f, Sweep = 0.12f, Rump = new Coat(C(0.55f, 0.56f, 0.58f), C(0.55f, 0.56f, 0.58f), salmon, salmon), Back = new Coat(black, salmon, salmon, salmon), Breast = new Coat(black, salmon, salmon, salmon), Front = new Coat(salmon),
                        NeckCoat = new Coat(green, green, salmon, salmon), Crown = new Coat(green), Face = new Coat(green), BillBase = red, BillTip = red, Tail = C(0.5f, 0.51f, 0.53f), Inner = white, Outer = black, WingTip = black,
                    };
                }
                case BirdSpecies.VelvetScoter:
                {
                    Color ink = C(0.06f, 0.06f, 0.07f), orange = C(0.95f, 0.55f, 0.15f);
                    return new Form
                    {
                        B = 0.33f, W = 0.17f, H = 0.145f, Z = -0.06f, Pitch = 2f, Head = 0.085f, Neck = 0.065f, HeadAt = new float2(-0.02f, 0.14f), HeadFly = new float2(0.09f, 0.02f),
                        Bill = 0.095f, BillDeep = 0.035f, BillWide = 0.022f, BillDown = 0.02f, TailZ = -0.49f, TailW = 0.06f, Legs = 0.1f, Chord = 0.18f, Wrist = 0.16f,
                        Tip = 0.05f, Sweep = 0.12f, Rump = new Coat(ink), Back = new Coat(ink), Breast = new Coat(ink), Front = new Coat(ink), NeckCoat = new Coat(ink), Crown = new Coat(ink), Face = new Coat(ink),
                        BillBase = orange, BillTip = orange, Tail = ink, Inner = ink, Outer = ink, WingTip = ink, Band = white, Bar = white, Mark = white,
                        MarkAt = new float2(0.15f, 0.2f), MarkSize = 0.2f,
                    };
                }
                case BirdSpecies.Shelduck:
                {
                    Color green = C(0.04f, 0.16f, 0.12f), rust = C(0.72f, 0.36f, 0.15f), red = C(0.88f, 0.14f, 0.12f);
                    return new Form
                    {
                        B = 0.31f, W = 0.145f, H = 0.135f, Z = -0.07f, Pitch = 8f, Head = 0.075f, Neck = 0.055f, HeadAt = new float2(0.02f, 0.18f), HeadFly = new float2(0.14f, 0.02f),
                        Bill = 0.095f, BillDeep = 0.03f, BillWide = 0.022f, BillDown = 0.008f, TailZ = -0.48f, TailW = 0.08f, TailBand = 0.05f, TailEnd = black, Legs = 0.15f,
                        Leg = C(0.9f, 0.5f, 0.52f), Chord = 0.18f, Wrist = 0.16f, Tip = 0.05f, Sweep = 0.12f, Rump = new Coat(white), Back = new Coat(white, black, white, white), Breast = new Coat(rust, rust, rust, rust), Front = new Coat(white, white, white, white),
                        NeckCoat = new Coat(green, green, green, white), Crown = new Coat(green), Face = new Coat(green), BillBase = red, BillTip = red, Tail = white, Inner = white, Outer = black, WingTip = black,
                        Bar = black,
                    };
                }
                case BirdSpecies.BarnacleGoose:
                {
                    Color steel = C(0.52f, 0.56f, 0.62f), pearl = C(0.8f, 0.8f, 0.81f);
                    return new Form
                    {
                        B = 0.31f, W = 0.165f, H = 0.155f, Z = -0.07f, Pitch = 6f, Head = 0.07f, Neck = 0.055f, HeadAt = new float2(0.02f, 0.21f), HeadFly = new float2(0.15f, 0.02f),
                        Bill = 0.045f, BillDeep = 0.022f, BillWide = 0.018f, TailZ = -0.48f, TailW = 0.08f, Legs = 0.16f, Leg = black, Chord = 0.18f, Wrist = 0.16f,
                        Tip = 0.05f, Sweep = 0.13f, Rump = new Coat(white), Back = new Coat(steel, steel, pearl, white), Breast = new Coat(steel, steel, pearl, white), Front = new Coat(black), NeckCoat = new Coat(black), Crown = new Coat(black, black, white, white), Face = new Coat(white, white, white, white),
                        BillBase = black, BillTip = black, Tail = black, Inner = steel, Outer = C(0.35f, 0.37f, 0.4f), WingTip = C(0.25f, 0.26f, 0.28f), Bar = C(0.25f, 0.26f, 0.28f),
                    };
                }
                case BirdSpecies.CanadaGoose:
                {
                    Color brown = C(0.46f, 0.37f, 0.28f), tan = C(0.68f, 0.58f, 0.47f);
                    return new Form
                    {
                        B = 0.31f, W = 0.16f, H = 0.15f, Z = -0.1f, Pitch = 6f, Head = 0.055f, Neck = 0.04f, HeadAt = new float2(0.05f, 0.28f), HeadFly = new float2(0.2f, 0.02f),
                        NeckBow = 0.01f, Bill = 0.065f, BillDeep = 0.022f, BillWide = 0.017f, BillDown = 0.008f, TailZ = -0.48f, TailW = 0.08f, TailBand = 0.05f, TailEnd = black,
                        Legs = 0.13f, Leg = black, Chord = 0.18f, Wrist = 0.16f, Tip = 0.05f, Sweep = 0.13f, Rump = new Coat(brown, white, white, white), Back = new Coat(brown, brown, tan, tan), Breast = new Coat(brown, brown, tan, tan),
                        Front = new Coat(tan), NeckCoat = new Coat(black), Crown = new Coat(black, black, black, white), Face = new Coat(black, black, white, white), BillBase = black, BillTip = black, Tail = black, Inner = brown, Outer = C(0.32f, 0.26f, 0.2f),
                        WingTip = C(0.28f, 0.23f, 0.18f), Bar = tan, Mark = white, MarkAt = new float2(-0.15f, -0.25f), MarkSize = 0.5f,
                    };
                }
                case BirdSpecies.MuteSwan:
                {
                    Color orange = C(0.95f, 0.45f, 0.12f), shade = C(0.86f, 0.87f, 0.89f);
                    return new Form
                    {
                        B = 0.29f, W = 0.16f, H = 0.15f, Z = -0.17f, Pitch = 2f, Head = 0.045f, Neck = 0.036f, HeadAt = new float2(0.03f, 0.33f), HeadFly = new float2(0.4f, 0.03f),
                        NeckBow = -0.09f, Bill = 0.07f, BillDeep = 0.022f, BillWide = 0.017f, BillDown = 0.03f, TailZ = -0.52f, TailW = 0.05f, TailMid = 0.05f, TailUp = 0.03f,
                        Legs = 0.12f, Leg = black, Chord = 0.17f, Wrist = 0.16f, Tip = 0.05f, Sweep = 0.12f, Rump = new Coat(white), Back = new Coat(white, white, white, shade), Breast = new Coat(white, white, white, shade),
                        Front = new Coat(white), NeckCoat = new Coat(white), Crown = new Coat(white), Face = new Coat(white, black, white, white), BillBase = orange, BillTip = orange, Tail = white, Inner = white, Outer = white,
                        WingTip = shade,
                    };
                }
                case BirdSpecies.Dipper:
                    return Small(C(0.2f, 0.14f, 0.11f), C(0.2f, 0.14f, 0.11f), white, C(0.36f, 0.2f, 0.13f), C(0.28f, 0.19f, 0.15f), C(0.28f, 0.19f, 0.15f), C(0.17f, 0.12f, 0.1f), C(0.17f, 0.12f, 0.1f), black, f => { f.Front = new Coat(C(0.20f, 0.14f, 0.11f), white, white, white); f.Breast = new Coat(C(0.20f, 0.14f, 0.11f), C(0.20f, 0.14f, 0.11f), C(0.36f, 0.20f, 0.13f), white); f.NeckCoat = new Coat(C(0.28f, 0.19f, 0.15f), C(0.28f, 0.19f, 0.15f), white, white); f.Face = new Coat(C(0.28f, 0.19f, 0.15f), C(0.28f, 0.19f, 0.15f), white, white); f.W = 0.175f; f.H = 0.17f; f.Pitch = 18f; f.TailZ = -0.45f; f.TailUp = 0.08f; f.Bill = 0.085f; f.Legs = 0.14f; });
                case BirdSpecies.Osprey:
                {
                    Color brown = C(0.28f, 0.21f, 0.16f);
                    return new Form
                    {
                        B = 0.26f, W = 0.11f, H = 0.11f, Z = 0.02f, Pitch = 22f, Head = 0.075f, Neck = 0.07f, HeadAt = new float2(0f, 0.09f), HeadFly = new float2(0.07f, 0.02f),
                        Bill = 0.055f, BillDeep = 0.025f, BillWide = 0.017f, BillDown = 0.03f, TailZ = -0.47f, TailW = 0.075f, Legs = 0.1f, Leg = C(0.6f, 0.65f, 0.7f), Chord = 0.16f,
                        Wrist = 0.17f, Tip = 0.09f, WristAt = 0.48f, TipAt = 0.62f, Sweep = 0.09f, Fingers = 4, FingerLong = 0.2f, Rump = new Coat(brown, brown, white, white), Back = new Coat(brown, brown, white, white), Breast = new Coat(brown, brown, white, white),
                        Front = new Coat(brown, C(0.6f, 0.5f, 0.4f), white, white), NeckCoat = new Coat(white, brown, white, white), Crown = new Coat(white, brown, white, white), Face = new Coat(white, brown, white, white), BillBase = black, BillTip = black, Tail = C(0.45f, 0.38f, 0.32f), Inner = brown, Outer = brown,
                        WingTip = black, Below = white, BelowTip = C(0.35f, 0.31f, 0.28f),
                    };
                }
                case BirdSpecies.RedThroatedDiver:
                {
                    Color ash = C(0.6f, 0.62f, 0.65f), brown = C(0.3f, 0.27f, 0.25f), wine = C(0.66f, 0.12f, 0.09f);
                    return new Form
                    {
                        B = 0.34f, W = 0.12f, H = 0.09f, Z = -0.11f, Pitch = 0f, Head = 0.06f, Neck = 0.045f, HeadAt = new float2(-0.02f, 0.19f), HeadFly = new float2(0.14f, 0f),
                        Bill = 0.1f, BillDeep = 0.015f, BillWide = 0.011f, BillDown = -0.012f, TailZ = -0.49f, TailW = 0.04f, Legs = 0.12f, Chord = 0.14f, Wrist = 0.13f,
                        Tip = 0.04f, Sweep = 0.12f, Rump = new Coat(brown, brown, white, white), Back = new Coat(brown, brown, brown, white), Breast = new Coat(brown, brown, white, white), Front = new Coat(ash, white, white, white), NeckCoat = new Coat(ash, ash, wine, wine), Crown = new Coat(ash, ash, ash, wine), Face = new Coat(ash, ash, ash, wine),
                        BillBase = black, BillTip = C(0.35f, 0.35f, 0.36f), Tail = brown, Inner = brown, Outer = brown, WingTip = black, Below = white, BelowTip = C(0.5f, 0.5f, 0.5f),
                    };
                }
                case BirdSpecies.TuftedDuck:
                {
                    Color ink = C(0.07f, 0.06f, 0.1f);
                    return new Form
                    {
                        B = 0.32f, W = 0.18f, H = 0.145f, Z = -0.05f, Pitch = 0f, Head = 0.1f, Neck = 0.07f, HeadAt = new float2(-0.03f, 0.16f), HeadFly = new float2(0.08f, 0.03f),
                        Bill = 0.08f, BillDeep = 0.026f, BillWide = 0.026f, BillDown = 0.012f, TailZ = -0.47f, TailW = 0.06f, Legs = 0.1f, CrestBack = 0.11f, CrestUp = 0.001f,
                        Crest = ink, Chord = 0.18f, Wrist = 0.16f, Tip = 0.05f, Sweep = 0.12f, Rump = new Coat(ink), Back = new Coat(ink, white, white, white), Breast = new Coat(ink, white, white, white), Front = new Coat(ink),
                        NeckCoat = new Coat(ink), Crown = new Coat(ink), Face = new Coat(ink), BillBase = C(0.55f, 0.62f, 0.72f), BillTip = C(0.45f, 0.52f, 0.62f), Tail = ink, Inner = white, Outer = ink, WingTip = ink,
                        Bar = white, Mark = C(0.95f, 0.8f, 0.15f), MarkAt = new float2(0.45f, 0.2f), MarkSize = 0.14f,
                    };
                }
                case BirdSpecies.Wigeon:
                {
                    Color chestnut = C(0.52f, 0.24f, 0.13f), cream = C(0.93f, 0.82f, 0.55f), pearl = C(0.68f, 0.69f, 0.71f), rose = C(0.72f, 0.52f, 0.48f);
                    return new Form
                    {
                        B = 0.32f, W = 0.16f, H = 0.135f, Z = -0.06f, Pitch = 3f, Head = 0.095f, Neck = 0.065f, HeadAt = new float2(-0.02f, 0.15f), HeadFly = new float2(0.09f, 0.03f),
                        Bill = 0.06f, BillDeep = 0.022f, BillWide = 0.02f, BillDown = 0.01f, TailZ = -0.49f, TailW = 0.05f, TailMid = 0.03f, Legs = 0.1f, Chord = 0.17f,
                        Wrist = 0.15f, Tip = 0.04f, Sweep = 0.13f, Rump = new Coat(black, black, white, white), Back = new Coat(pearl, pearl, pearl, white), Breast = new Coat(pearl, pearl, pearl, white), Front = new Coat(rose), NeckCoat = new Coat(chestnut), Crown = new Coat(cream, chestnut, chestnut, chestnut),
                        Face = new Coat(cream, cream, chestnut, chestnut), BillBase = C(0.6f, 0.66f, 0.74f), BillTip = black, Tail = C(0.35f, 0.34f, 0.34f), Inner = white, Outer = C(0.35f, 0.33f, 0.32f), WingTip = C(0.3f, 0.28f, 0.27f), Bar = white,
                    };
                }
                case BirdSpecies.BlackHeadedGull:
                {
                    var f = GullForm(C(0.70f, 0.73f, 0.77f), C(0.62f, 0.12f, 0.10f), 0.45f);
                    Color hood = C(0.26f, 0.16f, 0.12f), blood = C(0.55f, 0.10f, 0.09f);
                    f.Crown = new Coat(hood, hood, hood, white); f.Face = new Coat(hood); f.NeckCoat = new Coat(white); f.BillBase = blood; f.BillTip = blood; f.Bill = 0.095f; f.BillDeep = 0.013f;
                    f.Outer = white; f.WingTip = C(0.25f, 0.25f, 0.27f); f.BelowTip = C(0.3f, 0.3f, 0.32f); f.TipAt = 0.86f;
                    return f;
                }
                case BirdSpecies.RingOuzel:
                    return Small(C(0.1f, 0.09f, 0.09f), C(0.11f, 0.1f, 0.1f), white, C(0.13f, 0.12f, 0.12f), C(0.1f, 0.09f, 0.09f), C(0.1f, 0.09f, 0.09f), C(0.2f, 0.19f, 0.19f), C(0.09f, 0.08f, 0.08f), C(0.9f, 0.72f, 0.25f), f => { f.Breast = new Coat(C(0.10f, 0.09f, 0.09f), C(0.10f, 0.09f, 0.09f), C(0.11f, 0.10f, 0.10f), C(0.13f, 0.12f, 0.12f)); f.Front = new Coat(C(0.10f, 0.09f, 0.09f), white, white, white); f.NeckCoat = new Coat(C(0.10f, 0.09f, 0.09f)); f.Head = 0.085f; f.Neck = 0.075f; f.Bill = 0.09f; f.Pitch = 16f; f.TailZ = -0.55f; f.W = 0.125f; f.H = 0.13f; f.Bar = C(0.55f, 0.55f, 0.55f); f.Leg = C(0.35f, 0.26f, 0.2f); });
                case BirdSpecies.RoughLeggedBuzzard:
                {
                    Color brown = C(0.36f, 0.27f, 0.2f), cream = C(0.86f, 0.79f, 0.68f), dusk = C(0.18f, 0.13f, 0.1f);
                    return new Form
                    {
                        B = 0.26f, W = 0.12f, H = 0.12f, Z = 0.02f, Pitch = 22f, Head = 0.08f, Neck = 0.075f, HeadAt = new float2(0f, 0.085f), HeadFly = new float2(0.07f, 0.02f),
                        Bill = 0.045f, BillDeep = 0.024f, BillWide = 0.017f, BillDown = 0.025f, TailZ = -0.48f, TailW = 0.085f, TailBand = 0.11f, TailEnd = dusk, Legs = 0.09f,
                        Leg = cream, Chord = 0.2f, Wrist = 0.2f, Tip = 0.14f, WristAt = 0.46f, TipAt = 0.62f, Sweep = 0.06f, Fingers = 5, FingerLong = 0.2f, Rump = new Coat(white, brown, dusk, dusk),
                        Back = new Coat(brown, brown, dusk, dusk), Breast = new Coat(brown, brown, cream, cream), Front = new Coat(cream), NeckCoat = new Coat(cream), Crown = new Coat(cream), Face = new Coat(cream), BillBase = C(0.85f, 0.7f, 0.25f), BillTip = black, Tail = white,
                        Inner = brown, Outer = brown, WingTip = dusk, Below = cream, BelowTip = dusk,
                    };
                }
                case BirdSpecies.CommonBuzzard:
                {
                    Color brown = C(0.34f, 0.24f, 0.16f), pale = C(0.66f, 0.56f, 0.44f), dusk = C(0.18f, 0.13f, 0.1f);
                    return new Form
                    {
                        B = 0.27f, W = 0.13f, H = 0.125f, Z = 0.02f, Pitch = 22f, Head = 0.082f, Neck = 0.078f, HeadAt = new float2(0f, 0.085f), HeadFly = new float2(0.06f, 0.02f),
                        Bill = 0.045f, BillDeep = 0.024f, BillWide = 0.017f, BillDown = 0.025f, TailZ = -0.44f, TailW = 0.1f, TailBand = 0.05f, TailEnd = dusk, Legs = 0.09f,
                        Leg = C(0.9f, 0.75f, 0.25f), Chord = 0.21f, Wrist = 0.21f, Tip = 0.15f, WristAt = 0.46f, TipAt = 0.62f, Sweep = 0.05f, Fingers = 5, FingerLong = 0.2f, Rump = new Coat(brown),
                        Back = new Coat(brown, brown, brown, pale), Breast = new Coat(brown, brown, pale, pale), Front = new Coat(brown), NeckCoat = new Coat(brown), Crown = new Coat(brown), Face = new Coat(brown), BillBase = C(0.85f, 0.7f, 0.25f), BillTip = black, Tail = C(0.5f, 0.4f, 0.3f),
                        Inner = brown, Outer = brown, WingTip = dusk, Below = pale, BelowTip = dusk,
                    };
                }
                case BirdSpecies.PygmyOwl:   // no bigger than a starling, a round head and a short tail
                {
                    Color brown = C(0.36f, 0.28f, 0.21f), bars = C(0.86f, 0.82f, 0.74f), yellow = C(0.97f, 0.84f, 0.2f);
                    return new Form
                    {
                        B = 0.33f, W = 0.19f, H = 0.19f, Z = 0.06f, Pitch = 34f, Head = 0.18f, Neck = 0.17f, HeadAt = new float2(-0.07f, 0.1f), HeadFly = new float2(0f, 0.01f),
                        Bill = 0.035f, BillDeep = 0.025f, BillWide = 0.02f, BillDown = 0.022f, TailZ = -0.52f, TailW = 0.075f, TailBand = 0.05f, TailEnd = white, Legs = 0.14f, Leg = bars,
                        Chord = 0.24f, Wrist = 0.24f, Tip = 0.19f, Round = 0.14f, Sweep = 0.06f, Rump = new Coat(brown, brown, bars, bars), Back = new Coat(brown, brown, bars, bars), Breast = new Coat(brown, brown, bars, bars), Front = new Coat(brown, brown, bars, white),
                        NeckCoat = new Coat(brown, brown, white, bars), Crown = new Coat(brown, brown, brown, white), Face = new Coat(brown, bars, bars, white), BillBase = yellow, BillTip = C(0.85f, 0.74f, 0.25f), Tail = brown,
                        Inner = brown, Outer = brown, WingTip = C(0.27f, 0.21f, 0.16f), Below = bars, BelowTip = C(0.5f, 0.45f, 0.4f), Mark = yellow, MarkAt = new float2(0f, 0.08f), MarkSize = 0.17f, Disc = 0.96f, EyeX = 0.4f, Bands = new[] { (0.7f, C(0.62f, 0.54f, 0.45f)), (1f, brown) }, Brow = white,
                    };
                }
                case BirdSpecies.GreatGreyOwl:   // a huge round face in grey rings
                {
                    Color grey = C(0.5f, 0.49f, 0.47f), soot = C(0.33f, 0.32f, 0.31f), ash = C(0.72f, 0.7f, 0.67f), yellow = C(0.96f, 0.84f, 0.25f), ring = C(0.66f, 0.64f, 0.61f);
                    return new Form
                    {
                        B = 0.27f, W = 0.16f, H = 0.16f, Z = 0.06f, Pitch = 32f, Head = 0.17f, Neck = 0.15f, HeadAt = new float2(-0.05f, 0.1f), HeadFly = new float2(0f, 0.01f),
                        Bill = 0.03f, BillDeep = 0.032f, BillWide = 0.018f, BillDown = 0.03f, TailZ = -0.54f, TailW = 0.075f, TailBand = 0.06f, TailEnd = soot, Legs = 0.15f, Leg = grey,
                        Chord = 0.25f, Wrist = 0.25f, Tip = 0.17f, Sweep = 0.05f, TipAt = 0.66f, Fingers = 5, FingerLong = 0.17f, Rump = new Coat(grey, grey, ash, ash), Back = new Coat(soot, grey, ash, ash), Breast = new Coat(soot, grey, ash, ash), Front = new Coat(grey, grey, ash, ash),
                        NeckCoat = new Coat(soot, grey, grey, white), Crown = new Coat(soot, grey, soot, grey), Face = new Coat(soot, ash, ash, white), BillBase = yellow, BillTip = yellow, Tail = grey,
                        Inner = grey, Outer = C(0.62f, 0.57f, 0.48f), WingTip = soot, Below = ash, BelowTip = soot, Mark = yellow, MarkAt = new float2(0f, 0.1f), MarkSize = 0.115f, Disc = 1.2f, EyeX = 0.3f, Brow = white, BowTie = true,
                        Bands = new[] { (0.28f, grey), (0.35f, soot), (0.52f, ring), (0.59f, soot), (0.76f, ring), (0.83f, soot), (0.93f, ring), (1f, C(0.17f, 0.15f, 0.14f)) },
                    };
                }
                case BirdSpecies.EagleOwl:   // the largest: barrel-bodied, tawny and black, ear tufts, orange eyes, very broad wings
                {
                    Color umber = C(0.36f, 0.26f, 0.16f), bark = C(0.20f, 0.14f, 0.09f), tawny = C(0.66f, 0.49f, 0.30f), buff = C(0.76f, 0.61f, 0.41f), orange = C(0.98f, 0.52f, 0.06f);
                    return new Form
                    {
                        B = 0.31f, W = 0.195f, H = 0.19f, Z = 0.03f, Pitch = 36f, Head = 0.145f, Neck = 0.145f, HeadAt = new float2(-0.05f, 0.12f), HeadFly = new float2(0f, 0.01f),
                        Bill = 0.035f, BillDeep = 0.03f, BillWide = 0.02f, BillDown = 0.03f, TailZ = -0.52f, TailW = 0.095f, Legs = 0.13f, Leg = buff, Ears = 0.095f, Crest = bark,
                        Chord = 0.27f, Wrist = 0.27f, Tip = 0.18f, WristAt = 0.46f, TipAt = 0.66f, Sweep = 0.04f, Fingers = 5, FingerLong = 0.16f,
                        Rump = new Coat(umber, umber, tawny, tawny), Back = new Coat(bark, umber, tawny, buff), Breast = new Coat(bark, umber, tawny, tawny), Front = new Coat(umber, tawny, tawny, tawny), NeckCoat = new Coat(bark, umber, tawny, white), Crown = new Coat(bark, umber, tawny, tawny), Face = new Coat(umber, tawny, tawny, buff),
                        BillBase = dark, BillTip = black, Tail = umber, Inner = umber, Outer = C(0.44f, 0.32f, 0.20f), WingTip = bark, Below = buff, BelowTip = C(0.42f, 0.32f, 0.22f), Mark = orange, MarkAt = new float2(0f, 0.14f), MarkSize = 0.21f, Disc = 1.02f, EyeX = 0.44f, Bands = new[] { (0.88f, tawny), (1f, bark) }, Brow = C(0.86f, 0.80f, 0.70f), Fleck = bark, Flecks = OwlStreaks,
                    };
                }
                case BirdSpecies.UralOwl:   // pale and plain-faced, small dark eyes, a long tail
                {
                    Color dun = C(0.56f, 0.51f, 0.44f), umber = C(0.38f, 0.33f, 0.27f), pale = C(0.80f, 0.76f, 0.69f), disc = C(0.72f, 0.68f, 0.61f);
                    return new Form
                    {
                        B = 0.27f, W = 0.15f, H = 0.15f, Z = 0.09f, Pitch = 27f, Head = 0.13f, Neck = 0.125f, HeadAt = new float2(-0.05f, 0.1f), HeadFly = new float2(0f, 0.01f),
                        Bill = 0.03f, BillDeep = 0.022f, BillWide = 0.016f, BillDown = 0.024f, TailZ = -0.58f, TailW = 0.075f, TailMid = 0.05f, Legs = 0.16f, Leg = pale,
                        Chord = 0.24f, Wrist = 0.24f, Tip = 0.16f, TipAt = 0.66f, Sweep = 0.05f, Fingers = 5, FingerLong = 0.15f,
                        Rump = new Coat(dun, dun, pale, pale), Back = new Coat(umber, dun, pale, pale), Breast = new Coat(umber, dun, pale, pale), Front = new Coat(dun, pale, pale, pale), NeckCoat = new Coat(umber, dun, pale, pale), Crown = new Coat(dun, dun, disc, pale), Face = new Coat(dun, disc, disc, disc),
                        BillBase = C(0.90f, 0.76f, 0.30f), BillTip = C(0.86f, 0.70f, 0.26f), Tail = dun, Inner = dun, Outer = C(0.66f, 0.61f, 0.53f), WingTip = umber, Band = umber, Below = pale, BelowTip = C(0.52f, 0.48f, 0.42f), Mark = C(0.04f, 0.03f, 0.03f), MarkAt = new float2(0f, 0.1f), MarkSize = 0.14f, Disc = 1.08f, EyeX = 0.36f, Bands = new[] { (0.9f, C(0.78f, 0.75f, 0.69f)), (1f, umber) }, Fleck = umber, Flecks = OwlStreaks,
                    };
                }
                case BirdSpecies.TengmalmsOwl:   // small, with a large square head; white frames round yellow eyes that make it look surprised
                {
                    Color brown = C(0.38f, 0.28f, 0.20f), pale = C(0.84f, 0.79f, 0.71f), yellow = C(0.98f, 0.85f, 0.18f);
                    return new Form
                    {
                        B = 0.3f, W = 0.175f, H = 0.175f, Z = 0.05f, Pitch = 34f, Head = 0.185f, Neck = 0.165f, HeadAt = new float2(-0.09f, 0.11f), HeadFly = new float2(-0.01f, 0.01f),
                        Bill = 0.03f, BillDeep = 0.022f, BillWide = 0.018f, BillDown = 0.022f, TailZ = -0.5f, TailW = 0.075f, Legs = 0.1f, Leg = white,
                        Chord = 0.25f, Wrist = 0.25f, Tip = 0.18f, Round = 0.13f, Sweep = 0.05f,
                        Rump = new Coat(brown, brown, pale, pale), Back = new Coat(brown, brown, pale, pale), Breast = new Coat(brown, brown, pale, pale), Front = new Coat(brown, brown, pale, pale), NeckCoat = new Coat(brown, brown, brown, pale), Crown = new Coat(brown, brown, brown, brown), Face = new Coat(brown, white, white, white),
                        BillBase = C(0.92f, 0.82f, 0.45f), BillTip = C(0.88f, 0.76f, 0.36f), Tail = brown, Inner = brown, Outer = brown, WingTip = C(0.30f, 0.22f, 0.16f), Bar = pale, Below = pale, BelowTip = C(0.50f, 0.43f, 0.35f), Mark = yellow, MarkAt = new float2(0f, 0.1f), MarkSize = 0.2f, Disc = 0.98f, Square = 0.1f, EyeX = 0.43f, Bands = new[] { (0.82f, white), (1f, C(0.15f, 0.10f, 0.08f)) },
                    };
                }
                case BirdSpecies.LongEaredOwl:   // slim, long ear tufts close together, orange eyes in a rusty face
                {
                    Color brown = C(0.42f, 0.33f, 0.22f), ochre = C(0.78f, 0.58f, 0.34f), rust = C(0.76f, 0.50f, 0.28f), dusk = C(0.18f, 0.13f, 0.09f), orange = C(0.98f, 0.50f, 0.08f);
                    return new Form
                    {
                        B = 0.3f, W = 0.125f, H = 0.125f, Z = 0.02f, Pitch = 27f, Head = 0.115f, Neck = 0.11f, HeadAt = new float2(-0.09f, 0.12f), HeadFly = new float2(0f, 0.01f),
                        Bill = 0.03f, BillDeep = 0.022f, BillWide = 0.015f, BillDown = 0.024f, TailZ = -0.56f, TailW = 0.07f, Legs = 0.15f, Leg = ochre, Ears = 0.12f, Crest = dusk,
                        Chord = 0.18f, Wrist = 0.18f, Tip = 0.13f, WristAt = 0.48f, TipAt = 0.8f, Round = 0.12f, Sweep = 0.05f,
                        Rump = new Coat(brown, brown, ochre, ochre), Back = new Coat(brown, brown, ochre, ochre), Breast = new Coat(brown, brown, ochre, ochre), Front = new Coat(brown, ochre, ochre, ochre), NeckCoat = new Coat(brown, brown, ochre, ochre), Crown = new Coat(brown, brown, rust, rust), Face = new Coat(brown, rust, rust, rust),
                        BillBase = dusk, BillTip = dusk, Tail = brown, Inner = brown, Outer = C(0.72f, 0.52f, 0.30f), WingTip = C(0.34f, 0.26f, 0.18f), Band = dusk, Below = C(0.86f, 0.76f, 0.60f), BelowTip = C(0.46f, 0.37f, 0.27f), Mark = orange, MarkAt = new float2(0f, 0.1f), MarkSize = 0.19f, Disc = 1.04f, Bands = new[] { (0.86f, rust), (1f, dusk) }, Brow = C(0.90f, 0.86f, 0.78f), Fleck = dusk, Flecks = OwlStreaks,
                    };
                }
                case BirdSpecies.SnowyOwl:   // the male: white all over, yellow eyes
                {
                    Color snow = C(0.95f, 0.95f, 0.94f), yellow = C(0.98f, 0.82f, 0.12f);
                    return new Form
                    {
                        B = 0.32f, W = 0.18f, H = 0.175f, Z = 0f, Pitch = 30f, Head = 0.125f, Neck = 0.13f, HeadAt = new float2(-0.05f, 0.11f), HeadFly = new float2(0.01f, 0.01f),
                        Bill = 0.03f, BillDeep = 0.024f, BillWide = 0.017f, BillDown = 0.026f, TailZ = -0.5f, TailW = 0.085f, Legs = 0.07f, Leg = snow,
                        Chord = 0.24f, Wrist = 0.23f, Tip = 0.15f, WristAt = 0.45f, TipAt = 0.66f, Sweep = 0.07f, Fingers = 4, FingerLong = 0.16f,
                        Rump = new Coat(snow), Back = new Coat(snow), Breast = new Coat(snow), Front = new Coat(snow), NeckCoat = new Coat(snow), Crown = new Coat(snow), Face = new Coat(snow),
                        BillBase = dark, BillTip = black, Tail = snow, Inner = snow, Outer = snow, WingTip = C(0.88f, 0.88f, 0.87f), Mark = yellow, MarkAt = new float2(0f, 0.14f), MarkSize = 0.17f, Disc = 0.95f, EyeX = 0.38f, Bands = new[] { (0.9f, snow), (1f, C(0.84f, 0.84f, 0.83f)) },
                    };
                }
                case BirdSpecies.HenHarrier:   // the male: pale grey with black wing tips
                {
                    Color pale = C(0.66f, 0.69f, 0.74f), coal = C(0.1f, 0.1f, 0.11f), yellow = C(0.95f, 0.82f, 0.25f);
                    return new Form
                    {
                        B = 0.25f, W = 0.1f, H = 0.105f, Z = 0.07f, Pitch = 18f, Head = 0.085f, Neck = 0.08f, HeadAt = new float2(-0.02f, 0.07f), HeadFly = new float2(0.03f, 0.01f),
                        Bill = 0.04f, BillDeep = 0.022f, BillWide = 0.015f, BillDown = 0.022f, TailZ = -0.55f, TailW = 0.06f, TailBand = 0.04f, TailEnd = C(0.5f, 0.53f, 0.58f), Legs = 0.17f, Leg = yellow,
                        Chord = 0.18f, Wrist = 0.18f, Tip = 0.11f, WristAt = 0.46f, TipAt = 0.62f, Sweep = 0.05f, Fingers = 5, FingerLong = 0.21f,
                        Rump = new Coat(white, white, white, white), Back = new Coat(pale, pale, white, white), Breast = new Coat(pale, pale, white, white), Front = new Coat(pale, pale, pale, white), NeckCoat = new Coat(pale), Crown = new Coat(pale), Face = new Coat(pale),
                        BillBase = yellow, BillTip = coal, Tail = pale, Inner = pale, Outer = pale, WingTip = coal, Below = white, BelowTip = coal,
                    };
                }
                case BirdSpecies.Merlin:
                {
                    Color blue = C(0.4f, 0.47f, 0.58f), rust = C(0.8f, 0.58f, 0.38f), coal = C(0.14f, 0.15f, 0.18f), yellow = C(0.95f, 0.8f, 0.22f);
                    return new Form
                    {
                        B = 0.27f, W = 0.13f, H = 0.13f, Z = 0.04f, Pitch = 22f, Head = 0.1f, Neck = 0.095f, HeadAt = new float2(-0.03f, 0.08f), HeadFly = new float2(0.03f, 0.01f),
                        Bill = 0.045f, BillDeep = 0.028f, BillWide = 0.019f, BillDown = 0.025f, TailZ = -0.52f, TailW = 0.065f, TailBand = 0.08f, TailEnd = coal, Legs = 0.12f, Leg = yellow,
                        Chord = 0.18f, Wrist = 0.17f, Tip = 0.03f, WristAt = 0.38f, TipAt = 0.74f, Sweep = 0.15f,
                        Rump = new Coat(blue, blue, rust, rust), Back = new Coat(blue, blue, rust, rust), Breast = new Coat(blue, blue, rust, rust), Front = new Coat(blue, rust, rust, rust), NeckCoat = new Coat(blue, rust, rust, white), Crown = new Coat(blue, blue, blue, white), Face = new Coat(blue, blue, rust, white),
                        BillBase = yellow, BillTip = coal, Tail = blue, Inner = blue, Outer = C(0.3f, 0.35f, 0.43f), WingTip = coal, Below = C(0.82f, 0.72f, 0.6f), BelowTip = C(0.45f, 0.42f, 0.42f),
                    };
                }
                case BirdSpecies.Gyrfalcon:   // the grey bird of the fells, heavy and broad-winged for a falcon
                {
                    Color ash = C(0.5f, 0.52f, 0.55f), bars = C(0.86f, 0.86f, 0.85f), soot = C(0.27f, 0.29f, 0.32f), yellow = C(0.93f, 0.8f, 0.3f);
                    return new Form
                    {
                        B = 0.29f, W = 0.14f, H = 0.14f, Z = 0.03f, Pitch = 22f, Head = 0.09f, Neck = 0.09f, HeadAt = new float2(-0.01f, 0.08f), HeadFly = new float2(0.04f, 0.01f),
                        Bill = 0.045f, BillDeep = 0.028f, BillWide = 0.02f, BillDown = 0.026f, TailZ = -0.53f, TailW = 0.075f, TailBand = 0.04f, TailEnd = bars, Legs = 0.1f, Leg = yellow,
                        Chord = 0.2f, Wrist = 0.19f, Tip = 0.05f, WristAt = 0.4f, TipAt = 0.76f, Sweep = 0.12f,
                        Rump = new Coat(ash, ash, bars, bars), Back = new Coat(ash, ash, bars, bars), Breast = new Coat(ash, ash, bars, bars), Front = new Coat(ash, bars, bars, bars), NeckCoat = new Coat(ash, ash, bars, white), Crown = new Coat(ash, ash, ash, bars), Face = new Coat(ash, ash, soot, bars),
                        BillBase = yellow, BillTip = soot, Tail = ash, Inner = ash, Outer = C(0.42f, 0.44f, 0.47f), WingTip = soot, Below = bars, BelowTip = C(0.55f, 0.55f, 0.56f),
                    };
                }
                case BirdSpecies.Hobby:   // a swift's wings, a moustache, rust-red trousers
                {
                    Color slate = C(0.25f, 0.29f, 0.35f), hood = C(0.12f, 0.13f, 0.16f), bars = C(0.75f, 0.71f, 0.64f), rust = C(0.72f, 0.33f, 0.2f), yellow = C(0.95f, 0.8f, 0.22f);
                    return new Form
                    {
                        B = 0.26f, W = 0.115f, H = 0.115f, Z = 0.04f, Pitch = 24f, Head = 0.09f, Neck = 0.085f, HeadAt = new float2(-0.02f, 0.08f), HeadFly = new float2(0.03f, 0.01f),
                        Bill = 0.04f, BillDeep = 0.026f, BillWide = 0.018f, BillDown = 0.024f, TailZ = -0.51f, TailW = 0.055f, Legs = 0.11f, Leg = yellow,
                        Chord = 0.15f, Wrist = 0.14f, Tip = 0.02f, WristAt = 0.34f, TipAt = 0.72f, Sweep = 0.22f,
                        Rump = new Coat(slate, slate, rust, rust), Back = new Coat(slate, slate, bars, bars), Breast = new Coat(slate, slate, bars, bars), Front = new Coat(slate, bars, bars, bars), NeckCoat = new Coat(hood, hood, white, white), Crown = new Coat(hood, hood, white, white), Face = new Coat(hood, white, hood, white),
                        BillBase = yellow, BillTip = hood, Tail = slate, Inner = slate, Outer = C(0.19f, 0.22f, 0.27f), WingTip = hood, Below = bars, BelowTip = C(0.42f, 0.41f, 0.42f),
                    };
                }
                case BirdSpecies.Goshawk:
                {
                    Color slate = C(0.4f, 0.43f, 0.48f), bars = C(0.78f, 0.78f, 0.78f);
                    return new Form
                    {
                        B = 0.27f, W = 0.115f, H = 0.12f, Z = 0.04f, Pitch = 24f, Head = 0.075f, Neck = 0.075f, HeadAt = new float2(0f, 0.085f), HeadFly = new float2(0.06f, 0.02f),
                        Bill = 0.045f, BillDeep = 0.024f, BillWide = 0.016f, BillDown = 0.025f, TailZ = -0.52f, TailW = 0.07f, TailBand = 0.05f, TailEnd = C(0.2f, 0.22f, 0.25f), Legs = 0.12f,
                        Leg = C(0.9f, 0.78f, 0.25f), Chord = 0.21f, Wrist = 0.21f, Tip = 0.15f, WristAt = 0.44f, TipAt = 0.62f, Sweep = 0.07f, Fingers = 6, FingerLong = 0.19f, Rump = new Coat(slate, slate, white, white),
                        Back = new Coat(slate, slate, bars, bars), Breast = new Coat(slate, slate, bars, bars), Front = new Coat(slate, bars, bars, bars), NeckCoat = new Coat(slate, slate, bars, white), Crown = new Coat(slate, white, slate, white), Face = new Coat(slate, white, slate, white), BillBase = C(0.6f, 0.65f, 0.7f), BillTip = black, Tail = C(0.45f, 0.48f, 0.53f),
                        Inner = slate, Outer = slate, WingTip = C(0.3f, 0.32f, 0.36f), Below = bars, BelowTip = C(0.55f, 0.56f, 0.58f),
                    };
                }
                case BirdSpecies.LongTailedSkua:
                {
                    Color ash = C(0.45f, 0.45f, 0.47f), lemon = C(0.93f, 0.87f, 0.66f);
                    return new Form
                    {
                        B = 0.21f, W = 0.085f, H = 0.085f, Z = 0.12f, Pitch = 6f, Head = 0.062f, Neck = 0.055f, HeadAt = new float2(0.01f, 0.075f), HeadFly = new float2(0.05f, 0.02f),
                        Bill = 0.055f, BillDeep = 0.017f, BillWide = 0.012f, BillDown = 0.012f, TailZ = -0.2f, TailW = 0.05f, Streamer = 0.3f, Legs = 0.12f, Leg = black,
                        Chord = 0.13f, Wrist = 0.12f, Tip = 0.025f, WristAt = 0.42f, Sweep = 0.14f, Rump = new Coat(ash, ash, ash, ash), Back = new Coat(ash, ash, white, white), Breast = new Coat(ash, ash, white, white), Front = new Coat(ash, white, white, white),
                        NeckCoat = new Coat(lemon, lemon, lemon, white), Crown = new Coat(black, black, lemon, white), Face = new Coat(black, black, lemon, white), BillBase = black, BillTip = black, Tail = black, Inner = ash, Outer = C(0.2f, 0.2f, 0.22f), WingTip = black,
                    };
                }
                case BirdSpecies.Dotterel:
                {
                    Color brown = C(0.42f, 0.36f, 0.29f), grey = C(0.55f, 0.55f, 0.55f), rust = C(0.76f, 0.36f, 0.15f);
                    return new Form
                    {
                        B = 0.29f, W = 0.14f, H = 0.14f, Pitch = 16f, Head = 0.1f, Neck = 0.075f, HeadAt = new float2(0f, 0.12f), HeadFly = new float2(0.06f, 0.03f), Bill = 0.055f,
                        BillDeep = 0.013f, BillWide = 0.011f, TailZ = -0.47f, TailW = 0.06f, Legs = 0.2f, Leg = C(0.75f, 0.65f, 0.25f), Chord = 0.17f, Wrist = 0.155f, Tip = 0.04f,
                        Sweep = 0.13f, Rump = new Coat(brown, brown, white, white), Back = new Coat(brown, brown, black, black), Breast = new Coat(brown, brown, rust, rust), Front = new Coat(brown, white, white, white), NeckCoat = new Coat(brown, grey, grey, grey), Crown = new Coat(black, black, white, white), Face = new Coat(black, black, white, white), BillBase = black,
                        BillTip = black, Tail = brown, Inner = brown, Outer = C(0.3f, 0.26f, 0.21f), WingTip = C(0.27f, 0.23f, 0.19f),
                    };
                }
                case BirdSpecies.BlackWoodpecker:
                {
                    Color ink = C(0.05f, 0.05f, 0.06f), red = C(0.85f, 0.1f, 0.08f);
                    return new Form
                    {
                        B = 0.27f, W = 0.11f, H = 0.115f, Z = 0f, Pitch = 24f, Head = 0.075f, Neck = 0.06f, HeadAt = new float2(-0.02f, 0.13f), HeadFly = new float2(0.09f, 0.03f),
                        Bill = 0.12f, BillDeep = 0.018f, BillWide = 0.013f, TailZ = -0.46f, TailW = 0.05f, TailMid = 0.05f, Legs = 0.12f, Leg = C(0.4f, 0.4f, 0.42f), CrestBack = 0.03f,
                        CrestUp = 0.02f, Crest = red, Chord = 0.24f, Wrist = 0.23f, Tip = 0.13f, Sweep = 0.06f, Rump = new Coat(ink), Back = new Coat(ink), Breast = new Coat(ink),
                        Front = new Coat(ink), NeckCoat = new Coat(ink), Crown = new Coat(red, ink, ink, ink), Face = new Coat(red, ink, ink, ink), BillBase = C(0.85f, 0.84f, 0.76f), BillTip = C(0.6f, 0.6f, 0.58f), Tail = ink, Inner = ink, Outer = ink,
                        WingTip = ink,
                    };
                }
                case BirdSpecies.SpottedWoodpecker:
                {
                    Color red = C(0.86f, 0.12f, 0.09f), buff = C(0.88f, 0.83f, 0.74f);
                    return new Form
                    {
                        B = 0.28f, W = 0.125f, H = 0.13f, Z = 0f, Pitch = 24f, Head = 0.095f, Neck = 0.08f, HeadAt = new float2(-0.03f, 0.1f), HeadFly = new float2(0.05f, 0.02f),
                        Bill = 0.095f, BillDeep = 0.02f, BillWide = 0.015f, TailZ = -0.47f, TailW = 0.05f, TailMid = 0.04f, Legs = 0.12f, Leg = C(0.4f, 0.4f, 0.42f), Chord = 0.25f,
                        Wrist = 0.24f, Tip = 0.12f, Sweep = 0.06f, Rump = new Coat(black, black, red, red), Back = new Coat(black, black, buff, red), Breast = new Coat(black, white, buff, buff), Front = new Coat(black, buff, buff, buff), NeckCoat = new Coat(red, black, white, buff), Crown = new Coat(black, black, white, buff),
                        Face = new Coat(black, white, white, black), BillBase = black, BillTip = black, Tail = black, Inner = black, Outer = black, WingTip = black, Band = white, Bar = white,
                    };
                }
                case BirdSpecies.Crossbill:
                    return Small(C(0.62f, 0.2f, 0.14f), C(0.78f, 0.24f, 0.16f), C(0.8f, 0.24f, 0.15f), C(0.72f, 0.42f, 0.36f), C(0.8f, 0.24f, 0.15f), C(0.74f, 0.22f, 0.15f), C(0.22f, 0.17f, 0.15f), C(0.2f, 0.16f, 0.14f), C(0.32f, 0.29f, 0.28f), f => { f.W = 0.165f; f.H = 0.165f; f.Head = 0.13f; f.Bill = 0.075f; f.BillDeep = 0.042f; f.BillWide = 0.028f; f.BillDown = 0.035f; f.TailMid = -0.05f; f.TailZ = -0.48f; f.Rump = new Coat(C(0.90f, 0.30f, 0.20f), C(0.90f, 0.30f, 0.20f), C(0.72f, 0.42f, 0.36f), C(0.72f, 0.42f, 0.36f)); });
                case BirdSpecies.SiberianJay:
                {
                    Color grey = C(0.5f, 0.46f, 0.41f), cap = C(0.27f, 0.22f, 0.19f), fox = C(0.74f, 0.38f, 0.16f);
                    return new Form
                    {
                        B = 0.27f, W = 0.135f, H = 0.135f, Z = 0.03f, Pitch = 20f, Head = 0.1f, Neck = 0.09f, HeadAt = new float2(0f, 0.09f), HeadFly = new float2(0.05f, 0.02f),
                        Bill = 0.06f, BillDeep = 0.017f, BillWide = 0.014f, BillDown = 0.008f, TailZ = -0.52f, TailW = 0.075f, TailMid = 0.03f, Legs = 0.12f, Leg = black,
                        Chord = 0.25f, Wrist = 0.24f, Tip = 0.12f, Sweep = 0.06f, Rump = new Coat(fox, fox, grey, fox), Back = new Coat(grey, grey, grey, grey), Breast = new Coat(grey, grey, grey, grey), Front = new Coat(grey), NeckCoat = new Coat(cap, grey, grey, grey),
                        Crown = new Coat(cap, cap, cap, grey), Face = new Coat(C(0.6f, 0.52f, 0.42f), cap, cap, grey), BillBase = black, BillTip = black, Tail = fox, Inner = grey, Outer = grey, WingTip = C(0.32f, 0.28f, 0.25f), Bar = fox,
                        Band = fox,
                    };
                }
                case BirdSpecies.Jay:
                {
                    Color rose = C(0.68f, 0.5f, 0.42f), blue = C(0.3f, 0.52f, 0.82f);
                    return new Form
                    {
                        B = 0.27f, W = 0.135f, H = 0.135f, Z = 0.02f, Pitch = 18f, Head = 0.095f, Neck = 0.085f, HeadAt = new float2(0.01f, 0.09f), HeadFly = new float2(0.06f, 0.02f),
                        Bill = 0.075f, BillDeep = 0.025f, BillWide = 0.018f, BillDown = 0.01f, TailZ = -0.5f, TailW = 0.075f, Legs = 0.12f, Leg = C(0.6f, 0.45f, 0.38f), Chord = 0.25f,
                        Wrist = 0.24f, Tip = 0.12f, Sweep = 0.06f, Rump = new Coat(white), Back = new Coat(rose, rose, rose, rose), Breast = new Coat(rose, rose, rose, rose), Front = new Coat(rose), NeckCoat = new Coat(rose), Crown = new Coat(C(0.75f, 0.62f, 0.55f), rose, rose, white),
                        Face = new Coat(C(0.75f, 0.62f, 0.55f), rose, black, white), BillBase = black, BillTip = black, Tail = black, Inner = rose, Outer = black, WingTip = black, Band = blue, Bar = blue,
                    };
                }
                case BirdSpecies.HawkOwl:
                {
                    Color brown = C(0.33f, 0.27f, 0.22f), bars = C(0.68f, 0.64f, 0.58f);
                    return new Form
                    {
                        B = 0.26f, W = 0.13f, H = 0.13f, Z = 0.06f, Pitch = 30f, Head = 0.12f, Neck = 0.115f, HeadAt = new float2(-0.05f, 0.08f), HeadFly = new float2(0f, 0.01f),
                        Bill = 0.03f, BillDeep = 0.02f, BillWide = 0.015f, BillDown = 0.02f, TailZ = -0.54f, TailW = 0.055f, TailMid = 0.05f, Legs = 0.16f, Leg = white,
                        Chord = 0.2f, Wrist = 0.2f, Tip = 0.13f, Round = 0.13f, Sweep = 0.09f, Rump = new Coat(brown, brown, bars, bars), Back = new Coat(brown, brown, bars, bars), Breast = new Coat(brown, brown, bars, bars), Front = new Coat(brown, bars, bars, bars), NeckCoat = new Coat(brown, brown, black, bars),
                        Crown = new Coat(brown, black, black, white), Face = new Coat(white, white, white, white), BillBase = C(0.9f, 0.8f, 0.3f), BillTip = C(0.85f, 0.72f, 0.25f), Tail = brown, Inner = brown, Outer = brown, WingTip = C(0.25f, 0.2f, 0.17f), Below = bars,
                        BelowTip = C(0.45f, 0.42f, 0.38f), Mark = C(0.95f, 0.8f, 0.15f), MarkAt = new float2(0f, 0.12f), MarkSize = 0.16f, Disc = 1.02f, EyeX = 0.38f, SideBars = true, Bands = new[] { (0.74f, white), (1f, black) },
                    };
                }
                case BirdSpecies.Nuthatch:
                    return Small(C(0.44f, 0.52f, 0.62f), C(0.82f, 0.52f, 0.28f), C(0.86f, 0.62f, 0.38f), C(0.88f, 0.72f, 0.52f), C(0.44f, 0.52f, 0.62f), white, C(0.38f, 0.44f, 0.52f), C(0.3f, 0.34f, 0.4f), C(0.4f, 0.42f, 0.46f), f => { f.Crown = new Coat(C(0.44f, 0.52f, 0.62f), black, white, white); f.Face = new Coat(C(0.44f, 0.52f, 0.62f), black, white, white); f.W = 0.155f; f.H = 0.14f; f.B = 0.3f; f.Head = 0.12f; f.Bill = 0.12f; f.BillDeep = 0.02f; f.TailZ = -0.44f; f.Pitch = 8f; f.Legs = 0.08f; });
                case BirdSpecies.Cuckoo:
                {
                    Color grey = C(0.5f, 0.54f, 0.6f), bars = C(0.8f, 0.8f, 0.8f);
                    return new Form
                    {
                        B = 0.25f, W = 0.1f, H = 0.1f, Z = 0.08f, Pitch = 10f, Head = 0.07f, Neck = 0.062f, HeadAt = new float2(0.02f, 0.065f), HeadFly = new float2(0.06f, 0.02f),
                        Bill = 0.06f, BillDeep = 0.014f, BillWide = 0.012f, BillDown = 0.012f, TailZ = -0.53f, TailW = 0.065f, TailMid = 0.05f, Legs = 0.07f, Leg = C(0.92f, 0.75f, 0.2f),
                        Chord = 0.17f, Wrist = 0.17f, Tip = 0.03f, WristAt = 0.38f, Sweep = 0.14f, Rump = new Coat(grey, grey, bars, bars), Back = new Coat(grey, grey, bars, bars), Breast = new Coat(grey, grey, bars, bars), Front = new Coat(grey),
                        NeckCoat = new Coat(grey), Crown = new Coat(grey), Face = new Coat(grey), BillBase = C(0.85f, 0.72f, 0.25f), BillTip = black, Tail = C(0.24f, 0.26f, 0.3f), Inner = grey, Outer = C(0.38f, 0.41f, 0.46f), WingTip = C(0.32f, 0.34f, 0.38f),
                        Below = bars, BelowTip = C(0.5f, 0.52f, 0.55f),
                    };
                }
                case BirdSpecies.Redshank:
                {
                    Color brown = C(0.44f, 0.36f, 0.27f), fawn = C(0.74f, 0.66f, 0.55f), red = C(0.92f, 0.28f, 0.12f);
                    return new Form
                    {
                        B = 0.27f, W = 0.115f, H = 0.12f, Z = -0.03f, Pitch = 10f, Head = 0.08f, Neck = 0.055f, HeadAt = new float2(0.02f, 0.13f), HeadFly = new float2(0.07f, 0.03f),
                        Bill = 0.14f, BillDeep = 0.012f, BillWide = 0.01f, TailZ = -0.47f, TailW = 0.055f, Legs = 0.28f, Leg = red, Chord = 0.17f, Wrist = 0.155f,
                        Tip = 0.04f, Sweep = 0.14f, Rump = new Coat(white), Back = new Coat(brown, brown, fawn, white), Breast = new Coat(brown, brown, fawn, white), Front = new Coat(brown, fawn, fawn, fawn), NeckCoat = new Coat(brown, brown, fawn, fawn), Crown = new Coat(brown, brown, fawn, white), Face = new Coat(brown, brown, fawn, white),
                        BillBase = red, BillTip = black, Tail = white, TailEnd = brown, Inner = brown, Outer = C(0.28f, 0.22f, 0.17f), WingTip = C(0.24f, 0.19f, 0.15f), Band = white, Below = white,
                        BelowTip = C(0.5f, 0.46f, 0.42f),
                    };
                }
                case BirdSpecies.Razorbill:
                {
                    Color ink = C(0.06f, 0.06f, 0.07f);
                    return new Form
                    {
                        B = 0.32f, W = 0.16f, H = 0.15f, Z = -0.07f, Pitch = 3f, Head = 0.092f, Neck = 0.088f, HeadAt = new float2(-0.01f, 0.13f), HeadFly = new float2(0.08f, 0.02f),
                        Bill = 0.105f, BillDeep = 0.044f, BillWide = 0.013f, BillDown = 0.015f, BillSteps = 2, TailZ = -0.5f, TailW = 0.045f, TailMid = 0.03f, TailUp = 0.06f, Legs = 0.1f,
                        Chord = 0.15f, Wrist = 0.135f, Tip = 0.05f, Sweep = 0.1f,
                        Rump = new Coat(ink, ink, white, white), Back = new Coat(ink, ink, white, white), Breast = new Coat(ink, ink, white, white), Front = new Coat(ink, ink, white, white), NeckCoat = new Coat(ink), Crown = new Coat(ink), Face = new Coat(ink),
                        BillBase = ink, BillTip = ink, Tail = ink, Inner = ink, Outer = ink, WingTip = ink, Below = white, BelowTip = C(0.4f, 0.4f, 0.41f), Bar = white, Mark = white, MarkAt = new float2(0.85f, 0.1f), MarkSize = 0.2f,
                    };
                }
                case BirdSpecies.Shag:
                {
                    Color bottle = C(0.05f, 0.12f, 0.10f), gloss = C(0.08f, 0.16f, 0.14f), yellow = C(0.95f, 0.82f, 0.25f);
                    return new Form
                    {
                        B = 0.3f, W = 0.1f, H = 0.09f, Z = -0.12f, Pitch = 12f, Head = 0.045f, Neck = 0.034f, HeadAt = new float2(0.02f, 0.27f), HeadFly = new float2(0.18f, 0.03f), NeckBow = 0.02f,
                        Bill = 0.09f, BillDeep = 0.014f, BillWide = 0.011f, BillDown = 0.012f, TailZ = -0.5f, TailW = 0.045f, TailMid = 0.03f, Legs = 0.11f, Leg = bottle, CrestBack = -0.055f, CrestUp = 0.055f, Crest = bottle,
                        Chord = 0.18f, Wrist = 0.165f, Tip = 0.07f, Sweep = 0.09f,
                        Rump = new Coat(bottle), Back = new Coat(gloss, gloss, bottle, bottle), Breast = new Coat(gloss, gloss, bottle, bottle), Front = new Coat(bottle), NeckCoat = new Coat(bottle), Crown = new Coat(bottle), Face = new Coat(bottle, bottle, yellow, yellow),
                        BillBase = yellow, BillTip = C(0.3f, 0.28f, 0.22f), Tail = bottle, Inner = gloss, Outer = bottle, WingTip = bottle,
                    };
                }
                case BirdSpecies.CommonScoter:
                {
                    Color ink = C(0.05f, 0.05f, 0.055f), quill = C(0.24f, 0.23f, 0.23f);
                    return new Form
                    {
                        B = 0.32f, W = 0.165f, H = 0.14f, Z = -0.05f, Pitch = 3f, Head = 0.085f, Neck = 0.06f, HeadAt = new float2(-0.02f, 0.15f), HeadFly = new float2(0.09f, 0.02f),
                        Bill = 0.09f, BillDeep = 0.036f, BillWide = 0.022f, BillDown = 0.022f, TailZ = -0.53f, TailW = 0.04f, TailMid = 0.04f, TailUp = 0.07f, Legs = 0.1f,
                        Chord = 0.18f, Wrist = 0.16f, Tip = 0.05f, Sweep = 0.12f,
                        Rump = new Coat(ink), Back = new Coat(ink), Breast = new Coat(ink), Front = new Coat(ink), NeckCoat = new Coat(ink), Crown = new Coat(ink), Face = new Coat(ink),
                        BillBase = ink, BillTip = C(0.95f, 0.72f, 0.12f), Tail = ink, Inner = ink, Outer = quill, WingTip = quill,
                    };
                }
                case BirdSpecies.Teal:
                {
                    Color chestnut = C(0.50f, 0.24f, 0.12f), green = C(0.04f, 0.36f, 0.20f), pearl = C(0.60f, 0.60f, 0.61f), butter = C(0.93f, 0.82f, 0.42f), fawn = C(0.80f, 0.74f, 0.62f);
                    return new Form
                    {
                        B = 0.32f, W = 0.155f, H = 0.135f, Z = -0.06f, Pitch = 3f, Head = 0.095f, Neck = 0.066f, HeadAt = new float2(-0.02f, 0.16f), HeadFly = new float2(0.09f, 0.03f),
                        Bill = 0.085f, BillDeep = 0.02f, BillWide = 0.022f, BillDown = 0.01f, TailZ = -0.48f, TailW = 0.055f, Legs = 0.1f,
                        Chord = 0.18f, Wrist = 0.155f, Tip = 0.04f, Sweep = 0.13f,
                        Rump = new Coat(black, black, butter, butter), Back = new Coat(pearl, pearl, pearl, white), Breast = new Coat(pearl, pearl, pearl, white), Front = new Coat(fawn), NeckCoat = new Coat(chestnut), Crown = new Coat(chestnut, green, chestnut, chestnut), Face = new Coat(chestnut),
                        BillBase = black, BillTip = black, Tail = C(0.35f, 0.33f, 0.31f), Inner = C(0.44f, 0.42f, 0.40f), Outer = C(0.36f, 0.34f, 0.32f), WingTip = C(0.32f, 0.30f, 0.28f), Band = green, Bar = white, Below = white, BelowTip = C(0.5f, 0.48f, 0.46f),
                        Mark = green, MarkAt = new float2(-0.1f, 0.18f), MarkSize = 0.5f,
                    };
                }
                case BirdSpecies.CommonTern:
                {
                    Color grey = C(0.66f, 0.69f, 0.73f), orange = C(0.92f, 0.28f, 0.08f);
                    return new Form
                    {
                        B = 0.23f, W = 0.088f, H = 0.088f, Z = 0.08f, Pitch = 0f, Head = 0.07f, Neck = 0.06f, HeadAt = new float2(0.01f, 0.055f), HeadFly = new float2(0.06f, 0.015f),
                        Bill = 0.12f, BillDeep = 0.016f, BillWide = 0.012f, BillDown = 0.01f, TailZ = -0.33f, TailW = 0.09f, TailMid = -0.14f, Streamer = 0.13f, Legs = 0.09f, Leg = orange,
                        Chord = 0.145f, Wrist = 0.13f, Tip = 0.025f, WristAt = 0.42f, TipAt = 0.68f, Sweep = 0.15f,
                        Rump = new Coat(white), Back = new Coat(grey, grey, white, white), Breast = new Coat(grey, grey, white, white), Front = new Coat(grey, white, white, white),
                        NeckCoat = new Coat(black, white, white, white), Crown = new Coat(black, black, white, white), Face = new Coat(black, black, white, white),
                        BillBase = orange, BillTip = black, Tail = white, Inner = grey, Outer = grey, WingTip = C(0.26f, 0.27f, 0.30f), Below = white, BelowTip = C(0.3f, 0.3f, 0.33f),
                    };
                }
                case BirdSpecies.LesserBlackBackedGull: return GullForm(C(0.26f, 0.28f, 0.32f), C(0.95f, 0.78f, 0.15f), 0.85f);
                case BirdSpecies.RockPtarmigan:
                {
                    Color stone = C(0.46f, 0.44f, 0.41f), pale = C(0.62f, 0.59f, 0.55f), red = C(0.88f, 0.12f, 0.08f);
                    return new Form
                    {
                        B = 0.31f, W = 0.175f, H = 0.17f, Pitch = 8f, Head = 0.09f, Neck = 0.085f, HeadAt = new float2(-0.01f, 0.14f), HeadFly = new float2(0.07f, 0.02f),
                        Bill = 0.038f, BillDeep = 0.02f, BillWide = 0.018f, BillDown = 0.01f, TailZ = -0.48f, TailW = 0.11f, Legs = 0.09f, Leg = white,
                        Chord = 0.25f, Wrist = 0.24f, Tip = 0.1f, Sweep = 0.08f,
                        Rump = new Coat(stone, stone, white, white), Back = new Coat(stone, pale, white, white), Breast = new Coat(stone, pale, stone, white), Front = new Coat(stone, stone, pale, pale), NeckCoat = new Coat(stone), Crown = new Coat(stone), Face = new Coat(stone, stone, pale, pale),
                        BillBase = black, BillTip = black, Tail = black, Inner = pale, Outer = white, WingTip = white, Mark = red, MarkAt = new float2(0.25f, 0.6f), MarkSize = 0.3f,
                    };
                }
                case BirdSpecies.HazelGrouse:
                {
                    Color ash = C(0.50f, 0.48f, 0.46f), rust = C(0.56f, 0.34f, 0.20f), spot = C(0.80f, 0.75f, 0.68f), wing = C(0.46f, 0.37f, 0.28f);
                    return new Form
                    {
                        B = 0.29f, W = 0.16f, H = 0.16f, Z = 0.01f, Pitch = 14f, Head = 0.085f, Neck = 0.08f, HeadAt = new float2(0f, 0.14f), HeadFly = new float2(0.07f, 0.02f),
                        Bill = 0.04f, BillDeep = 0.022f, BillWide = 0.018f, BillDown = 0.012f, TailZ = -0.5f, TailW = 0.12f, TailMid = 0.03f, TailBand = 0.06f, TailEnd = black, Legs = 0.1f, Leg = C(0.55f, 0.50f, 0.45f),
                        CrestBack = 0.02f, CrestUp = 0.05f, Crest = ash, Chord = 0.26f, Wrist = 0.25f, Tip = 0.11f, Sweep = 0.06f,
                        Rump = new Coat(ash, ash, spot, spot), Back = new Coat(ash, ash, rust, spot), Breast = new Coat(ash, rust, spot, spot), Front = new Coat(rust, rust, spot, spot), NeckCoat = new Coat(ash, ash, black, black), Crown = new Coat(ash, ash, white, black), Face = new Coat(ash, ash, black, black),
                        BillBase = black, BillTip = black, Tail = ash, Inner = wing, Outer = wing, WingTip = C(0.40f, 0.33f, 0.26f), Bar = spot, Mark = C(0.85f, 0.15f, 0.10f), MarkAt = new float2(0.25f, 0.5f), MarkSize = 0.18f,
                    };
                }
                case BirdSpecies.Dunlin:
                {
                    Color chestnut = C(0.60f, 0.35f, 0.18f), pale = C(0.80f, 0.75f, 0.68f), quill = C(0.33f, 0.28f, 0.24f);
                    return new Form
                    {
                        B = 0.27f, W = 0.125f, H = 0.125f, Z = -0.03f, Pitch = 5f, Head = 0.085f, Neck = 0.068f, HeadAt = new float2(0.02f, 0.09f), HeadFly = new float2(0.05f, 0.02f),
                        Bill = 0.17f, BillDeep = 0.013f, BillWide = 0.01f, BillDown = 0.035f, BillSteps = 3, TailZ = -0.45f, TailW = 0.05f, Legs = 0.17f, Leg = black,
                        Chord = 0.18f, Wrist = 0.165f, Tip = 0.045f, Sweep = 0.13f,
                        Rump = new Coat(quill, white, white, white), Back = new Coat(chestnut, chestnut, black, black), Breast = new Coat(chestnut, chestnut, black, black), Front = new Coat(chestnut, pale, pale, pale), NeckCoat = new Coat(chestnut, pale, pale, pale), Crown = new Coat(chestnut, pale, pale, pale), Face = new Coat(chestnut, pale, pale, white),
                        BillBase = black, BillTip = black, Tail = quill, Inner = chestnut, Outer = quill, WingTip = quill, Band = white, Below = white, BelowTip = C(0.55f, 0.52f, 0.49f),
                    };
                }
                case BirdSpecies.CollaredDove:
                {
                    Color fawn = C(0.78f, 0.70f, 0.64f), rose = C(0.84f, 0.76f, 0.73f), quill = C(0.30f, 0.27f, 0.26f), smoke = C(0.62f, 0.62f, 0.66f);
                    return new Form
                    {
                        B = 0.27f, W = 0.125f, H = 0.125f, Z = 0.02f, Pitch = 12f, Head = 0.072f, Neck = 0.062f, HeadAt = new float2(0f, 0.11f), HeadFly = new float2(0.06f, 0.02f),
                        Bill = 0.05f, BillDeep = 0.013f, BillWide = 0.011f, TailZ = -0.52f, TailW = 0.09f, TailBand = 0.11f, TailEnd = white, Legs = 0.08f, Leg = C(0.75f, 0.25f, 0.28f),
                        Chord = 0.23f, Wrist = 0.2f, Tip = 0.07f, WristAt = 0.44f, Sweep = 0.13f,
                        Rump = new Coat(smoke, fawn, smoke, smoke), Back = new Coat(fawn, fawn, rose, rose), Breast = new Coat(fawn, fawn, rose, rose), Front = new Coat(rose), NeckCoat = new Coat(black, rose, rose, rose), Crown = new Coat(rose), Face = new Coat(rose),
                        BillBase = quill, BillTip = quill, Tail = C(0.60f, 0.54f, 0.50f), Inner = fawn, Outer = smoke, WingTip = quill, Below = C(0.86f, 0.84f, 0.84f), BelowTip = C(0.5f, 0.47f, 0.46f), Bar = smoke,
                    };
                }
                case BirdSpecies.Rook:
                {
                    Color violet = C(0.09f, 0.07f, 0.13f), coal = C(0.06f, 0.06f, 0.07f), bone = C(0.74f, 0.71f, 0.66f);
                    return new Form
                    {
                        B = 0.27f, W = 0.13f, H = 0.14f, Pitch = 16f, Head = 0.085f, Neck = 0.075f, HeadAt = new float2(0.03f, 0.1f), HeadFly = new float2(0.08f, 0.02f),
                        Bill = 0.13f, BillDeep = 0.026f, BillWide = 0.017f, BillDown = 0.012f, TailZ = -0.46f, TailW = 0.08f, TailMid = 0.05f, Legs = 0.13f, Leg = coal, CrestBack = -0.05f, CrestUp = 0.035f, Crest = violet,
                        Chord = 0.22f, Wrist = 0.21f, Tip = 0.13f, WristAt = 0.45f, TipAt = 0.64f, Sweep = 0.1f, Fingers = 5, FingerLong = 0.18f,
                        Rump = new Coat(violet), Back = new Coat(violet), Breast = new Coat(violet), Front = new Coat(violet), NeckCoat = new Coat(violet), Crown = new Coat(violet), Face = new Coat(violet, bone, bone, bone),
                        BillBase = bone, BillTip = C(0.42f, 0.40f, 0.38f), Tail = coal, Inner = violet, Outer = coal, WingTip = coal,
                    };
                }
                case BirdSpecies.Sparrowhawk:
                {
                    Color slate = C(0.34f, 0.40f, 0.50f), rufous = C(0.82f, 0.52f, 0.34f), bars = C(0.86f, 0.70f, 0.58f), yellow = C(0.95f, 0.80f, 0.22f);
                    return new Form
                    {
                        B = 0.23f, W = 0.1f, H = 0.105f, Z = 0.08f, Pitch = 26f, Head = 0.075f, Neck = 0.07f, HeadAt = new float2(-0.02f, 0.085f), HeadFly = new float2(0.04f, 0.02f),
                        Bill = 0.04f, BillDeep = 0.022f, BillWide = 0.015f, BillDown = 0.02f, TailZ = -0.55f, TailW = 0.065f, TailBand = 0.06f, TailEnd = C(0.18f, 0.20f, 0.25f), Legs = 0.16f, Leg = yellow,
                        Chord = 0.23f, Wrist = 0.23f, Tip = 0.16f, WristAt = 0.44f, TipAt = 0.64f, Sweep = 0.05f, Fingers = 5, FingerLong = 0.13f,
                        Rump = new Coat(slate, slate, white, white), Back = new Coat(slate, slate, bars, bars), Breast = new Coat(slate, slate, rufous, bars), Front = new Coat(slate, rufous, rufous, rufous), NeckCoat = new Coat(slate, slate, rufous, rufous), Crown = new Coat(slate, slate, rufous, rufous), Face = new Coat(slate, rufous, rufous, bars),
                        BillBase = yellow, BillTip = black, Tail = C(0.42f, 0.46f, 0.54f), Inner = slate, Outer = slate, WingTip = C(0.26f, 0.30f, 0.38f), Below = bars, BelowTip = C(0.60f, 0.52f, 0.47f), Mark = yellow, MarkAt = new float2(0.5f, 0.2f), MarkSize = 0.15f,
                    };
                }
                case BirdSpecies.TawnyOwl:
                {
                    Color brown = C(0.42f, 0.29f, 0.18f), buff = C(0.74f, 0.62f, 0.47f), disc = C(0.66f, 0.55f, 0.43f);
                    return new Form
                    {
                        B = 0.31f, W = 0.17f, H = 0.17f, Z = 0f, Pitch = 27f, Head = 0.16f, Neck = 0.15f, HeadAt = new float2(-0.09f, 0.1f), HeadFly = new float2(-0.01f, 0.01f),
                        Bill = 0.03f, BillDeep = 0.022f, BillWide = 0.016f, BillDown = 0.025f, TailZ = -0.54f, TailW = 0.075f, Legs = 0.08f, Leg = buff,
                        Chord = 0.22f, Wrist = 0.22f, Tip = 0.19f, Round = 0.13f, WristAt = 0.48f, TipAt = 0.8f, Sweep = 0.04f,
                        Rump = new Coat(brown, brown, buff, buff), Back = new Coat(brown, brown, buff, buff), Breast = new Coat(brown, brown, buff, buff), Front = new Coat(brown, buff, buff, buff), NeckCoat = new Coat(brown, brown, brown, buff), Crown = new Coat(brown), Face = new Coat(brown, disc, disc, buff),
                        BillBase = C(0.85f, 0.76f, 0.45f), BillTip = C(0.75f, 0.66f, 0.38f), Tail = brown, Inner = brown, Outer = C(0.50f, 0.37f, 0.25f), WingTip = C(0.36f, 0.26f, 0.17f), Below = buff, BelowTip = C(0.52f, 0.42f, 0.32f), Bar = buff,
                        Mark = C(0.03f, 0.03f, 0.04f), MarkAt = new float2(0f, 0.1f), MarkSize = 0.19f, Disc = 1.02f, Bands = new[] { (0.88f, disc), (1f, C(0.26f, 0.17f, 0.11f)) }, Brow = C(0.86f, 0.77f, 0.63f),
                    };
                }
                case BirdSpecies.Treecreeper:
                    return Small(C(0.50f, 0.37f, 0.23f), C(0.90f, 0.87f, 0.81f), white, white, C(0.46f, 0.34f, 0.21f), white, C(0.42f, 0.31f, 0.20f), C(0.56f, 0.40f, 0.24f), C(0.25f, 0.20f, 0.16f), f => { f.W = 0.115f; f.H = 0.105f; f.Pitch = 4f; f.Head = 0.1f; f.HeadAt = new float2(0.01f, 0.05f); f.Bill = 0.12f; f.BillDeep = 0.013f; f.BillWide = 0.01f; f.BillDown = 0.035f; f.BillSteps = 3; f.TailZ = -0.54f; f.TailW = 0.045f; f.TailMid = 0.04f; f.Legs = 0.045f; f.Band = C(0.88f, 0.76f, 0.55f); f.Bar = C(0.88f, 0.76f, 0.55f); f.Crown = new Coat(C(0.46f, 0.34f, 0.21f), C(0.46f, 0.34f, 0.21f), white, white); f.Face = new Coat(C(0.46f, 0.34f, 0.21f), C(0.46f, 0.34f, 0.21f), white, white); });
                case BirdSpecies.Nutcracker:
                {
                    Color choco = C(0.33f, 0.22f, 0.14f), speck = C(0.66f, 0.57f, 0.47f), cap = C(0.15f, 0.10f, 0.07f), ink = C(0.07f, 0.07f, 0.09f);
                    return new Form
                    {
                        B = 0.27f, W = 0.13f, H = 0.13f, Z = 0f, Pitch = 18f, Head = 0.09f, Neck = 0.08f, HeadAt = new float2(0.01f, 0.09f), HeadFly = new float2(0.06f, 0.02f),
                        Bill = 0.125f, BillDeep = 0.026f, BillWide = 0.017f, BillDown = 0.008f, TailZ = -0.45f, TailW = 0.08f, TailBand = 0.06f, TailEnd = white, Legs = 0.13f, Leg = ink,
                        Chord = 0.25f, Wrist = 0.24f, Tip = 0.12f, Sweep = 0.06f,
                        Rump = new Coat(choco, choco, white, white), Back = new Coat(choco, speck, choco, speck), Breast = new Coat(speck, choco, speck, choco), Front = new Coat(choco, speck, choco, speck), NeckCoat = new Coat(choco, speck, choco, speck), Crown = new Coat(cap, cap, speck, speck), Face = new Coat(cap, speck, choco, speck),
                        BillBase = ink, BillTip = ink, Tail = ink, Inner = ink, Outer = ink, WingTip = ink,
                    };
                }
                case BirdSpecies.LaplandBunting:
                    return Small(C(0.50f, 0.35f, 0.21f), C(0.84f, 0.77f, 0.66f), black, white, black, black, C(0.44f, 0.27f, 0.16f), C(0.24f, 0.18f, 0.14f), C(0.95f, 0.78f, 0.22f), f => { f.Pitch = 8f; f.BillDeep = 0.03f; f.BillWide = 0.026f; f.NeckCoat = new Coat(C(0.74f, 0.36f, 0.13f), C(0.74f, 0.36f, 0.13f), black, black); f.Mark = C(0.95f, 0.90f, 0.76f); f.MarkAt = new float2(-0.4f, 0.05f); f.MarkSize = 0.38f; f.Bar = white; f.Legs = 0.12f; f.TailMid = -0.03f; });
                case BirdSpecies.RedNeckedPhalarope:
                {
                    Color slate = C(0.29f, 0.31f, 0.35f), rust = C(0.80f, 0.32f, 0.12f), buff = C(0.80f, 0.62f, 0.38f);
                    return new Form
                    {
                        B = 0.29f, W = 0.135f, H = 0.11f, Z = -0.06f, Pitch = 2f, Head = 0.085f, Neck = 0.05f, HeadAt = new float2(-0.01f, 0.18f), HeadFly = new float2(0.07f, 0.03f),
                        Bill = 0.13f, BillDeep = 0.009f, BillWide = 0.008f, TailZ = -0.45f, TailW = 0.045f, Legs = 0.1f,
                        Chord = 0.19f, Wrist = 0.17f, Tip = 0.045f, Sweep = 0.13f,
                        Rump = new Coat(slate, slate, white, white), Back = new Coat(slate, buff, slate, white), Breast = new Coat(slate, buff, slate, white), Front = new Coat(slate), NeckCoat = new Coat(slate, rust, rust, rust), Crown = new Coat(slate, slate, slate, white), Face = new Coat(slate, slate, white, white),
                        BillBase = black, BillTip = black, Tail = slate, Inner = slate, Outer = slate, WingTip = slate, Band = white, Below = white, BelowTip = C(0.5f, 0.5f, 0.52f),
                    };
                }
                case BirdSpecies.Skylark:
                    return Small(C(0.52f, 0.41f, 0.27f), C(0.84f, 0.76f, 0.60f), C(0.80f, 0.68f, 0.48f), C(0.94f, 0.91f, 0.85f), C(0.50f, 0.39f, 0.25f), C(0.76f, 0.65f, 0.48f), C(0.46f, 0.35f, 0.23f), C(0.28f, 0.21f, 0.15f), C(0.60f, 0.50f, 0.40f), f => { f.Pitch = 13f; f.CrestUp = 0.055f; f.CrestBack = 0.03f; f.Crest = C(0.50f, 0.39f, 0.25f); f.Chord = 0.28f; f.Wrist = 0.25f; f.TailZ = -0.49f; f.Legs = 0.13f; f.Leg = C(0.75f, 0.55f, 0.42f); f.Band = C(0.68f, 0.58f, 0.44f); f.Below = C(0.80f, 0.74f, 0.64f); f.BelowTip = C(0.55f, 0.47f, 0.38f); f.W = 0.125f; f.H = 0.13f; });
                case BirdSpecies.LittleAuk:
                {
                    Color ink = C(0.05f, 0.05f, 0.06f), ash = C(0.72f, 0.72f, 0.73f);
                    return new Form
                    {
                        B = 0.33f, W = 0.2f, H = 0.18f, Z = -0.05f, Pitch = 3f, Head = 0.13f, Neck = 0.13f, HeadAt = new float2(-0.05f, 0.11f), HeadFly = new float2(0.02f, 0.02f),
                        Bill = 0.055f, BillDeep = 0.032f, BillWide = 0.024f, BillDown = 0.012f, TailZ = -0.46f, TailW = 0.05f, Legs = 0.1f, Chord = 0.16f, Wrist = 0.14f, Tip = 0.05f, Sweep = 0.1f,
                        Rump = new Coat(ink, ink, white, white), Back = new Coat(ink, ink, white, white), Breast = new Coat(ink, ink, white, white), Front = new Coat(ink, ink, white, white), NeckCoat = new Coat(ink, ink, white, white), Crown = new Coat(ink, ink, white, white), Face = new Coat(ink, ink, white, white),
                        BillBase = black, BillTip = black, Tail = ink, Inner = ink, Outer = ink, WingTip = ink, Below = ash, BelowTip = C(0.3f, 0.3f, 0.31f), Bar = white,
                    };
                }
                case BirdSpecies.ArcticSkua:
                {
                    Color soot = C(0.24f, 0.19f, 0.16f), cap = C(0.13f, 0.10f, 0.09f), straw = C(0.62f, 0.54f, 0.40f);
                    return new Form
                    {
                        B = 0.25f, W = 0.095f, H = 0.095f, Z = 0.07f, Pitch = 5f, Head = 0.07f, Neck = 0.064f, HeadAt = new float2(0.01f, 0.08f), HeadFly = new float2(0.06f, 0.02f),
                        Bill = 0.07f, BillDeep = 0.019f, BillWide = 0.013f, BillDown = 0.015f, TailZ = -0.36f, TailW = 0.075f, TailMid = 0.03f, Streamer = 0.12f, Legs = 0.12f, Leg = black,
                        Chord = 0.145f, Wrist = 0.14f, Tip = 0.03f, WristAt = 0.42f, Sweep = 0.15f,
                        Rump = new Coat(soot), Back = new Coat(soot), Breast = new Coat(soot), Front = new Coat(soot), NeckCoat = new Coat(soot, straw, soot, soot), Crown = new Coat(cap, cap, straw, soot), Face = new Coat(cap, cap, soot, soot),
                        BillBase = black, BillTip = black, Tail = cap, Inner = soot, Outer = soot, WingTip = cap, Below = soot, BelowTip = C(0.78f, 0.76f, 0.72f),
                    };
                }
                case BirdSpecies.Fulmar:
                {
                    Color ash = C(0.55f, 0.58f, 0.62f), quill = C(0.40f, 0.42f, 0.46f), horn = C(0.72f, 0.70f, 0.48f);
                    return new Form
                    {
                        B = 0.28f, W = 0.135f, H = 0.125f, Z = 0f, Pitch = 2f, Head = 0.1f, Neck = 0.1f, HeadAt = new float2(-0.02f, 0.09f), HeadFly = new float2(0.03f, 0.01f),
                        Bill = 0.075f, BillDeep = 0.028f, BillWide = 0.02f, BillDown = 0.018f, TailZ = -0.47f, TailW = 0.085f, TailMid = 0.02f, Legs = 0.08f,
                        Chord = 0.115f, Wrist = 0.112f, Tip = 0.045f, WristAt = 0.42f, TipAt = 0.8f, Sweep = 0.07f,
                        Rump = new Coat(ash, ash, white, white), Back = new Coat(ash, ash, white, white), Breast = new Coat(ash, ash, white, white), Front = new Coat(white), NeckCoat = new Coat(white), Crown = new Coat(white), Face = new Coat(white),
                        BillBase = ash, BillTip = horn, Tail = C(0.68f, 0.70f, 0.73f), Inner = ash, Outer = ash, WingTip = quill, Below = white, BelowTip = C(0.62f, 0.63f, 0.66f), Mark = black, MarkAt = new float2(0.55f, 0.12f), MarkSize = 0.17f,
                    };
                }
                case BirdSpecies.GlaucousGull:
                {
                    var f = GullForm(C(0.80f, 0.83f, 0.87f), C(0.90f, 0.62f, 0.62f), 1.1f);
                    f.WingTip = white; f.Outer = C(0.86f, 0.88f, 0.90f); f.BelowTip = white;
                    return f;
                }
                case BirdSpecies.KingEider:
                {
                    Color powder = C(0.62f, 0.74f, 0.88f), orange = C(0.98f, 0.55f, 0.10f), salmon = C(0.95f, 0.76f, 0.62f), mint = C(0.72f, 0.86f, 0.72f);
                    return new Form
                    {
                        B = 0.33f, W = 0.18f, H = 0.145f, Z = -0.06f, Pitch = 2f, Head = 0.09f, Neck = 0.074f, HeadAt = new float2(-0.02f, 0.15f), HeadFly = new float2(0.09f, 0.02f),
                        Bill = 0.075f, BillDeep = 0.058f, BillWide = 0.026f, BillDown = 0.03f, TailZ = -0.48f, TailW = 0.07f, Legs = 0.1f, Chord = 0.17f, Wrist = 0.15f, Tip = 0.05f, Sweep = 0.11f,
                        Rump = new Coat(black, black, white, black), Back = new Coat(black), Breast = new Coat(black, black, black, black), Front = new Coat(salmon), NeckCoat = new Coat(white, salmon, salmon, salmon), Crown = new Coat(powder, powder, white, white), Face = new Coat(orange, mint, white, white),
                        BillBase = orange, BillTip = C(0.85f, 0.18f, 0.12f), Tail = black, Inner = black, Outer = black, WingTip = black, Band = white, Bar = white,
                    };
                }
                case BirdSpecies.GreatNorthernDiver:   // here from October to May: grey and white, and the summer dress before it leaves
                case BirdSpecies.GreatNorthernDiverSummer:
                {
                    bool summer = s == BirdSpecies.GreatNorthernDiverSummer;
                    Color slate = C(0.27f, 0.28f, 0.30f), scale = C(0.40f, 0.41f, 0.43f), steel = C(0.72f, 0.75f, 0.79f);
                    var f = new Form
                    {
                        B = 0.34f, W = 0.135f, H = 0.1f, Z = -0.11f, Pitch = 0f, Head = 0.07f, Neck = 0.06f, HeadAt = new float2(-0.02f, 0.15f), HeadFly = new float2(0.12f, 0f),
                        Bill = 0.115f, BillDeep = 0.026f, BillWide = 0.015f, BillDown = 0.008f, TailZ = -0.48f, TailW = 0.04f, Legs = 0.12f, Chord = 0.14f, Wrist = 0.13f, Tip = 0.04f, Sweep = 0.12f,
                        Rump = new Coat(slate, slate, white, white), Back = new Coat(slate, scale, scale, white), Breast = new Coat(slate, scale, white, white), Front = new Coat(slate, white, white, white), NeckCoat = new Coat(slate, slate, white, white), Crown = new Coat(slate, slate, white, white), Face = new Coat(slate, slate, white, white),
                        BillBase = steel, BillTip = steel, Tail = slate, Inner = slate, Outer = slate, WingTip = black, Below = white, BelowTip = C(0.45f, 0.45f, 0.46f),
                    };
                    if (summer)
                    {
                        Color ink = C(0.04f, 0.07f, 0.07f);
                        f.Rump = new Coat(black, black, white, white); f.Back = new Coat(black, black, black, white); f.Breast = new Coat(black, black, white, white); f.Front = new Coat(black, white, white, white);
                        f.NeckCoat = f.Crown = f.Face = new Coat(ink); f.BillBase = f.BillTip = black; f.Tail = f.Inner = f.Outer = black; f.Fleck = white; f.Flecks = DiverSquares;
                    }
                    return f;
                }
                case BirdSpecies.RingedPlover:
                {
                    Color sand = C(0.58f, 0.48f, 0.36f), orange = C(0.98f, 0.55f, 0.10f), quill = C(0.28f, 0.24f, 0.20f);
                    return new Form
                    {
                        B = 0.29f, W = 0.14f, H = 0.14f, Pitch = 10f, Head = 0.1f, Neck = 0.085f, HeadAt = new float2(0f, 0.1f), HeadFly = new float2(0.05f, 0.03f),
                        Bill = 0.07f, BillDeep = 0.018f, BillWide = 0.014f, TailZ = -0.48f, TailW = 0.06f, TailBand = 0.06f, TailEnd = quill, Legs = 0.17f, Leg = orange, Chord = 0.17f, Wrist = 0.155f, Tip = 0.04f, Sweep = 0.14f,
                        Rump = new Coat(sand, sand, white, white), Back = new Coat(sand, sand, white, white), Breast = new Coat(sand, sand, white, white), Front = new Coat(black), NeckCoat = new Coat(white), Crown = new Coat(sand, black, black, white), Face = new Coat(black, white, black, white),
                        BillBase = orange, BillTip = black, Tail = sand, Inner = sand, Outer = quill, WingTip = quill, Band = white, Below = white, BelowTip = C(0.6f, 0.57f, 0.53f),
                    };
                }
                case BirdSpecies.RockPipit:
                    return Small(C(0.33f, 0.32f, 0.28f), C(0.52f, 0.50f, 0.42f), C(0.56f, 0.53f, 0.43f), C(0.72f, 0.69f, 0.58f), C(0.31f, 0.30f, 0.26f), C(0.54f, 0.52f, 0.44f), C(0.27f, 0.26f, 0.23f), C(0.20f, 0.19f, 0.17f), C(0.20f, 0.18f, 0.16f), f => { f.W = 0.12f; f.H = 0.125f; f.Pitch = 11f; f.Legs = 0.14f; f.Leg = C(0.32f, 0.22f, 0.20f); f.TailZ = -0.54f; f.Bill = 0.085f; f.BillDeep = 0.016f; });
                case BirdSpecies.BrentGoose:
                {
                    Color soot = C(0.10f, 0.10f, 0.11f), slate = C(0.30f, 0.29f, 0.29f), pale = C(0.68f, 0.66f, 0.64f);
                    return new Form
                    {
                        B = 0.31f, W = 0.16f, H = 0.15f, Z = -0.07f, Pitch = 6f, Head = 0.065f, Neck = 0.054f, HeadAt = new float2(0.02f, 0.19f), HeadFly = new float2(0.14f, 0.02f),
                        Bill = 0.045f, BillDeep = 0.022f, BillWide = 0.018f, TailZ = -0.48f, TailW = 0.075f, Legs = 0.14f, Leg = black, Chord = 0.17f, Wrist = 0.15f, Tip = 0.045f, Sweep = 0.13f,
                        Rump = new Coat(white), Back = new Coat(slate, slate, pale, white), Breast = new Coat(slate, slate, pale, pale), Front = new Coat(soot), NeckCoat = new Coat(soot), Crown = new Coat(soot), Face = new Coat(soot),
                        BillBase = black, BillTip = black, Tail = soot, Inner = slate, Outer = C(0.20f, 0.20f, 0.21f), WingTip = soot, Mark = white, MarkAt = new float2(-0.7f, -1.3f), MarkSize = 0.45f,
                    };
                }
                case BirdSpecies.GreatCrestedGrebe:
                {
                    Color umber = C(0.36f, 0.28f, 0.22f), rust = C(0.70f, 0.34f, 0.14f), rose = C(0.85f, 0.55f, 0.52f), flank = C(0.72f, 0.60f, 0.50f);
                    return new Form
                    {
                        B = 0.31f, W = 0.12f, H = 0.1f, Z = -0.1f, Pitch = 0f, Head = 0.062f, Neck = 0.038f, HeadAt = new float2(0.0f, 0.27f), HeadFly = new float2(0.2f, 0.01f),
                        Bill = 0.1f, BillDeep = 0.014f, BillWide = 0.011f, TailZ = -0.44f, TailW = 0.03f, Legs = 0.1f, CrestBack = 0.045f, CrestUp = 0.05f, Crest = black, Chord = 0.16f, Wrist = 0.14f, Tip = 0.05f, Sweep = 0.11f,
                        Rump = new Coat(umber, umber, white, white), Back = new Coat(umber, umber, flank, white), Breast = new Coat(umber, umber, flank, white), Front = new Coat(umber, white, white, white), NeckCoat = new Coat(umber, white, white, white), Crown = new Coat(black, rust, rust, black), Face = new Coat(black, white, white, white),
                        BillBase = rose, BillTip = rose, Tail = umber, Inner = umber, Outer = umber, WingTip = umber, Band = white, Below = white, BelowTip = C(0.6f, 0.56f, 0.53f),
                    };
                }
                case BirdSpecies.SlavonianGrebe:
                {
                    Color ink = C(0.07f, 0.07f, 0.08f), gold = C(0.96f, 0.72f, 0.12f), rust = C(0.62f, 0.24f, 0.11f), slate = C(0.23f, 0.21f, 0.21f);
                    return new Form
                    {
                        B = 0.31f, W = 0.145f, H = 0.12f, Z = -0.07f, Pitch = 0f, Head = 0.085f, Neck = 0.055f, HeadAt = new float2(-0.01f, 0.19f), HeadFly = new float2(0.12f, 0.02f),
                        Bill = 0.075f, BillDeep = 0.015f, BillWide = 0.012f, TailZ = -0.43f, TailW = 0.035f, Legs = 0.1f, CrestBack = 0.06f, CrestUp = 0.055f, Crest = gold, Chord = 0.17f, Wrist = 0.15f, Tip = 0.05f, Sweep = 0.11f,
                        Rump = new Coat(slate, slate, white, white), Back = new Coat(slate, slate, rust, white), Breast = new Coat(slate, rust, rust, white), Front = new Coat(rust), NeckCoat = new Coat(rust), Crown = new Coat(ink, gold, ink, ink), Face = new Coat(ink),
                        BillBase = ink, BillTip = C(0.85f, 0.85f, 0.82f), Tail = slate, Inner = slate, Outer = slate, WingTip = slate, Band = white, Below = white, BelowTip = C(0.55f, 0.53f, 0.52f), Mark = gold, MarkAt = new float2(-0.15f, 0.28f), MarkSize = 0.5f,
                    };
                }
                case BirdSpecies.Coot:
                {
                    Color soot = C(0.11f, 0.11f, 0.12f), ink = C(0.05f, 0.05f, 0.055f);
                    return new Form
                    {
                        B = 0.34f, W = 0.19f, H = 0.165f, Z = -0.06f, Pitch = -4f, Head = 0.09f, Neck = 0.07f, HeadAt = new float2(-0.01f, 0.15f), HeadFly = new float2(0.09f, 0.02f),
                        Bill = 0.075f, BillDeep = 0.036f, BillWide = 0.02f, BillDown = 0.025f, TailZ = -0.47f, TailW = 0.05f, Legs = 0.1f, Chord = 0.18f, Wrist = 0.16f, Tip = 0.07f, Sweep = 0.08f,
                        Rump = new Coat(soot), Back = new Coat(soot), Breast = new Coat(soot), Front = new Coat(soot), NeckCoat = new Coat(ink), Crown = new Coat(ink), Face = new Coat(white, ink, ink, ink),
                        BillBase = white, BillTip = white, Tail = soot, Inner = soot, Outer = soot, WingTip = soot,
                    };
                }
                case BirdSpecies.Moorhen:
                {
                    Color slate = C(0.20f, 0.23f, 0.28f), brown = C(0.27f, 0.21f, 0.15f), red = C(0.90f, 0.12f, 0.08f);
                    return new Form
                    {
                        B = 0.32f, W = 0.15f, H = 0.14f, Z = -0.05f, Pitch = -3f, Head = 0.085f, Neck = 0.062f, HeadAt = new float2(0f, 0.15f), HeadFly = new float2(0.09f, 0.02f),
                        Bill = 0.08f, BillDeep = 0.03f, BillWide = 0.018f, BillDown = 0.02f, TailZ = -0.5f, TailW = 0.06f, TailUp = 0.1f, Legs = 0.1f, Chord = 0.2f, Wrist = 0.18f, Tip = 0.09f, Sweep = 0.07f,
                        Rump = new Coat(brown, brown, white, white), Back = new Coat(brown, brown, slate, slate), Breast = new Coat(brown, brown, slate, slate), Front = new Coat(slate), NeckCoat = new Coat(slate), Crown = new Coat(C(0.12f, 0.13f, 0.16f)), Face = new Coat(red, slate, slate, slate),
                        BillBase = red, BillTip = C(0.96f, 0.82f, 0.18f), Tail = white, Inner = brown, Outer = brown, WingTip = brown, Bar = white,
                    };
                }
                case BirdSpecies.GreyWagtail:
                    return Small(C(0.45f, 0.49f, 0.54f), C(0.88f, 0.84f, 0.40f), C(0.96f, 0.86f, 0.15f), C(0.95f, 0.88f, 0.35f), C(0.45f, 0.49f, 0.54f), C(0.45f, 0.49f, 0.54f), C(0.14f, 0.14f, 0.15f), black, black, f => { f.B = 0.21f; f.Z = 0.1f; f.W = 0.1f; f.H = 0.105f; f.Pitch = 5f; f.Head = 0.085f; f.Neck = 0.07f; f.TailZ = -0.58f; f.TailW = 0.045f; f.Legs = 0.14f; f.Leg = C(0.6f, 0.45f, 0.4f); f.Band = white; f.Rump = new Coat(C(0.80f, 0.80f, 0.25f), C(0.80f, 0.80f, 0.25f), C(0.96f, 0.86f, 0.15f), C(0.96f, 0.86f, 0.15f)); f.Face = new Coat(C(0.45f, 0.49f, 0.54f), white, black, black); f.NeckCoat = new Coat(C(0.45f, 0.49f, 0.54f), C(0.45f, 0.49f, 0.54f), black, black); });
                case BirdSpecies.Greenshank:
                {
                    Color grey = C(0.45f, 0.45f, 0.44f), pale = C(0.80f, 0.80f, 0.79f), olive = C(0.58f, 0.64f, 0.42f), quill = C(0.24f, 0.24f, 0.25f);
                    return new Form
                    {
                        B = 0.25f, W = 0.105f, H = 0.11f, Z = -0.05f, Pitch = 10f, Head = 0.07f, Neck = 0.045f, HeadAt = new float2(0.03f, 0.15f), HeadFly = new float2(0.08f, 0.03f),
                        Bill = 0.17f, BillDeep = 0.014f, BillWide = 0.01f, BillDown = -0.018f, BillSteps = 3, TailZ = -0.45f, TailW = 0.055f, Legs = 0.3f, Leg = olive, Chord = 0.175f, Wrist = 0.16f, Tip = 0.04f, Sweep = 0.14f,
                        Rump = new Coat(white), Back = new Coat(grey, grey, white, white), Breast = new Coat(grey, grey, white, white), Front = new Coat(grey, pale, white, white), NeckCoat = new Coat(grey, pale, pale, white), Crown = new Coat(grey, pale, pale, white), Face = new Coat(grey, pale, pale, white),
                        BillBase = olive, BillTip = quill, Tail = white, Inner = grey, Outer = quill, WingTip = quill, Below = white, BelowTip = C(0.55f, 0.55f, 0.55f),
                    };
                }
                case BirdSpecies.Whimbrel:
                {
                    Color brown = C(0.38f, 0.31f, 0.23f), buff = C(0.68f, 0.60f, 0.48f), cap = C(0.20f, 0.15f, 0.11f), quill = C(0.18f, 0.14f, 0.12f);
                    return new Form
                    {
                        B = 0.25f, W = 0.11f, H = 0.115f, Z = -0.05f, Pitch = 8f, Head = 0.065f, Neck = 0.042f, HeadAt = new float2(0.03f, 0.15f), HeadFly = new float2(0.07f, 0.03f),
                        Bill = 0.17f, BillDeep = 0.014f, BillWide = 0.011f, BillDown = 0.075f, BillSteps = 4, TailZ = -0.44f, TailW = 0.06f, Legs = 0.23f, Leg = C(0.42f, 0.45f, 0.48f), Chord = 0.18f, Wrist = 0.165f, Tip = 0.045f, Sweep = 0.13f,
                        Rump = new Coat(white, white, buff, white), Back = new Coat(brown, brown, buff, white), Breast = new Coat(brown, brown, buff, buff), Front = new Coat(brown, buff, buff, buff), NeckCoat = new Coat(brown, buff, buff, buff), Crown = new Coat(cap, buff, brown, buff), Face = new Coat(cap, buff, buff, white),
                        BillBase = C(0.35f, 0.25f, 0.22f), BillTip = quill, Tail = brown, Inner = brown, Outer = quill, WingTip = quill, Below = buff, BelowTip = C(0.42f, 0.36f, 0.3f),
                    };
                }
                case BirdSpecies.Snipe:
                {
                    Color umber = C(0.30f, 0.21f, 0.13f), straw = C(0.86f, 0.72f, 0.42f), buff = C(0.68f, 0.56f, 0.40f);
                    return new Form
                    {
                        B = 0.24f, W = 0.115f, H = 0.115f, Z = -0.09f, Pitch = 4f, Head = 0.075f, Neck = 0.06f, HeadAt = new float2(0.0f, 0.07f), HeadFly = new float2(0.03f, 0.01f),
                        Bill = 0.27f, BillDeep = 0.014f, BillWide = 0.011f, BillDown = 0.01f, TailZ = -0.42f, TailW = 0.06f, TailBand = 0.04f, TailEnd = C(0.78f, 0.42f, 0.18f), Legs = 0.13f, Leg = C(0.55f, 0.58f, 0.40f), Chord = 0.2f, Wrist = 0.18f, Tip = 0.04f, Sweep = 0.16f,
                        Rump = new Coat(umber, straw, white, white), Back = new Coat(umber, straw, buff, white), Breast = new Coat(umber, straw, buff, white), Front = new Coat(umber, buff, buff, buff), NeckCoat = new Coat(umber, buff, buff, buff), Crown = new Coat(umber, straw, umber, buff), Face = new Coat(straw, umber, buff, buff),
                        BillBase = C(0.60f, 0.46f, 0.34f), BillTip = umber, Tail = umber, Inner = umber, Outer = C(0.24f, 0.18f, 0.13f), WingTip = C(0.24f, 0.18f, 0.13f), Bar = straw, Below = C(0.72f, 0.68f, 0.62f), BelowTip = C(0.42f, 0.37f, 0.32f),
                    };
                }
                case BirdSpecies.SandMartin:
                    return Small(C(0.44f, 0.36f, 0.28f), white, white, white, C(0.42f, 0.34f, 0.27f), C(0.42f, 0.34f, 0.27f), C(0.38f, 0.31f, 0.25f), C(0.36f, 0.29f, 0.23f), black, f => { f.Front = new Coat(C(0.44f, 0.36f, 0.28f)); f.Face = new Coat(C(0.42f, 0.34f, 0.27f), C(0.42f, 0.34f, 0.27f), white, white); f.W = 0.115f; f.H = 0.115f; f.Head = 0.1f; f.Bill = 0.035f; f.BillWide = 0.02f; f.Pitch = 0f; f.TailMid = -0.05f; f.TailZ = -0.5f; f.Legs = 0.06f; f.Chord = 0.17f; f.Wrist = 0.14f; f.Tip = 0.025f; f.WristAt = 0.34f; f.Sweep = 0.2f; f.Below = C(0.34f, 0.28f, 0.23f); f.BelowTip = C(0.28f, 0.23f, 0.19f); });
                case BirdSpecies.ShortEaredOwl:
                {
                    Color tawny = C(0.66f, 0.52f, 0.33f), umber = C(0.36f, 0.27f, 0.17f), cream = C(0.90f, 0.82f, 0.66f), dusk = C(0.12f, 0.10f, 0.08f);
                    return new Form
                    {
                        B = 0.28f, W = 0.13f, H = 0.13f, Z = 0f, Pitch = 20f, Head = 0.125f, Neck = 0.115f, HeadAt = new float2(-0.05f, 0.09f), HeadFly = new float2(0f, 0.01f),
                        Bill = 0.03f, BillDeep = 0.02f, BillWide = 0.015f, BillDown = 0.022f, TailZ = -0.53f, TailW = 0.07f, TailBand = 0.05f, TailEnd = umber, Legs = 0.12f, Leg = cream,
                        Chord = 0.18f, Wrist = 0.18f, Tip = 0.13f, Round = 0.12f, WristAt = 0.5f, TipAt = 0.84f, Sweep = 0.05f,
                        Rump = new Coat(tawny, tawny, cream, cream), Back = new Coat(umber, tawny, cream, cream), Breast = new Coat(umber, tawny, cream, cream), Front = new Coat(umber, tawny, tawny, cream), NeckCoat = new Coat(umber, tawny, tawny, tawny), Crown = new Coat(umber, tawny, tawny, tawny), Face = new Coat(tawny, cream, cream, cream),
                        BillBase = dusk, BillTip = dusk, Tail = tawny, Inner = tawny, Outer = C(0.80f, 0.64f, 0.40f), WingTip = dusk, Band = dusk, Bar = umber, Below = cream, BelowTip = dusk, Mark = C(0.98f, 0.84f, 0.16f), MarkAt = new float2(0f, 0.1f), MarkSize = 0.16f, Disc = 1.02f, EyeX = 0.38f, Shade = dusk, Bands = new[] { (0.88f, cream), (1f, umber) }, Brow = C(0.94f, 0.90f, 0.80f),
                    };
                }
                case BirdSpecies.Peregrine:
                {
                    Color slate = C(0.27f, 0.31f, 0.38f), hood = C(0.10f, 0.11f, 0.14f), bars = C(0.80f, 0.79f, 0.77f), yellow = C(0.95f, 0.80f, 0.22f);
                    return new Form
                    {
                        B = 0.28f, W = 0.13f, H = 0.13f, Z = 0.02f, Pitch = 22f, Head = 0.085f, Neck = 0.085f, HeadAt = new float2(-0.01f, 0.08f), HeadFly = new float2(0.04f, 0.01f),
                        Bill = 0.045f, BillDeep = 0.028f, BillWide = 0.02f, BillDown = 0.026f, TailZ = -0.51f, TailW = 0.065f, TailBand = 0.05f, TailEnd = hood, Legs = 0.1f, Leg = yellow,
                        Chord = 0.18f, Wrist = 0.17f, Tip = 0.03f, WristAt = 0.38f, TipAt = 0.74f, Sweep = 0.16f,
                        Rump = new Coat(slate, slate, bars, bars), Back = new Coat(slate, slate, bars, bars), Breast = new Coat(slate, slate, bars, bars), Front = new Coat(slate, white, white, white), NeckCoat = new Coat(hood, hood, white, white), Crown = new Coat(hood, hood, white, white), Face = new Coat(hood, hood, hood, white),
                        BillBase = yellow, BillTip = hood, Tail = slate, Inner = slate, Outer = C(0.22f, 0.25f, 0.31f), WingTip = hood, Below = bars, BelowTip = C(0.46f, 0.46f, 0.48f),
                    };
                }
                case BirdSpecies.Woodcock:
                {
                    Color rust = C(0.52f, 0.30f, 0.15f), leaf = C(0.40f, 0.26f, 0.15f), buff = C(0.74f, 0.58f, 0.40f), bark = C(0.18f, 0.12f, 0.08f);
                    return new Form
                    {
                        B = 0.29f, W = 0.155f, H = 0.15f, Z = -0.05f, Pitch = 6f, Head = 0.09f, Neck = 0.085f, HeadAt = new float2(-0.03f, 0.08f), HeadFly = new float2(0.0f, 0f),
                        Bill = 0.21f, BillDeep = 0.016f, BillWide = 0.013f, BillDown = 0.03f, TailZ = -0.44f, TailW = 0.08f, TailBand = 0.03f, TailEnd = C(0.80f, 0.78f, 0.74f), Legs = 0.08f, Leg = buff,
                        Chord = 0.25f, Wrist = 0.24f, Tip = 0.1f, Sweep = 0.08f,
                        Rump = new Coat(rust, rust, buff, buff), Back = new Coat(leaf, rust, buff, buff), Breast = new Coat(leaf, rust, buff, buff), Front = new Coat(leaf, buff, buff, buff), NeckCoat = new Coat(leaf, rust, buff, buff), Crown = new Coat(bark, bark, buff, buff), Face = new Coat(buff, buff, buff, buff),
                        BillBase = C(0.70f, 0.50f, 0.40f), BillTip = bark, Tail = bark, Inner = rust, Outer = leaf, WingTip = leaf, Below = C(0.62f, 0.50f, 0.37f), BelowTip = C(0.44f, 0.34f, 0.25f), Mark = black, MarkAt = new float2(-0.1f, 0.35f), MarkSize = 0.17f,
                    };
                }
                case BirdSpecies.GreatGreyShrike:
                    return Small(C(0.60f, 0.63f, 0.67f), white, white, white, C(0.60f, 0.63f, 0.67f), white, black, black, black, f => { f.B = 0.23f; f.Z = 0.08f; f.W = 0.115f; f.H = 0.12f; f.Pitch = 22f; f.Legs = 0.16f; f.Head = 0.1f; f.Neck = 0.085f; f.TailZ = -0.54f; f.TailW = 0.05f; f.TailMid = 0.07f; f.Bill = 0.06f; f.BillDeep = 0.026f; f.BillDown = 0.018f; f.Bar = white; f.Band = white; f.Mark = black; f.MarkAt = new float2(0.35f, 0.05f); f.MarkSize = 0.55f; f.Rump = new Coat(C(0.72f, 0.74f, 0.77f), C(0.72f, 0.74f, 0.77f), white, white); });
                case BirdSpecies.ReedBunting:
                    return Small(C(0.52f, 0.36f, 0.22f), C(0.80f, 0.77f, 0.72f), black, C(0.92f, 0.90f, 0.87f), black, black, C(0.54f, 0.30f, 0.16f), C(0.16f, 0.13f, 0.11f), C(0.22f, 0.20f, 0.20f), f => { f.NeckCoat = new Coat(white, white, white, black); f.Front = new Coat(C(0.52f, 0.36f, 0.22f), C(0.80f, 0.77f, 0.72f), C(0.80f, 0.77f, 0.72f), black); f.TailZ = -0.55f; f.TailMid = -0.04f; f.BillDeep = 0.028f; f.BillWide = 0.024f; f.Pitch = 22f; });
                case BirdSpecies.TreeSparrow:
                    return Small(C(0.48f, 0.32f, 0.19f), C(0.72f, 0.65f, 0.56f), C(0.76f, 0.71f, 0.65f), C(0.84f, 0.80f, 0.75f), C(0.46f, 0.21f, 0.11f), white, C(0.44f, 0.27f, 0.15f), C(0.30f, 0.22f, 0.15f), black, f => { f.NeckCoat = new Coat(C(0.48f, 0.32f, 0.19f), white, white, black); f.Crown = new Coat(C(0.46f, 0.21f, 0.11f), C(0.46f, 0.21f, 0.11f), white, white); f.Face = new Coat(C(0.46f, 0.21f, 0.11f), C(0.46f, 0.21f, 0.11f), white, black); f.Mark = black; f.MarkAt = new float2(-0.25f, -0.2f); f.MarkSize = 0.26f; f.Bar = white; f.BillDeep = 0.034f; f.BillWide = 0.028f; f.W = 0.15f; f.H = 0.15f; });
                case BirdSpecies.Goldfinch:
                    return Small(C(0.62f, 0.44f, 0.28f), C(0.80f, 0.66f, 0.50f), C(0.86f, 0.76f, 0.64f), white, black, C(0.80f, 0.08f, 0.08f), black, black, C(0.90f, 0.82f, 0.72f), f => { f.Crown = new Coat(black, black, white, white); f.Face = new Coat(C(0.80f, 0.08f, 0.08f)); f.Rump = new Coat(white); f.Bar = C(0.98f, 0.85f, 0.10f); f.Band = C(0.98f, 0.85f, 0.10f); f.Bill = 0.085f; f.BillDeep = 0.026f; f.TailMid = -0.04f; });
                case BirdSpecies.Linnet:
                    return Small(C(0.52f, 0.31f, 0.18f), C(0.78f, 0.64f, 0.50f), C(0.82f, 0.18f, 0.18f), C(0.92f, 0.88f, 0.82f), C(0.55f, 0.53f, 0.52f), C(0.60f, 0.57f, 0.55f), C(0.48f, 0.28f, 0.17f), C(0.16f, 0.13f, 0.12f), C(0.36f, 0.33f, 0.32f), f => { f.Face = new Coat(C(0.82f, 0.18f, 0.18f), C(0.58f, 0.56f, 0.54f), C(0.58f, 0.56f, 0.54f), C(0.78f, 0.72f, 0.66f)); f.Outer = C(0.20f, 0.17f, 0.15f); f.WingTip = C(0.20f, 0.17f, 0.15f); f.Bar = white; f.TailMid = -0.05f; f.BillDeep = 0.026f; f.Pitch = 18f; });
                case BirdSpecies.Whinchat:
                    return Small(C(0.48f, 0.36f, 0.24f), C(0.90f, 0.64f, 0.38f), C(0.93f, 0.60f, 0.30f), C(0.95f, 0.86f, 0.72f), C(0.28f, 0.20f, 0.14f), C(0.22f, 0.16f, 0.12f), C(0.34f, 0.25f, 0.17f), white, black, f => { f.Crown = new Coat(C(0.28f, 0.20f, 0.14f), white, C(0.22f, 0.16f, 0.12f), white); f.Face = new Coat(C(0.28f, 0.20f, 0.14f), C(0.22f, 0.16f, 0.12f), C(0.22f, 0.16f, 0.12f), white); f.TailBand = 0.07f; f.TailEnd = black; f.TailZ = -0.49f; f.Pitch = 26f; f.Legs = 0.17f; f.Head = 0.12f; f.Bar = white; f.Band = white; });
                case BirdSpecies.YellowWagtail:
                    return Small(C(0.50f, 0.55f, 0.24f), C(0.95f, 0.86f, 0.12f), C(0.97f, 0.88f, 0.10f), C(0.97f, 0.89f, 0.16f), C(0.22f, 0.25f, 0.30f), C(0.18f, 0.20f, 0.24f), C(0.26f, 0.25f, 0.20f), black, black, f => { f.B = 0.24f; f.Z = 0.05f; f.W = 0.11f; f.H = 0.115f; f.Pitch = 9f; f.Head = 0.095f; f.Neck = 0.078f; f.TailZ = -0.53f; f.TailW = 0.045f; f.Legs = 0.18f; f.Bar = C(0.92f, 0.90f, 0.70f); f.Band = C(0.92f, 0.90f, 0.70f); f.Face = new Coat(C(0.22f, 0.25f, 0.30f), C(0.18f, 0.20f, 0.24f), C(0.97f, 0.88f, 0.10f), C(0.97f, 0.88f, 0.10f)); });
                case BirdSpecies.CrestedTit:
                    return Small(C(0.50f, 0.41f, 0.31f), C(0.78f, 0.66f, 0.52f), C(0.84f, 0.77f, 0.68f), C(0.88f, 0.83f, 0.76f), C(0.72f, 0.72f, 0.70f), white, C(0.45f, 0.37f, 0.28f), C(0.42f, 0.35f, 0.27f), black, f => { f.CrestUp = 0.13f; f.CrestBack = 0.02f; f.Crest = C(0.30f, 0.30f, 0.30f); f.Face = new Coat(C(0.72f, 0.72f, 0.70f), white, white, black); f.NeckCoat = new Coat(C(0.50f, 0.41f, 0.31f), black, black, black); f.W = 0.155f; f.H = 0.155f; f.Head = 0.125f; f.Bill = 0.055f; });
                case BirdSpecies.LongTailedTit:
                    return Small(black, C(0.86f, 0.62f, 0.60f), white, C(0.90f, 0.74f, 0.72f), white, white, C(0.10f, 0.09f, 0.09f), black, black, f => { f.B = 0.18f; f.Z = 0.24f; f.W = 0.13f; f.H = 0.13f; f.Pitch = 12f; f.Head = 0.105f; f.Neck = 0.1f; f.HeadAt = new float2(-0.03f, 0.06f); f.HeadFly = new float2(0f, 0.01f); f.Bill = 0.025f; f.TailZ = -0.5f; f.TailW = 0.035f; f.TailMid = 0.05f; f.Legs = 0.09f; f.Bar = white; f.Rump = new Coat(C(0.80f, 0.56f, 0.54f), C(0.86f, 0.62f, 0.60f), C(0.86f, 0.62f, 0.60f), C(0.86f, 0.62f, 0.60f)); f.Chord = 0.28f; f.Wrist = 0.25f; f.Tip = 0.12f; });
                case BirdSpecies.GreenWoodpecker:
                {
                    Color moss = C(0.38f, 0.50f, 0.18f), lime = C(0.72f, 0.74f, 0.46f), red = C(0.88f, 0.10f, 0.08f), rump = C(0.90f, 0.86f, 0.22f), quill = C(0.28f, 0.28f, 0.18f);
                    return new Form
                    {
                        B = 0.28f, W = 0.125f, H = 0.13f, Z = 0f, Pitch = 20f, Head = 0.085f, Neck = 0.075f, HeadAt = new float2(-0.01f, 0.11f), HeadFly = new float2(0.07f, 0.02f),
                        Bill = 0.12f, BillDeep = 0.02f, BillWide = 0.015f, TailZ = -0.45f, TailW = 0.05f, TailMid = 0.05f, Legs = 0.12f, Leg = C(0.45f, 0.47f, 0.40f), Chord = 0.24f, Wrist = 0.23f, Tip = 0.12f, Sweep = 0.06f,
                        Rump = new Coat(rump, rump, lime, lime), Back = new Coat(moss, moss, lime, lime), Breast = new Coat(moss, moss, lime, lime), Front = new Coat(moss, lime, lime, lime), NeckCoat = new Coat(red, lime, lime, lime), Crown = new Coat(red, lime, lime, lime), Face = new Coat(red, black, black, lime),
                        BillBase = C(0.55f, 0.53f, 0.42f), BillTip = quill, Tail = C(0.34f, 0.36f, 0.20f), Inner = moss, Outer = quill, WingTip = quill, Below = lime, BelowTip = C(0.45f, 0.45f, 0.33f),
                    };
                }
                case BirdSpecies.Blackcap:
                    return Small(C(0.48f, 0.48f, 0.46f), C(0.66f, 0.66f, 0.65f), C(0.70f, 0.70f, 0.70f), C(0.88f, 0.87f, 0.85f), black, C(0.64f, 0.64f, 0.63f), C(0.42f, 0.41f, 0.38f), C(0.38f, 0.37f, 0.34f), C(0.20f, 0.20f, 0.21f), f => { f.Crown = new Coat(black, black, C(0.64f, 0.64f, 0.63f), C(0.70f, 0.70f, 0.70f)); f.Face = new Coat(black, black, C(0.64f, 0.64f, 0.63f), C(0.70f, 0.70f, 0.70f)); f.NeckCoat = new Coat(C(0.55f, 0.55f, 0.54f), C(0.60f, 0.60f, 0.59f), C(0.70f, 0.70f, 0.70f), C(0.70f, 0.70f, 0.70f)); f.W = 0.125f; f.H = 0.13f; f.Bill = 0.08f; });
                case BirdSpecies.SpottedFlycatcher:
                    return Small(C(0.50f, 0.46f, 0.41f), C(0.76f, 0.72f, 0.67f), C(0.82f, 0.79f, 0.74f), C(0.92f, 0.91f, 0.88f), C(0.56f, 0.52f, 0.47f), C(0.68f, 0.64f, 0.59f), C(0.40f, 0.36f, 0.31f), C(0.38f, 0.34f, 0.29f), black, f => { f.Pitch = 28f; f.W = 0.115f; f.H = 0.12f; f.Head = 0.105f; f.Bill = 0.07f; f.BillWide = 0.022f; f.TailZ = -0.54f; f.Bar = C(0.80f, 0.76f, 0.70f); f.Legs = 0.13f; });
                default:   // pink-footed goose
                {
                    Color cocoa = C(0.22f, 0.15f, 0.11f), fawn = C(0.60f, 0.50f, 0.42f), blue = C(0.52f, 0.54f, 0.56f), pink = C(0.90f, 0.45f, 0.48f);
                    return new Form
                    {
                        B = 0.3f, W = 0.155f, H = 0.145f, Z = -0.08f, Pitch = 6f, Head = 0.065f, Neck = 0.055f, HeadAt = new float2(0.03f, 0.22f), HeadFly = new float2(0.17f, 0.02f),
                        Bill = 0.06f, BillDeep = 0.024f, BillWide = 0.02f, BillDown = 0.012f, TailZ = -0.48f, TailW = 0.09f, TailBand = 0.05f, Legs = 0.16f,
                        Chord = 0.18f, Wrist = 0.16f, Tip = 0.05f, Sweep = 0.13f,
                        Rump = new Coat(white), Back = new Coat(blue, blue, fawn, white), Breast = new Coat(blue, blue, fawn, fawn), Front = new Coat(fawn), NeckCoat = new Coat(cocoa, cocoa, C(0.38f, 0.28f, 0.22f), fawn),
                        Crown = new Coat(cocoa), Face = new Coat(cocoa), BillBase = dark, BillTip = pink, Leg = pink, Tail = C(0.35f, 0.33f, 0.32f), TailEnd = white,
                        Inner = blue, Outer = C(0.25f, 0.23f, 0.22f), WingTip = C(0.2f, 0.18f, 0.17f), Bar = C(0.36f, 0.32f, 0.3f),
                    };
                }
            }
        }

        /// <summary>
        /// A small bird of woods, gardens and heath: one build, its paint by part (back, flank, breast, belly, crown, cheek and throat, wing, tail, bill), and what sets
        /// the species apart.
        /// </summary>
        static Form Small(Color back, Color flank, Color breast, Color belly, Color crown, Color face, Color wing, Color tail, Color bill, System.Action<Form> own = null)
        {
            var f = new Form
            {
                B = 0.275f, W = 0.135f, H = 0.14f, Pitch = 20f, Head = 0.11f, Neck = 0.1f, HeadAt = new float2(-0.005f, 0.085f), HeadFly = new float2(0.04f, 0.02f),
                Bill = 0.065f, BillDeep = 0.02f, BillWide = 0.017f, TailZ = -0.52f, TailW = 0.065f, Legs = 0.13f,
                Chord = 0.26f, Wrist = 0.22f, Tip = 0.08f, Sweep = 0.11f,
            };
            Paint(f, back, flank, breast, belly, crown, face, wing, tail, bill);
            own?.Invoke(f);
            return f;
        }

        static void Paint(Form f, Color back, Color flank, Color breast, Color belly, Color crown, Color face, Color wing, Color tail, Color bill)
        {
            f.Rump = new Coat(back, back, belly, belly); f.Back = new Coat(back, back, flank, belly); f.Breast = new Coat(back, back, flank, breast); f.Front = new Coat(back, breast, breast, breast);
            f.NeckCoat = new Coat(crown, back, breast, breast); f.Crown = new Coat(crown, crown, face, breast); f.Face = new Coat(crown, face, face, breast);
            f.BillBase = f.BillTip = bill; f.Tail = tail; f.Inner = f.Outer = f.WingTip = wing;
        }

        /// <summary>The gulls: white with a mantle, black wing tips; the size of the bill and the colour of mantle and legs tell them apart.</summary>
        static Form GullForm(Color mantle, Color leg, float heavy)
        {
            Color black = C(0.05f, 0.05f, 0.06f), white = C(0.93f, 0.93f, 0.92f), yellow = C(0.93f, 0.80f, 0.18f);
            return new Form
            {
                B = 0.28f, W = 0.125f, H = 0.12f, Z = 0f, Pitch = 4f, Head = 0.075f + 0.012f * heavy, Neck = 0.065f + 0.012f * heavy, HeadAt = new float2(0.01f, 0.1f), HeadFly = new float2(0.07f, 0.02f),
                Bill = 0.07f + 0.02f * heavy, BillDeep = 0.012f + 0.012f * heavy, BillWide = 0.01f + 0.006f * heavy, BillDown = 0.015f, TailZ = -0.48f, TailW = 0.1f, Legs = 0.12f, Leg = leg,
                Chord = 0.155f, Wrist = 0.14f, Tip = 0.04f, WristAt = 0.43f, TipAt = 0.76f, Sweep = 0.13f,
                Rump = new Coat(white), Back = new Coat(mantle, mantle, white, white), Breast = new Coat(mantle, mantle, white, white), Front = new Coat(white), NeckCoat = new Coat(white), Crown = new Coat(white), Face = new Coat(white),
                BillBase = yellow, BillTip = heavy > 0.8f ? C(0.93f, 0.66f, 0.15f) : yellow, Tail = white, Inner = mantle, Outer = mantle, WingTip = black, Below = white, BelowTip = black,
            };
        }

        /// <summary>The model's vertices, normals, colours and triangles (metres; feet at y 0, the bill toward +z).</summary>
        public static void Build(BirdSpecies s, BirdPose pose, List<Vector3> P, List<Vector3> N, List<Color> Col, List<int> I)
        {
            var f = Of(s);
            float L = BirdRules.Length(s), span = BirdRules.Span(s) / L;   // everything below in body lengths, scaled at the end
            bool folded = pose == BirdPose.Folded || pose == BirdPose.Afloat;
            float pitch = folded ? math.radians(f.Pitch) : 0f, cp = math.cos(pitch), sp = math.sin(pitch);
            bool swims = BirdRules.Swimmer(s);
            float cy = f.H + (swims ? 0f : f.Legs);
            float3 At(float x, float y, float z) { float zz = z - f.Z; return new float3(x, cy + y * cp + zz * sp, f.Z + zz * cp - y * sp); }   // body space to the model: lifted at the breast

            void Quad(float3 a, float3 b, float3 c, float3 d, Color col, Color col2)
            {
                var n = math.normalizesafe(math.cross(b - a, d - a) + math.cross(d - c, b - c), new float3(0, 1, 0));
                int i = P.Count;
                P.Add(a); P.Add(b); P.Add(c); P.Add(d); Col.Add(col); Col.Add(col); Col.Add(col2); Col.Add(col2);
                for (int k = 0; k < 4; k++) N.Add(n);
                I.Add(i); I.Add(i + 1); I.Add(i + 2); I.Add(i); I.Add(i + 2); I.Add(i + 3);
            }
            void Tri(float3 a, float3 b, float3 c, Color col)
            {
                var n = math.normalizesafe(math.cross(b - a, c - a), new float3(0, 1, 0));
                int i = P.Count;
                P.Add(a); P.Add(b); P.Add(c);
                for (int k = 0; k < 3; k++) { N.Add(n); Col.Add(col); I.Add(i + k); }
            }
            // a skin over rings of `sides` points: smooth normals, the colours run from ring to ring
            void Skin(int first, int sides, int rings)
            {
                for (int k = 0; k < sides * rings; k++) N.Add(Vector3.zero);
                for (int r = 0; r + 1 < rings; r++)
                    for (int k = 0; k < sides; k++)
                    {
                        int a = first + r * sides + k, b = first + r * sides + (k + 1) % sides, c = b + sides, d = a + sides;
                        foreach (var (x, y, z) in new[] { (a, b, c), (a, c, d) })
                        {
                            I.Add(x); I.Add(y); I.Add(z);
                            Vector3 n = math.cross((float3)(P[y] - P[x]), (float3)(P[z] - P[x]));
                            N[x] += n; N[y] += n; N[z] += n;
                        }
                    }
                for (int k = first; k < first + sides * rings; k++) N[k] = math.normalizesafe(N[k], new float3(0, 1, 0));
            }
            // a ring of six round a centre in the plane across `dir` (y, z)
            void Ring(float3 c, float2 dir, float w, float h, in Coat coat)
            {
                dir = math.normalize(dir);
                var up = new float3(0f, dir.y, -dir.x);   // dir = (y, z) of the way forward
                for (int k = 0; k < 6; k++)
                {
                    float a = k * math.PI / 3f;
                    P.Add(c + new float3(math.sin(a) * w, 0, 0) + up * (math.cos(a) * h));
                    Col.Add(k == 0 ? coat.Top : k == 1 || k == 5 ? coat.Up : k == 3 ? coat.Under : coat.Low);
                }
            }

            // body: six rings from the tail's root to the front of the breast
            float2 fwd = new float2(sp, cp);
            int start = P.Count, bodyAt = start, neckAt, wingAt = -1;
            Ring(At(0, f.H * 0.2f, f.Z - f.B), fwd, f.W * 0.3f, f.H * 0.25f, f.Rump);
            Ring(At(0, f.H * 0.08f, f.Z - f.B * 0.62f), fwd, f.W * 0.72f, f.H * 0.7f, f.Rump);
            Ring(At(0, 0, f.Z - f.B * 0.1f), fwd, f.W, f.H, f.Back);
            Ring(At(0, 0, f.Z + f.B * 0.45f), fwd, f.W * 0.95f, f.H * 0.95f, f.Breast);
            Ring(At(0, f.H * 0.1f, f.Z + f.B * 0.92f), fwd, f.W * 0.6f, f.H * 0.62f, f.Front);
            Ring(At(0, f.H * 0.12f, f.Z + f.B * 1.12f), fwd, f.W * 0.08f, f.H * 0.08f, f.Front);
            Skin(start, 6, 6);

            // neck and head: from inside the breast up to the crown, then forward to the bill
            float2 at = folded ? f.HeadAt : f.HeadFly;
            float3 root = At(0, f.H * 0.1f, f.Z + f.B * 0.62f), front = At(0, f.H * 0.1f, f.Z + f.B);
            float3 head = front + new float3(0, at.y, at.x);
            float2 rise = (head - root).yz;
            float R = f.Head;
            start = neckAt = P.Count;
            Ring(root, rise, math.max(f.Neck, f.W * 0.6f), math.max(f.Neck, f.H * 0.6f), f.NeckCoat);
            Ring(math.lerp(root, head, 0.62f) + new float3(0, 0, folded ? f.NeckBow : 0f), rise, f.Neck, f.Neck, f.NeckCoat);
            Ring(head + new float3(0, R * 0.05f, -R * 0.45f), new float2(0.25f, 1f), R * 0.85f, R * 0.88f, f.Crown);
            Ring(head + new float3(0, R * 0.05f, R * 0.35f), new float2(0f, 1f), R * 0.9f, R * 0.9f, f.Face);
            Ring(head + new float3(0, -R * 0.08f, R * 1.0f), new float2(-0.1f, 1f), R * 0.3f, R * 0.35f, f.Face);
            Skin(start, 6, 5);

            // bill: four-sided, tapered, curved down over its steps
            void BillRing(float u, Color col)
            {
                float taper = f.BillSteps == 2 ? (u <= 0.5f ? 1f - 0.4f * u : 0.8f - 1.44f * (u - 0.5f)) : 1f - 0.88f * u;
                var c = head + new float3(0, -R * 0.08f - f.BillDown * u * u, R * (f.Disc > 0f ? 1.08f : 0.85f) + f.Bill * u);
                foreach (var o in new[] { new float2(0, 1), new float2(1, 0), new float2(0, -1), new float2(-1, 0) })
                { P.Add(c + new float3(o.x * f.BillWide * taper, o.y * f.BillDeep * taper, 0)); Col.Add(col); }
            }
            if (f.BillBand.a > 0f)   // the puffin's: each colour a piece of its own, so the bands have edges
                foreach (var (u, v, c) in new[] { (0f, 0.34f, f.BillBase), (0.34f, 0.46f, f.BillBand), (0.46f, 0.66f, f.BillTip), (0.66f, 0.74f, f.BillBand), (0.74f, 1f, f.BillTip) })
                { start = P.Count; BillRing(u, c); BillRing(v, c); Skin(start, 4, 2); }
            else
            {
                start = P.Count;
                for (int k = 0; k <= f.BillSteps; k++) { float u = k / (float)f.BillSteps; BillRing(u, u < 0.4f ? f.BillBase : f.BillTip); }
                Skin(start, 4, f.BillSteps + 1);
            }

            if (f.Disc > 0f) Face();
            else if (f.Mark.a > 0f)
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    float3 c = head + new float3(sd * R * (0.93f - 0.75f * math.max(0f, f.MarkAt.x - 0.3f)), R * f.MarkAt.y, R * f.MarkAt.x);
                    float m = R * f.MarkSize;
                    Quad(c + new float3(0, 0, -m), c + new float3(0, m, 0), c + new float3(-sd * m * 0.35f, 0, m), c + new float3(0, -m, 0), f.Mark, f.Mark);
                }

            // An owl's face: a shallow cone of coloured bands before the head, and on it the eyes, the pale crescents between them and the bow tie.
            void Face()
            {
                float3 On(float x, float y, float lift) => head + R * new float3(x, y, 1.17f - 0.5f * math.length(new float2(x, y)) + lift);   // a point of the disc, in head radii from its middle
                int Fan(float2 mid, float size, int sides, float lift, Color col)
                {
                    int first = P.Count;
                    for (int k = 0; k < sides; k++) { float a = 2f * math.PI * (k + 0.5f) / sides; Add(On(mid.x + size * math.sin(a), mid.y + size * math.cos(a), lift), col); }
                    for (int k = 2; k < sides; k++) { I.Add(first); I.Add(first + k - 1); I.Add(first + k); }
                    return first;
                }
                void Add(float3 at, Color col) { P.Add(at); N.Add(math.normalize(new float3((at.x - head.x) / R * 0.4f, 0.12f + (at.y - head.y) / R * 0.3f, 1f))); Col.Add(col); }
                void Strip(System.Func<float, (float2 a, float2 b)> edge, int steps, float lift, Color col)
                {
                    int first = P.Count;
                    for (int k = 0; k <= steps; k++) { var (a, b) = edge(k / (float)steps); Add(On(a.x, a.y, lift), col); Add(On(b.x, b.y, lift), col); }
                    for (int k = 0; k < steps; k++) { int i = first + 2 * k; I.Add(i); I.Add(i + 1); I.Add(i + 3); I.Add(i); I.Add(i + 3); I.Add(i + 2); }
                }
                int around = f.BowTie ? 16 : 8;
                float from = 0f;
                for (int b = 0; b < f.Bands.Length; b++)
                {
                    float to = f.Bands[b].to; bool last = b == f.Bands.Length - 1;
                    for (int k = 0; k <= around; k++)
                    {
                        float a = 2f * math.PI * k / around, r1 = f.Disc * (1f - f.Square * math.cos(4f * a)), x = math.sin(a), y = math.cos(a);
                        Color col = last && f.SideBars && math.abs(x) < 0.6f ? f.Bands[0].c : f.Bands[b].c;
                        Add(On(from * r1 * x, from * r1 * y, 0f), col); Add(On(to * r1 * x, to * r1 * y, 0f), col);
                        if (k == 0) continue;
                        int i = P.Count - 4; I.Add(i); I.Add(i + 1); I.Add(i + 3); I.Add(i); I.Add(i + 3); I.Add(i + 2);
                    }
                    from = to;
                }
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    int side = sd; var eye = new float2(side * f.EyeX, f.MarkAt.y);
                    if (f.Shade.a > 0f) Fan(eye, 1.9f * f.MarkSize, 6, 0.035f, f.Shade);
                    bool light = f.Mark.r + f.Mark.g > 0.3f;   // a yellow or orange iris round a black pupil; a dark eye is dark all over
                    Fan(eye, f.MarkSize, 6, 0.05f, f.Mark);
                    if (light) Fan(eye, 0.5f * f.MarkSize, 6, 0.065f, C(0.03f, 0.03f, 0.03f));
                    if (f.Brow.a > 0f)   // from over the inner corner of the eye in to the bill's root and out again below it
                        Strip(u => { float t = 2f * u - 1f, x = 0.05f + 0.2f * t * t, w = 0.13f * (1f - 0.55f * t * t), y = f.MarkAt.y - 0.04f + 0.44f * t; return (new float2(side * x, y), new float2(side * (x + w), y)); }, 4, 0.02f, f.Brow);
                    if (f.BowTie)
                    {
                        Strip(u => (new float2(side * math.lerp(0.12f, 0.58f, u), math.lerp(-0.92f, -0.84f, u)), new float2(side * math.lerp(0.14f, 0.52f, u), math.lerp(-1.08f, -1.2f, u))), 1, 0.04f, C(0.96f, 0.96f, 0.94f));
                        Strip(u => (new float2(0f, math.lerp(-0.42f, -1.2f, u)), new float2(side * math.lerp(0.07f, 0.17f, u), math.lerp(-0.42f, -1.2f, u))), 2, 0.05f, C(0.04f, 0.04f, 0.04f));
                    }
                }
            }

            // crest: a blade from the forehead back over the nape
            if (f.CrestUp > 0f)
                Tri(head + new float3(0, R * 0.75f, R * 0.5f), head + new float3(0, R * 0.55f, -R * 0.9f), head + new float3(0, R * 0.6f + f.CrestUp, -R * 0.7f - f.CrestBack), f.Crest);

            if (f.Ears > 0f)
                for (int sd = -1; sd <= 1; sd += 2)
                    Tri(head + new float3(sd * R * 0.2f, R * 0.72f, R * 0.35f), head + new float3(sd * R * 0.82f, R * 0.4f, -R * 0.05f), head + new float3(sd * R * 0.95f, R * 0.6f + f.Ears, R * 0.05f), f.Crest);

            // tail: two halves, square, forked or wedged, with a band at the end
            float tr = f.W * 0.3f, tz0 = f.Z - f.B * 0.85f, ty = f.H * 0.25f, drop = (folded ? 0.02f : 0f) - (folded ? f.TailUp : 0f), tw = f.TailW * (folded ? 0.8f : 1.25f), band = f.TailBand;
            for (int sd = -1; sd <= 1; sd += 2)
            {
                float3 a = At(0, ty, tz0), b = At(sd * tr, ty, tz0), c = At(sd * tw, ty - drop, f.TailZ + band), d = At(0, ty + 0.004f + (folded ? f.TailUp : 0f), f.TailZ - f.TailMid + band);
                Quad(a, b, c, d, f.Tail, f.Tail);
                if (band > 0f) Quad(d, c, At(sd * tw * 1.05f, ty - drop, f.TailZ), At(0, ty + 0.004f + (folded ? f.TailUp : 0f), f.TailZ - f.TailMid), f.TailEnd, f.TailEnd);
                if (f.Streamer > 0f) Tri(At(sd * (tw - 0.02f), ty - drop, f.TailZ + 0.03f), At(sd * tw, ty - drop, f.TailZ + 0.03f), At(sd * tw * (f.TailMid < 0f ? 1.15f : 0.35f), ty + (f.TailMid < 0f ? 0f : 0.05f), f.TailZ - f.Streamer), f.Tail);
            }

            if (folded)
            {
                // legs, and the closed wing along the flank: a curved panel from the shoulder to a point over the tail's root
                float w = math.max(0.0022f / L, 0.013f), lz = f.Z + 0.02f, top = cy - f.H * 0.6f;
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    float lx = sd * f.W * 0.4f;
                    if (!swims && pose != BirdPose.Afloat)   // two strips crosswise: seen from the side too
                    {
                        Quad(new float3(lx - w, 0, lz), new float3(lx + w, 0, lz), new float3(lx + w, top, lz), new float3(lx - w, top, lz), f.Leg, f.Leg);
                        Quad(new float3(lx, 0, lz - w), new float3(lx, 0, lz + w), new float3(lx, top, lz + w), new float3(lx, top, lz - w), f.Leg, f.Leg);
                    }
                    int g = P.Count;
                    if (sd > 0) wingAt = g;
                    float z0 = f.Z + f.B * 0.62f, z1 = f.Z - f.B * 0.25f, z2 = math.max(f.Z - f.B * 1.15f, f.TailZ + 0.06f);
                    foreach (var (z, u, col) in new[] { (z0, 0.8f, f.Inner), (z1, 1f, f.Inner), (z1, 1f, f.Outer), (z2, 0.25f, f.WingTip) })
                    {
                        float mid = z == z2 ? 0.3f : 0.1f;   // toward the tail's root, a little up
                        P.Add(At(sd * f.W * (0.45f + 0.35f * u), f.H * (mid + 0.62f * u), z)); P.Add(At(sd * f.W * (0.45f + 0.55f * u), f.H * (mid + 0.25f * u), z)); P.Add(At(sd * f.W * (0.45f + 0.53f * u), f.H * (mid - 0.42f * u), z));
                        for (int k = 0; k < 3; k++) { Col.Add(col); N.Add(math.normalize(new float3(sd * (k == 0 ? 0.6f : 1f), k == 0 ? 0.8f : k == 1 ? 0.15f : -0.2f, 0))); }
                    }
                    foreach (int r in new[] { 0, 2 })
                        for (int k = 0; k < 2; k++) { int a = g + r * 3 + k; I.Add(a); I.Add(a + 1); I.Add(a + 4); I.Add(a); I.Add(a + 4); I.Add(a + 3); }
                    if (f.Bar.a > 0f)   // across the closed wing at its middle
                    {
                        float x = sd * f.W * 1.02f, zb = z1 + 0.02f, t = 0.035f;
                        Quad(At(x, f.H * 0.38f, zb - t), At(x, f.H * 0.38f, zb), At(x, -f.H * 0.3f, zb + 0.02f), At(x, -f.H * 0.3f, zb - t + 0.02f), f.Bar, f.Bar);
                    }
                }
            }
            else
            {
                if (f.Trail > 0f)   // a heron's and a crane's legs, stretched out behind
                    for (int sd = -1; sd <= 1; sd += 2)
                    {
                        float x = sd * f.W * 0.25f, z0 = f.Z - f.B * 0.7f, z1 = f.TailZ - f.Trail;
                        Quad(new float3(x - 0.008f, cy - f.H * 0.3f, z0), new float3(x + 0.008f, cy - f.H * 0.3f, z0), new float3(x + 0.008f, cy - f.H * 0.2f, z1), new float3(x - 0.008f, cy - f.H * 0.2f, z1), f.Leg, f.Leg);
                    }
                // spread wings: three panels a side (coverts, flight feathers, tip), the under side in its own paint where it differs
                var (ai, ao) = pose == BirdPose.Up ? (48f, 28f) : pose == BirdPose.Down ? (-34f, -20f) : f.Fingers > 0 ? (s == BirdSpecies.GoldenEagle ? (9f, 5f) : (6f, 2f)) : s == BirdSpecies.Swift ? (-4f, -8f) : (6f, -6f);
                float half = span * 0.5f, zl = f.Z + f.B * 0.55f, end = f.Fingers > 0 ? 1f - f.FingerLong : 1f - f.Round;   // where the wing ends and its fingers or its round end begin
                for (int layer = 0; layer < (f.Below.a > 0f ? 2 : 1); layer++)
                    for (int sd = -1; sd <= 1; sd += 2)
                    {
                        float2 Along(float u)   // x, y of the wing's line at a share of the half span, bent at the wrist
                        {
                            float a = math.radians(ai), b = math.radians(ai + ao), x0 = f.W * 0.5f, len = half - x0, u1 = math.min(u, f.WristAt), u2 = math.max(0f, u - f.WristAt);
                            return new float2(sd * (x0 + len * (u1 * math.cos(a) + u2 * math.cos(b))), f.H * 0.45f + len * (u1 * math.sin(a) + u2 * math.sin(b)));
                        }
                        float Chord(float u) => span * (u < f.WristAt ? math.lerp(f.Chord, f.Wrist, u / f.WristAt) : math.lerp(f.Wrist, f.Tip, math.pow((u - f.WristAt) / (end - f.WristAt), 1.3f)));
                        float Lead(float u) => zl + (u < f.WristAt ? span * 0.03f * u / f.WristAt : span * (0.03f - f.Sweep * math.pow((u - f.WristAt) / (end - f.WristAt), 1.25f)));   // the wrist forward, the hand swept back
                        float off = layer == 1 ? -0.012f : 0f;
                        (float u, float v, Color c)[] panels = layer == 0
                            ? new[] { (0f, f.WristAt, f.Inner), (f.WristAt, f.TipAt, f.Outer), (f.TipAt, end, f.WingTip) }
                            : new[] { (0f, f.WristAt, f.Below), (f.WristAt, f.TipAt, s == BirdSpecies.Lapwing ? f.BelowTip : f.Below), (f.TipAt, end, f.BelowTip) };
                        float3 E(float2 p, float z) => new float3(p.x, cy + p.y + off, z);
                        foreach (var (u, v, c) in panels)
                        {
                            float2 p0 = Along(u), p1 = Along(v);
                            Quad(E(p0, Lead(u)), E(p1, Lead(v)), E(p1, Lead(v) - Chord(v)), E(p0, Lead(u) - Chord(u)), c, c);
                        }
                        if (f.Band.a > 0f && layer == 0)
                        {
                            float ua = f.WristAt - 0.13f, ub = f.WristAt - 0.01f;
                            float2 p0 = Along(ua), p1 = Along(ub);
                            Quad(new float3(p0.x, cy + p0.y + 0.01f, Lead(ua) - 0.1f * Chord(ua)), new float3(p1.x, cy + p1.y + 0.01f, Lead(ub) - 0.1f * Chord(ub)), new float3(p1.x, cy + p1.y + 0.01f, Lead(ub) - Chord(ub)), new float3(p0.x, cy + p0.y + 0.01f, Lead(ua) - Chord(ua)), f.Band, f.Band);
                        }
                        float zi = Lead(end), ci = Chord(end), len = half - f.W * 0.5f;
                        if (f.Round > 0f) Quad(E(Along(end), zi), E(Along(1f), zi - ci * 0.32f), E(Along(1f), zi - ci * 0.74f), E(Along(end), zi - ci), panels[2].c, panels[2].c);
                        // The spread hand: feathers side by side at the wing's end that fan out from it, the longest near the front, each bent up at its tip, with air between them.
                        for (int k = 0; k < f.Fingers && layer == 0; k++)
                        {
                            float at01 = f.Fingers > 1 ? k / (f.Fingers - 1f) : 0f, turn = math.radians(math.lerp(6f, -40f, at01)), w = 0.5f * ci / f.Fingers;
                            float reach = f.FingerLong * len / math.cos(math.radians(8f)) * (1f - 1.1f * (at01 - 0.28f) * (at01 - 0.28f)), z = zi - ci * (k + 0.5f) / f.Fingers;
                            float3 F(float along, float across)   // from the feather's root: along it and across (forward), body lengths
                            {
                                float o = along * math.cos(turn) - across * math.sin(turn);
                                float2 p = Along(end + o / len);
                                return new float3(p.x, cy + p.y + (pose == BirdPose.Down ? 0.02f : 0.1f) * along * along / (f.FingerLong * len), z + along * math.sin(turn) + across * math.cos(turn));
                            }
                            int i = P.Count;
                            Quad(F(-0.6f * w, w), F(0.86f * reach, 0.8f * w), F(0.86f * reach, -0.8f * w), F(-0.6f * w, -w), f.WingTip, f.WingTip);
                            P.Add(F(reach, 0f)); N.Add(N[i]); Col.Add(f.WingTip); I.Add(i + 1); I.Add(i + 4); I.Add(i + 2);   // its rounded tip
                        }
                    }
            }
            if (f.Flecks != null && (folded || !BirdRules.Owl(BirdNames.SpeciesOf(s))))   // an owl's streaks are seen while it sits
                foreach (var (on, ring, point, along, high) in f.Flecks)
                {
                    if (on == Part.Wing && wingAt < 0) continue;
                    int first = on == Part.Body ? bodyAt : on == Part.Neck ? neckAt : wingAt, sides = on == Part.Wing ? 3 : 6;
                    float3 S(float u, float v)   // on the skin between its points (the right side)
                    {
                        int a = math.min((int)u, on == Part.Wing ? 2 : 4), b = math.min((int)v, sides - 2), i = first + a * sides + b;
                        return math.lerp(math.lerp(P[i], P[i + 1], v - b), math.lerp(P[i + sides], P[i + sides + 1], v - b), u - a);
                    }
                    float3 m = S(ring, point), du = S(ring + 0.05f, point) - m, dv = S(ring, point + 0.05f) - m, n = math.normalizesafe(math.cross(du, dv));
                    if (math.dot(n, new float3(1f, 0.2f, 0f)) < 0f) n = -n;
                    float3 x = math.normalizesafe(du) * along, y = math.normalizesafe(dv) * high; m += n * 0.006f;
                    for (int sd = -1; sd <= 1; sd += 2)
                    {
                        float3 M(float3 q) => new float3(sd * q.x, q.y, q.z);
                        if (on == Part.Wing) Quad(M(m - x - y), M(m + x - y), M(m + x + y), M(m - x + y), f.Fleck, f.Fleck);
                        else Tri(M(m - x - y), M(m + x), M(m - x + y), f.Fleck);
                    }
                }
            // The shader turns the normal of a face seen from behind: every face must be wound the way its normals point (the closed wing of one side was
            // not, and was black in the sun).
            for (int k = 0; k < I.Count; k += 3)
                if (math.dot(math.cross(P[I[k + 1]] - P[I[k]], P[I[k + 2]] - P[I[k]]), N[I[k]] + N[I[k + 1]] + N[I[k + 2]]) < 0f) (I[k + 1], I[k + 2]) = (I[k + 2], I[k + 1]);
            for (int k = 0; k < P.Count; k++) P[k] *= L;
        }
    }
}

using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The models of the birds of 2026-12-23 (tasks/plan_20261223_seasonal_birds.md) and of the mallard and the eider, drake and hen, original and built in code: a six-sided body and
    /// a head with its neck, both rounded and painted ring by ring, a bill with its own depth and curve, a tail that is square, forked
    /// or wedged, wings in three panels, and the few marks that name the bird from a car: the bullfinch's red breast under a black
    /// cap, the waxwing's crest and yellow tail band, the puffin's bill, the lapwing's crest and round wings, the curlew's bill, the
    /// swift's sickle, the pin tail of the long-tailed duck. Under 200 vertices each; the same object space as <see cref="BirdMesh"/>.
    /// </summary>
    static class BirdModels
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
            /// <summary>Two long thin tail feathers: their extra length.</summary>
            public float Streamer;
            public float Legs = 0.12f;
            /// <summary>Wing: chord at the body, wrist and tip (spans), wrist's place (0..1 of the half span), tip panel's start (0..1), sweep of the tip (spans).</summary>
            public float Chord = 0.24f, Wrist = 0.22f, Tip = 0.06f, WristAt = 0.42f, TipAt = 0.72f, Sweep = 0.1f;
            /// <summary>Crest: length backward and rise.</summary>
            public float CrestBack, CrestUp;
            public Coat Rump, Back, Breast, Front, NeckCoat, Crown, Face;
            public Color BillBase, BillTip, Leg = C(0.2f, 0.17f, 0.15f), Tail, TailEnd, Crest;
            /// <summary>Wing paint: coverts (inner), flight feathers (outer), tip; the trailing band (alpha 0: none); the under side (alpha 0: as above).</summary>
            public Color Inner, Outer, WingTip, Band, Below, BelowTip;
            /// <summary>The closed wing: a bar across it (alpha 0: none).</summary>
            public Color Bar;
            public bool FingerTips;
            /// <summary>A mark on the cheek (alpha 0: none): its place from the head's middle (forward, up) and half size, in head radii.</summary>
            public Color Mark;
            public float2 MarkAt;
            public float MarkSize = 0.3f;
        }

        /// <summary>A colour as seen on the screen (sRGB): the shader takes vertex colours as linear light.</summary>
        static Color C(float r, float g, float b) => new Color(math.pow(r, 2.2f), math.pow(g, 2.2f), math.pow(b, 2.2f));

        static Form Of(BirdSpecies s)
        {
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
                        Chord = 0.21f, Wrist = 0.2f, Tip = 0.09f, WristAt = 0.45f, TipAt = 0.78f, Sweep = 0.09f, FingerTips = true,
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
                        BillBase = slate, BillTip = orange, Leg = orange, Tail = black, Inner = black, Outer = black, WingTip = black, Below = C(0.45f, 0.44f, 0.44f), BelowTip = C(0.3f, 0.3f, 0.3f),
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
                    Color ash = C(0.52f, 0.54f, 0.57f), check = C(0.75f, 0.75f, 0.74f);
                    return new Form
                    {
                        B = 0.34f, W = 0.125f, H = 0.09f, Z = -0.12f, Pitch = 0f, Head = 0.062f, Neck = 0.05f, HeadAt = new float2(-0.02f, 0.17f), HeadFly = new float2(0.13f, 0.0f),
                        Bill = 0.115f, BillDeep = 0.018f, BillWide = 0.012f, BillDown = 0.01f, TailZ = -0.49f, TailW = 0.04f, Legs = 0.12f,
                        Chord = 0.14f, Wrist = 0.13f, Tip = 0.04f, Sweep = 0.12f,
                        Rump = new Coat(black, black, white, white), Back = new Coat(black, black, black, white), Breast = new Coat(black, black, white, white), Front = new Coat(black, white, white, white),
                        NeckCoat = new Coat(ash, black, black, black), Crown = new Coat(ash, ash, ash, black), Face = new Coat(ash, ash, black, black),
                        BillBase = black, BillTip = black, Tail = black, Inner = black, Outer = black, WingTip = black, Below = white, BelowTip = C(0.4f, 0.4f, 0.4f), Bar = check,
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

        /// <summary>The model's vertices, normals, colours and triangles (metres; feet at y 0, the bill toward +z).</summary>
        public static void Build(BirdSpecies s, BirdPose pose, List<Vector3> P, List<Vector3> N, List<Color> Col, List<int> I)
        {
            var f = Of(s);
            float L = BirdRules.Length(s), span = BirdRules.Span(s) / L;   // everything below in body lengths, scaled at the end
            bool folded = pose == BirdPose.Folded;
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
            int start = P.Count;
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
            start = P.Count;
            Ring(root, rise, math.max(f.Neck, f.W * 0.6f), math.max(f.Neck, f.H * 0.6f), f.NeckCoat);
            Ring(math.lerp(root, head, 0.62f), rise, f.Neck, f.Neck, f.NeckCoat);
            Ring(head + new float3(0, R * 0.05f, -R * 0.45f), new float2(0.25f, 1f), R * 0.85f, R * 0.88f, f.Crown);
            Ring(head + new float3(0, R * 0.05f, R * 0.35f), new float2(0f, 1f), R * 0.9f, R * 0.9f, f.Face);
            Ring(head + new float3(0, -R * 0.08f, R * 1.0f), new float2(-0.1f, 1f), R * 0.3f, R * 0.35f, f.Face);
            Skin(start, 6, 5);

            // bill: four-sided, tapered, curved down over its steps
            start = P.Count;
            for (int k = 0; k <= f.BillSteps; k++)
            {
                float u = k / (float)f.BillSteps, taper = f.BillSteps == 2 ? (k == 0 ? 1f : k == 1 ? 0.8f : 0.08f) : 1f - 0.88f * u;
                var c = head + new float3(0, -R * 0.08f - f.BillDown * u * u, R * 0.85f + f.Bill * u);
                foreach (var o in new[] { new float2(0, 1), new float2(1, 0), new float2(0, -1), new float2(-1, 0) })
                { P.Add(c + new float3(o.x * f.BillWide * taper, o.y * f.BillDeep * taper, 0)); Col.Add(u < 0.4f ? f.BillBase : f.BillTip); }
            }
            Skin(start, 4, f.BillSteps + 1);

            if (f.Mark.a > 0f)
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    float3 c = head + new float3(sd * R * (0.93f - 0.75f * math.max(0f, f.MarkAt.x - 0.3f)), R * f.MarkAt.y, R * f.MarkAt.x);
                    float m = R * f.MarkSize;
                    Quad(c + new float3(0, 0, -m), c + new float3(0, m, 0), c + new float3(-sd * m * 0.35f, 0, m), c + new float3(0, -m, 0), f.Mark, f.Mark);
                }

            // crest: a blade from the forehead back over the nape
            if (f.CrestUp > 0f)
                Tri(head + new float3(0, R * 0.75f, R * 0.5f), head + new float3(0, R * 0.55f, -R * 0.9f), head + new float3(0, R * 0.6f + f.CrestUp, -R * 0.7f - f.CrestBack), f.Crest);

            // tail: two halves, square, forked or wedged, with a band at the end
            float tr = f.W * 0.3f, tz0 = f.Z - f.B * 0.85f, ty = f.H * 0.25f, drop = folded ? 0.02f : 0f, tw = f.TailW * (folded ? 0.8f : 1.25f), band = f.TailBand;
            for (int sd = -1; sd <= 1; sd += 2)
            {
                float3 a = At(0, ty, tz0), b = At(sd * tr, ty, tz0), c = At(sd * tw, ty - drop, f.TailZ + band), d = At(0, ty + 0.004f, f.TailZ - f.TailMid + band);
                Quad(a, b, c, d, f.Tail, f.Tail);
                if (band > 0f) Quad(d, c, At(sd * tw * 1.05f, ty - drop, f.TailZ), At(0, ty + 0.004f, f.TailZ - f.TailMid), f.TailEnd, f.TailEnd);
                if (f.Streamer > 0f) Tri(At(sd * (tw - 0.02f), ty - drop, f.TailZ + 0.03f), At(sd * tw, ty - drop, f.TailZ + 0.03f), At(sd * tw * (f.TailMid < 0f ? 1.15f : 0.35f), ty + (f.TailMid < 0f ? 0f : 0.05f), f.TailZ - f.Streamer), f.Tail);
            }

            if (folded)
            {
                // legs, and the closed wing along the flank: a curved panel from the shoulder to a point over the tail's root
                float w = math.max(0.004f / L, 0.013f), lz = f.Z + 0.02f, top = cy - f.H * 0.6f;
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    float lx = sd * f.W * 0.4f;
                    if (!swims) Quad(new float3(lx - w, 0, lz), new float3(lx + w, 0, lz), new float3(lx + w, top, lz), new float3(lx - w, top, lz), f.Leg, f.Leg);
                    int g = P.Count;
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
                        float x = sd * f.W * 1.02f, zb = z1 + 0.02f, t = s == BirdSpecies.BlackThroatedDiver ? 0.05f : 0.035f;
                        Quad(At(x, f.H * 0.38f, zb - t), At(x, f.H * 0.38f, zb), At(x, -f.H * 0.3f, zb + 0.02f), At(x, -f.H * 0.3f, zb - t + 0.02f), f.Bar, f.Bar);
                    }
                }
            }
            else
            {
                // spread wings: three panels a side (coverts, flight feathers, tip), the under side in its own paint where it differs
                var (ai, ao) = pose == BirdPose.Up ? (48f, 28f) : pose == BirdPose.Down ? (-34f, -20f) : s == BirdSpecies.Raven ? (6f, 2f) : s == BirdSpecies.Swift ? (-4f, -8f) : (6f, -6f);
                float half = span * 0.5f, zl = f.Z + f.B * 0.55f;
                for (int layer = 0; layer < (f.Below.a > 0f ? 2 : 1); layer++)
                    for (int sd = -1; sd <= 1; sd += 2)
                    {
                        float2 Along(float u)   // x, y of the wing's line at a share of the half span, bent at the wrist
                        {
                            float a = math.radians(ai), b = math.radians(ai + ao), x0 = f.W * 0.5f, len = half - x0, u1 = math.min(u, f.WristAt), u2 = math.max(0f, u - f.WristAt);
                            return new float2(sd * (x0 + len * (u1 * math.cos(a) + u2 * math.cos(b))), f.H * 0.45f + len * (u1 * math.sin(a) + u2 * math.sin(b)));
                        }
                        float Chord(float u) => span * (u < f.WristAt ? math.lerp(f.Chord, f.Wrist, u / f.WristAt) : math.lerp(f.Wrist, f.Tip, math.pow((u - f.WristAt) / (1f - f.WristAt), 1.3f)));
                        float Lead(float u) => zl + (u < f.WristAt ? span * 0.03f * u / f.WristAt : span * (0.03f - f.Sweep * math.pow((u - f.WristAt) / (1f - f.WristAt), 1.25f)));   // the wrist forward, the hand swept back
                        float off = layer == 1 ? -0.012f : 0f;
                        (float u, float v, Color c)[] panels = layer == 0
                            ? new[] { (0f, f.WristAt, f.Inner), (f.WristAt, f.TipAt, f.Outer), (f.TipAt, 1f, f.WingTip) }
                            : new[] { (0f, f.WristAt, f.Below), (f.WristAt, f.TipAt, s == BirdSpecies.Lapwing ? f.BelowTip : f.Below), (f.TipAt, 1f, f.BelowTip) };
                        foreach (var (u, v, c) in panels)
                        {
                            float2 p0 = Along(u), p1 = Along(v);
                            float3 E(float2 p, float z) => new float3(p.x, cy + p.y + off, z);
                            Quad(E(p0, Lead(u)), E(p1, Lead(v)), E(p1, Lead(v) - Chord(v)), E(p0, Lead(u) - Chord(u)), c, c);
                        }
                        if (f.FingerTips && layer == 0)   // the raven's spread hand
                        {
                            float2 e = Along(1f), i1 = Along(0.93f);
                            for (int k = 0; k < 2; k++)
                                Tri(new float3(i1.x, cy + i1.y, Lead(1f) - span * (0.02f + 0.04f * k)), new float3(e.x + sd * span * 0.02f, cy + e.y, Lead(1f) - span * (0.05f + 0.045f * k)), new float3(i1.x, cy + i1.y, Lead(1f) - span * (0.05f + 0.045f * k)), f.WingTip);
                        }
                    }
            }
            for (int k = 0; k < P.Count; k++) P[k] *= L;
        }
    }
}

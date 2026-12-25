using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The females (owner 2026-12-25: "for ducks and passerines make sure to have female versions in addition"): the male's build in the female's plumage, for every duck
    /// and every songbird whose sexes can be told apart from some metres, and the snowy owl. The hens of mallard and eider are with their drakes in <see cref="Of"/>.
    /// </summary>
    public static partial class BirdModels
    {
        static Form HenOf(BirdSpecies s)
        {
            var f = Of(BirdNames.SpeciesOf(s));
            Color none = default, white = C(0.93f, 0.93f, 0.92f), dark = C(0.13f, 0.12f, 0.12f), cream = C(0.90f, 0.86f, 0.76f);
            // a brown duck: back, flank, breast, belly, head, cheek, wing, bill; no marks of the drake's
            void Duck(Color back, Color flank, Color breast, Color belly, Color head, Color cheek, Color wing, Color bill)
            {
                f.Rump = new Coat(back, flank, flank, belly); f.Back = new Coat(back, back, flank, belly); f.Breast = new Coat(back, flank, flank, belly); f.Front = new Coat(breast);
                f.NeckCoat = new Coat(head, head, breast, breast); f.Crown = new Coat(head, head, cheek, cheek); f.Face = new Coat(head, head, cheek, cheek);
                f.BillBase = f.BillTip = bill; f.Tail = f.Inner = f.Outer = f.WingTip = wing; f.Crest = head; f.Mark = none;
            }
            switch (s)
            {
                case BirdSpecies.LongTailedDuckHen:   // winter: white head with a dark crown and cheek, brown back, no long tail
                {
                    Color brown = C(0.30f, 0.23f, 0.18f), soot = C(0.20f, 0.15f, 0.12f), ash = C(0.62f, 0.56f, 0.51f);
                    Duck(brown, ash, ash, white, white, white, soot, C(0.36f, 0.40f, 0.42f));
                    f.Crown = new Coat(soot, white, white, white); f.Face = new Coat(soot, white, white, white); f.Mark = soot; f.Bar = none;
                    f.Streamer = 0f; f.Z = -0.06f; f.B = 0.32f; f.W = 0.17f; f.H = 0.145f; f.Head = 0.1f; f.Neck = 0.078f; f.HeadAt = new float2(-0.03f, 0.16f); f.TailZ = -0.48f; f.TailMid = 0.03f; f.Bill = 0.075f;   // as big a bird, but the drake's length is a third tail
                    break;
                }
                case BirdSpecies.GoldeneyeHen:   // chocolate head, white collar, grey body
                {
                    Color choc = C(0.36f, 0.20f, 0.12f), slate = C(0.40f, 0.41f, 0.43f), ash = C(0.58f, 0.59f, 0.60f);
                    Duck(slate, ash, ash, white, choc, choc, C(0.24f, 0.24f, 0.26f), dark);
                    f.NeckCoat = new Coat(white); f.BillTip = C(0.85f, 0.62f, 0.25f); f.Inner = slate; f.Band = white; f.Bar = white;
                    break;
                }
                case BirdSpecies.MerganserHen:   // rusty head that runs into the grey neck
                {
                    Color rust = C(0.58f, 0.34f, 0.21f), grey = C(0.47f, 0.45f, 0.44f), ash = C(0.60f, 0.58f, 0.56f);
                    Duck(grey, ash, C(0.68f, 0.63f, 0.59f), white, rust, C(0.66f, 0.45f, 0.32f), C(0.25f, 0.24f, 0.24f), C(0.82f, 0.28f, 0.16f));
                    f.NeckCoat = new Coat(rust, C(0.62f, 0.44f, 0.34f), C(0.74f, 0.66f, 0.60f), C(0.74f, 0.66f, 0.60f)); f.Inner = grey; f.Tail = grey; f.Band = white;
                    break;
                }
                case BirdSpecies.GoosanderHen:   // the same with a sharp edge between the chestnut head and the pale breast, and a white chin
                {
                    Color chestnut = C(0.50f, 0.23f, 0.12f), grey = C(0.52f, 0.54f, 0.57f), ash = C(0.66f, 0.68f, 0.70f);
                    Duck(grey, ash, C(0.86f, 0.85f, 0.83f), white, chestnut, chestnut, C(0.20f, 0.20f, 0.22f), C(0.80f, 0.14f, 0.09f));
                    f.NeckCoat = new Coat(chestnut, chestnut, chestnut, white); f.Face = new Coat(chestnut, chestnut, chestnut, white); f.Inner = grey; f.Tail = grey; f.Band = white; f.CrestBack = 0.05f;
                    break;
                }
                case BirdSpecies.VelvetScoterHen:   // dark brown with two pale spots on the face and the white wing patch
                {
                    Color bark = C(0.21f, 0.16f, 0.13f), umber = C(0.29f, 0.23f, 0.19f);
                    Duck(bark, umber, umber, C(0.36f, 0.30f, 0.26f), bark, bark, bark, C(0.24f, 0.23f, 0.22f));
                    f.Band = f.Bar = white; f.Mark = C(0.74f, 0.68f, 0.60f); f.MarkAt = new float2(-0.2f, -0.05f); f.MarkSize = 0.3f;
                    break;
                }
                case BirdSpecies.CommonScoterHen:   // dark brown, pale cheeks under a dark cap
                {
                    Color bark = C(0.19f, 0.14f, 0.11f), umber = C(0.27f, 0.21f, 0.17f), cheek = C(0.70f, 0.63f, 0.54f);
                    Duck(bark, umber, umber, C(0.36f, 0.30f, 0.26f), bark, cheek, bark, dark);
                    f.NeckCoat = new Coat(bark, bark, cheek, cheek); f.Outer = f.WingTip = C(0.30f, 0.26f, 0.23f);
                    break;
                }
                case BirdSpecies.TuftedDuckHen:   // dark brown, paler flanks, a stub of a tuft, the yellow eye
                {
                    Color bark = C(0.24f, 0.17f, 0.12f), umber = C(0.45f, 0.33f, 0.24f);
                    Duck(bark, umber, C(0.36f, 0.26f, 0.19f), C(0.72f, 0.66f, 0.59f), bark, bark, bark, C(0.42f, 0.47f, 0.54f));
                    f.Band = white; f.Bar = none; f.CrestBack = 0.04f; f.Mark = C(0.95f, 0.8f, 0.15f);
                    break;
                }
                case BirdSpecies.WigeonHen:   // rufous brown with a white belly, a short grey bill
                {
                    Color rufous = C(0.55f, 0.36f, 0.24f), umber = C(0.36f, 0.26f, 0.18f), cheek = C(0.54f, 0.40f, 0.29f);
                    Duck(umber, rufous, C(0.60f, 0.42f, 0.30f), white, C(0.44f, 0.32f, 0.23f), cheek, C(0.38f, 0.33f, 0.28f), C(0.55f, 0.61f, 0.69f));
                    f.BillTip = dark; f.Bar = C(0.80f, 0.76f, 0.70f);
                    break;
                }
                case BirdSpecies.TealHen:   // small and streaked brown, the green patch in the wing, a pale streak by the tail
                {
                    Color umber = C(0.35f, 0.27f, 0.19f), straw = C(0.58f, 0.47f, 0.34f);
                    Duck(umber, straw, C(0.60f, 0.49f, 0.36f), cream, C(0.38f, 0.29f, 0.20f), C(0.62f, 0.52f, 0.39f), umber, C(0.32f, 0.29f, 0.26f));
                    f.Rump = new Coat(umber, straw, cream, cream); f.Bar = f.Band;
                    break;
                }
                case BirdSpecies.KingEiderHen:   // a warm rusty brown, the bill dark and without the shield
                {
                    Color rust = C(0.42f, 0.30f, 0.20f), bark = C(0.27f, 0.19f, 0.13f), fawn = C(0.50f, 0.38f, 0.27f);
                    Duck(bark, rust, rust, bark, fawn, fawn, bark, C(0.22f, 0.21f, 0.20f));
                    f.Inner = rust; f.Band = none; f.Bar = C(0.70f, 0.62f, 0.52f); f.Bill = 0.09f; f.BillDeep = 0.036f;
                    break;
                }

                case BirdSpecies.SnowyOwlHen:   // white with dark bars on the breast and spots on the back and the wings; the face stays white
                {
                    Color snow = C(0.92f, 0.91f, 0.88f), bars = C(0.62f, 0.60f, 0.56f), spot = C(0.24f, 0.21f, 0.18f);
                    f.Back = new Coat(bars, bars, snow, snow); f.Breast = new Coat(bars, bars, snow, snow); f.Crown = new Coat(bars, snow, white, white); f.Inner = f.Outer = C(0.80f, 0.79f, 0.75f); f.WingTip = bars; f.TailEnd = bars; f.TailBand = 0.05f;
                    f.Below = snow; f.BelowTip = C(0.74f, 0.73f, 0.70f); f.Fleck = spot; f.Flecks = OwlBars; f.Band = bars;
                    break;
                }

                // songbirds: back, flank, breast, belly, crown, cheek, wing, tail, bill
                case BirdSpecies.SparrowHen:   // dusty brown, a pale stripe behind the eye, no bib
                    Paint(f, C(0.50f, 0.39f, 0.27f), C(0.68f, 0.61f, 0.52f), C(0.70f, 0.63f, 0.54f), C(0.78f, 0.73f, 0.66f), C(0.48f, 0.39f, 0.29f), C(0.68f, 0.59f, 0.47f), C(0.44f, 0.33f, 0.22f), C(0.34f, 0.27f, 0.20f), C(0.62f, 0.52f, 0.38f));
                    f.Crown = new Coat(C(0.48f, 0.39f, 0.29f), C(0.80f, 0.70f, 0.54f), C(0.66f, 0.57f, 0.46f), C(0.70f, 0.63f, 0.54f)); f.Bar = C(0.82f, 0.76f, 0.66f);
                    break;
                case BirdSpecies.ChaffinchHen:   // olive brown and grey, the cock's white wing bars
                    Paint(f, C(0.48f, 0.44f, 0.33f), C(0.70f, 0.65f, 0.57f), C(0.72f, 0.67f, 0.59f), C(0.86f, 0.83f, 0.78f), C(0.50f, 0.46f, 0.37f), C(0.66f, 0.61f, 0.52f), C(0.26f, 0.23f, 0.20f), C(0.26f, 0.24f, 0.22f), C(0.60f, 0.54f, 0.47f));
                    f.Rump = new Coat(C(0.50f, 0.53f, 0.34f), C(0.50f, 0.53f, 0.34f), C(0.86f, 0.83f, 0.78f), white);
                    break;
                case BirdSpecies.BramblingHen:   // grey-brown head with dark lines, the orange paler
                    Paint(f, C(0.42f, 0.33f, 0.25f), C(0.86f, 0.70f, 0.52f), C(0.88f, 0.64f, 0.40f), white, C(0.44f, 0.36f, 0.28f), C(0.62f, 0.57f, 0.50f), C(0.24f, 0.20f, 0.17f), C(0.16f, 0.14f, 0.13f), C(0.82f, 0.70f, 0.40f));
                    f.Inner = C(0.82f, 0.56f, 0.33f); f.Rump = new Coat(white, white, white, white);
                    break;
                case BirdSpecies.BullfinchHen:   // the cock's black cap over a grey-pink brown breast
                {
                    Color fawn = C(0.66f, 0.54f, 0.47f), brown = C(0.47f, 0.42f, 0.38f), cap = C(0.05f, 0.05f, 0.07f), nape = C(0.52f, 0.53f, 0.55f);
                    f.Back = new Coat(brown, brown, fawn, fawn); f.Breast = new Coat(brown, brown, fawn, fawn); f.Front = new Coat(nape, fawn, fawn, fawn); f.NeckCoat = new Coat(nape, fawn, fawn, fawn);
                    f.Crown = new Coat(cap, cap, fawn, fawn); f.Face = new Coat(cap, cap, fawn, cap); f.Inner = brown;
                    break;
                }
                case BirdSpecies.GreenfinchHen:   // duller, browner, less yellow
                    Paint(f, C(0.47f, 0.45f, 0.31f), C(0.62f, 0.60f, 0.43f), C(0.63f, 0.61f, 0.42f), C(0.76f, 0.73f, 0.57f), C(0.47f, 0.46f, 0.33f), C(0.57f, 0.55f, 0.40f), C(0.38f, 0.36f, 0.30f), C(0.28f, 0.27f, 0.22f), C(0.82f, 0.71f, 0.62f));
                    f.Bar = f.Band = C(0.80f, 0.74f, 0.34f);
                    break;
                case BirdSpecies.SiskinHen:   // grey-green and streaked, no black cap
                {
                    Color olive = C(0.47f, 0.49f, 0.33f), pale = C(0.86f, 0.85f, 0.70f);
                    Paint(f, olive, C(0.76f, 0.75f, 0.62f), C(0.82f, 0.81f, 0.58f), white, C(0.46f, 0.48f, 0.34f), C(0.70f, 0.70f, 0.48f), C(0.20f, 0.20f, 0.16f), C(0.22f, 0.21f, 0.17f), C(0.62f, 0.55f, 0.45f));
                    f.Rump = new Coat(C(0.70f, 0.70f, 0.34f), C(0.70f, 0.70f, 0.34f), pale, white); f.Fleck = C(0.30f, 0.29f, 0.21f); f.Flecks = Streaks;
                    break;
                }
                case BirdSpecies.LinnetHen:   // streaked brown, no red
                    Paint(f, C(0.49f, 0.35f, 0.24f), C(0.74f, 0.62f, 0.48f), C(0.77f, 0.67f, 0.53f), C(0.90f, 0.86f, 0.79f), C(0.50f, 0.42f, 0.34f), C(0.63f, 0.55f, 0.46f), C(0.45f, 0.31f, 0.21f), C(0.20f, 0.16f, 0.14f), C(0.38f, 0.34f, 0.31f));
                    f.Outer = f.WingTip = C(0.24f, 0.20f, 0.17f); f.Fleck = C(0.36f, 0.26f, 0.18f); f.Flecks = Streaks;
                    break;
                case BirdSpecies.RedpollHen:   // the red forehead and black chin, but no pink breast
                    Paint(f, C(0.47f, 0.39f, 0.30f), C(0.74f, 0.67f, 0.58f), C(0.80f, 0.74f, 0.66f), C(0.93f, 0.91f, 0.88f), C(0.47f, 0.39f, 0.31f), C(0.62f, 0.53f, 0.43f), C(0.30f, 0.25f, 0.20f), C(0.24f, 0.20f, 0.17f), C(0.85f, 0.72f, 0.30f));
                    f.Face = new Coat(C(0.78f, 0.12f, 0.14f), C(0.62f, 0.53f, 0.43f), C(0.62f, 0.53f, 0.43f), C(0.05f, 0.05f, 0.06f)); f.Fleck = C(0.33f, 0.26f, 0.20f); f.Flecks = Streaks;
                    break;
                case BirdSpecies.CrossbillHen:   // grey-green, the rump yellow-green
                    Paint(f, C(0.43f, 0.45f, 0.27f), C(0.60f, 0.62f, 0.36f), C(0.62f, 0.64f, 0.35f), C(0.70f, 0.69f, 0.55f), C(0.46f, 0.48f, 0.29f), C(0.50f, 0.51f, 0.34f), C(0.24f, 0.21f, 0.17f), C(0.21f, 0.18f, 0.15f), C(0.32f, 0.29f, 0.28f));
                    f.Rump = new Coat(C(0.70f, 0.73f, 0.27f), C(0.70f, 0.73f, 0.27f), C(0.70f, 0.69f, 0.55f), C(0.70f, 0.69f, 0.55f));
                    break;
                case BirdSpecies.YellowhammerHen:   // brown streaks over a duller yellow
                    Paint(f, C(0.48f, 0.35f, 0.22f), C(0.76f, 0.68f, 0.40f), C(0.80f, 0.74f, 0.42f), C(0.90f, 0.85f, 0.55f), C(0.50f, 0.42f, 0.25f), C(0.75f, 0.69f, 0.38f), C(0.38f, 0.27f, 0.17f), C(0.27f, 0.20f, 0.15f), C(0.5f, 0.52f, 0.58f));
                    f.Rump = new Coat(C(0.62f, 0.36f, 0.19f), C(0.62f, 0.36f, 0.19f), C(0.90f, 0.85f, 0.55f), C(0.90f, 0.85f, 0.55f)); f.Fleck = C(0.42f, 0.31f, 0.17f); f.Flecks = Streaks;
                    break;
                case BirdSpecies.ReedBuntingHen:   // brown head, cream stripes over the eye and under the cheek
                {
                    Color brown = C(0.42f, 0.29f, 0.19f), buff = C(0.84f, 0.76f, 0.62f);
                    Paint(f, C(0.52f, 0.37f, 0.23f), C(0.76f, 0.67f, 0.54f), buff, C(0.92f, 0.89f, 0.83f), brown, brown, C(0.52f, 0.32f, 0.18f), C(0.18f, 0.14f, 0.12f), C(0.34f, 0.30f, 0.28f));
                    f.Crown = new Coat(brown, buff, brown, buff); f.Face = new Coat(brown, buff, brown, buff); f.NeckCoat = new Coat(brown, C(0.62f, 0.50f, 0.36f), buff, buff); f.Fleck = C(0.34f, 0.23f, 0.15f); f.Flecks = Streaks;
                    break;
                }
                case BirdSpecies.SnowBuntingHen:   // greyer and more buff, less white in the wing
                {
                    Color streak = C(0.36f, 0.29f, 0.23f), buff = C(0.70f, 0.55f, 0.40f), snow = C(0.93f, 0.91f, 0.87f);
                    f.Rump = new Coat(streak, buff, snow, snow); f.Back = new Coat(streak, C(0.52f, 0.42f, 0.32f), snow, snow); f.Breast = new Coat(streak, C(0.52f, 0.42f, 0.32f), snow, snow); f.Front = new Coat(streak, buff, buff, snow);
                    f.NeckCoat = new Coat(buff, buff, C(0.82f, 0.72f, 0.60f), snow); f.Crown = new Coat(C(0.52f, 0.40f, 0.29f), buff, buff, snow); f.Face = new Coat(C(0.52f, 0.40f, 0.29f), buff, buff, snow);
                    f.Inner = C(0.46f, 0.38f, 0.31f); f.Outer = C(0.22f, 0.19f, 0.17f); f.WingTip = C(0.16f, 0.14f, 0.13f); f.Band = snow; f.Bar = snow;
                    break;
                }
                case BirdSpecies.LaplandBuntingHen:   // no black face: a buff cheek framed in brown, some rust on the nape
                    Paint(f, C(0.49f, 0.36f, 0.23f), C(0.78f, 0.69f, 0.56f), C(0.80f, 0.72f, 0.60f), white, C(0.34f, 0.25f, 0.17f), C(0.74f, 0.60f, 0.42f), C(0.45f, 0.29f, 0.18f), C(0.25f, 0.19f, 0.15f), C(0.86f, 0.68f, 0.32f));
                    f.NeckCoat = new Coat(C(0.66f, 0.38f, 0.20f), C(0.66f, 0.38f, 0.20f), C(0.80f, 0.72f, 0.60f), C(0.86f, 0.80f, 0.70f)); f.Mark = C(0.80f, 0.66f, 0.47f); f.Fleck = C(0.24f, 0.17f, 0.12f); f.Flecks = Streaks;
                    break;
                case BirdSpecies.BlackbirdHen:   // dark brown, the throat paler, the bill brown
                    Paint(f, C(0.27f, 0.20f, 0.15f), C(0.33f, 0.25f, 0.18f), C(0.40f, 0.29f, 0.20f), C(0.31f, 0.25f, 0.20f), C(0.26f, 0.20f, 0.15f), C(0.31f, 0.24f, 0.18f), C(0.25f, 0.18f, 0.13f), C(0.19f, 0.14f, 0.11f), C(0.50f, 0.37f, 0.20f));
                    f.Crown = new Coat(C(0.26f, 0.20f, 0.15f), C(0.26f, 0.20f, 0.15f), C(0.31f, 0.24f, 0.18f), C(0.55f, 0.46f, 0.36f)); f.NeckCoat = new Coat(C(0.26f, 0.20f, 0.15f), C(0.29f, 0.22f, 0.16f), C(0.42f, 0.32f, 0.23f), C(0.50f, 0.40f, 0.30f));
                    break;
                case BirdSpecies.RingOuzelHen:   // brown, scaled, the crescent dull
                {
                    Color brown = C(0.25f, 0.20f, 0.16f), dull = C(0.66f, 0.58f, 0.50f);
                    Paint(f, brown, C(0.32f, 0.27f, 0.23f), brown, C(0.36f, 0.31f, 0.27f), brown, brown, C(0.31f, 0.27f, 0.23f), C(0.19f, 0.15f, 0.13f), C(0.66f, 0.54f, 0.28f));
                    f.Front = new Coat(brown, dull, dull, dull); f.NeckCoat = new Coat(brown);
                    break;
                }
                case BirdSpecies.RedstartHen:   // grey-brown and buff; the red tail is hers too
                    Paint(f, C(0.50f, 0.42f, 0.34f), C(0.80f, 0.66f, 0.50f), C(0.82f, 0.67f, 0.50f), C(0.92f, 0.86f, 0.76f), C(0.50f, 0.43f, 0.35f), C(0.62f, 0.54f, 0.44f), C(0.40f, 0.33f, 0.26f), C(0.84f, 0.34f, 0.08f), dark);
                    f.Rump = new Coat(C(0.84f, 0.34f, 0.08f));
                    break;
                case BirdSpecies.WheatearHen:   // brown where he is grey and black; the white rump and the black T
                    Paint(f, C(0.55f, 0.46f, 0.36f), C(0.88f, 0.74f, 0.55f), C(0.89f, 0.71f, 0.49f), C(0.94f, 0.88f, 0.78f), C(0.54f, 0.46f, 0.37f), C(0.66f, 0.52f, 0.37f), C(0.30f, 0.24f, 0.19f), white, dark);
                    f.Crown = new Coat(C(0.54f, 0.46f, 0.37f), cream, C(0.66f, 0.52f, 0.37f), C(0.89f, 0.74f, 0.54f)); f.Rump = new Coat(white);
                    break;
                case BirdSpecies.WhinchatHen:   // paler: the cheek brown, the stripe buff
                    Paint(f, C(0.52f, 0.41f, 0.29f), C(0.86f, 0.70f, 0.50f), C(0.88f, 0.69f, 0.46f), C(0.94f, 0.87f, 0.75f), C(0.44f, 0.34f, 0.24f), C(0.50f, 0.38f, 0.27f), C(0.40f, 0.31f, 0.22f), white, dark);
                    f.Crown = new Coat(C(0.44f, 0.34f, 0.24f), cream, C(0.50f, 0.38f, 0.27f), cream); f.Face = new Coat(C(0.44f, 0.34f, 0.24f), cream, C(0.50f, 0.38f, 0.27f), cream); f.Band = none; f.Bar = cream;
                    break;
                case BirdSpecies.BluethroatHen:   // a cream throat in a dark necklace, no blue
                {
                    Color brown = C(0.42f, 0.36f, 0.28f), lace = C(0.18f, 0.16f, 0.16f);
                    Paint(f, brown, C(0.74f, 0.68f, 0.58f), C(0.84f, 0.79f, 0.68f), C(0.92f, 0.89f, 0.82f), C(0.40f, 0.34f, 0.26f), C(0.56f, 0.48f, 0.38f), C(0.36f, 0.30f, 0.23f), C(0.24f, 0.18f, 0.14f), C(0.18f, 0.15f, 0.13f));
                    f.Front = new Coat(brown, brown, lace, lace); f.NeckCoat = new Coat(brown, brown, cream, cream); f.Crown = new Coat(C(0.40f, 0.34f, 0.26f), cream, C(0.56f, 0.48f, 0.38f), cream); f.Rump = new Coat(brown, C(0.78f, 0.36f, 0.14f), white, white);
                    break;
                }
                case BirdSpecies.PiedFlycatcherHen:   // the cock's pattern in brown
                {
                    Color brown = C(0.45f, 0.38f, 0.31f);
                    Paint(f, brown, C(0.86f, 0.83f, 0.77f), C(0.88f, 0.85f, 0.79f), white, brown, C(0.58f, 0.51f, 0.43f), C(0.33f, 0.27f, 0.22f), C(0.28f, 0.23f, 0.19f), dark);
                    break;
                }
                case BirdSpecies.BlackcapHen:   // the cap red-brown
                {
                    Color cap = C(0.60f, 0.31f, 0.15f), cheek = C(0.66f, 0.63f, 0.58f), breast = C(0.74f, 0.71f, 0.65f);
                    Paint(f, C(0.49f, 0.45f, 0.38f), C(0.68f, 0.65f, 0.58f), breast, C(0.88f, 0.86f, 0.80f), cap, cheek, C(0.43f, 0.39f, 0.32f), C(0.39f, 0.35f, 0.29f), C(0.24f, 0.22f, 0.21f));
                    f.Crown = new Coat(cap, cap, cheek, breast); f.Face = new Coat(cap, cap, cheek, breast); f.NeckCoat = new Coat(C(0.55f, 0.51f, 0.44f), C(0.60f, 0.57f, 0.50f), breast, breast);
                    break;
                }
                case BirdSpecies.GreyWagtailHen:   // no black throat, the yellow paler but under the tail
                {
                    Color grey = C(0.48f, 0.51f, 0.53f), pale = C(0.92f, 0.89f, 0.72f);
                    Paint(f, grey, C(0.86f, 0.84f, 0.68f), pale, C(0.94f, 0.90f, 0.58f), grey, grey, C(0.17f, 0.17f, 0.17f), dark, dark);
                    f.Rump = new Coat(C(0.80f, 0.80f, 0.30f), C(0.80f, 0.80f, 0.30f), C(0.96f, 0.86f, 0.20f), C(0.96f, 0.86f, 0.20f)); f.Face = new Coat(grey, white, white, white); f.NeckCoat = new Coat(grey, grey, white, white);
                    break;
                }
                case BirdSpecies.YellowWagtailHen:   // brown-olive above, a pale stripe over the eye, washed yellow
                {
                    Color olive = C(0.50f, 0.48f, 0.33f), wash = C(0.92f, 0.86f, 0.48f);
                    Paint(f, olive, C(0.86f, 0.80f, 0.48f), C(0.92f, 0.87f, 0.62f), C(0.95f, 0.88f, 0.38f), C(0.46f, 0.45f, 0.35f), C(0.50f, 0.48f, 0.37f), C(0.32f, 0.29f, 0.23f), C(0.16f, 0.14f, 0.12f), dark);
                    f.Crown = new Coat(C(0.46f, 0.45f, 0.35f), cream, C(0.50f, 0.48f, 0.37f), cream); f.Face = new Coat(C(0.46f, 0.45f, 0.35f), cream, C(0.50f, 0.48f, 0.37f), cream); f.NeckCoat = new Coat(olive, olive, cream, wash);
                    break;
                }
            }
            return f;
        }

        static readonly (Part, float, float, float, float)[] OwlBars =
        {
            (Part.Wing, 0.3f, 0.5f, 0.012f, 0.02f), (Part.Wing, 0.6f, 1.1f, 0.012f, 0.02f), (Part.Wing, 0.9f, 0.5f, 0.012f, 0.02f), (Part.Wing, 2.25f, 1f, 0.012f, 0.018f),
            (Part.Body, 4.2f, 2.2f, 0.01f, 0.03f), (Part.Body, 3.8f, 2.5f, 0.01f, 0.03f), (Part.Body, 3.4f, 2.1f, 0.01f, 0.03f), (Part.Body, 2.9f, 2.5f, 0.01f, 0.03f), (Part.Body, 2.4f, 2.1f, 0.01f, 0.03f),
        };

        /// <summary>The streaked breast and flanks of the brown finches and buntings.</summary>
        static readonly (Part, float, float, float, float)[] Streaks =
        {
            (Part.Body, 4.1f, 2.3f, 0.018f, 0.007f), (Part.Body, 3.7f, 1.9f, 0.02f, 0.007f), (Part.Body, 3.4f, 2.5f, 0.02f, 0.007f), (Part.Body, 2.9f, 2.1f, 0.022f, 0.007f), (Part.Body, 2.3f, 2.15f, 0.022f, 0.007f),
        };
    }
}

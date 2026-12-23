using System;
using Unity.Mathematics;
using UnityEngine;
using static Rally.Actors.AnimalMesh;

namespace Rally.Actors
{
    /// <summary>An animal's antlers by the time of year: none, growing under brown velvet, or clean bone.</summary>
    public enum Antlers : byte { None, Velvet, Hard }

    /// <summary>
    /// How each animal looks by sex, season and distance (2026-12-23, owner: "refresh all the mammals so they look more realistic"): the
    /// seasonal coats and the antlers' year, the builder per kind, and the limbs they share. The meshes are the MooseMesh .. FoxMesh classes.
    /// </summary>
    public static class AnimalLooks
    {
        /// <summary>
        /// The winter coat: grown in by October, shed in May (reindeer and muskox into June). Bears sleep the winter and sheep are at home then: one coat.
        /// </summary>
        public static bool WinterCoat(ActorKind kind, DateTime local) => kind switch
        {
            ActorKind.Bear or ActorKind.Sheep or ActorKind.Muskox => false,
            ActorKind.Reindeer => local.Month >= 10 || local.Month <= 5,
            _ => local.Month >= 10 || local.Month <= 4,
        };

        /// <summary>
        /// The antlers' year. Moose bulls: velvet May–August, clean September–December, cast by the new year. Red deer stags: velvet May–July,
        /// clean August–March, cast in April. Roe bucks: clean April–October, cast in November, velvet over the winter. Reindeer: both sexes; bulls
        /// clean September–November and cast after the rut, cows clean September–May and cast at calving.
        /// </summary>
        public static Antlers AntlersOf(ActorKind kind, bool bull, int month)
        {
            switch (kind)
            {
                case ActorKind.Moose: return !bull ? Antlers.None : month >= 9 ? Antlers.Hard : month >= 5 ? Antlers.Velvet : Antlers.None;
                case ActorKind.RedDeer: return !bull ? Antlers.None : month >= 8 || month <= 3 ? Antlers.Hard : month >= 5 ? Antlers.Velvet : Antlers.None;
                case ActorKind.RoeDeer: return !bull ? Antlers.None : month >= 4 && month <= 10 ? Antlers.Hard : month == 11 || month == 12 ? Antlers.None : Antlers.Velvet;
                case ActorKind.Reindeer:
                    if (bull) return month >= 9 && month <= 11 ? Antlers.Hard : month >= 4 && month <= 8 ? Antlers.Velvet : Antlers.None;
                    return month >= 9 || month <= 5 ? Antlers.Hard : Antlers.Velvet;
                default: return Antlers.None;
            }
        }

        static AnimalMesh Make(ActorKind kind, bool bull, bool winter, Antlers antlers, int lod, out Painter paint) => kind switch
        {
            ActorKind.Muskox => MuskoxMesh.Make(bull, lod, out paint), ActorKind.Reindeer => ReindeerMesh.Make(bull, winter, antlers, lod, out paint),
            ActorKind.Bear => BearMesh.Make(lod, out paint), ActorKind.Wolf => WolfMesh.Make(winter, lod, out paint),
            ActorKind.RoeDeer => DeerMesh.MakeRoe(bull, winter, antlers, lod, out paint), ActorKind.RedDeer => DeerMesh.MakeRed(bull, winter, antlers, lod, out paint),
            ActorKind.Sheep => SheepMesh.Make(bull, lod, out paint), ActorKind.Lynx => LynxMesh.Make(winter, lod, out paint), ActorKind.Fox => FoxMesh.Make(winter, lod, out paint),
            _ => MooseMesh.Make(bull, winter, antlers, lod, out paint),
        };

        /// <summary>The arrays (review, tests).</summary>
        public static Shape Shape(ActorKind kind, bool bull, bool winter, Antlers antlers, int lod) => Make(kind, bull, winter, antlers, lod, out var paint).Build(paint);

        public static Mesh Build(ActorKind kind, bool bull, bool winter, Antlers antlers, int lod)
            => Make(kind, bull, winter, antlers, lod, out var paint).Finish($"{kind} {(bull ? "male" : "female")}{(winter ? " winter" : "")} {antlers} LOD{lod}", AnimalRig.For(kind), paint);

        // ---- limbs ----

        /// <summary>The measures of a leg pair: half widths across and along the animal at the shoulder and the thigh, how far their muscle reaches above the joint, the cannon bone's half width; <c>Plain</c> 0 bony joints .. 1 a straight thick leg (bear).</summary>
        public struct Limb { public float Cannon, ForeW, ForeD, ForeUp, HindW, HindD, HindUp, Join, Plain; }

        /// <summary>The legs of an animal on hooves: shoulder, forearm, knee, cannon, fetlock; thigh, stifle, hock; two toes near, one block further off.</summary>
        public static void Hooves(AnimalMesh b, AnimalRig rig, in Limb m, float toe = 1f, float tall = 1f)
        {
            float T = m.Cannon, hy = T * 2.3f * tall;
            for (int leg = 0; leg < 4; leg++)
            {
                Upper(rig, leg, m, out var keys, out float footZ, out float x);
                keys[8] = new Ring(x, hy * 2.1f, footZ + 0.1f * T, T * 1.4f, T * 1.5f, T * 1.75f);        // fetlock
                keys[9] = new Ring(x, hy * 1.15f, footZ + 0.7f * T, T * 1.2f * toe, T * 1.3f, T * 1.2f);   // pastern
                b.Loft(Part.Leg, keys, 8, 2, Weigh(rig, leg, m), m.Join, leg);
                int lo = 6 + leg;
                int toes = b.Lod == 0 ? 2 : 1;
                for (int t = 0; t < toes; t++)
                {
                    float dx = toes == 1 ? 0f : (t == 0 ? -1f : 1f) * T, w = toes == 1 ? 1.7f : 0.85f;
                    b.Loft(Part.Hoof, new[]
                    {
                        new Ring(x + dx * 0.55f * toe, hy * 1.25f, footZ + 0.75f * T, T * w * 0.85f * toe, T * 0.95f, T * 0.95f),
                        new Ring(x + dx * 0.8f * toe, hy * 0.6f, footZ + 1.25f * T, T * w * 1.1f * toe, T * 1.6f, T * 1.4f),
                        new Ring(x + dx * 0.95f * toe, 0f, footZ + 1.5f * T, T * w * 1.2f * toe, T * 2.1f, T * 1.6f),
                    }, 7, 1, _ => One(lo), leg: leg, capStart: false);
                }
            }
        }

        /// <summary>The legs of an animal on paws; <paramref name="paw"/>: the paw's half length, <paramref name="wide"/> its half width.</summary>
        public static void Paws(AnimalMesh b, AnimalRig rig, in Limb m, float paw, float wide, float hindPaw)
        {
            float T = m.Cannon;
            for (int leg = 0; leg < 4; leg++)
            {
                float L = leg < 2 ? paw : hindPaw, h = math.min(wide * 1.15f, rig.KneePivot(leg).y * 0.3f);
                Upper(rig, leg, m, out var keys, out float footZ, out float x);
                keys[8] = new Ring(x, h * 1.25f, footZ + 0.05f * L, T * 1.15f, T * 1.3f, T * 1.35f);
                keys[9] = new Ring(x, h * 0.62f, footZ + 0.35f * L, wide * 0.86f, L * 0.7f, L * 0.55f);
                int lo = 6 + leg;
                var all = new Ring[12]; Array.Copy(keys, all, 10);
                all[10] = new Ring(x, h * 0.25f, footZ + 0.5f * L, wide, L * 1.0f, L * 0.75f, 0.85f);
                all[11] = new Ring(x, 0f, footZ + 0.5f * L, wide * 0.95f, L * 0.98f, L * 0.75f, 0.85f);
                b.Loft(Part.Leg, all, 9, 2, Weigh(rig, leg, m), m.Join, leg);
            }
        }

        static void Upper(AnimalRig rig, int leg, in Limb m, out Ring[] k, out float footZ, out float x)
        {
            float3 hip = rig.HipPivot[leg], knee = rig.KneePivot(leg);
            float T = m.Cannon, U = hip.y - knee.y, z = hip.z, kz = knee.z, kh = knee.y;
            x = hip.x; footZ = kz;
            k = new Ring[10];
            float even = m.Plain;
            float J(float f, float plain) => T * math.lerp(f, plain, even);
            if (leg < 2)
            {
                k[0] = new Ring(x * 0.8f, hip.y + m.ForeUp, z - 0.06f * U, m.ForeW * 0.7f, m.ForeD * 0.8f, m.ForeD * 0.8f);
                k[1] = new Ring(x * 0.95f, hip.y + 0.1f * U, z, m.ForeW, m.ForeD, m.ForeD * 0.95f);
                k[2] = new Ring(x, hip.y - 0.25f * U, z - 0.02f * U, m.ForeW * 0.78f, m.ForeD * 0.62f, m.ForeD * 0.76f);
                k[3] = new Ring(x, hip.y - 0.55f * U, z, J(1.9f, 1.3f), J(2.2f, 1.4f), J(2.4f, 1.5f));
                k[4] = new Ring(x, kh + 0.14f * U, z + 0.1f * T, J(1.4f, 1.12f), J(1.6f, 1.15f), J(1.6f, 1.2f));
                k[5] = new Ring(x, kh, z + 0.15f * T, J(1.55f, 1.06f), J(1.8f, 1.1f), J(1.6f, 1.12f));
                k[6] = new Ring(x, kh * 0.82f, z, J(1.12f, 1.02f), J(1.25f, 1.05f), J(1.35f, 1.08f));
                k[7] = new Ring(x, kh * 0.5f, z, T, T * 1.1f, T * 1.2f);
            }
            else
            {
                k[0] = new Ring(x * 0.72f, hip.y + m.HindUp, z - 0.03f * U, m.HindW * 0.72f, m.HindD * 0.8f, m.HindD * 0.95f);
                k[1] = new Ring(x * 0.92f, hip.y, z, m.HindW, m.HindD, m.HindD * 1.2f);
                k[2] = new Ring(x, hip.y - 0.36f * U, z + 0.03f * U, m.HindW * 0.78f, m.HindD * 0.82f, m.HindD * 0.95f);
                k[3] = new Ring(x, hip.y - 0.66f * U, math.lerp(z, kz, 0.52f), J(2.1f, 1.45f), J(2.9f, 1.7f), J(3.2f, 1.8f));
                k[4] = new Ring(x, kh + 0.13f * U, math.lerp(z, kz, 0.88f), J(1.35f, 1.2f), J(1.8f, 1.35f), J(2.1f, 1.4f));
                k[5] = new Ring(x, kh, kz, J(1.5f, 1.12f), J(1.6f, 1.25f), J(2.3f, 1.35f));
                k[6] = new Ring(x, kh * 0.84f, kz, J(1.2f, 1.05f), J(1.35f, 1.2f), J(1.7f, 1.25f));
                k[7] = new Ring(x, kh * 0.5f, kz, T, T * 1.15f, T * 1.3f);
            }
        }

        static Func<float3, BoneWeight> Weigh(AnimalRig rig, int leg, Limb m)
        {
            int up = 2 + leg, lo = 6 + leg;
            float hip = rig.HipPivot[leg].y, kh = rig.KneePivot(leg).y, U = hip - kh, top = hip + (leg < 2 ? m.ForeUp : m.HindUp) * 0.7f;
            return p => p.y > kh + 0.08f * U ? Two(0, up, (top - p.y) / (top - hip + 0.35f * U)) : Two(up, lo, (kh + 0.08f * U - p.y) / (0.16f * U));
        }

        // ---- colours ----

        static readonly Color32 HornBase = new Color32(74, 60, 46, 0), Horn = new Color32(134, 114, 88, 0), HornTip = new Color32(212, 200, 174, 0), Velvet = new Color32(98, 76, 58, 0);

        /// <summary>Antler bone, dark and rough at the root and polished pale at the tips; brown fur in velvet.</summary>
        public static Coat Antler(in Spot at, Antlers a, float rootY, float span)
        {
            float u = math.saturate((at.P.y - rootY) / span);
            if (a == Antlers.Velvet) return new Coat { C = Vary(Velvet, at.P, 0.08f), Shag = 0.35f };
            return new Coat { C = Vary(u < 0.4f ? Mix(HornBase, Horn, u / 0.4f) : Mix(Horn, HornTip, (u - 0.55f) / 0.45f * at.U), at.P, 0.06f) };
        }

        static readonly Color32 EyeDark = new Color32(20, 14, 11, 0), HoofCol = new Color32(32, 28, 24, 0);
        /// <summary>Eyes and hooves, the same on every animal; false: the coat's own business.</summary>
        public static bool Common(in Spot at, out Coat coat)
        {
            coat = default;
            if (at.Part == Part.Eye) { coat = new Coat { C = EyeDark, Fx = -1f }; return true; }
            if (at.Part == Part.Hoof) { coat = new Coat { C = Vary(HoofCol, at.P, 0.08f) }; return true; }
            return false;
        }
    }
}

using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Actors
{
    /// <summary>The names of the mammals on and beside the road, and which of the live ones is near a click (Core/AnimalPick).</summary>
    public sealed class AnimalNames : IAnimalNames
    {
        readonly IEnumerable<AnimalView> views;
        public AnimalNames(IEnumerable<AnimalView> views) { this.views = views; }

        public static (string no, string en) Of(ActorKind kind) => kind switch
        {
            ActorKind.Moose => ("elg", "moose"), ActorKind.Muskox => ("moskus", "muskox"), ActorKind.Reindeer => ("rein", "reindeer"),
            ActorKind.Bear => ("brunbjørn", "brown bear"), ActorKind.Wolf => ("ulv", "grey wolf"), ActorKind.RoeDeer => ("rådyr", "roe deer"),
            ActorKind.RedDeer => ("hjort", "red deer"), ActorKind.Sheep => ("sau", "sheep"), ActorKind.Lynx => ("gaupe", "Eurasian lynx"),
            ActorKind.Fox => ("rødrev", "red fox"), _ => ("", kind.ToString()),
        };

        public void Offer(AnimalPick pick)
        {
            foreach (var v in views)
            {
                if (v == null || !v.Drawn) continue;
                var at = v.Middle;
                if (!pick.Near(at, v.Actor.Spec.Radius, out float score)) continue;
                var (no, en) = Of(v.Actor.Spec.Kind);
                pick.Take(score, no, en, at, () => v != null && v.Drawn ? v.Middle : (float3?)null);
            }
        }
    }
}

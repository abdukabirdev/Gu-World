using System;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Living
{
    /// <summary>What a force is. A new skill is one of these and four numbers: nothing else has to be written for it.</summary>
    public enum ImpactKind { Blow, Cut, Blast, Fire, Water, Cold, Lightning, Wind, Weight }

    /// <summary>Where a force comes from, as what it strikes feels it.</summary>
    public enum Side { Level, Above, Below, Round }

    /// <summary>One force upon the world: its kind, strength, point, direction and reach. Everything alive in the world answers to this and only this.</summary>
    public struct Impact
    {
        public ImpactKind Kind;
        /// <summary>1 is a grown man's full blow; the moon blade of the first rank is about 2, a master's hundreds.</summary>
        public float Power;
        public V3 At;
        /// <summary>Where it goes (length 1).</summary>
        public V3 Dir;
        /// <summary>How far round the point it reaches, metres.</summary>
        public float Radius;
        /// <summary>For a cut: the line of the edge, across the flight. Level for a swing, upright for a chop, between them for an oblique one.</summary>
        public V3 Edge;
        /// <summary>It comes from every side at once: it goes round the thing and closes on it.</summary>
        public bool Round;
        /// <summary>Of a blade on its way: this blow is so many metres of its flight, from <see cref="At"/> on, and what stands there is cut once. 0: it strikes where it is.</summary>
        public float Flies;

        /// <summary>Of water that runs on over the land: it wets what it comes by and leaves nothing standing there.</summary>
        public bool RunsOn;

        /// <summary>Whether it comes by a point on this part of its way, and not before it or after.</summary>
        public bool Passes(V3 p)
        {
            var far = V3.Dot(p - At, Dir);

            return Flies <= 0 || far >= 0 && far < Flies;
        }

        /// <summary>The place of a blade's edge that is nearest to a point as it comes by; a force that does not fly stays where it is.</summary>
        public V3 Edged(V3 p)
        {
            if (Flies <= 0)
            {
                return At;
            }

            var on = At + Dir * Math.Max(0, Math.Min(Flies, V3.Dot(p - At, Dir)));

            return on + Edge * Math.Max(-Radius, Math.Min(Radius, V3.Dot(p - on, Edge)));
        }

        /// <summary>Where it comes from: a blow down the slope is still a blow from the side.</summary>
        public Side From => Round ? Side.Round : Dir.Y < -0.78f ? Side.Above : Dir.Y > 0.6f ? Side.Below : Side.Level;

        public Impact(ImpactKind kind, float power, V3 at, V3 dir, float radius)
        {
            Kind = kind;
            Power = power;
            At = at;
            Dir = dir.Length > 1e-4f ? dir.Normalized : new V3(0, -1, 0);
            Radius = radius;
            Round = false;
            RunsOn = false;
            Flies = 0;
            var side = V3.Cross(new V3(0, 1, 0), Dir);
            Edge = side.Length > 1e-3f ? side.Normalized : new V3(1, 0, 0);
        }

        /// <summary>The plane a cut goes by: its normal, upward.</summary>
        public V3 Plane
        {
            get
            {
                var n = V3.Cross(Dir, Edge);

                if (n.Length < 1e-3f)
                {
                    return new V3(0, 1, 0);
                }

                n = n.Normalized;

                return n.Y < 0 ? n * -1 : n;
            }
        }

        /// <summary>The same force with another strength (what is left of it after a stem, or at a distance).</summary>
        public Impact With(float power)
        {
            var other = this;
            other.Power = power;

            return other;
        }

        /// <summary>The share of the strength felt at a distance from the point: all of it in the inner third, none beyond the reach.</summary>
        public float Fades(float distance)
        {
            if (distance <= Radius * 0.33f)
            {
                return 1;
            }

            if (distance >= Radius || Radius <= 0)
            {
                return 0;
            }

            var t = 1 - (distance - Radius * 0.33f) / (Radius * 0.67f);

            return t * t * (3 - 2 * t);
        }

        /// <summary>Damage to creatures, as strength upon the world.</summary>
        public const float DamagePerPower = 11;

        /// <summary>What a path does to the world.</summary>
        public static ImpactKind KindOf(GuPath path, StatusKind status, SkillShape shape)
        {
            switch (status)
            {
                case StatusKind.Burn: return ImpactKind.Fire;
                case StatusKind.Freeze: return ImpactKind.Cold;
            }

            switch (path)
            {
                case GuPath.Moon:
                case GuPath.Blood: return ImpactKind.Cut;
                case GuPath.Fire: return ImpactKind.Fire;
                case GuPath.Water: return ImpactKind.Water;
                case GuPath.Ice: return ImpactKind.Cold;
                case GuPath.Lightning: return ImpactKind.Lightning;
                case GuPath.Wind:
                case GuPath.Sound: return ImpactKind.Wind;
                case GuPath.Earth:
                case GuPath.Strength: return shape == SkillShape.Nova || shape == SkillShape.Storm || shape == SkillShape.Blink ? ImpactKind.Blast : ImpactKind.Blow;
                case GuPath.Bone: return shape == SkillShape.Nova ? ImpactKind.Blast : ImpactKind.Cut;
                case GuPath.Wine: return ImpactKind.Water;
                default: return shape == SkillShape.Nova || shape == SkillShape.Storm ? ImpactKind.Blast : ImpactKind.Blow;
            }
        }

        /// <summary>A Gu's skill as a force: any skill of the book, and any added later, comes out by its own numbers.</summary>
        public static Impact Of(SkillDef skill, GuPath path, float damage, V3 at, V3 dir)
        {
            var kind = KindOf(path, skill.Status, skill.Shape);
            var reach = skill.Shape == SkillShape.Nova || skill.Shape == SkillShape.Blink ? skill.Radius : skill.Shape == SkillShape.Cone ? skill.Range * 0.5f : skill.Shape == SkillShape.Storm ? 1.6f : Math.Max(0.6f, skill.Radius);

            return new Impact(kind, Math.Max(0, damage) / DamagePerPower, at, dir, reach);
        }
    }
}

using System;
using System.Collections.Generic;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Living
{
    /// <summary>A cut into a trunk that did not go through.</summary>
    [Serializable]
    public struct Notch
    {
        /// <summary>Height on the trunk, metres above its foot.</summary>
        public float Height;
        /// <summary>The share of the trunk's section that is gone there.</summary>
        public float Share;
        /// <summary>Which side it was cut from (points into the trunk).</summary>
        public V3 Dir;
        /// <summary>The cut's plane.</summary>
        public V3 Plane;
    }

    /// <summary>What the world remembers of a tree something was done to.</summary>
    public sealed class TreeWounds
    {
        /// <summary>Where it stands (<see cref="LivingWorld.KeyOf"/>).</summary>
        public long Key;
        public Matter Wood = Matter.Pine;
        public float Height, Radius;
        public readonly List<Notch> Notches = new List<Notch>();
        public Matters.State State;
        /// <summary>The leaves left, 0–1.</summary>
        public float Leaves = 1;
        /// <summary>Seconds it will still burn; 0 when it does not.</summary>
        public float Alight;
        /// <summary>Heat gathered from the fires under it, and when (the world's own seconds): it cools.</summary>
        public float Heat;
        public double HeatAt;
        /// <summary>Cut through or broken: the height of the stump, the plane of the cut, where the rest of it fell, the angle it lies at.</summary>
        public bool Down;
        public float Stump;
        public V3 Plane = new V3(0, 1, 0);
        public V3 Fell;
        public float Lies;
        /// <summary>Broken by a blow or a blast: the end is torn, not cut clean.</summary>
        public bool Torn;
        /// <summary>The limbs cut off, by their number in the tree's own list.</summary>
        public readonly List<int> LimbsGone = new List<int>();
        public int Day;
    }

    /// <summary>What a force did to a tree.</summary>
    public struct TreeAnswer
    {
        /// <summary>How hard it shook, 0–1 (leaves come down by it).</summary>
        public float Shaken;
        /// <summary>The share of the section cut away there by now.</summary>
        public float Notched;
        /// <summary>It is through: the tree comes down.</summary>
        public bool Falls;
        public V3 Fell;
        public bool Lights;
        /// <summary>The strength left after the stem: a blade goes on to the next one.</summary>
        public float Left;
    }

    /// <summary>
    /// The rules of wood: how much of a trunk a force cuts, when what is left no longer holds, which way the
    /// tree goes and how it falls. A trunk is judged by its section where it was hit, so a sapling goes at a
    /// swing and a giant takes a master.
    /// </summary>
    public static class Timber
    {
        /// <summary>What is left of a section when the tree can no longer stand on it.</summary>
        public const float Holds = 0.26f;

        /// <summary>The matter of a tree by its kind's name, its trunk and its age.</summary>
        public static Matter MatterOf(string kind, float radius, bool dead)
        {
            if (dead)
            {
                return Matter.DeadWood;
            }

            var name = (kind ?? "").ToLowerInvariant();

            if (name.Contains("bamboo") || name.Contains("бамбук"))
            {
                return Matter.Bamboo;
            }

            if (radius > 0.95f)
            {
                return Matter.OldWood;
            }

            return name.Contains("pine") || name.Contains("fir") || name.Contains("сосн") || name.Contains("ел") || name.Contains("cedar") || name.Contains("кедр") ? Matter.Pine : Matter.Hardwood;
        }

        /// <summary>The section to be cut, square metres. Bamboo is hollow.</summary>
        public static float Section(Matter wood, float radius) => (float)Math.PI * radius * radius * (wood == Matter.Bamboo ? 0.36f : 1);

        /// <summary>A force upon a trunk at a height, where the trunk is this thick. Remembers it in the tree's wounds.</summary>
        /// <param name="lean">Which way the tree leans or the ground falls away (adds to where it goes).</param>
        public static TreeAnswer Strike(TreeWounds tree, Impact force, float height, float radius, V3 lean = default)
        {
            var answer = new TreeAnswer { Left = 0 };

            if (tree.Down && height > tree.Stump)
            {
                answer.Left = force.Power;

                return answer;
            }

            var works = Matters.Works(tree.Wood, force.Kind, tree.State) * force.Power;
            var hard = Matters.Of(tree.Wood).Hard;
            var section = Section(tree.Wood, radius);
            var whole = Math.Max(1e-4f, section * hard);
            var push = force.Kind == ImpactKind.Cut ? 0.25f : 1;
            answer.Shaken = Math.Min(1, push * force.Power / (0.6f + 26 * tree.Radius * tree.Radius * tree.Height * 0.2f));

            switch (force.Kind)
            {
                case ImpactKind.Fire:
                case ImpactKind.Lightning:
                    answer.Lights = Matters.Lights(tree.Wood, force.Kind == ImpactKind.Lightning ? force.Power * 1.5f + 2 : force.Power, tree.State);
                    break;
                case ImpactKind.Water:
                    tree.State.Wet = Math.Min(1, tree.State.Wet + 0.4f + force.Power * 0.1f);
                    tree.State.Frozen *= 0.5f;
                    break;
                case ImpactKind.Cold:
                    tree.State.Frozen = Math.Min(1, tree.State.Frozen + force.Power / (2 + 40 * tree.Radius * tree.Radius));
                    tree.Leaves *= 1 - 0.3f * tree.State.Frozen;
                    break;
                case ImpactKind.Wind:
                    tree.Leaves = Math.Max(tree.Wood == Matter.Pine || tree.Wood == Matter.Bamboo ? 0.8f : 0, tree.Leaves - force.Power * 0.02f);
                    answer.Shaken = Math.Min(1, answer.Shaken * 2.5f);
                    break;
            }

            if (works <= 0)
            {
                answer.Left = force.Kind == ImpactKind.Wind ? force.Power * 0.9f : 0;

                return answer;
            }

            // The blow lands in the notch nearest this height, or opens one.
            var at = -1;

            for (var i = 0; i < tree.Notches.Count; i++)
            {
                if (Math.Abs(tree.Notches[i].Height - height) < 0.18f + radius * 0.5f)
                {
                    at = i;
                    break;
                }
            }

            var notch = at >= 0 ? tree.Notches[at] : new Notch { Height = height, Plane = force.Kind == ImpactKind.Cut ? force.Plane : new V3(0, 1, 0), Dir = force.Dir };
            var before = notch.Share;
            notch.Share = Math.Min(1, before + works / whole);
            notch.Dir = force.Dir;
            answer.Notched = notch.Share;

            if (notch.Share < 0.02f)
            {
                // A scratch: not worth remembering.
                return answer;
            }

            if (at >= 0)
            {
                tree.Notches[at] = notch;
            }
            else
            {
                tree.Notches.Add(notch);
            }

            // What it stands on shrinks with every cut and with the fire.
            if (1 - notch.Share > Holds * (1 + tree.State.Burnt))
            {
                return answer;
            }

            var took = (1 - before) * whole / Math.Max(0.01f, Matters.Works(tree.Wood, force.Kind, tree.State));
            answer.Falls = true;
            answer.Left = Math.Max(0, force.Power - took);
            answer.Fell = Goes(force, notch.Plane, lean, tree.Wood);
            tree.Down = true;
            tree.Stump = notch.Height;
            tree.Plane = notch.Plane;
            tree.Fell = answer.Fell;
            tree.Torn = force.Kind != ImpactKind.Cut;
            tree.Notches.RemoveAll(n => n.Height >= notch.Height - 0.01f);

            return answer;
        }

        /// <summary>Which way it goes: with the blow, down the slope of an oblique cut, a little with its own lean.</summary>
        public static V3 Goes(Impact force, V3 plane, V3 lean, Matter wood)
        {
            var way = new V3(force.Dir.X, 0, force.Dir.Z);
            way = way.Length > 0.05f ? way.Normalized : new V3(0, 0, 0);
            var slide = new V3(plane.X, 0, plane.Z);
            var go = way + slide * 1.4f + new V3(lean.X, 0, lean.Z) * 0.8f;

            return go.Length > 0.05f ? go.Normalized : new V3(1, 0, 0);
        }

        /// <summary>
        /// A step of a tree's own fire: the leaves go first, the bark chars, a thin or dead stem burns through and
        /// comes down, a thick one goes out black and stands. True when it comes down in this step.
        /// </summary>
        public static bool Burn(TreeWounds tree, float dt, float rain, float height)
        {
            var pass = Matters.Of(tree.Wood);
            tree.Alight -= dt * (1 + rain * 6);
            tree.State.Burnt = Math.Min(1, tree.State.Burnt + dt / pass.BurnsFor * (1 - 0.7f * rain));
            tree.State.Wet = 0;
            tree.State.Frozen = 0;
            tree.Leaves = Math.Max(0, tree.Leaves - dt / (pass.BurnsFor * 0.35f));

            if (tree.Alight > 0)
            {
                return false;
            }

            tree.Alight = 0;

            if (tree.Down || tree.State.Burnt < 0.75f || tree.Radius > (tree.Wood == Matter.DeadWood ? 0.28f : 0.13f))
            {
                return false;
            }

            tree.Down = true;
            tree.Torn = true;
            tree.Stump = Math.Min(height * 0.12f, 1.1f);
            tree.Notches.Clear();

            return true;
        }

        /// <summary>Whether a limb of this radius still bears a climber of this weight at a distance from the trunk.</summary>
        public static bool Bears(Matter wood, float radius, float kilograms, float out_, Matters.State state)
        {
            // Bending: the moment against π/4·r³ of the wood's strength, 40 MPa green.
            var strength = 40e6f * (wood == Matter.DeadWood ? 0.45f : 1) * (1 - 0.8f * state.Burnt) * (1 - 0.25f * state.Frozen);

            return kilograms * 9.81f * Math.Max(0.2f, out_) < (float)(Math.PI / 4) * radius * radius * radius * strength;
        }
    }

    /// <summary>
    /// A tree coming down, as a rod turning about its stump: slow at first, fast at the end, its crown braking
    /// on the air, then the ground (or another trunk) and a short rebound. Step it by the frame's time.
    /// </summary>
    public sealed class TreeFall
    {
        readonly float length, drag;
        /// <summary>The angle from upright it comes to rest at, radians.</summary>
        public readonly float Rest;
        public float Angle { get; private set; }
        public float Speed { get; private set; }
        /// <summary>It struck the ground in this step, with this speed of its top (metres a second); 0 otherwise.</summary>
        public float Struck { get; private set; }
        public bool Done { get; private set; }
        public float Seconds { get; private set; }
        int bounces;

        public TreeFall(float length, float crown, float rest, float push = 0.12f)
        {
            this.length = Math.Max(0.5f, length);
            drag = 0.05f + 0.022f * crown;
            Rest = Math.Max(0.15f, rest);
            Angle = 0.02f;
            Speed = push / (float)Math.Sqrt(this.length);
        }

        public void Step(float dt)
        {
            Struck = 0;

            if (Done)
            {
                return;
            }

            for (var left = Math.Min(dt, 0.2f); left > 0;)
            {
                var h = Math.Min(left, 1 / 120f);
                left -= h;
                Seconds += h;
                Speed += (1.5f * 9.81f / length * (float)Math.Sin(Angle) - drag * Speed * Math.Abs(Speed)) * h;
                Angle += Speed * h;

                if (Angle < Rest)
                {
                    continue;
                }

                var top = Speed * length;
                Angle = Rest;

                if (bounces == 0 || top > 1.5f)
                {
                    Struck = Math.Max(Struck, top);
                }

                bounces++;
                Speed = -Speed * (bounces == 1 ? 0.16f : 0.08f);

                if (bounces > 3 || Math.Abs(Speed) * length < 0.4f)
                {
                    Speed = 0;
                    Done = true;

                    return;
                }
            }
        }

        /// <summary>
        /// The angle a trunk comes to rest at over the ground along its way: the first of its points to touch
        /// decides. Heights are above the stump's foot, asked at a distance along the fall.
        /// </summary>
        public static float RestOver(Func<float, float> ground, float stump, float length, float thick, float crown)
        {
            var rest = (float)Math.PI * 0.72f;

            for (var s = Math.Min(1.2f, length * 0.3f); s <= length; s += Math.Max(0.35f, length / 24))
            {
                // The crown's limbs hold the top off the ground.
                var share = s / length;
                var off = thick * (1 - 0.6f * share) + (share > 0.45f ? crown * 0.22f * (float)Math.Sin((share - 0.45f) / 0.55f * Math.PI) : 0);
                var low = 0.3f;
                var high = rest;

                // The point s along the trunk is at (s·sin a, stump + s·cos a): it touches where that meets the ground.
                if (stump + s * (float)Math.Cos(high) > ground(s * (float)Math.Sin(high)) + off)
                {
                    continue;
                }

                for (var k = 0; k < 18; k++)
                {
                    var mid = (low + high) * 0.5f;

                    if (stump + s * (float)Math.Cos(mid) > ground(s * (float)Math.Sin(mid)) + off)
                    {
                        low = mid;
                    }
                    else
                    {
                        high = mid;
                    }
                }

                rest = Math.Min(rest, high);
            }

            return rest;
        }
    }
}

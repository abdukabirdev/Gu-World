using System;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Living
{
    /// <summary>What the world remembers of a stone something was done to.</summary>
    public sealed class StoneWounds
    {
        public long Key;
        /// <summary>Its size across, metres.</summary>
        public float Size;
        public float Cracked;
        public bool Broken;
        public Matters.State State;
        public int Day;
    }

    /// <summary>What a stone does when struck.</summary>
    public struct StoneAnswer
    {
        /// <summary>Metres a second it leaves with (a pebble flies, a boulder rolls, a crag stands).</summary>
        public V3 Leaves;
        public bool Moves, Cracks, Splits;
        /// <summary>How many pieces it falls into.</summary>
        public int Pieces;
        public float Left;
    }

    /// <summary>The rules of stone: small ones fly, middling ones roll, great ones crack and split along the blow.</summary>
    public static class Stones
    {
        /// <summary>Kilograms of a stone of this size (rounded, half its box full).</summary>
        public static float Weight(float size) => Matters.Of(Matter.Stone).Density * 0.36f * size * size * size;

        /// <summary>Strength it takes to split it: by the face of the break.</summary>
        public static float Holds(float size) => Matters.Of(Matter.Stone).Hard * 0.6f * size * size;

        public static StoneAnswer Strike(StoneWounds stone, Impact force)
        {
            var answer = new StoneAnswer();

            if (stone.Broken)
            {
                answer.Left = force.Power;

                return answer;
            }

            if (force.Kind == ImpactKind.Cold)
            {
                stone.State.Frozen = Math.Min(1, stone.State.Frozen + force.Power / (4 + stone.Size * stone.Size * 6));

                return answer;
            }

            if (force.Kind == ImpactKind.Fire)
            {
                // Heat on frozen stone cracks it.
                stone.Cracked = Math.Min(0.95f, stone.Cracked + (stone.State.Frozen > 0.5f ? force.Power / Holds(stone.Size) : 0));
                stone.State.Frozen = 0;
                stone.State.Wet = 0;
                answer.Cracks = stone.Cracked > 0.3f;

                return answer;
            }

            if (force.Kind == ImpactKind.Water)
            {
                stone.State.Wet = 1;
            }

            var works = Matters.Works(Matter.Stone, force.Kind, stone.State) * force.Power;
            var share = works / Holds(stone.Size);
            var before = stone.Cracked;
            stone.Cracked = Math.Min(1, before + (share > 0.04f ? share : 0));

            if (stone.Cracked >= 1 && stone.Size > 0.18f)
            {
                stone.Broken = true;
                answer.Splits = true;
                answer.Pieces = Pieces(stone.Size, share);
                answer.Left = Math.Max(0, force.Power - (1 - before) * Holds(stone.Size) / Math.Max(0.01f, Matters.Works(Matter.Stone, force.Kind, stone.State)));
            }
            else
            {
                answer.Cracks = before < 0.3f && stone.Cracked >= 0.3f;
            }

            // What the blow does not break it throws: 60 kg·m/s for a man's full blow.
            var momentum = force.Power * (force.Kind == ImpactKind.Cut ? 12 : force.Kind == ImpactKind.Wind ? 25 : force.Kind == ImpactKind.Water ? 45 : 60);
            var speed = Math.Min(26, momentum / Math.Max(0.02f, Weight(stone.Size) / Math.Max(1, answer.Pieces)));

            if (speed > 0.25f)
            {
                answer.Moves = !answer.Splits;
                answer.Leaves = (force.Dir + new V3(0, 0.35f, 0)).Normalized * speed;
            }

            return answer;
        }

        /// <summary>A stone of a metre falls into about eight, a crag into fifteen, a cobble into two or three.</summary>
        public static int Pieces(float size, float share) => Math.Max(2, Math.Min(15, (int)Math.Round(2 + 5 * Math.Sqrt(size) + 2 * Math.Min(3, share))));
    }

    /// <summary>
    /// Water standing in a hollow: rain and a stream near by fill it, it soaks away and dries, cold skins it
    /// with ice, a blast empties it. One for each hollow deep enough to hold any.
    /// </summary>
    public sealed class Puddle
    {
        public V3 At;
        public float Radius, Depth;
        /// <summary>Metres of water over the floor.</summary>
        public float Level;
        public float Ice;

        /// <summary>The water's face above the hollow's floor and how wide it is there.</summary>
        public float Width => Depth <= 0 ? 0 : Radius * (float)Math.Sqrt(Math.Min(1, Math.Max(0, Level / Depth)));

        /// <param name="stream">Height of a stream's water over this hollow's floor, if one is within reach of its rim; negative for none.</param>
        public void Live(float hours, float rain, float frost, float stream)
        {
            var fill = rain * 0.30f * hours;

            if (stream > 0)
            {
                fill += (Math.Min(stream, Depth) - Level) * Math.Min(1, hours * 14);
            }

            Level = Math.Max(0, Math.Min(Depth * 0.92f, Level + fill - (stream > 0 ? 0 : 0.018f * hours)));
            Ice = Math.Max(0, Math.Min(1, Ice + (frost > 0.05f ? frost * hours * 0.5f : -hours)));
        }

        /// <summary>Whether the ice holds this weight.</summary>
        public bool Holds(float kilograms) => Ice > 0.35f && kilograms < 900 * Ice * Ice;
    }
}

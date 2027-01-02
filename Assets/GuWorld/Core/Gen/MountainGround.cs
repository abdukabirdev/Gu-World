using System;

namespace GuWorld.Core.Gen
{
    /// <summary>
    /// What the bare mountain's ground is like (<see cref="Massif"/>): what grows at a point and which layers the terrain is
    /// painted with, by the masks brought from Blender, the woods' own patches and the ground's steepness; and the rivers'
    /// beds cut into it.
    /// </summary>
    public static class MountainGround
    {
        static readonly Noise patches = new Noise(6607);

        public static Biome BiomeOf(in MountainWoods.Place at, float slope)
        {
            if (at.Marsh > 0.35f)
            {
                return Biome.Marsh;
            }

            if (at.Rock > 0.5f || slope > 0.95f)
            {
                return Biome.Rock;
            }

            if (at.Water < 3 * at.Shore)
            {
                return Biome.Riverbank;
            }

            if (at.Wood > 0.35f)
            {
                switch (at.Most)
                {
                    case MountainWoods.Bamboo: return Biome.Bamboo;
                    case MountainWoods.Maple: return Biome.Maple;
                    case MountainWoods.Fir: return Biome.Fir;
                    case MountainWoods.Pine: return Biome.PineForest;
                    default: return Biome.Broadleaf;
                }
            }

            return at.Scree > 0.55f || (at.Height > 1500 && at.Green < 0.3f) ? Biome.Rock : Biome.Meadow;
        }

        public static Biome BiomeAt(Waters waters, Vec2 p, float height, float slope) => BiomeOf(MountainWoods.Look(waters, p.X, p.Z, height), slope);

        /// <summary>The ground layers' weights at a point (they add up to 1), and the biome there. `slope`: the ground's own, a rise over a run.</summary>
        public static Biome Paint(Waters waters, Vec2 p, float height, float slope, float[] weights)
        {
            var at = MountainWoods.Look(waters, p.X, p.Z, height);
            var biome = BiomeOf(at, slope);
            Array.Clear(weights, 0, Surface.Layers);
            var grain = patches.Perlin(p.X * 0.035f, p.Z * 0.035f) * 0.5f + 0.5f;
            var fine = patches.Perlin(p.X * 0.21f + 9, p.Z * 0.21f) * 0.5f + 0.5f;
            weights[Surface.Grass] = 1;
            // Where little is green, bare earth shows through; high up, small stones.
            var poor = Noise.Clamp01(1 - at.Green * 1.35f);
            Mix(weights, Surface.Dirt, poor * (0.25f + 0.55f * grain) * Noise.Smooth(1700, 1300, height));
            Mix(weights, Surface.Gravel, poor * Noise.Smooth(1100, 1700, height) * (0.45f + 0.4f * grain));
            Mix(weights, Surface.Moss, Noise.Clamp01(at.Wet * 0.6f + 0.25f * at.North * at.Green) * (0.35f + 0.65f * fine));

            if (at.Wood > 0.02f)
            {
                var needles = biome == Biome.PineForest || biome == Biome.Fir;
                Mix(weights, Surface.ForestFloor, Noise.Smooth(0.05f, 0.6f, at.Floor) * (0.72f + 0.26f * grain));
                Mix(weights, Surface.Moss, at.Floor * (biome == Biome.Bamboo ? 0.45f : needles ? 0.32f : 0.22f) * Noise.Smooth(0.35f, 0.75f, fine));
            }

            Mix(weights, Surface.Gravel, Noise.Smooth(0.2f, 0.75f, at.Scree) * (0.6f + 0.4f * grain));
            // Bare rock: where the relief stands up as rock, and wherever the ground itself is too steep for soil.
            var steep = (float)(Math.Atan(slope) * 180 / Math.PI);
            Mix(weights, Surface.Rock, Math.Max(Massif.Bare(p.X, p.Z, at.Steep), Math.Max(Noise.Smooth(0.35f, 0.8f, at.Rock) * 0.9f, Noise.Smooth(39, 52, steep))));

            if (at.Marsh > 0)
            {
                Mix(weights, Surface.Mud, at.Marsh * (0.7f + 0.3f * grain));
                Mix(weights, Surface.Moss, at.Marsh * 0.5f * Noise.Smooth(0.45f, 0.8f, fine) * Noise.Smooth(Massif.MarshLevel, Massif.MarshLevel + 0.5f, height));
            }

            var strand = at.Water / at.Shore;

            if (strand < 9)
            {
                // Mud, and with it sand and pebbles, settle where the water runs quietly: on a steep course it is broken stone that lies there (GuNear tells them apart by the mud).
                Mix(weights, Surface.Mud, (1 - Noise.Smooth(1.5f, 6, strand)) * 0.55f * grain * Noise.Smooth(24, 12, at.Steep));
                // (In the water itself hardly anything but pebbles: where less of them was laid they were taken for dry ones, and the bed shone pale through the water.)
                Mix(weights, Surface.Gravel, (1 - Noise.Smooth(0.2f, 3.2f, strand)) * Noise.Lerp(0.72f + 0.28f * fine, 0.95f, Noise.Smooth(0.5f, 0, strand)) * (1 - 0.9f * Noise.Smooth(36, 46, steep)));
            }

            // Before a den the wolves have trodden all that grew into dark earth; here and there the old floor shows.
            var yard = Dens.Yard(p.X, p.Z);

            if (yard > 0)
            {
                Mix(weights, Surface.Dirt, 0.97f * Noise.Smooth(0.05f, 0.7f, yard));
                Mix(weights, Surface.ForestFloor, 0.45f * yard * Noise.Smooth(0.58f, 0.8f, fine));
                Mix(weights, Surface.Mud, 0.5f * yard * Noise.Smooth(0.55f, 0.85f, grain));
            }

            var pool = Vec2.Distance(p, Massif.PoolAt) - Massif.PoolRadius;

            if (pool < 14)
            {
                Mix(weights, Surface.Gravel, 1 - Noise.Smooth(2, 13, pool));
                // Here and there the bare rock of its bed.
                Mix(weights, Surface.Rock, 0.5f * Noise.Smooth(3, -4, pool) * Noise.Smooth(0.55f, 0.75f, fine));
            }

            return biome;
        }

        /// <summary>Lays a layer over what is there by a share: the others give way.</summary>
        static void Mix(float[] weights, int layer, float share)
        {
            share = Noise.Clamp01(share);

            if (share <= 0)
            {
                return;
            }

            for (var i = 0; i < Surface.Layers; i++)
            {
                weights[i] *= 1 - share;
            }

            weights[layer] += share;
        }

        // ------------------------------------------------------------------ The beds

        /// <summary>How deep the water stands in the middle of a bed this wide, metres.</summary>
        public static float Deep(float width) => 0.24f + 0.045f * width;

        static readonly Noise stones = new Noise(9109);

        /// <summary>The ground with the streams' beds cut in: a shallow stony bed, banks easing up to the land as it was within a few metres.</summary>
        public static float Carve(Waters waters, Vec2 p, float h)
        {
            // How far a place is in the bed of a stream that runs out of the pool: its rim is open there.
            var leaves = 0f;

            if (waters.Nearest(p, out var distance, out var level, out var width, out _))
            {
                leaves = level < Massif.PoolLevel + 0.5f ? Noise.Smooth(width * 0.5f + 3.4f + width * 0.32f, width * 0.5f, distance) : 0;
                var half = width * 0.5f;
                var bank = 3.4f + width * 0.32f;
                var beyond = distance - half;
                // Past the lip of the fall the land drops away: the bed ends there.
                var held = Noise.Smooth(level - 7, level - 2.5f, h);

                if (beyond < bank && held > 0)
                {
                    float cut;

                    if (beyond < 0)
                    {
                        var t = distance / half;
                        cut = level - 0.12f - Deep(width) * (1 - t * t) + 0.10f * stones.Perlin(p.X * 0.7f, p.Z * 0.7f) * (1 - t * t);
                    }
                    else
                    {
                        var shore = level - 0.12f + 0.26f * (float)Math.Pow(beyond, 0.8);
                        cut = Noise.Lerp(shore, Math.Max(h, level + 0.12f), Noise.Smooth(0.35f, bank, beyond));
                    }

                    h = Noise.Lerp(h, cut, held);
                }
            }

            // The pool under the great fall: deepest where the water strikes.
            var fromPool = Vec2.Distance(p, Massif.PoolAt);

            if (fromPool < Massif.PoolRadius + 12)
            {
                var rim = Noise.Smooth(Massif.PoolRadius - 1, Massif.PoolRadius + 12, fromPool);
                var t = Math.Min(1, fromPool / Massif.PoolRadius);
                var bed = Massif.PoolLevel - 0.15f - 3.2f * (1 - t * t) - 1.6f * Noise.Smooth(16, 0, Vec2.Distance(p, Massif.Foot));

                if (h < Massif.PoolLevel + 9)
                {
                    // All round it stands a little higher than the spring's water does.
                    h = Noise.Lerp(Math.Min(h, bed), Math.Max(h, Noise.Lerp(Massif.PoolLevel + 0.3f * rim, h, leaves)), rim);
                }
            }

            return h;
        }
    }
}

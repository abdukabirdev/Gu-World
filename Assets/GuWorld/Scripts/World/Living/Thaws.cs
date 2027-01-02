using System.Collections.Generic;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// Where the snow is gone though it lies all round: fire, lava and lightning have melted it, a blast has blown it off. Kept by
    /// dots of half a metre, what share of it is gone there; round the hero it is a picture that the land's shaders read
    /// (GuThawed in Mountain.hlsl). A new fall fills it up again.
    /// </summary>
    public static class Thaws
    {
        const int Size = 256, Most = 30000;
        const float Dot = 0.5f, Reach = Size * Dot * 0.5f - 6;
        static readonly int MapId = Shader.PropertyToID("_GuThaw"), AtId = Shader.PropertyToID("_GuThawAt");
        static readonly Dictionary<long, float> gone = new Dictionary<long, float>();
        static readonly List<long> keys = new List<long>();
        static readonly byte[] dots = new byte[Size * Size];
        static Texture2D map;
        static Vector2 middle = new Vector2(float.NaN, 0);
        static float look, fills;
        static bool changed, shown;

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
        static int Number(float v) => Mathf.FloorToInt(v / Dot);

        /// <summary>The share of the snow that is left at a place.</summary>
        public static float Left(float x, float z) => gone.Count > 0 && gone.TryGetValue(Key(Number(x), Number(z)), out var share) ? 1 - share : 1;

        /// <summary>A force upon snow. Returns whether any melted.</summary>
        public static bool Feel(in Impact force)
        {
            if (!Massif.On || !Seasons.Snowy)
            {
                return false;
            }

            var at = LivingField.From(force.At);

            switch (force.Kind)
            {
                case ImpactKind.Fire: return Melt(at, force.Radius * 1.15f, 0.035f * force.Power);
                case ImpactKind.Lightning: return Melt(at, force.Radius * 0.8f, 0.03f * force.Power);
                case ImpactKind.Water: return Melt(at, force.Radius * 0.7f, 0.008f * force.Power);
                case ImpactKind.Blast: return Melt(at, force.Radius * 1.3f, 0.06f * force.Power);
                default: return false;
            }
        }

        /// <summary>So many metres of snow go in the middle of a circle, fewer toward its edge.</summary>
        public static bool Melt(Vector3 at, float radius, float metres)
        {
            if (!Massif.On || !Seasons.Snowy || at.y > Ground.SampleHeight(at) + radius + 1)
            {
                return false;
            }

            var deep = Seasons.Lies(at);

            if (deep < 0.004f)
            {
                return false;
            }

            if (gone.Count > Most)
            {
                gone.Clear();
            }

            var any = false;

            for (var z = Number(at.z - radius); z <= Number(at.z + radius); z++)
            {
                for (var x = Number(at.x - radius); x <= Number(at.x + radius); x++)
                {
                    float dx = (x + 0.5f) * Dot - at.x, dz = (z + 0.5f) * Dot - at.z;
                    var far = (dx * dx + dz * dz) / (radius * radius);

                    if (far >= 1)
                    {
                        continue;
                    }

                    var key = Key(x, z);
                    gone.TryGetValue(key, out var was);
                    var now = Mathf.Min(1, was + metres * (1 - far) / Mathf.Max(0.02f, deep));

                    if (now > was)
                    {
                        gone[key] = now;
                        any = true;
                    }
                }
            }

            changed |= any;

            return any;
        }

        public static void Update(Vector3 hero, float hours)
        {
            if (gone.Count == 0)
            {
                if (shown)
                {
                    shown = false;
                    Shader.SetGlobalVector(AtId, Vector4.zero);
                }

                return;
            }

            fills += hours;

            if (fills > 0.05f)
            {
                Fills(hero);
                fills = 0;
            }

            look -= Time.deltaTime;
            var now = new Vector2(Mathf.Round(hero.x / 8) * 8, Mathf.Round(hero.z / 8) * 8);

            if (look > 0 || !changed && shown && now == middle)
            {
                return;
            }

            look = 0.1f;
            middle = now;
            changed = false;
            shown = true;
            System.Array.Clear(dots, 0, dots.Length);

            foreach (var pair in gone)
            {
                int x = (int)(pair.Key >> 32), z = (int)(uint)pair.Key;

                if (Mathf.Abs(x * Dot - now.x) < Reach + 2 && Mathf.Abs(z * Dot - now.y) < Reach + 2)
                {
                    dots[(z & (Size - 1)) * Size + (x & (Size - 1))] = (byte)(pair.Value * 255);
                }
            }

            if (map == null)
            {
                map = new Texture2D(Size, Size, TextureFormat.R8, false, true) { name = "Thawed snow", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            }

            map.SetPixelData(dots, 0);
            map.Apply(false);
            Shader.SetGlobalTexture(MapId, map);
            Shader.SetGlobalVector(AtId, new Vector4(now.x, now.y, Reach, 1));
        }

        /// <summary>It snows: what was bare is white again.</summary>
        static void Fills(Vector3 hero)
        {
            var falls = SnowCover.Hour * Climate.Pours(Atmosphere.Whole) * Climate.Snowy(Seasons.Warmth(hero.y)) * fills;

            if (falls <= 0 || !Seasons.Snowy)
            {
                if (!Seasons.Snowy)
                {
                    gone.Clear();
                }

                return;
            }

            var by = falls / Mathf.Max(0.04f, Seasons.Lies(hero));
            keys.Clear();
            keys.AddRange(gone.Keys);

            foreach (var key in keys)
            {
                var left = gone[key] - by;

                if (left <= 0.01f)
                {
                    gone.Remove(key);
                }
                else
                {
                    gone[key] = left;
                }
            }

            changed = true;
        }

        public static void Close()
        {
            gone.Clear();
            shown = false;
            middle = new Vector2(float.NaN, 0);
            Shader.SetGlobalVector(AtId, Vector4.zero);

            if (map != null)
            {
                Object.Destroy(map);
                map = null;
            }
        }
    }
}

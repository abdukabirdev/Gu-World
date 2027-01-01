using System.Collections.Generic;
using GuWorld.Actors;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// A bolt from the clouds: a broken channel with branches, white hot in a blue glow that is as wide as it takes to be seen from
    /// where one stands. It strikes two or three times down the same way, a few frames each, and its last light dies along the
    /// channel. The flash of the sky and the thunder are the Atmosphere's.
    /// </summary>
    public sealed class Lightning : MonoBehaviour
    {
        /// <summary>When it strikes again (seconds), how bright.</summary>
        static readonly (float at, float bright)[] strokes = { (0, 1), (0.085f, 0.8f), (0.17f, 0.95f) };

        readonly List<(LineRenderer line, bool glow)> lines = new List<(LineRenderer, bool)>();
        float age;
        const float Life = 0.62f;
        static Material core, glow, through;
        static readonly Color Channel = new Color(6.5f, 7.2f, 8.6f, 1);
        static readonly int ColourId = Shader.PropertyToID("_BaseColor");
        static float now;
        static int seen;
        static Vector3 heart;

        /// <summary>A bolt that stands this moment: where its light comes from, and how bright it is (0–1).</summary>
        public static bool Lights(out Vector3 from, out float bright)
        {
            from = heart;
            bright = Time.frameCount - seen <= 1 ? now : 0;

            return bright > 0.02f;
        }

        /// <param name="foot">Where it runs on to down what it struck (a trunk), if anywhere.</param>
        public static void Strike(Vector3 from, Vector3 to, Vector3? foot = null)
        {
            var root = new GameObject("Lightning").AddComponent<Lightning>();
            var eye = Game.Rig != null ? Game.Rig.transform.position : to;
            // Two fingers thick, and never less than two dots of the screen.
            var wide = Mathf.Max(0.045f, (to - eye).magnitude * 0.0021f);
            var trunk = root.Line(from, to, 6, wide, 1);
            heart = to + (from - to).normalized * 14;
            now = 1;
            seen = Time.frameCount;

            if (foot != null)
            {
                // Down the trunk it keeps to the wood.
                var down = root.Line(to, foot.Value, 5, wide * 0.7f, 1, 0.022f);

                if ((to - eye).magnitude < 70)
                {
                    // Leaves do not hide it, it shines through them, a third as bright.
                    root.Draw(down, wide, 1, Through, false);
                    var last = new Vector3[9];
                    System.Array.Copy(trunk, trunk.Length - last.Length, last, 0, last.Length);
                    root.Draw(last, wide, 1, Through, false);
                }
            }

            // Branches leave it on the way and die in the air; one of them parts again.
            for (var i = Random.Range(4, 7); i > 0; i--)
            {
                var start = trunk[Random.Range(trunk.Length / 7, trunk.Length * 4 / 5)];
                var way = ((to - from).normalized + Random.onUnitSphere * 0.75f).normalized;
                var limb = root.Line(start, start + way * ((to - start).magnitude * Random.Range(0.16f, 0.42f)), 4, wide * 0.5f, 0.1f);

                if (i % 2 == 0)
                {
                    var on = limb[Random.Range(limb.Length / 3, limb.Length * 2 / 3)];
                    root.Line(on, on + (way + Random.onUnitSphere * 0.8f).normalized * (to - start).magnitude * Random.Range(0.06f, 0.15f), 3, wide * 0.3f, 0.1f);
                }
            }
        }

        /// <summary>Broken as air breaks: every half of it is broken again, finer and finer, to the last hand's breadth.</summary>
        /// <param name="times">How many times it is halved.</param>
        /// <param name="ends">How thick it is at its end, of its beginning.</param>
        /// <param name="strays">How far it strays from the straight way, of its length.</param>
        Vector3[] Line(Vector3 from, Vector3 to, int times, float wide, float ends, float strays = 0.062f)
        {
            var at = new Vector3[(1 << times) + 1];
            at[0] = from;
            at[at.Length - 1] = to;
            var off = (to - from).magnitude * strays;

            for (var step = at.Length - 1; step > 1; step /= 2, off *= 0.56f)
            {
                for (var i = step / 2; i < at.Length; i += step)
                {
                    at[i] = (at[i - step / 2] + at[i + step / 2]) * 0.5f + Random.insideUnitSphere * off;
                }
            }

            core = core != null ? core : Bright("Bolt", Channel, 0.55f, false);
            glow = glow != null ? glow : Bright("Bolt's glow", new Color(0.10f, 0.14f, 0.34f, 1), 0, true);
            var broad = Mathf.Max(0.5f, wide * 9);
            Draw(Coarser(at, broad * 3), broad, ends, glow, true);
            Draw(at, wide, ends, core, false);

            return at;
        }

        /// <summary>The glow is broader than the last breaks of the channel are long: it follows only the greater ones. Its pieces lay over one another at every bend, and by night the bolt was a string of white beads.</summary>
        static Vector3[] Coarser(Vector3[] at, float least)
        {
            var step = 1;
            var whole = (at[at.Length - 1] - at[0]).magnitude;

            while (step * 2 < at.Length && whole * step / (at.Length - 1) < least)
            {
                step *= 2;
            }

            var few = new Vector3[(at.Length - 1) / step + 1];

            for (var i = 0; i < few.Length; i++)
            {
                few[i] = at[i * step];
            }

            return few;
        }

        /// <summary>What is drawn only where something stands before it.</summary>
        static Material Through
        {
            get
            {
                if (through == null)
                {
                    through = Bright("Bolt through the leaves", new Color(2.1f, 2.5f, 3.4f, 0.36f), 0.2f, false);
                    through.SetFloat("_ZTest", (float)CompareFunction.Greater);
                }

                return through;
            }
        }

        void Draw(Vector3[] at, float wide, float ends, Material material, bool glows)
        {
            var holder = new GameObject("Line");
            holder.transform.SetParent(transform, false);
            var line = holder.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.textureMode = LineTextureMode.Stretch;
            line.numCornerVertices = 0;
            line.widthCurve = new AnimationCurve(new Keyframe(0, wide), new Keyframe(1, wide * ends));
            line.positionCount = at.Length;
            line.SetPositions(at);
            lines.Add((line, glows));
        }

        /// <summary>
        /// Light, brighter than white: even by day it is the brightest thing there. `solid`: how much of its width is full. Only the glow is
        /// added to the picture: where the channel bends its pieces lie over one another, and added together they stood on it as white beads.
        /// </summary>
        static Material Bright(string name, Color colour, float solid, bool added)
        {
            const int high = 32;
            var across = new Texture2D(1, high, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = name };

            for (var y = 0; y < high; y++)
            {
                var d = Mathf.Abs((y + 0.5f) / high * 2 - 1);
                var a = Mathf.Clamp01((1 - d) / (1 - solid));
                across.SetPixel(0, y, new Color(1, 1, 1, a * a * (3 - 2 * a)));
            }

            across.Apply(false, true);
            var material = new Material(Models.Glow(Color.white, added, across)) { name = name };
            material.SetColor("_BaseColor", colour);

            return material;
        }

        void Update()
        {
            age += Time.deltaTime;

            if (age > Life)
            {
                Destroy(gameObject);

                return;
            }

            var beat = 0f;

            foreach (var (at, bright) in strokes)
            {
                // Full for three frames, then it goes out.
                beat = age < at ? beat : Mathf.Max(beat, bright * Mathf.Exp(-Mathf.Max(0, age - at - 0.045f) * 26));
            }

            now = beat;
            seen = Time.frameCount;

            if (core != null)
            {
                // By day it has to outshine the sky; in the dark a third of that is white already.
                core.SetColor(ColourId, Channel * Mathf.Lerp(0.30f, 1, LivingFx.Day));
            }

            // The channel cools, violet, after the last of them.
            var last = 0.16f * Mathf.Clamp01(1 - age / Life);

            foreach (var (line, glows) in lines)
            {
                var much = Prefs.NoFlashes ? Mathf.Max(beat * 0.5f, last) : Mathf.Max(beat, last);
                line.startColor = line.endColor = beat > last || !glows ? new Color(1, 1, 1, much) : new Color(0.85f, 0.55f, 1, much);
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// The water's face as it moves where something struck it. A square of forty metres about the blow is kept as heights in a picture and
    /// stepped on the card by the law of waves (Shaders/Swell); the water's shaders look down into it (GuSwell in Rings.hlsl). A blade leaves
    /// a trench as deep as it was strong: its walls stand for a moment, fall in and clap together; a blast leaves a bowl that rises in its
    /// middle again; a jet a dent that boils. Then the waves run out and the water is still, and nothing of this costs anything.
    /// </summary>
    public static class Swell
    {
        const int Dots = 256, Most = 8;
        const float Side = 40, Beat = 1 / 60f;

        sealed class Stroke
        {
            public Vector2 From, To;
            public float Wide, Deep, Froth, Age, Holds, Closes;
            /// <summary>1 held open, 2 boils, 3 thrown up, 4 pushed down at once (the last two for one step).</summary>
            public int Kind;
            public System.Action Claps;
        }

        static readonly int PictureId = Shader.PropertyToID("_GuSwell"), AtId = Shader.PropertyToID("_GuSwellAt"), DeepestId = Shader.PropertyToID("_GuSwellDeep"), PlaceId = Shader.PropertyToID("_Place"), MovedId = Shader.PropertyToID("_Moved"),
            StrokeId = Shader.PropertyToID("_Stroke"), HowId = Shader.PropertyToID("_StrokeHow"), ManyId = Shader.PropertyToID("_Strokes");
        static readonly int CrestId = Shader.PropertyToID("_GuCrest"), LevelId = Shader.PropertyToID("_Level"), DeepId = Shader.PropertyToID("_DeepHue"), ThinId = Shader.PropertyToID("_ThinHue"), FoamId = Shader.PropertyToID("_FoamHue");
        static readonly List<Stroke> strokes = new List<Stroke>();
        static readonly Vector4[] lines = new Vector4[Most], hows = new Vector4[Most];
        static RenderTexture now, before;
        static Material step;
        static Vector2 corner, asked;
        static float high, left, level, tells, deepest;
        static Vector2 lean;
        static bool fresh, runs;
        static Mesh net;
        static Material crest;

        /// <summary>How far the water stands from its level at most now, metres; 0: it is still.</summary>
        public static float High => runs ? high : 0;

        static Vector2 Flat(Vector3 at) => new Vector2(at.x, at.z);

        static bool Add(Stroke one, Vector3 at)
        {
            if (strokes.Count >= 40)
            {
                return false;
            }

            var middle = (one.From + one.To) * 0.5f;
            var off = Mathf.Max(Mathf.Abs(middle.x - corner.x - Side / 2), Mathf.Abs(middle.y - corner.y - Side / 2));

            // A drop far off does not take the water from under a wave that is looked at.
            if (runs && one.Kind == 4 && off > Side * 0.46f && high > 0.04f)
            {
                return false;
            }

            if (!runs)
            {
                asked = Snapped(middle);
                corner = asked;
                fresh = runs = true;
                high = tells = deepest = 0;
                level = at.y;
            }
            else if (off > Side * (one.Kind == 4 ? 0.40f : 0.26f))
            {
                asked = Snapped(middle);
            }

            strokes.Add(one);

            return true;
        }

        /// <summary>The corner of the square with this middle, whole dots away from any other.</summary>
        static Vector2 Snapped(Vector2 middle)
        {
            const float dot = Side / Dots;

            return new Vector2(Mathf.Round((middle.x - Side / 2) / dot) * dot, Mathf.Round((middle.y - Side / 2) / dot) * dot);
        }

        /// <summary>A blade goes through the water along a line: a trench so deep, that heals.</summary>
        /// <param name="claps">Called when its walls meet.</param>
        public static void Cut(Vector3 from, Vector3 to, float deep, System.Action claps = null)
        {
            Add(new Stroke { From = Flat(from), To = Flat(to), Kind = 1, Wide = 0.34f + deep * 0.30f, Deep = deep, Froth = 0.35f, Holds = 0.14f + deep * 0.13f, Closes = 0.42f + deep * 0.16f, Claps = claps }, from);
        }

        /// <summary>Something burst in it or fell into it: a round hollow.</summary>
        public static void Bowl(Vector3 at, float wide, float deep, System.Action claps = null)
        {
            Add(new Stroke { From = Flat(at), To = Flat(at), Kind = 1, Wide = wide, Deep = deep, Froth = 0.45f, Holds = 0.05f + deep * 0.05f, Closes = 0.30f + deep * 0.15f, Claps = claps }, at);
        }

        /// <summary>It boils there for so many seconds.</summary>
        public static void Boil(Vector3 at, float wide, float hard, float seconds, float froth = 0.5f)
        {
            Add(new Stroke { From = Flat(at), To = Flat(at), Kind = 2, Wide = wide, Deep = hard, Froth = froth, Holds = seconds, Closes = 0.3f }, at);
        }

        /// <summary>A drop, a foot, a stone: pushed down at once by so much. False: it lies too far from what moves now.</summary>
        public static bool Drop(Vector3 at, float wide, float deep, float froth = 0) =>
            Add(new Stroke { From = Flat(at), To = Flat(at), Kind = 4, Wide = Mathf.Max(0.25f, wide), Deep = deep, Froth = froth }, at);

        /// <summary>Thrown up along a line, so many metres a second.</summary>
        static void Up(Vector2 from, Vector2 to, float wide, float fast, float froth) =>
            strokes.Add(new Stroke { From = from, To = to, Kind = 3, Wide = wide, Deep = fast, Froth = froth });

        static RenderTexture Picture(string name)
        {
            var made = new RenderTexture(Dots, Dots, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, useMipMap = true, autoGenerateMips = false };
            made.Create();

            return made;
        }

        public static void Update(float dt)
        {
            if (!runs)
            {
                return;
            }

            if (step == null)
            {
                var shader = Resources.Load<Shader>("Shaders/Swell");

                if (shader == null)
                {
                    strokes.Clear();
                    runs = false;

                    return;
                }

                step = new Material(shader);
                now = Picture("The water's swell");
                before = Picture("The water's swell before");
            }

            if (!now.IsCreated() || !before.IsCreated())
            {
                now.Create();
                before.Create();
                fresh = true;
            }

            left = Mathf.Min(left + dt, Beat * 3.2f);
            var most = 0f;

            for (; left >= Beat; left -= Beat)
            {
                var n = 0;

                for (var i = 0; i < strokes.Count && n < Most; i++)
                {
                    var one = strokes[i];
                    var deep = one.Deep;

                    if (one.Kind == 1)
                    {
                        // Cut open at once, then the walls come in, the faster the nearer they are.
                        var t = Mathf.Clamp01((one.Age - one.Holds) / one.Closes);
                        deep *= Mathf.Clamp01(one.Age / 0.05f + 0.4f) * (1 - t * t);
                        most = Mathf.Max(most, deep);
                    }

                    lines[n] = new Vector4(one.From.x, one.From.y, one.To.x, one.To.y);
                    hows[n] = new Vector4(one.Wide, deep, one.Kind, one.Froth);
                    n++;
                    one.Age += Beat;
                }

                for (var i = strokes.Count - 1; i >= 0; i--)
                {
                    var one = strokes[i];

                    if (one.Age <= 0 || one.Kind < 3 && one.Age < one.Holds + one.Closes)
                    {
                        continue;
                    }

                    strokes.RemoveAt(i);

                    if (one.Kind == 1)
                    {
                        // The walls meet: what was pushed down comes up.
                        Up(one.From, one.To, one.Wide * 0.75f, 0.9f + 1.15f * Mathf.Sqrt(one.Deep), 0.75f);
                        one.Claps?.Invoke();
                    }

                    most = Mathf.Max(most, one.Kind == 3 ? one.Deep * 0.30f : one.Kind == 4 ? one.Deep : 0.10f);
                }

                var moved = (asked - corner) / Side;
                corner = asked;
                step.SetVector(PlaceId, new Vector4(corner.x, corner.y, Side, Beat));
                step.SetVector(MovedId, new Vector4(moved.x, moved.y, fresh ? 1 : 0, 0));
                step.SetVectorArray(StrokeId, lines);
                step.SetVectorArray(HowId, hows);
                step.SetFloat(ManyId, n);
                fresh = false;
                Graphics.Blit(now, before, step);
                (now, before) = (before, now);
                high = Mathf.Max(most, high * (1 - 0.62f * Beat));
                // What was thrown up comes down again and goes nearly as deep as the first time.
                deepest = Mathf.Max(most * 1.15f, deepest * (1 - 0.34f * Beat));
            }

            if (strokes.Count == 0 && high < 0.01f)
            {
                runs = false;
                Shader.SetGlobalVector(AtId, Vector4.zero);

                return;
            }

            // By its coarse pictures the river's shader knows where there is nothing to look into.
            now.GenerateMips();
            Shader.SetGlobalTexture(PictureId, now);
            Shader.SetGlobalVector(AtId, new Vector4(corner.x, corner.y, 1 / Side, Mathf.Max(0.02f, high)));
            Shader.SetGlobalFloat(DeepestId, deepest);
            Crest(dt);
        }

        // ------------------------------------------------------------------ What stands over the level

        /// <summary>A net of a fifth of a metre over the whole square, its corners from 0 to 1.</summary>
        static Mesh Net()
        {
            const int cells = 200;
            var corners = new Vector3[(cells + 1) * (cells + 1)];
            var faces = new int[cells * cells * 6];

            for (int j = 0, n = 0; j <= cells; j++)
            {
                for (var i = 0; i <= cells; i++)
                {
                    corners[j * (cells + 1) + i] = new Vector3(i / (float)cells, 0, j / (float)cells);

                    if (i < cells && j < cells)
                    {
                        var v = j * (cells + 1) + i;
                        (faces[n], faces[n + 1], faces[n + 2], faces[n + 3], faces[n + 4], faces[n + 5]) = (v, v + cells + 1, v + 1, v + 1, v + cells + 1, v + cells + 2);
                        n += 6;
                    }
                }
            }

            var made = new Mesh { name = "The water's crests", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
            made.SetVertices(corners);
            made.SetTriangles(faces, 0);
            made.UploadMeshData(true);

            return made;
        }

        /// <summary>A wave higher than a hand is drawn by itself; of smaller ones the river's own face shows enough.</summary>
        static void Crest(float dt)
        {
            var stands = high > 0.07f && Quality.Level >= 1;
            Shader.SetGlobalFloat(CrestId, stands ? 1 : 0);

            if (!stands)
            {
                return;
            }

            if (crest == null)
            {
                crest = new Material(Resources.Load<Shader>("Shaders/Crest")) { name = "The water's crests" };
                net = Net();
            }

            var middle = corner + Vector2.one * (Side / 2);
            tells -= dt;

            if (tells <= 0 && LivingField.Instance != null && LivingField.Instance.Rules != null)
            {
                // How the river lies there, and what colour it has.
                tells = 0.3f;
                var rules = LivingField.Instance.Rules;
                float? At(float x, float z) => rules.Water(middle.x + x, middle.y + z);

                if (At(0, 0) is float stood && Mathf.Abs(stood - level) < 3)
                {
                    level = stood;
                    lean = new Vector2(At(5, 0) is float e ? (e - level) / 5 : At(-5, 0) is float w ? (level - w) / 5 : 0, At(0, 5) is float n ? (n - level) / 5 : At(0, -5) is float s ? (level - s) / 5 : 0);
                    lean = Vector2.ClampMagnitude(lean, 0.25f);
                }
                else
                {
                    lean = Vector2.zero;
                }

                var silt = LivingField.Instance.Silt(middle.x, middle.y, 6);
                var peat = Core.Gen.Massif.On && Core.Gen.Massif.InMarsh(middle.x, middle.y) ? 1f : 0;
                crest.SetColor(DeepId, Color.Lerp(Color.Lerp(new Color(0.012f, 0.050f, 0.060f), new Color(0.150f, 0.112f, 0.062f), silt), new Color(0.0035f, 0.0026f, 0.0018f), peat));
                crest.SetColor(ThinId, Color.Lerp(Color.Lerp(new Color(0.100f, 0.300f, 0.280f), new Color(0.300f, 0.225f, 0.125f), silt), new Color(0.060f, 0.036f, 0.014f), peat));
                crest.SetColor(FoamId, Color.Lerp(Color.Lerp(new Color(0.84f, 0.90f, 0.92f), new Color(0.62f, 0.54f, 0.41f), silt), new Color(0.30f, 0.25f, 0.17f), peat));
            }

            crest.SetVector(LevelId, new Vector4(level, lean.x, lean.y, 0));
            Graphics.RenderMesh(new RenderParams(crest) { worldBounds = new Bounds(new Vector3(middle.x, level, middle.y), new Vector3(Side, 14, Side)), shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off }, net, 0, Matrix4x4.identity);
        }

        public static void Close()
        {
            strokes.Clear();
            runs = false;
            Shader.SetGlobalVector(AtId, Vector4.zero);

            if (crest != null)
            {
                Object.Destroy(crest);
                Object.Destroy(net);
                crest = null;
            }

            if (now != null)
            {
                now.Release();
                before.Release();
                Object.Destroy(now);
                Object.Destroy(before);
                Object.Destroy(step);
                now = before = null;
                step = null;
            }
        }
    }
}

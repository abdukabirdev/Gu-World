using GuWorld.Core;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// The year of the bare mountain as it is seen: the day of it, how warm it is at a height (what the sky adds comes and goes
    /// little by little), how deep the snow lies there, how long it has not rained. The rules are Core's <see cref="Climate"/>;
    /// this keeps them going with the game's clock and tells the shaders. In the old world nobody calls it, and there it is
    /// one and the same summer's day for ever (_GuYear.w stays nought).
    /// </summary>
    public static class Seasons
    {
        static readonly int DeepId = Shader.PropertyToID("_GuSnowDeep"), YearId = Shader.PropertyToID("_GuYear"), GrassId = Shader.PropertyToID("_GuGrassHue"), EarthId = Shader.PropertyToID("_GuEarthHue"),
            FloorId = Shader.PropertyToID("_GuFloorHue"), LeafId = Shader.PropertyToID("_GuLeafHue"), OpensId = Shader.PropertyToID("_GuLeafOpens"), FallsId = Shader.PropertyToID("_GuLeafFalls"),
            FarOwnId = Shader.PropertyToID("_GuFarOwn"), FarTurnedId = Shader.PropertyToID("_GuFarTurned"), RimeId = Shader.PropertyToID("_GuRime");

        /// <summary>A game minute: no change of the snow or of a leaf is seen sooner.</summary>
        const float Minute = 1 / 60f;

        static readonly SnowCover snow = new SnowCover();
        static readonly Vector4[] told = new Vector4[SnowCover.Count], farOwn = new Vector4[SnowCover.Count * 2], farTurned = new Vector4[SnowCover.Count * 2];
        static Elapsed clock;
        static float weather, owed;
        static bool kept;

        /// <summary>Hours since the last frame.</summary>
        public static float Gone { get; private set; }
        /// <summary>Hours since it last rained or snowed.</summary>
        public static float Rainless { get; private set; }

        public static int Day => Game.Session != null ? Game.Session.State.Day : Climate.Opens;
        /// <summary>The day of the year with its hours, 0–40.</summary>
        public static float D => Climate.DayOf(Day, Atmosphere.Hour);
        public static Season Season => Climate.SeasonOf(D);

        /// <summary>Degrees in the open at a height, now.</summary>
        public static float Warmth(float height) => Climate.Warmth(D, Atmosphere.Hour, weather, height);

        /// <summary>Metres by which the great river stands higher than in full summer, and the brooks and their pools.</summary>
        public static float River => kept ? Climate.River(D) : 0;
        public static float Brook => kept ? Climate.Brook(D) : 0;

        /// <summary>Metres of snow on level ground at a place.</summary>
        public static float Deep(Vector3 at) => Lies(at) * Thaws.Left(at.x, at.z);
        /// <summary>How deep it lies round about, where nothing has melted it.</summary>
        public static float Lies(Vector3 at) => snow.At(at.y + Climate.Edge(at.x, at.z));
        public static bool Snowy => snow.Any;
        /// <summary>How dry grass and fallen leaves are at a place, 0–1.</summary>
        public static float Dry(Vector3 at) => Deep(at) > 0.01f ? 0 : Climate.Dry(Rainless, Warmth(at.y));

        // ------------------------------------------------------------------ The year goes on

        /// <summary>The bare mountain opens on a fine day of summer.</summary>
        public static void Open()
        {
            Game.Session.State.Day = Climate.Opens;
            Atmosphere.Hour = Climate.OpensAt;
            kept = true;
            var leaves = (Climate.Leafy[])System.Enum.GetValues(typeof(Climate.Leafy));
            var opens = new Vector4[12];
            var falls = new Vector4[12];

            foreach (var kind in leaves)
            {
                var of = Climate.Of(kind);
                opens[(int)kind] = new Vector4(of.OpensFrom, of.OpensTo, of.TurnsFrom, of.TurnsTo);
                falls[(int)kind] = new Vector4(of.FallsFrom, of.FallsTo, of.Stays, of.Turned);
            }

            Shader.SetGlobalVectorArray(OpensId, opens);
            Shader.SetGlobalVectorArray(FallsId, falls);
            Anew();
        }

        /// <summary>The day was set: the snow and the dry spell are counted over from the days before it, the weather's share of the warmth is here at once.</summary>
        public static void Anew()
        {
            clock = default;
            clock.Next(Day, Atmosphere.Hour);
            Gone = owed = 0;
            snow.Since(Day, Atmosphere.Hour);
            Rainless = Climate.SinceRain(Day, Atmosphere.Hour);
            Settle();
        }

        /// <summary>What the sky adds to the warmth is all here at once.</summary>
        public static void Settle()
        {
            weather = Under(Atmosphere.Whole);
            Tell();
        }

        /// <summary>Some hours of this weather at once (for pictures: the snow lies that has only begun to fall).</summary>
        public static void Lie(float hours)
        {
            Settle();

            for (var left = hours; left > 0; left -= 0.5f)
            {
                snow.Live(Mathf.Min(left, 0.5f), D, Atmosphere.Hour, Atmosphere.Whole, weather);
            }

            Tell();
        }

        /// <summary>Goes to the next season: to its middle, and in winter to a day with snow as far down as there is one.</summary>
        public static void Next() => To(Climate.NextSeason(Day));

        /// <summary>To the middle of a season that is not there yet: this year's, or the next one's when it has gone by.</summary>
        public static void Into(Season season)
        {
            if (season == Season)
            {
                return;
            }

            var day = Day;
            var then = day - ((day - 1) % Climate.Year + Climate.Year) % Climate.Year + (int)season * Climate.Quarter + 5;
            To(then > day ? then : then + Climate.Year);
        }

        /// <summary>To the same hour of a day; the middle of winter is the whitest day about it.</summary>
        public static void To(int day)
        {
            if (Mathf.FloorToInt(Climate.DayOf(day, 0)) == 35)
            {
                day = SnowCover.Deepest(day - 3, day + 3, Atmosphere.Hour);
            }

            Game.Session.State.Day = Mathf.Max(1, day);
            Anew();
        }

        /// <summary>What the sky adds. Snow asked for with a key is snow whatever the season: it brings the frost along.</summary>
        static float Under(Sky whole)
        {
            var adds = Climate.Under(whole, Atmosphere.Hour);

            return Atmosphere.Forced == Sky.Snow ? Mathf.Min(adds, -0.5f - Climate.Warmth(D, Atmosphere.Hour, 0f, Game.Focus.y + Mathf.Min(0, Climate.Edge(Game.Focus.x, Game.Focus.z)))) : adds;
        }

        /// <summary>A frame of the year, under the sky over all of the mountain.</summary>
        public static void Live(Sky whole, float dt)
        {
            if (!kept)
            {
                return;
            }

            var gone = clock.Next(Day, Atmosphere.Hour);

            if (gone < 0 || gone > 30)
            {
                Anew();

                return;
            }

            Gone = gone;
            var asked = Atmosphere.Forced == Sky.Snow;
            weather = Mathf.Lerp(weather, Under(whole), 1 - Mathf.Exp(-dt / (asked ? 4 : 18)));
            Rainless = Climate.Pours(whole) > 0 ? 0 : Mathf.Min(100, Rainless + gone);
            owed += gone;

            if (owed < Minute)
            {
                return;
            }

            // The snow one has asked for need not be waited for as long as the other.
            for (var left = owed * (asked ? 3 : 1); left > 0; left -= 0.5f)
            {
                snow.Live(Mathf.Min(left, 0.5f), D, Atmosphere.Hour, whole, weather);
            }

            owed = 0;
            Tell();
        }

        static Vector4 Hue((float r, float g, float b) of, float r, float g, float b, float w) => new Vector4(of.r * r, of.g * g, of.b * b, w);

        /// <summary>The shaders' share of it. The summer's own colours are those of Claude/together/design/look.md: a meadow darker than the rock, not a lawn.</summary>
        static void Tell()
        {
            var d = D;

            for (var i = 0; i < SnowCover.Count; i++)
            {
                var next = Mathf.Min(i + 1, SnowCover.Count - 1);
                told[i] = new Vector4(snow.Depth[i], snow.Depth[next], snow.Boughs[i], snow.Boughs[next]);
            }

            Shader.SetGlobalVectorArray(DeepId, told);
            // Rime comes only under a sky nothing falls from.
            Shader.SetGlobalVector(RimeId, new Vector4(Climate.Pours(Atmosphere.Whole) > 0 ? 0 : Climate.Rime(Atmosphere.Hour), Climate.ColdFrom(Warmth(0)), 1 / 450f, 0));
            Shader.SetGlobalVector(YearId, new Vector4(d, Climate.Tall(d), Climate.Fallen(d), 1));
            Shader.SetGlobalVector(GrassId, Hue(Climate.Grass(d), 0.64f, 0.70f, 0.70f, Climate.Flowers(d)));
            Shader.SetGlobalVector(EarthId, Hue(Climate.Earth(d), 0.64f, 0.70f, 0.70f, Climate.Ferns(d)));
            // The floor of the woods is gold with what has fallen, then brown.
            var fallen = Climate.Fallen(d) * (d > 20 ? 1 : 0.5f);
            var old = d > 30 ? Mathf.Clamp01((d - 30) / 5) : 0;
            Shader.SetGlobalVector(FloorId, new Vector4(0.80f * Mathf.Lerp(1, Mathf.Lerp(1.75f, 1.15f, old), fallen), 0.75f * Mathf.Lerp(1, Mathf.Lerp(1.22f, 0.95f, old), fallen), 0.86f * Mathf.Lerp(1, Mathf.Lerp(0.45f, 0.75f, old), fallen), Climate.Mushrooms(d)));
            // Broad leaves in full summer, and how dark the evergreens stand in winter.
            Shader.SetGlobalVector(LeafId, new Vector4(0.77f, 0.74f, 0.89f, Climate.Turning(d, 1.06f, 1, 1, 0.86f)));

            // The woods on the picture of the whole mountain: each height is as far in the year as its trees are.
            for (var i = 0; i < SnowCover.Count; i++)
            {
                for (var n = 0; n < 2; n++)
                {
                    var (own, turned) = Climate.Afar(n == 0 ? Climate.Leafy.Broad : Climate.Leafy.Maple, d, i * SnowCover.Every);
                    farOwn[n * SnowCover.Count + i] = new Vector4(own.r, own.g, own.b, 0);
                    farTurned[n * SnowCover.Count + i] = new Vector4(turned.r, turned.g, turned.b, 0);
                }
            }

            Forest.Blossom(Climate.Blossoms(d));
            Shader.SetGlobalVectorArray(FarOwnId, farOwn);
            Shader.SetGlobalVectorArray(FarTurnedId, farTurned);
        }

        // ------------------------------------------------------------------ Of one place

        /// <summary>What a place adds of its own: a slope to the south, a wood, a bank, the spray of a fall.</summary>
        public static Climate.Spot SpotAt(Vector3 at)
        {
            var spot = new Climate.Spot { Height = at.y, Water = 999, Falls = 999 };
            var plan = Ground.Plan;

            if (plan == null)
            {
                return spot;
            }

            var p = new Vec2(at.x, at.z);
            float east = plan.Land.Height(at.x + 12, at.z) - plan.Land.Height(at.x - 12, at.z), north = plan.Land.Height(at.x, at.z + 12) - plan.Land.Height(at.x, at.z - 12);
            var rises = Mathf.Sqrt(east * east + north * north);
            spot.Slope = Mathf.Atan(rises / 24) * Mathf.Rad2Deg;
            // It looks to where it falls.
            spot.South = rises > 0.01f ? north / rises : 0;
            spot.Marsh = Massif.InMarsh(at.x, at.z);

            if (plan.Waters.Nearest(p, out var far, out _, out var wide, out _))
            {
                spot.Water = Mathf.Max(0, far - wide * 0.5f);
            }

            foreach (var fall in plan.Waters.Falls)
            {
                spot.Falls = Mathf.Min(spot.Falls, Vec2.Distance(p, fall.Foot));
            }

            var trees = 0;
            int cx = Mathf.FloorToInt(at.x / Scatter.CellSize), cz = Mathf.FloorToInt(at.z / Scatter.CellSize);

            foreach (var thing in plan.Scatter.Cell(cx, cz))
            {
                trees += thing.Kind == Strewn.Tree && thing.Height > 5 ? 1 : 0;
            }

            spot.Wood = trees >= 3;

            return spot;
        }

        /// <summary>Degrees and dampness (0–1) at a place, now.</summary>
        public static (float warmth, float damp) At(in Climate.Spot spot)
        {
            var sky = Atmosphere.Whole;

            return (Warmth(spot.Height) + Climate.Of(spot, Atmosphere.Hour, sky), Climate.Damp(D, Atmosphere.Hour, sky, spot));
        }
    }
}

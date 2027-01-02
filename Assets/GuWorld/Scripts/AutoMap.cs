using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using GuWorld.Core;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;
using GuWorld.World;
using UnityEngine;

namespace GuWorld
{
    /// <summary>
    /// The self-driving look over the empty map: <c>GuWorld.exe -autotest [-quality N] [-map lines.txt]</c>. It goes by a list
    /// of lines — a view, a flight, a strike — takes pictures into Logs/autotest/map and writes how fast each place runs.
    /// A line: <c>view name x z turn up [h=1.7] [sky=Rain] [hour=9.5] [wait=1.5] [fps=2]</c>, <c>fly name x z turn up speed=40 secs=8</c>, <c>route name only=1 path=…</c>,
    /// <c>strike name x z kind=Cut power=14 radius=1 at=0.4,1.5,4</c> (at the tree or the stone nearest the place),
    /// <c>shot name x z kind=Lightning of=tree far=55 aim=0.3 times=1 at=0.4,3 then=7</c> (the player's own button from so far: at the tree, bush or stone nearest the place, or at the ground there; `then`: one more picture from so near; `slow=0.1`: the clock held back while it flies),
    /// <c>beast name x z kind=Kite off=6 side=60 rise=1 n=0</c> (the n-th nearest of them close up, wherever it is then; `side`: degrees round from the way it looks),
    /// <c>walk name x z turn secs=10 run=1 leap=3</c> (on foot as the player goes, leaping every so many seconds), <c>menu name</c>.
    /// </summary>
    public static class AutoMap
    {
        static readonly string[] usual =
        {
            "view 01_start -2280 8040 223 18", "view 01_guyue 248 1144 269 25", "view 01_bai -2640 8470 151 8 h=6", "view 01_xiong 3592 -9296 314 18", "view 02_forest -11360 -3200 0 1", "view 03_maples -269 5013 15 4", "view 04_willow -2723 6374 60 -3", "view 05_fall -2289 8050 214 24", "view 06_pool -2316 8080 196 6",
            "view 07_marsh 5398 5790 62 -4", "view 08_foot 7649 1011 173 -4", "view 08_dragon -11604 -10832 155 -4", "view 09_fall1 -10095 -4803 301 -13", "view 09_fall2 559 46 219 -20", "view 09_fall3 11908 -1262 117 -20", "view 10_plain -7895 6972 142 12",
            "view 11_peak 3600 -1500 300 -6 h=700", "view 12_front 5200 -11200 318 -3 h=260", "view 12_dragon -12800 -9300 150 -8 h=420", "view 12_crest 13400 1200 340 -8 h=500", "view 13_top -3040 1080 135 -8 h=30", "fly 14_flight 248 1144 90 -6 h=45 speed=60 secs=10",
            "view 15_dawn 248 1144 100 3 hour=6.6", "view 16_evening 248 1144 260 4 hour=18.3", "view 17_night 248 1144 0 6 hour=23", "view 18_cloudy 248 1144 300 6 sky=Cloudy hour=12", "view 19_rain -501 385 0 1 sky=Rain hour=12",
            "view 20_storm -2289 8050 214 24 sky=Storm hour=15", "view 21_fog -459 413 260 6 sky=Fog hour=8", "view 22_snow -452 393 0 3 sky=Snow hour=11", "view 23_snow_slope 248 1144 269 -8 h=60 sky=Snow hour=11",
            "strike 24_fell -501 385 kind=Cut at=0.3,1.2,2.4,6", "strike 25_split -501 385 kind=Blow at=0.15,0.6,2", "strike 26_crater -440 420 kind=Blast power=18 radius=3 at=0.1,0.5,3", "strike 27_fire -440 420 kind=Fire power=6 radius=1.7 at=3,12",
        };

        static string folder;
        static readonly StringBuilder report = new StringBuilder(), errors = new StringBuilder();

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            var at = Array.IndexOf(args, name);

            return at >= 0 && at < args.Length - 1 ? args[at + 1] : null;
        }

        static void Note(string line)
        {
            report.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,7:0.0}  {1}", Time.realtimeSinceStartup, line));
            File.WriteAllText(Path.Combine(folder, "map.txt"), report.ToString());
        }

        public static void Start(Game game)
        {
            var root = Application.isEditor ? Path.Combine(Application.dataPath, "..") : Path.Combine(Application.dataPath, "..", "..", "..");
            var logs = Path.GetFullPath(Path.Combine(root, "Logs", "autotest"));
            folder = Path.Combine(Directory.Exists(Path.GetDirectoryName(logs)) ? logs : Path.Combine(Application.persistentDataPath, "autotest"), "map");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "errors.txt"), "");
            Application.logMessageReceived += (text, trace, type) =>
            {
                if ((type == LogType.Error || type == LogType.Exception || type == LogType.Assert) && errors.Length < 200000)
                {
                    errors.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,7:0.0}  [{1}] {2}", Time.realtimeSinceStartup, type, text)).AppendLine(trace);
                    File.WriteAllText(Path.Combine(folder, "errors.txt"), errors.ToString());
                }
            };

            // As in AutoTest: 0 light, 1 ordinary, 2 high.
            Quality.Set(int.Parse(Arg("-quality") ?? "1") + 1, false);
            game.StartCoroutine(Run());
        }

        sealed class Line
        {
            public string What, Name;
            public float X, Z, Turn, Up;
            readonly Dictionary<string, string> more = new Dictionary<string, string>();

            public Line(string text)
            {
                var words = text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                var plain = new List<string>();

                foreach (var word in words)
                {
                    var cut = word.IndexOf('=');

                    if (cut > 0)
                    {
                        more[word.Substring(0, cut)] = word.Substring(cut + 1);
                    }
                    else
                    {
                        plain.Add(word);
                    }
                }

                What = plain[0];
                Name = plain.Count > 1 ? plain[1] : "";
                X = plain.Count > 2 ? F(plain[2]) : 0;
                Z = plain.Count > 3 ? F(plain[3]) : 0;
                Turn = plain.Count > 4 ? F(plain[4]) : 0;
                Up = plain.Count > 5 ? F(plain[5]) : 0;
            }

            static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
            public float Number(string key, float usual) => more.TryGetValue(key, out var v) ? F(v) : usual;
            public string Text(string key, string usual) => more.TryGetValue(key, out var v) ? v : usual;
        }

        static IEnumerator Run()
        {
            var began = Time.realtimeSinceStartup;

            while (EmptyMap.Instance == null || !EmptyMap.Instance.Ready)
            {
                if (Time.realtimeSinceStartup - began > 240)
                {
                    Note("the map did not open in four minutes");
                    Application.Quit();
                    yield break;
                }

                yield return null;
            }

            // Not by the screen's own beat: behind a locked screen Windows shows three frames a second, and every measure is of that.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            Note($"open after {Time.realtimeSinceStartup - began:0.0} s; quality {Quality.Names[Quality.Level + 1 < Quality.Names.Length ? Quality.Level + 1 : Quality.Level]} {Screen.width}x{Screen.height}; {Forest.Count()}; {Memory()} MB");
            var file = Arg("-map");
            var lines = file != null && File.Exists(file) ? File.ReadAllLines(file) : usual;

            foreach (var text in lines)
            {
                if (text.Trim().Length == 0 || text[0] == '#')
                {
                    continue;
                }

                var line = new Line(text);

                switch (line.What)
                {
                    case "view": yield return View(line); break;
                    case "fly": yield return Fly(line); break;
                    case "strike": yield return Strike(line); break;
                    case "shot": yield return Shot(line); break;
                    case "cave": yield return Cave(line); break;
                    case "meet": yield return Meet(line); break;
                    // As a player does it, by the keys and the mouse: `keys name x z turn up do=W:2,M,left,shot:map` (the words: see AutoKeys).
                    case "keys":
                        Set(line);
                        CameraRig.Photo = null;
                        EmptyMap.Instance.Hide(false);
                        yield return EmptyMap.Instance.Stand((line.Name, line.X, line.Z, line.Turn, line.Up));
                        yield return AutoKeys.Run(line.Name, line.Text("do", ""), Shoot, Note);
                        break;
                    case "man": yield return Man(line); break;
                    case "beast": yield return Animal(line); break;
                    case "walk": yield return Walk(line); break;
                    case "route": yield return Route(line); break;
                    // How the land is loaded from here on, with the counters in the corner: `eyes name only=1`.
                    case "eyes":
                        EmptyMap.Instance.Watch(line.Number("only", 1) > 0, line.Number("numbers", 1) > 0);
                        break;
                    case "menu":
                        CameraRig.Photo = null;
                        EmptyMap.Instance.Hide(false);
                        Game.Ui.Show(UI.Ui.Page.Pause);
                        yield return new WaitForSecondsRealtime(0.8f);
                        yield return Shoot(line.Name);
                        Game.Ui.Show(UI.Ui.Page.None);
                        yield return new WaitForSecondsRealtime(0.3f);
                        break;
                    // A page of the interface over the place one stands at: `page name what=sheet tab=0`, `what=map half=900 x= z=`, `what=loading`.
                    case "page":
                        CameraRig.Photo = null;
                        EmptyMap.Instance.Hide(false);

                        switch (line.Text("what", "sheet"))
                        {
                            case "sheet": Game.Ui.Sheet((int)line.Number("tab", 0)); break;
                            case "map": Game.Ui.AtlasAt(line.X, line.Z, line.Number("half", 2600)); break;
                            case "loading": Game.Ui.Loading("Гора Цинмао"); Game.Ui.LoadingProgress(0.62f, "Трава и листва"); break;
                            default: Game.Ui.Show(UI.Ui.Page.Pause); break;
                        }

                        yield return new WaitForSecondsRealtime(line.Number("wait", 1.6f));
                        yield return Shoot(line.Name);
                        Game.Ui.Show(UI.Ui.Page.None);
                        yield return new WaitForSecondsRealtime(0.3f);
                        break;
                    // Over the map to another place, as one does it with the mouse: the sheet opens there, two clicks in its middle.
                    case "travel":
                        CameraRig.Photo = null;
                        EmptyMap.Instance.Hide(false);
                        Game.Ui.AtlasAt(line.X, line.Z, line.Number("half", 900));
                        yield return new WaitForSecondsRealtime(0.6f);
                        Game.Ui.AtlasPress(new Vector2(Screen.width, Screen.height) / 2, 1);
                        yield return new WaitForSecondsRealtime(0.4f);
                        yield return Shoot(line.Name + "_map");
                        Game.Ui.AtlasPress(new Vector2(Screen.width, Screen.height) / 2, 2);
                        yield return new WaitForSecondsRealtime(line.Number("wait", 7));
                        yield return Shoot(line.Name);
                        Note($"{line.Name}: asked for {line.X:0} {line.Z:0}, stands at {Wanderer.Instance.transform.position.x:0} {Wanderer.Instance.transform.position.z:0}, {Wanderer.Instance.transform.position.y - Ground.SampleHeight(Wanderer.Instance.transform.position):0.0} m over the land");
                        break;
                    // The debug lines: `lens name on=Bodies,Soil`.
                    case "lens":
                    {
                        var on = new HashSet<string>(line.Text("on", "").Split(','));
                        (Lens.Bodies, Lens.Soil, Lens.Reach, Lens.Wind) = (on.Contains("Bodies"), on.Contains("Soil"), on.Contains("Reach"), on.Contains("Wind"));
                        (Lens.Stream, Lens.Limbs, Lens.Aim) = (on.Contains("Stream"), on.Contains("Limbs"), on.Contains("Aim"));
                        break;
                    }
                    // What costs how much: the same place measured with other numbers.
                    case "tune":
                    {
                        var urp = UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset;
                        urp.shadowCascadeCount = (int)line.Number("cascades", urp.shadowCascadeCount);
                        urp.shadowDistance = line.Number("shadows", urp.shadowDistance);
                        urp.renderScale = line.Number("scale", urp.renderScale);
                        urp.msaaSampleCount = (int)line.Number("msaa", urp.msaaSampleCount);
                        Quality.Corners(urp, line.Number("corners", 0) > 0);
                        Switch(line);
                        Note($"{line.Name}: {urp.shadowCascadeCount} rings of shadow to {urp.shadowDistance:0} m, scale {urp.renderScale:0.00}, msaa {urp.msaaSampleCount}");
                        yield return new WaitForSecondsRealtime(1.2f);
                        break;
                    }
                    // The lines over the picture as the player sees them, without the camera held.
                    case "screen":
                        CameraRig.Photo = null;
                        EmptyMap.Instance.Hide(false);
                        yield return EmptyMap.Instance.Stand((line.Name, line.X, line.Z, line.Turn, line.Up));
                        yield return new WaitForSecondsRealtime(2);
                        yield return Shoot(line.Name);
                        break;
                }
            }

            Note("finished");
            yield return null;
            yield return null;
            Application.Quit();
        }

        static readonly Dictionary<string, GameObject> gone = new Dictionary<string, GameObject>();

        /// <summary>To learn what costs how much: `off=Water,Grass` takes these objects out of the picture, `on=` brings them back; `debris=0` draws no loose wood; `stones=x:z:r` hides the stones there (`stones=0`: all again); `tell=_GuPool:0:0:0:0` gives the shaders another number.</summary>
        static void Switch(Line line)
        {
            foreach (var name in line.Text("off", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var found = GameObject.Find(name.Replace('_', ' '));
                Note(found == null ? $"{line.Name}: no {name}" : $"{line.Name}: without {name}");

                if (found != null)
                {
                    gone[name] = found;
                    found.SetActive(false);
                }
            }

            foreach (var name in line.Text("on", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (gone.TryGetValue(name, out var back))
                {
                    back.SetActive(true);
                }
            }

            Debris.Unseen = line.Number("debris", Debris.Unseen ? 0 : 1) < 0.5f;
            var at = line.Text("stones", "").Split(':');

            if (at.Length == 3)
            {
                float x = float.Parse(at[0], CultureInfo.InvariantCulture), z = float.Parse(at[1], CultureInfo.InvariantCulture), r = float.Parse(at[2], CultureInfo.InvariantCulture);
                const float side = Scatter.CellSize;

                for (var cz = Mathf.FloorToInt((z - r) / side); cz <= Mathf.FloorToInt((z + r) / side); cz++)
                {
                    for (var cx = Mathf.FloorToInt((x - r) / side); cx <= Mathf.FloorToInt((x + r) / side); cx++)
                    {
                        foreach (var thing in Ground.Plan.Scatter.Cell(cx, cz))
                        {
                            if (thing.Kind == Strewn.Boulder && Vec2.Distance(thing.At, new Vec2(x, z)) < r)
                            {
                                Forest.Hidden.Add(Core.Living.LivingWorld.KeyOf(thing.At.X, thing.At.Z));
                            }
                        }
                    }
                }

                Note($"{line.Name}: {Forest.Hidden.Count} stones hidden");
            }
            else if (at[0] == "0")
            {
                Forest.Hidden.Clear();
            }

            var told = line.Text("tell", "").Split(':');

            if (told.Length == 5)
            {
                Shader.SetGlobalVector(told[0], new Vector4(float.Parse(told[1], CultureInfo.InvariantCulture), float.Parse(told[2], CultureInfo.InvariantCulture), float.Parse(told[3], CultureInfo.InvariantCulture), float.Parse(told[4], CultureInfo.InvariantCulture)));
            }
        }

        static long Memory() => Counters.Memory();

        static void Set(Line line)
        {
            var hour = line.Number("hour", 9.5f);
            var sky = (Sky)Enum.Parse(typeof(Sky), line.Text("sky", "Clear"));
            // The day of the year, or a season's middle; told nothing, it is the summer's day the map opens on.
            var season = line.Text("season", "");
            var day = (int)line.Number("day", season == "" ? Core.Living.Climate.Opens - 1 : (int)(Core.Living.Season)Enum.Parse(typeof(Core.Living.Season), season) * Core.Living.Climate.Quarter + 5);
            // Snow that has begun to fall lies already; so does what is asked for by hours of its falling.
            var hours = line.Number("snow", sky == Sky.Snow ? 14 : 0);
            Atmosphere.Hour = hour;
            var high = 0;

            // Snow asked for brings as much frost along as the place looked at needs: the eye must be there before it is laid.
            if (line.X != 0 || line.Z != 0)
            {
                var eye = Eye(line);
                CameraRig.Photo = (eye, CameraRig.Photo.HasValue ? CameraRig.Photo.Value.Item2 : Quaternion.identity);
                high = sky == Sky.Snow ? Mathf.RoundToInt(eye.y / 100) : 0;
            }

            if (stands == (day, hour, sky, hours, high))
            {
                return;
            }

            stands = (day, hour, sky, hours, high);
            Atmosphere.Forced = sky;
            Seasons.To(day + 1);
            // The sky first: what lies has fallen from this one, not from the one of the view before.
            Atmosphere.Settle();

            if (hours > 0)
            {
                Seasons.Lie(hours);
                Atmosphere.Settle();
            }
        }

        static (int day, float hour, Sky sky, float snow, int high) stands = (-1, 0, Sky.Clear, 0, 0);

        static IEnumerator Ready(string name, float least)
        {
            var began = Time.realtimeSinceStartup;
            yield return null;
            yield return null;

            while (Time.realtimeSinceStartup - began < 60 && (Streamer.Instance.Missing > 0 || Forest.Missing > 0 || FarWoods.Waiting > 0 || MountainScene.Waiting > 0 || Game.Rig != null && !Hollows.Ready(Game.Rig.transform.position) || Time.realtimeSinceStartup - began < least))
            {
                yield return null;
            }

            if (Time.realtimeSinceStartup - began > least + 0.5f)
            {
                Note($"{name}: stood after {Time.realtimeSinceStartup - began:0.0} s (tiles {Streamer.Instance.Missing}, woods {Forest.Missing}, far {FarWoods.Waiting}, slopes {MountainScene.Waiting} still missing)");
            }
        }

        static IEnumerator Shoot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
            yield return null;
            yield return null;
        }

        static IEnumerator Pace(string name, float secs)
        {
            var times = new List<float>();
            var cpu = new List<double>();
            var gpu = new List<double>();
            var timing = new FrameTiming[1];
            var start = Time.realtimeSinceStartup;
            var last = start;

            while (last - start < secs)
            {
                yield return null;
                var now = Time.realtimeSinceStartup;
                times.Add(now - last);
                last = now;
                FrameTimingManager.CaptureFrameTimings();

                if (FrameTimingManager.GetLatestTimings(1, timing) > 0)
                {
                    cpu.Add(timing[0].cpuMainThreadFrameTime);
                    gpu.Add(timing[0].gpuFrameTime);
                }
            }

            times.Sort();
            cpu.Sort();
            gpu.Sort();
            Note(string.Format(CultureInfo.InvariantCulture, "{0}: {1:0.0} fps (median {2:0.0}, worst frame {3:0} ms, slowest of twenty {4:0} ms) main {5:0.0} ms, gpu {6:0.0} ms, detail {7:0.00}, {8} things, {9} MB", name, times.Count / (last - start), 1 / times[times.Count / 2],
                times[times.Count - 1] * 1000, times[Mathf.Max(0, times.Count - 1 - times.Count / 20)] * 1000, cpu.Count > 0 ? cpu[cpu.Count / 2] : -1, gpu.Count > 0 ? gpu[gpu.Count / 2] : -1, Governor.Detail, Forest.Drawn, Memory()));
        }

        /// <summary>
        /// The same way through the land by the one or the other way of loading (<see cref="Gaze"/>), nothing holding the frames back:
        /// <c>route name only=1 path=x:z:turn:up:h:secs,…</c>; the eye goes from each of the places to the next in so many seconds.
        /// What of the land was still on its way is counted too: the price of loading little.
        /// </summary>
        static IEnumerator Route(Line line)
        {
            Set(line);
            EmptyMap.Instance.Hide(true);
            var stops = new List<float[]>();

            foreach (var one in line.Text("path", "").Split(','))
            {
                stops.Add(Array.ConvertAll(one.Split(':'), v => float.Parse(v, CultureInfo.InvariantCulture)));
            }

            Vector3 Place(float[] stop) => new Vector3(stop[0], Ground.Plan.Land.Height(stop[0], stop[1]) + stop[4], stop[1]);
            Gaze.Set(line.Number("only", 0) > 0);
            CameraRig.Photo = (Place(stops[0]), Quaternion.Euler(-stops[0][3], stops[0][2], 0));
            yield return Ready(line.Name, 6);
            yield return Resources.UnloadUnusedAssets();
            GC.Collect();
            yield return new WaitForSecondsRealtime(1);
            Application.targetFrameRate = -1;
            Governor.Hold = true;
            List<float> times = new List<float>(), cpu = new List<float>(), gpu = new List<float>();
            double near = 0, far = 0, tiles = 0, woods = 0, farther = 0, grass = 0, memory = 0;
            long most = 0;
            int late = 0, looks = 0;
            var timing = new FrameTiming[1];
            float last = Time.realtimeSinceStartup, began = last, next = last;

            for (var s = 1; s < stops.Count; s++)
            {
                float[] from = stops[s - 1], to = stops[s];
                var start = Time.realtimeSinceStartup;

                while (true)
                {
                    var t = Mathf.Clamp01((Time.realtimeSinceStartup - start) / Mathf.Max(0.01f, to[5]));
                    var smooth = t * t * (3 - 2 * t);
                    var at = new Vector3(Mathf.Lerp(from[0], to[0], t), 0, Mathf.Lerp(from[1], to[1], t));
                    at.y = Mathf.Max(Ground.Plan.Land.Height(at.x, at.z), Ground.SampleHeight(at)) + Mathf.Lerp(from[4], to[4], smooth);
                    CameraRig.Photo = (at, Quaternion.Euler(-Mathf.Lerp(from[3], to[3], smooth), Mathf.LerpAngle(from[2], to[2], smooth), 0));
                    yield return null;
                    var now = Time.realtimeSinceStartup;
                    times.Add(now - last);
                    last = now;
                    FrameTimingManager.CaptureFrameTimings();

                    if (FrameTimingManager.GetLatestTimings(1, timing) > 0)
                    {
                        cpu.Add((float)timing[0].cpuMainThreadFrameTime);
                        gpu.Add((float)timing[0].gpuFrameTime);
                    }

                    late += Streamer.Instance.Missing > 0 || FarWoods.Waiting > 0 ? 1 : 0;

                    if (now > next)
                    {
                        next = now + 0.25f;
                        looks++;
                        var standing = FarWoods.Standing;
                        near += Forest.TreesDrawn;
                        far += standing.trees;
                        tiles += Streamer.Instance.Standing;
                        woods += Forest.Squares;
                        farther += standing.squares;
                        grass += GrassField.Squares;
                        var held = Memory();
                        memory += held;
                        most = Math.Max(most, held);
                    }

                    if (t >= 1)
                    {
                        break;
                    }
                }
            }

            var all = last - began;
            times.Sort();
            cpu.Sort();
            gpu.Sort();
            float Middle(List<float> of) => of.Count > 0 ? of[of.Count / 2] : 0;
            // The slowest hundredth of the frames, together.
            var slow = 0f;
            var few = Mathf.Max(1, times.Count / 100);

            for (var i = 0; i < few; i++)
            {
                slow += times[times.Count - 1 - i];
            }

            Note(string.Format(CultureInfo.InvariantCulture, "route {0} | {1} | {2:0.0} fps | 1% low {3:0.0} fps | worst {4:0} ms | cpu {5:0.0} ms | gpu {6:0.0} ms | memory {7:0} MB, most {8} | trees near {9:0}, far {10:0} | squares land {11:0.0}, woods {12:0.0}, far woods {13:0}, grass {14:0} | still loading {15:0}% of the time",
                line.Name, Gaze.Only ? "eyes" : "circle", times.Count / all, few / slow, times[times.Count - 1] * 1000, Middle(cpu), Middle(gpu), memory / looks, most, near / looks, far / looks, tiles / looks, woods / looks, farther / looks, grass / looks, late * 100f / times.Count));
            Application.targetFrameRate = 60;
            Governor.Hold = false;
            yield return Shoot(line.Name);
        }

        /// <summary>The eyes of one who swims are so high over the water (see Wanderer): no picture is taken from under it.</summary>
        const float Floats = 0.32f;

        /// <summary>Two forces one after the other, as the sheet's buttons send them: `meet name x z turn pair=3 at=1,4,8`.</summary>
        static IEnumerator Meet(Line line)
        {
            Set(line);
            EmptyMap.Instance.Hide(true);
            var eye = Eye(line);
            var way = Quaternion.Euler(line.Number("down", 7), line.Turn, 0) * Vector3.forward;
            CameraRig.Photo = (eye, Quaternion.LookRotation(way));
            yield return Ready(line.Name, 1.5f);
            var pair = Meetings.All[(int)line.Number("pair", 0)];
            Meetings.Show(pair, () => (eye, way));
            var since = Time.time;

            foreach (var word in line.Text("at", "1,4,8").Split(','))
            {
                while (Time.time - since < float.Parse(word, CultureInfo.InvariantCulture))
                {
                    yield return null;
                }

                yield return Shoot(line.Name + "_" + word);
            }

            Note($"{line.Name}: {pair.Name}, {Phenomena.Count} still going on");
        }

        static Vector3 Eye(Line line) => new Vector3(line.X, Ground.Plan.Land.Height(line.X, line.Z) + line.Number("h", 1.7f), line.Z);

        /// <summary>So many metres under the water's face, but over its bed.</summary>
        static float Deep(Vector3 eye, float metres)
        {
            float top = LivingField.Top(eye.x, eye.z), bed = Ground.SampleHeight(new Vector3(eye.x, 0, eye.z));

            return Mathf.Max(top - metres, Mathf.Min(bed + 0.5f, top - 0.2f));
        }

        /// <summary>
        /// In a cave (`of=moon|lake|bear|hidden`): x, `y=` and z are metres from its sill, east, up and north; `spell=` is thrown from there along
        /// the look, and pictures are taken `at=` so many seconds after.
        /// </summary>
        static IEnumerator Cave(Line line)
        {
            Set(line);
            EmptyMap.Instance.Hide(true);
            var cave = Core.Gen.Caves.All(Ground.Plan.Land.Height).Find(c => c.Name == line.Text("of", "moon"));
            var eye = new Vector3(cave.Sill.X + line.X, cave.Sill.Y + line.Number("y", 1.7f), cave.Sill.Z + line.Z);
            var look = Quaternion.Euler(-line.Up, line.Turn, 0);
            CameraRig.Photo = (eye, look);
            yield return Ready(line.Name, line.Number("wait", 2));
            yield return Shoot(line.Name);

            if (line.Text("spell", "") is string named && named != "")
            {
                var times = (int)line.Number("times", 1);

                for (var i = 0; i < times; i++)
                {
                    EmptyMap.Instance.Shoot((Spell)Enum.Parse(typeof(Spell), named), eye, look * Quaternion.Euler(0, (i - (times - 1) * 0.5f) * line.Number("step", 0), 0) * Vector3.forward, Side.Level, line.Number("roll", 0));
                    yield return new WaitForSeconds(0.25f);
                }

                var since = Time.time;

                foreach (var word in line.Text("at", "0.4,3").Split(','))
                {
                    while (Time.time - since < float.Parse(word, CultureInfo.InvariantCulture))
                    {
                        yield return null;
                    }

                    yield return Shoot(line.Name + "_" + word);
                }
            }

            yield return Pace(line.Name, line.Number("fps", 2));
        }

        static IEnumerator View(Line line)
        {
            Set(line);
            EmptyMap.Instance.Hide(true);
            CameraRig.Photo = (Eye(line), Quaternion.Euler(-line.Up, line.Turn, 0));
            yield return Ready(line.Name, line.Number("wait", 1.5f));
            // The very ground, once its tile stands.
            var eye = Eye(line);
            eye.y = Mathf.Max(eye.y, Ground.SampleHeight(eye) + Mathf.Min(1.7f, line.Number("h", 1.7f)));
            // `dive=3`: from so many metres under the water's face.
            eye.y = line.Number("dive", 0) > 0 ? Deep(eye, line.Number("dive", 0)) : Mathf.Max(eye.y, LivingField.Top(eye.x, eye.z) + Floats);
            CameraRig.Photo = (eye, Quaternion.Euler(-line.Up, line.Turn, 0));
            yield return null;
            yield return Shoot(line.Name);
            var secs = line.Number("fps", 2);

            if (secs > 0)
            {
                yield return Pace(line.Name, secs);
            }
        }

        static IEnumerator Animal(Line line)
        {
            Set(line);
            EmptyMap.Instance.Hide(true);
            var eye = Eye(line);
            CameraRig.Photo = (eye, Quaternion.identity);
            yield return Ready(line.Name, line.Number("wait", 1.5f));
            var kind = (Beast)Enum.Parse(typeof(Beast), line.Text("kind", "Kite"));
            var off = line.Number("off", 3);

            if (kind == Beast.Bird)
            {
                // The flock is sent now, and waited for.
                Wildlife.Instance.Send(eye, line.Turn, 12, 230);
                yield return new WaitForSecondsRealtime(1.5f);
            }

            for (var i = 0; i < 12; i++)
            {
                if (!Wildlife.Instance.Where(kind, eye, (int)line.Number("n", 0), out var at, out var ahead))
                {
                    Note($"{line.Name}: no {kind} about");
                    yield break;
                }

                at.y += line.Number("middle", 0);
                var from = at + Quaternion.Euler(0, line.Number("side", 60), 0) * ahead * off + Vector3.up * line.Number("rise", off * 0.25f);
                from.y = Mathf.Max(from.y, Ground.SampleHeight(from) + 0.25f);
                CameraRig.Photo = (from, Quaternion.LookRotation(at - from));

                if (i == 11)
                {
                    Note($"{line.Name}: {kind} at {at.x:0.0} {at.z:0.0}, {at.y - Ground.SampleHeight(at):0.0} m over the ground");
                    yield return Shoot(line.Name);
                }

                yield return null;
            }
        }

        static IEnumerator Fly(Line line)
        {
            Set(line);
            EmptyMap.Instance.Hide(true);
            var turn = Quaternion.Euler(-line.Up, line.Turn, 0);
            CameraRig.Photo = (Eye(line), turn);
            yield return Ready(line.Name, 1.5f);
            var way = Quaternion.Euler(0, line.Turn, 0) * Vector3.forward * line.Number("speed", 40);
            var secs = line.Number("secs", 8);
            var at = Eye(line);
            var began = Time.realtimeSinceStartup;
            var height = at.y;
            var game = Game.Instance;
            game.StartCoroutine(Pace(line.Name, secs));

            while (Time.realtimeSinceStartup - began < secs)
            {
                yield return null;
                at += way * Time.unscaledDeltaTime;
                height = Mathf.Lerp(height, Ground.Plan.Land.Height(at.x, at.z) + line.Number("h", 1.7f), 1 - Mathf.Exp(-1.5f * Time.unscaledDeltaTime));
                CameraRig.Photo = (new Vector3(at.x, Mathf.Max(height, Ground.SampleHeight(at) + 1.5f), at.z), turn);
            }

            yield return Shoot(line.Name);
            yield return null;
        }

        /// <summary>On foot straight ahead: whether the ground holds, the trees and the stones stand in the way, and how fast it runs meanwhile.</summary>
        static IEnumerator Walk(Line line)
        {
            Set(line);
            CameraRig.Photo = null;
            EmptyMap.Instance.Hide(false);
            yield return EmptyMap.Instance.Stand((line.Name, line.X, line.Z, line.Turn, line.Up));
            var walker = Wanderer.Instance;
            var secs = line.Number("secs", 10);
            var every = line.Number("leap", 0);
            var run = line.Number("run", 1) > 0;
            Game.Instance.StartCoroutine(Pace(line.Name, secs));
            float began = Time.time, gone = 0, lowest = 0, highest = 0, next = every, air = 0, closest = float.MaxValue;
            var last = walker.transform.position;
            var near = new List<Forest.Stand>();

            while (Time.time - began < secs)
            {
                var leap = every > 0 && Time.time - began > next;
                next += leap ? every : 0;
                walker.Led = (new Vector2(0, 1), run, leap);
                yield return null;
                var at = walker.transform.position;
                gone += new Vector2(at.x - last.x, at.z - last.z).magnitude;
                last = at;
                var over = at.y - Ground.SampleHeight(at);
                lowest = Mathf.Min(lowest, over);
                highest = Mathf.Max(highest, over);
                air += walker.Grounded ? 0 : Time.deltaTime;
                near.Clear();
                Forest.Near(at, 4, true, near);

                foreach (var tree in near)
                {
                    closest = Mathf.Min(closest, new Vector2(tree.At.x - at.x, tree.At.z - at.z).magnitude - tree.Radius);
                }
            }

            walker.Led = null;
            Note(string.Format(CultureInfo.InvariantCulture, "{0}: on foot {1:0.0} m in {2:0} s, over the ground {3:0.00} to {4:0.00} m, {5:0.0} s in the air, nearest trunk {6}", line.Name, gone, secs, lowest, highest, air, closest < 100 ? closest.ToString("0.00", CultureInfo.InvariantCulture) + " m" : "none"));
            yield return Shoot(line.Name);
            yield return null;
        }

        /// <summary>Where one stands so far from a place and sees it best: nothing in the way, and rather from a little above than from below.</summary>
        static Vector3 Vantage(Vector3 foot, Vector3 middle, float from, float thick, float tall)
        {
            var eye = foot + Vector3.back * from + Vector3.up * tall;
            var free = -100f;
            var trees = new List<Forest.Stand>();
            var bushes = new List<Forest.Shrub>();
            Forest.Near(foot, from + 4, true, trees);
            Forest.Shrubs(foot, from + 4, bushes);

            // How much of what grows is in the way: a trunk beside the eye, a crown or a bush it stands in, a leafy bough across the look.
            float Crowded(Vector3 at)
            {
                var much = 0f;

                foreach (var tree in trees)
                {
                    if ((tree.At - foot).sqrMagnitude < 0.3f)
                    {
                        continue;
                    }

                    var off = new Vector2(tree.At.x - at.x, tree.At.z - at.z).magnitude - tree.Radius;
                    much += off < 1.2f ? 2 : 0;
                    var near = LivingField.NearOf(tree);

                    for (var i = 0; off < 9 && near.Shape != null && i < near.Shape.Limbs.Count; i++)
                    {
                        much += near.LimbGap(i, LivingField.To(at), out _) < 1.1f ? 0.6f : 0;
                        much += from < 20 && near.LimbGap(i, LivingField.To(Vector3.Lerp(at, middle, 0.35f)), out _) < 0.8f ? 0.3f : 0;
                    }
                }

                foreach (var bush in bushes)
                {
                    if ((bush.At - foot).sqrMagnitude > 0.1f && new Vector2(bush.At.x - at.x, bush.At.z - at.z).magnitude < bush.Width * 0.5f + 0.7f && bush.Height > 0.7f)
                    {
                        much += 1;
                    }
                }

                return Mathf.Min(3, much);
            }

            for (var i = 0; i < 24; i++)
            {
                var way = Quaternion.Euler(0, i * 15, 0) * Vector3.forward;
                var at = foot - way * from;
                at.y = Ground.SampleHeight(at) + tall;
                var to = middle - at;
                var seen = Physics.SphereCast(at, 0.35f, to.normalized, out var hit, Mathf.Max(0.1f, to.magnitude - thick - 0.6f)) ? hit.distance / to.magnitude : 1;
                seen -= Mathf.Abs(at.y - tall - foot.y) * 0.05f * Mathf.Min(1, 9 / from) + Crowded(at) * 0.5f;

                if (seen > free + 0.01f)
                {
                    free = seen;
                    eye = at;
                }
            }

            return eye;
        }

        /// <summary>The thing nearest a place that is so large: where its foot is, how tall and thick it is.</summary>
        static bool Nearest(Line line, string of, Vector3 place, out Vector3 foot, out float tall, out float thick)
        {
            (foot, tall, thick) = (new Vector3(place.x, Ground.SampleHeight(place), place.z), 0, 0);

            if (of == "ground")
            {
                return true;
            }

            var reach = line.Number("reach", 45);
            var best = float.MaxValue;

            if (of == "bush")
            {
                var bushes = new List<Forest.Shrub>();
                Forest.Shrubs(place, reach, bushes);
                var named = line.Text("named", "");

                foreach (var one in bushes)
                {
                    var far = new Vector2(one.At.x - place.x, one.At.z - place.z).magnitude;

                    if (Shrubs.Woody(one.Kind) && (named == "" || one.Kind == named) && one.Width >= line.Number("least", 0.8f) && one.Width <= line.Number("most", 9) && far < best)
                    {
                        best = far;
                        (foot, tall, thick) = (one.At, one.Height, one.Width * 0.5f);
                    }
                }

                return best < float.MaxValue;
            }

            var near = new List<Forest.Stand>();
            Forest.Near(place, reach, of == "tree", near);

            foreach (var one in near)
            {
                var far = new Vector2(one.At.x - place.x, one.At.z - place.z).magnitude;
                var size = of == "tree" ? one.Height : one.Radius;

                if (size >= line.Number("least", of == "tree" ? 9 : 0.55f) && size <= line.Number("most", of == "tree" ? 99 : 4) && far < best)
                {
                    best = far;
                    (foot, tall, thick) = (one.At, one.Height, one.Radius);
                }
            }

            return best < float.MaxValue;
        }

        /// <summary>The player's own button, pressed from so far: the camera stands there and looks at what is struck.</summary>
        static IEnumerator Shot(Line line)
        {
            Set(line);
            EmptyMap.Instance.Hide(true);
            // `spell=Fireball`: anything that can be thrown; `kind=Fire`: the plain one of that force.
            var kind = line.Text("spell", "") is string named && named != "" ? (Spell)Enum.Parse(typeof(Spell), named) : Casting.Plain((ImpactKind)Enum.Parse(typeof(ImpactKind), line.Text("kind", "Lightning")));
            var place = Eye(line);
            CameraRig.Photo = (place, Quaternion.identity);
            yield return Ready(line.Name, 1.5f);
            var of = line.Text("of", "ground");

            if (!Nearest(line, of, place, out var foot, out var tall, out var thick))
            {
                Note($"{line.Name}: no {of} there");
                yield break;
            }

            var aim = foot + Vector3.up * (tall * line.Number("aim", of == "tree" ? 0.2f : 0.5f));
            var far = line.Number("far", of == "tree" ? 55 : 12);
            var high = line.Number("h", 1.7f);
            var eye = line.Turn != 0 ? foot - Quaternion.Euler(0, line.Turn, 0) * Vector3.forward * far : Vantage(foot, aim, far, thick, high);
            eye.y = line.Number("dive", 0) > 0 ? Deep(eye, line.Number("dive", 0)) : Mathf.Max(Ground.SampleHeight(eye) + high, LivingField.Top(eye.x, eye.z) + Floats);
            aim.y = of == "ground" ? LivingField.Top(aim.x, aim.z) : aim.y;
            CameraRig.Photo = (eye, Quaternion.LookRotation(aim - eye));
            yield return Ready(line.Name, 1.5f);
            yield return Shoot(line.Name + "_0");
            var times = (int)line.Number("times", 1);
            var step = line.Number("step", 0);
            var aside = Vector3.Cross(Vector3.up, aim - eye).normalized;
            var deeper = Vector3.ProjectOnPlane(aim - eye, Vector3.up).normalized;
            var struck = 0;
            var from = (Side)Enum.Parse(typeof(Side), line.Text("from", "Level"));
            // A shot is a fifth of a second on its way: for pictures of its flight the clock is held back (`slow=0.1`).
            Time.timeScale = line.Number("slow", 1);

            for (var i = 0; i < times; i++)
            {
                // One beside another, then a second row behind.
                var row = (int)line.Number("row", 99);
                var at = aim + aside * (step * (i % row - (Mathf.Min(times, row) - 1) * 0.5f)) + deeper * (step * (i / row));
                at.y = of == "ground" ? LivingField.Top(at.x, at.z) : at.y;
                // `lift=8`: it is thrown so many metres over that, into the air.
                at.y += line.Number("lift", 0);
                struck += EmptyMap.Instance.Shoot(kind, eye, (at - eye).normalized, from, line.Number("roll", 0)) ? 1 : 0;

                if (i < times - 1)
                {
                    yield return new WaitForSeconds(line.Number("every", 0.5f));
                }
            }

            Note($"{line.Name}: {kind} at a {of} {foot.x:0.0} {foot.z:0.0} ({foot.y:0} m up), thick {thick:0.00}, tall {tall:0.0}, from {far:0} m: {struck} of {times} met something");
            var since = Time.time;

            // `at=3,10u`: the second of them looks up at the crown (`up=0.6` of the height).
            foreach (var word in line.Text("at", "0.4,3").Split(','))
            {
                var t = float.Parse(word.TrimEnd('u'), CultureInfo.InvariantCulture);

                while (Time.time - since < t)
                {
                    yield return null;
                }

                var to = word.EndsWith("u") ? foot + Vector3.up * (tall * line.Number("up", 0.6f)) : aim;

                if (Quaternion.Angle(CameraRig.Photo.Value.Item2, Quaternion.LookRotation(to - eye)) > 0.5f)
                {
                    CameraRig.Photo = (eye, Quaternion.LookRotation(to - eye));
                    yield return new WaitForSeconds(0.2f);
                }

                yield return Shoot(line.Name + "_" + word);
            }

            Time.timeScale = 1;

            if (line.Number("then", 0) > 0)
            {
                var near = line.Number("then", 7);
                aim = foot + Vector3.up * Mathf.Min(tall * 0.5f, line.Number("thenaim", 1.2f));
                eye = Vantage(foot, aim, near, thick, high);
                CameraRig.Photo = (eye, Quaternion.LookRotation(aim - eye));
                yield return Ready(line.Name, 1.2f);
                yield return Shoot(line.Name + "_near");
            }

            yield return Pace(line.Name, 1);
        }

        /// <summary>
        /// The white man: <c>man name x z turn feat=11 pics=6 secs=2.5 far=3.6 side=70 high=1.1</c> (a feat of his, seen from so many degrees aside),
        /// <c>do=go speed=5</c> (he goes ahead), <c>do=drop h=9</c> (he falls from so high), <c>do=Blast power=8 off=1.5</c> (a force strikes him),
        /// <c>do=self run=1 fly=0</c> (oneself seen from aside, going ahead).
        /// </summary>
        static IEnumerator Man(Line line)
        {
            Set(line);
            EmptyMap.Instance.Hide(true);
            CameraRig.Photo = null;
            var walker = Wanderer.Instance;
            var at = new Vector3(line.X, 0, line.Z);
            at.y = Mathf.Max(Ground.SampleHeight(at), LivingField.Top(at.x, at.z) - 1.38f) + 0.05f;
            var what = line.Text("do", "feat");
            var turn = Quaternion.Euler(0, line.Turn, 0);
            int pics = (int)line.Number("pics", 6);
            var secs = line.Number("secs", 2.5f);
            walker.Fly(false);
            walker.Stand(at, line.Turn, -line.Up);
            WhiteMan.Call(false);
            WhiteMan.Shows = false;

            if (what == "self")
            {
                walker.Held = true;
                yield return Ready(line.Name, 1.5f);
                walker.Held = false;
                at.y = Mathf.Max(Under(at), LivingField.Top(at.x, at.z) - 1.38f) + 0.05f;
                walker.Stand(at, line.Turn, -line.Up);
                WhiteMan.Become(true);
                yield return new WaitForSeconds(0.6f);

                if (line.Number("fly", 0) > 0)
                {
                    walker.Fly(true);
                }

                walker.Led = (new Vector2(0, line.Number("go", 1)), line.Number("run", 1) > 0, false);

                for (var i = 0; i < pics; i++)
                {
                    yield return new WaitForSeconds(secs / pics);

                    if (line.Text("cast", "") is string cast && cast != "" && i == 1)
                    {
                        var (eye, way) = WhiteMan.Instance.Aims(Game.Rig.transform.position, Game.Rig.transform.forward);
                        WhiteMan.Casts(way);
                        EmptyMap.Instance.Shoot((Spell)Enum.Parse(typeof(Spell), cast), eye, way);
                        yield return new WaitForSeconds(0.1f);
                    }

                    yield return Shoot(line.Name + "_" + i);
                }

                Note($"{line.Name}: oneself, {WhiteMan.Instance.Told}");
                yield return Pace(line.Name, 1);
                walker.Led = null;
                walker.Fly(false);
                WhiteMan.Become(false);
                yield break;
            }

            var far = line.Number("far", 3.6f);
            var side = Quaternion.Euler(0, line.Turn + line.Number("side", 70), 0) * Vector3.forward;
            Vector3 Eye(Vector3 middle)
            {
                var eye = middle + side * far;
                eye.y = Mathf.Max(Ground.SampleHeight(eye), LivingField.Top(eye.x, eye.z)) + line.Number("high", 1.15f);

                return eye;
            }

            var looks = at + Vector3.up * 0.95f;
            CameraRig.Photo = (Eye(looks), Quaternion.LookRotation(looks - Eye(looks)));
            yield return Ready(line.Name, 1.5f);
            at.y = Mathf.Max(Under(at), LivingField.Top(at.x, at.z) - 1.38f) + 0.03f + (what == "drop" ? line.Number("h", 8) : 0);
            yield return WhiteMan.Instance.Comes((at, line.Turn));
            WhiteMan.Clean();
            WhiteMan.Instance.Led = null;
            yield return new WaitForSeconds(what == "drop" ? 0.02f : 0.7f);
            var man = WhiteMan.Instance;

            switch (what)
            {
                case "feat":
                    WhiteMan.Ask(Core.Mannequin.Feats.All[(int)line.Number("feat", 11)]);
                    break;
                case "go":
                    man.Led = (at + turn * Vector3.forward * line.Number("to", 40), line.Number("speed", 5));
                    break;
                case "drop":
                    break;
                default:
                {
                    var kind = (ImpactKind)Enum.Parse(typeof(ImpactKind), what);
                    var way = turn * Vector3.forward;
                    var from = man.Middle - way * line.Number("off", 1.2f) + Vector3.up * line.Number("lift", 0);
                    LivingField.Strike(new Impact(kind, line.Number("power", 8), LivingField.To(from), LivingField.To(way), line.Number("radius", 1.5f)), kind == ImpactKind.Blast);
                    break;
                }
            }

            var began = Time.time;
            var times = line.Text("at", "") is string told && told != "" ? Array.ConvertAll(told.Split(','), one => float.Parse(one, CultureInfo.InvariantCulture)) : null;
            pics = times?.Length ?? pics;

            for (var i = 0; i < pics; i++)
            {
                var due = times != null ? times[i] : secs * (i + 0.5f) / pics;

                do
                {
                    looks = Vector3.Lerp(looks, man.Middle, 1 - Mathf.Exp(-8 * Time.deltaTime));
                    CameraRig.Photo = (Eye(looks), Quaternion.LookRotation(looks - Eye(looks)));
                    yield return null;
                }
                while (Time.time - began < due);

                yield return Shoot(line.Name + "_" + i);
            }

            Note($"{line.Name}: {man.Told}");
            yield return Pace(line.Name, 0.7f);
            man.Led = null;
        }

        static float Under(Vector3 at)
        {
            var best = float.NegativeInfinity;

            foreach (var hit in Physics.RaycastAll(at + Vector3.up * 3, Vector3.down, 30, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                // (Not on the head of whoever walks there.)
                best = hit.collider is CharacterController ? best : Mathf.Max(best, hit.point.y);
            }

            return float.IsNegativeInfinity(best) ? Ground.SampleHeight(at) : best;
        }

        /// <summary>The tree or the stone nearest a place, seen from where nothing hides it, and what a force does to it.</summary>
        static IEnumerator Strike(Line line)
        {
            Set(line);
            EmptyMap.Instance.Hide(true);
            var kind = (ImpactKind)Enum.Parse(typeof(ImpactKind), line.Text("kind", "Cut"));
            var place = Eye(line);
            CameraRig.Photo = (place, Quaternion.identity);
            yield return Ready(line.Name, 1.5f);
            var foot = Ground.SampleHeight(place) * Vector3.up + new Vector3(place.x, 0, place.z);
            var tall = 0f;
            var thick = 0f;
            var tree = kind == ImpactKind.Cut;

            if (tree || kind == ImpactKind.Blow)
            {
                var near = new List<Forest.Stand>();
                Forest.Near(place, line.Number("reach", 45), tree, near);
                var best = float.MaxValue;
                float least = line.Number("least", tree ? 0.14f : 0.55f), most = line.Number("most", tree ? 0.6f : 2.2f);

                foreach (var one in near)
                {
                    var far = (one.At - place).magnitude;

                    if (one.Radius >= least && one.Radius <= most && far < best)
                    {
                        best = far;
                        foot = one.At;
                        tall = one.Height;
                        thick = one.Radius;
                    }
                }

                if (best == float.MaxValue)
                {
                    Note($"{line.Name}: nothing to strike among {near.Count}");
                    yield break;
                }
            }

            var from = line.Number("far", tree ? 9 : kind == ImpactKind.Blow ? 4.5f : 7.5f);
            var eye = Vantage(foot, foot + Vector3.up * (tree ? 1.5f : 0.5f), from, thick, 1.7f);

            var look = (foot + Vector3.up * (tree ? Mathf.Min(2.4f, tall * 0.25f) : 0.3f)) - eye;
            CameraRig.Photo = (eye, Quaternion.LookRotation(look));
            yield return Ready(line.Name, 1);
            yield return Shoot(line.Name + "_0");
            var goes = Vector3.ProjectOnPlane(Quaternion.Euler(0, 65, 0) * look, Vector3.up).normalized;
            var strength = line.Number("power", tree ? 40 * Mathf.PI * thick * thick * 1.25f : 70 * thick * thick);
            var point = tree ? foot + Vector3.up * 1.1f - goes * thick : kind == ImpactKind.Blow ? foot + Vector3.up * tall * 0.5f - goes * thick * 0.45f : foot;
            LivingField.Strike(new Impact(kind, strength, LivingField.To(point), LivingField.To(tree || kind == ImpactKind.Blow ? goes : Vector3.down), line.Number("radius", tree ? Mathf.Max(1, thick * 2.2f) : 1.2f)), !tree);
            Note($"{line.Name}: {kind} {strength:0.0} at {point.x:0.0} {point.z:0.0}, thick {thick:0.00}, tall {tall:0.0}");
            var since = Time.time;

            foreach (var word in line.Text("at", "0.5,2").Split(','))
            {
                var t = float.Parse(word, CultureInfo.InvariantCulture);

                while (Time.time - since < t)
                {
                    yield return null;
                }

                yield return Shoot(line.Name + "_" + word);
            }

            yield return Pace(line.Name, 1);
        }
    }
}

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
    /// A line: <c>view name x z turn up [h=1.7] [sky=Rain] [hour=9.5] [wait=1.5] [fps=2]</c>, <c>fly name x z turn up speed=40 secs=8</c>,
    /// <c>strike name x z kind=Cut power=14 radius=1 at=0.4,1.5,4</c> (at the tree or the stone nearest the place),
    /// <c>beast name x z kind=Kite off=6 side=60 rise=1 n=0</c> (the n-th nearest of them close up, wherever it is then; `side`: degrees round from the way it looks),
    /// <c>walk name x z turn secs=10 run=1 leap=3</c> (on foot as the player goes, leaping every so many seconds), <c>menu name</c>.
    /// </summary>
    public static class AutoMap
    {
        static readonly string[] usual =
        {
            "view 01_start 760 5480 176 11", "view 01_brook 2797 1020 0 3", "view 01_meadow 1840 3520 221 12", "view 01_edge 2000 -520 317 8", "view 02_forest 2251 1041 0 1", "view 03_wood 2853 1034 140 -8", "view 04_willow 2300 1049 100 -3", "view 05_fall 1151 4530 214 24", "view 06_pool 1124 4560 196 6",
            "view 07_marsh 4790 3790 62 -4", "view 08_river 5560 5790 60 -4", "view 09_west -1500 -500 200 -4", "view 10_slope 2215 1085 100 -14 h=60", "view 11_peak 260 1420 320 6",
            "view 12_from_afar 5600 -4200 318 6 h=40", "view 13_top 112 1536 135 -8 h=30", "fly 14_flight 2797 1020 20 -6 h=45 speed=60 secs=10",
            "view 15_dawn 2797 1020 100 3 hour=6.6", "view 16_evening 2797 1020 260 4 hour=18.3", "view 17_night 2797 1020 0 6 hour=23", "view 18_cloudy 2734 1020 300 6 sky=Cloudy hour=12", "view 19_rain 2251 1041 0 1 sky=Rain hour=12",
            "view 20_storm 1151 4530 214 24 sky=Storm hour=15", "view 21_fog 2293 1069 260 6 sky=Fog hour=8", "view 22_snow 2797 1020 0 3 sky=Snow hour=11", "view 23_snow_slope 2215 1085 100 -14 h=60 sky=Snow hour=11",
            "strike 24_fell 2797 1020 kind=Cut at=0.3,1.2,2.4,6", "strike 25_split 2797 1020 kind=Blow at=0.15,0.6,2", "strike 26_crater 2820 1050 kind=Blast power=18 radius=3 at=0.1,0.5,3", "strike 27_fire 2820 1050 kind=Fire power=6 radius=1.7 at=3,12",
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
                    errors.AppendLine("[" + type + "] " + text).AppendLine(trace);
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
                    case "beast": yield return Animal(line); break;
                    case "walk": yield return Walk(line); break;
                    case "menu":
                        CameraRig.Photo = null;
                        EmptyMap.Instance.Hide(false);
                        Game.Ui.Show(UI.Ui.Page.Pause);
                        yield return new WaitForSecondsRealtime(0.8f);
                        yield return Shoot(line.Name);
                        Game.Ui.Show(UI.Ui.Page.None);
                        yield return new WaitForSecondsRealtime(0.3f);
                        break;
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

        /// <summary>To learn what costs how much: `off=Water,Grass` takes these objects out of the picture, `on=` brings them back; `stones=x:z:r` hides the stones there (`stones=0`: all again); `tell=_GuPool:0:0:0:0` gives the shaders another number.</summary>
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

        static long Memory() => UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / (1024 * 1024);

        static void Set(Line line)
        {
            var hour = line.Number("hour", 9.5f);
            var sky = (Sky)Enum.Parse(typeof(Sky), line.Text("sky", "Clear"));
            Atmosphere.Hour = hour;

            if (Atmosphere.Forced != sky)
            {
                Atmosphere.Forced = sky;
                Atmosphere.Settle();
            }
        }

        static IEnumerator Ready(string name, float least)
        {
            var began = Time.realtimeSinceStartup;
            yield return null;
            yield return null;

            while (Time.realtimeSinceStartup - began < 60 && (Streamer.Instance.Missing > 0 || Forest.Missing > 0 || FarWoods.Waiting > 0 || Time.realtimeSinceStartup - began < least))
            {
                yield return null;
            }

            if (Time.realtimeSinceStartup - began > least + 0.5f)
            {
                Note($"{name}: stood after {Time.realtimeSinceStartup - began:0.0} s (tiles {Streamer.Instance.Missing}, woods {Forest.Missing}, far {FarWoods.Waiting} still missing)");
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

        static Vector3 Eye(Line line) => new Vector3(line.X, Ground.Plan.Land.Height(line.X, line.Z) + line.Number("h", 1.7f), line.Z);

        static IEnumerator View(Line line)
        {
            Set(line);
            EmptyMap.Instance.Hide(true);
            CameraRig.Photo = (Eye(line), Quaternion.Euler(-line.Up, line.Turn, 0));
            yield return Ready(line.Name, line.Number("wait", 1.5f));
            // The very ground, once its tile stands.
            var eye = Eye(line);
            eye.y = Mathf.Max(eye.y, Ground.SampleHeight(eye) + Mathf.Min(1.7f, line.Number("h", 1.7f)));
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
            var eye = foot + Vector3.back * from + Vector3.up * 1.7f;
            var free = -1f;
            var middle = foot + Vector3.up * (tree ? 1.5f : 0.5f);

            for (var i = 0; i < 24; i++)
            {
                var way = Quaternion.Euler(0, i * 15, 0) * Vector3.forward;
                var at = foot - way * from;
                at.y = Ground.SampleHeight(at) + 1.7f;
                var to = middle - at;
                var seen = Physics.SphereCast(at, 0.35f, to.normalized, out var hit, Mathf.Max(0.1f, to.magnitude - thick - 0.6f)) ? hit.distance / to.magnitude : 1;
                // From a little above rather than from below.
                seen -= Mathf.Abs(at.y - 1.7f - foot.y) * 0.05f;

                if (seen > free + 0.01f)
                {
                    free = seen;
                    eye = at;
                }
            }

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

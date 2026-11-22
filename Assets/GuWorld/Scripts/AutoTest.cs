using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GuWorld.Actors;
using GuWorld.Core;
using GuWorld.UI;
using GuWorld.World;
using UnityEngine;

namespace GuWorld
{
    /// <summary>
    /// A self-driving smoke test: <c>GuWorld.exe -autotest [-quality N]</c>. It never touches the player's save,
    /// logs every error to Logs/autotest/errors.txt, visits the valley's places taking a screenshot and the
    /// frame rate at each, fights a wolf, opens the pages, for each quality level asked (all three by default).
    /// </summary>
    public static class AutoTest
    {
        public static bool On { get; private set; }

        static string folder;
        static StringBuilder errors = new StringBuilder();
        static StringBuilder report = new StringBuilder();

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();

            for (var i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == name)
                {
                    return args[i + 1];
                }
            }

            return null;
        }

        public static void Detect()
        {
            foreach (var arg in Environment.GetCommandLineArgs())
            {
                if (arg == "-autotest")
                {
                    On = true;
                }
            }
        }

        public static void Start(Game game)
        {
            var root = Application.isEditor ? Path.Combine(Application.dataPath, "..") : Path.Combine(Application.dataPath, "..", "..", "..");
            folder = Path.GetFullPath(Path.Combine(root, "Logs", "autotest"));

            if (!Directory.Exists(Path.GetDirectoryName(folder)))
            {
                folder = Path.Combine(Application.persistentDataPath, "autotest");
            }

            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "errors.txt"), "");
            Application.logMessageReceived += (text, trace, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                {
                    errors.AppendLine("[" + type + "] " + text);
                    errors.AppendLine(trace);
                    File.WriteAllText(Path.Combine(folder, "errors.txt"), errors.ToString());
                }
            };

            game.StartCoroutine(Run(game));
        }

        static void Note(string line)
        {
            report.AppendLine(line);
            File.WriteAllText(Path.Combine(folder, "report.txt"), report.ToString());
        }

        static IEnumerator Run(Game game)
        {
            // -quality N: the old three levels (0 light, 1 ordinary, 2 high = the presets low, medium, high); -preset N: one of the five.
            var asked = Arg("-quality");
            var preset = Arg("-preset");
            var levels = preset != null ? new[] { int.Parse(preset) } : asked != null ? new[] { int.Parse(asked) + 1 } : new[] { 1, 2, 3 };

            foreach (var level in levels)
            {
                Quality.Set(level, false);
                Note("== Quality " + level + " (" + Quality.Names[level] + ") " + Screen.width + "x" + Screen.height + " ==");
                var began = Time.realtimeSinceStartup;
                game.Begin(true);

                while (!Game.Playing)
                {
                    yield return null;
                }

                // Patrols, bandits and wolves now meet the hero on the tour: dead, the rest of it measured the «Вы пали» page.
                Game.Session.Godmode = true;

                if (AutoTour.File_ != null)
                {
                    yield return AutoTour.Run(game, AutoTour.File_, folder, Time.realtimeSinceStartup - began);
                    Note("tour finished");
                    yield return Frames(5);
                    Application.Quit();
                    yield break;
                }

                yield return Frames(30);
                var places = new (string name, Vector3 at)[]
                {
                    ("village", new Vector3(0, 0, -16)),
                    ("north_gate", At("north_gate")),
                    ("grove", At("grove")),
                    ("forest_edge", At("forest_edge")),
                    ("ford", At("river")),
                    ("waterfall", At("waterfall")),
                    ("hermit_cave", Door("door_hermit")),
                    ("camp", At("camp")),
                    ("border_stone", At("border_stone")),
                    ("ridge", At("ridge")),
                    ("village_gate_south", new Vector3(0, 0, -76)),
                    ("village_gate_north", new Vector3(0, 0, 92)),
                };
                var n = 0;

                foreach (var (name, at) in places)
                {
                    n++;
                    // Loaded first and settled, as in the big world below: measured 20 frames after the teleport, the
                    // valley's places counted the streaming's hitches (6–10 fps on 2026-11-22, against 44–59 far off).
                    Streamer.Instance?.LoadNow(at);
                    Game.Hero.Teleport(Game.Ground(at) + Vector3.up * 0.2f);
                    Game.Rig.Follow(Game.Hero, 0);
                    yield return Settle();
                    yield return Measure(90);
                    Shot(level, n, name);
                    Note(string.Format("q{0} {1,-18} at ({2:0},{3:0},{4:0}) {5}", level, name, at.x, at.y, at.z, measured));
                    Strays(level, name);
                    Census(level, name);
                    yield return Frames(2);
                }

                // The big world: the town's streets and market, the other settlements, the far places.
                if (WorldMode.Big)
                {
                    var big = new List<(string name, Vector3 at)>
                    {
                        ("town_market", new Vector3(0, 0, -104)),
                        ("town_street_east", new Vector3(180, 0, 10)),
                        ("town_outskirts", new Vector3(-300, 0, 120)),
                    };

                    foreach (var id in new[] { "bai_village", "xiong_village", "willow", "trade_post", "bandit_fort" })
                    {
                        var settlement = Regions.Settlement(id);

                        if (settlement != null)
                        {
                            big.Add((id, new Vector3(settlement.At.X, 0, settlement.At.Z - 12)));
                        }
                    }

                    foreach (var id in new[] { "peak", "great_tree", "tomb", "marsh" })
                    {
                        var place = Regions.Place(id);

                        if (place != null)
                        {
                            big.Add((id, new Vector3(place.At.X, 0, place.At.Z - place.Radius - 6)));
                        }
                    }

                    foreach (var (name, at) in big)
                    {
                        n++;
                        Streamer.Instance?.LoadNow(at);
                        Game.Hero.Teleport(Game.Ground(at) + Vector3.up * 0.2f);
                        Game.Rig.Follow(Game.Hero, 0);
                        yield return Settle();
                        yield return Measure(90);
                        Shot(level, n, name);
                        Note(string.Format("q{0} {1,-18} at ({2:0},{3:0}) {4}", level, name, at.x, at.z, measured));
                        Strays(level, name);
                        Census(level, name);

                        // The town and its people counted while standing in it (ROADMAP 13: the old log counted them at
                        // the end of the tour, far off at the marsh — «0 raised, 0 drawn far», «0 townsfolk shown»).
                        if (name == "town_market")
                        {
                            foreach (var town in Engine.FindAll<Town>())
                            {
                                Note("q" + level + " in town: " + town.Count());
                            }

                            foreach (var folk in Engine.FindAll<Townsfolk>())
                            {
                                Note("q" + level + " in town: " + folk.Count());
                            }
                        }
                    }

                    // The valley again, warmed up: the first stops are measured while the town's far cells are still
                    // being merged (a cell a frame) and the woods' grounds worked out.
                    foreach (var (name, at) in new[] { ("village", new Vector3(0, 0, -16)), ("grove", At("grove")), ("border_stone", At("border_stone")) })
                    {
                        n++;
                        Streamer.Instance?.LoadNow(at);
                        Game.Hero.Teleport(Game.Ground(at) + Vector3.up * 0.2f);
                        Game.Rig.Follow(Game.Hero, 0);
                        yield return Settle();
                        yield return new WaitForSecondsRealtime(4);
                        yield return Measure(90);
                        Shot(level, n, name + "_again");
                        Note(string.Format("q{0} {1,-18} again {2}", level, name, measured));
                        Strays(level, name + " again");
                        Census(level, name + " again");
                    }

                    foreach (var town in Engine.FindAll<Town>())
                    {
                        Note("q" + level + " after the tour: " + town.Count());
                    }

                    Note("q" + level + " governor detail " + Governor.Detail.ToString("0.00"));
                    Note("q" + level + " " + Forest.Count());

                    foreach (var grass in Engine.FindAll<GrassField>())
                    {
                        Note("q" + level + " " + grass.Count());
                    }

                    foreach (var folk in Engine.FindAll<Townsfolk>())
                    {
                        Note("q" + level + " after the tour: " + folk.Count());
                    }

                    // The immortal aperture: in, a Gu lent, wolves called, a killer move tried, out.
                    Aperture.Enter();
                    yield return new WaitForSecondsRealtime(2);
                    Shot(level, 40, "aperture");
                    Game.Session.SandboxTryMove("moon_on_wind");
                    Aperture.Instance?.Call("wolf", 3);
                    Game.Ui.Show(Ui.Page.Sandbox);
                    yield return Frames(15);
                    Shot(level, 41, "page_Sandbox");
                    Game.Ui.Show(Ui.Page.Moves);
                    yield return Frames(15);
                    Shot(level, 42, "page_Moves");
                    Game.Ui.Show(Ui.Page.None);
                    yield return new WaitForSecondsRealtime(1.5f);
                    Shot(level, 43, "aperture_wolves");
                    Aperture.Leave();
                    yield return new WaitForSecondsRealtime(2);
                    Note("q" + level + " aperture: in and out, " + (Game.Session.InSandbox ? "STILL INSIDE" : "back"));
                }

                // A wolf beside the hero.
                Game.Hero.Teleport(Game.Ground(At("forest_edge")) + Vector3.up * 0.2f);
                Game.Rig.Follow(Game.Hero, 0);
                yield return Frames(30);
                var p = Game.Hero.transform.position;
                Enemy.Spawn(Bestiary.Get("wolf"), p + Game.Hero.transform.forward * 5f, Game.Hero.transform.eulerAngles.y + 180, "autotest");
                yield return new WaitForSecondsRealtime(0.5f);
                Shot(level, 50, "wolf_a");
                yield return new WaitForSecondsRealtime(1.5f);
                Shot(level, 51, "wolf_b");
                Game.Hero.Teleport(Game.Ground(new Vector3(0, 0, -16)) + Vector3.up * 0.2f);
                yield return Frames(10);

                var pages = new[] { Ui.Page.Aperture, Ui.Page.Status, Ui.Page.Moves, Ui.Page.Codex, Ui.Page.Clans, Ui.Page.Bag, Ui.Page.Journal, Ui.Page.Map, Ui.Page.Shop, Ui.Page.Fusion, Ui.Page.Spring, Ui.Page.Pause, Ui.Page.Settings, Ui.Page.Help, Ui.Page.Title, Ui.Page.NewPath, Ui.Page.NewHero, Ui.Page.Slots, Ui.Page.About, Ui.Page.FirstRun };
                n = 60;

                foreach (var page in pages)
                {
                    Game.Ui.Show(page);
                    yield return Frames(15);
                    Shot(level, n++, "page_" + page);
                    yield return Frames(3);
                }

                Game.Ui.Show(Ui.Page.None);
                Note("q" + level + " done");
            }

            Note("ALL DONE, errors logged: " + (errors.Length > 0 ? "yes" : "none"));
            yield return Frames(5);
            Application.Quit();
        }

        static Vector3 At(string place)
        {
            foreach (var p in Valley.Places)
            {
                if (p.Id == place)
                {
                    return new Vector3(p.At.X, 0, p.At.Z);
                }
            }

            throw new Exception("no place " + place);
        }

        static Vector3 Door(string id)
        {
            var door = Valley.Thing(id);

            return new Vector3(door.To.X, 0, door.To.Z);
        }

        static IEnumerator Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                yield return null;
            }
        }

        /// <summary>After a teleport: 40 frames and at least a second and a half, so what streams in has come.</summary>
        static IEnumerator Settle()
        {
            var until = Time.realtimeSinceStartup + 1.5f;
            yield return Frames(40);

            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
            }
        }

        static string measured;

        /// <summary>
        /// `count` frames into `measured`: the average fps, the median frame's fps, the worst frame; the median main
        /// thread and GPU times (which of the two holds the frame back) and the process's memory.
        /// </summary>
        static IEnumerator Measure(int count)
        {
            var times = new float[count];
            var cpu = new List<double>();
            var gpu = new List<double>();
            var timing = new FrameTiming[1];
            var start = Time.realtimeSinceStartup;
            var last = start;

            for (var i = 0; i < count; i++)
            {
                yield return null;
                var now = Time.realtimeSinceStartup;
                times[i] = now - last;
                last = now;
                FrameTimingManager.CaptureFrameTimings();

                if (FrameTimingManager.GetLatestTimings(1, timing) > 0)
                {
                    cpu.Add(timing[0].cpuMainThreadFrameTime);
                    gpu.Add(timing[0].gpuFrameTime);
                }
            }

            var total = last - start;
            Array.Sort(times);
            cpu.Sort();
            gpu.Sort();
            // Unity's own reserve (the process's working set reads 0 in the player).
            var memory = UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / (1024 * 1024);
            measured = string.Format("fps {0:0.0} median {1:0.0} worst {2:0} ms · main {3:0.0} ms gpu {4:0.0} ms · {5} MB",
                count / total, 1 / times[count / 2], times[count - 1] * 1000,
                cpu.Count > 0 ? cpu[cpu.Count / 2] : -1, gpu.Count > 0 ? gpu[gpu.Count / 2] : -1, memory);
        }

        /// <summary>
        /// Meshes near the hero with a triangle longer than 120 m on an edge: on 2026-11-22 flat sand-coloured slivers
        /// cut across the sky at the border stone and the market. Each is noted with its path, so it can be found.
        /// </summary>
        static void Strays(int level, string place)
        {
            var hero = Game.Hero.transform.position;

            foreach (var filter in Engine.FindAll<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                var renderer = filter.GetComponent<Renderer>();

                // The sky and the far land are long on purpose (the far land is cut away round the hero by its shader).
                if (mesh == null || !mesh.isReadable || renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                    mesh.name == "Far land" || mesh.name == "Sky")
                {
                    continue;
                }

                if ((renderer.bounds.ClosestPoint(hero) - hero).sqrMagnitude > 400f * 400f)
                {
                    continue;
                }

                var vertices = mesh.vertices;
                var triangles = mesh.triangles;
                var scale = filter.transform.lossyScale;
                var most = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                var longest = 0f;

                for (var i = 0; i + 2 < triangles.Length; i += 3)
                {
                    Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
                    longest = Mathf.Max(longest, (a - b).sqrMagnitude, (b - c).sqrMagnitude, (c - a).sqrMagnitude);
                }

                longest = Mathf.Sqrt(longest) * most;

                if (longest > 120f || float.IsNaN(longest))
                {
                    var path = filter.name;

                    for (var up = filter.transform.parent; up != null; up = up.parent)
                    {
                        path = up.name + "/" + path;
                    }

                    Note(string.Format("q{0} {1}: long triangle {2:0} m in {3} (mesh {4}, {5} verts, bounds {6:0}×{7:0}×{8:0})", level, place, longest, path,
                        mesh.name, vertices.Length, renderer.bounds.size.x, renderer.bounds.size.y, renderer.bounds.size.z));
                }
            }
        }

        /// <summary>
        /// What stands about at a place (2026-11-22: the border stone took 70–105 ms of the main thread in the build at
        /// the end of a tour but 34 ms in the editor fresh — something gathers): living beasts and fighters, people,
        /// renderers, lights, particles; and what is held in memory, by kind. (The render counters read 0 in a release player.)
        /// </summary>
        static void Census(int level, string place)
        {
            var enemies = Engine.FindAll<Enemy>();
            var awake = 0;
            var hero = Game.Hero.transform.position;

            foreach (var enemy in enemies)
            {
                if ((enemy.transform.position - hero).sqrMagnitude < 120 * 120)
                {
                    awake++;
                }
            }

            var particles = 0;

            foreach (var system in Engine.FindAll<ParticleSystem>())
            {
                if (system.isPlaying)
                {
                    particles++;
                }
            }

            Note(string.Format("q{0} {1}: {2} enemies ({3} within 120 m), {4} npcs, {5} renderers, {6} lights, {7} particle systems playing, {8} colliders",
                level, place, enemies.Length, awake, Engine.FindAll<Npc>().Length, Engine.FindAll<Renderer>().Length, Engine.FindAll<Light>().Length, particles,
                Engine.FindAll<Collider>().Length));

            // What is held in memory, by kind (2026-11-22: the process grew ~400 MB every 30 s of the tour, 1.5 → 6.9 GB).
            long meshVertices = 0;
            var meshes = Resources.FindObjectsOfTypeAll<Mesh>();

            foreach (var mesh in meshes)
            {
                meshVertices += mesh.vertexCount;
            }

            long texels = 0;
            var textures = Resources.FindObjectsOfTypeAll<Texture2D>();

            foreach (var texture in textures)
            {
                texels += (long)texture.width * texture.height;
            }

            var renderTextures = Resources.FindObjectsOfTypeAll<RenderTexture>();
            long rtTexels = 0;

            foreach (var texture in renderTextures)
            {
                rtTexels += (long)texture.width * texture.height;
            }

            Note(string.Format("q{0} {1}: held {2} meshes ({3}k vertices), {4} textures ({5} Mpx), {6} render textures ({7} Mpx), {8} materials, {9} game objects, {10} terrain data, managed {11} MB",
                level, place, meshes.Length, meshVertices / 1000, textures.Length, texels / 1000000, renderTextures.Length, rtTexels / 1000000,
                Resources.FindObjectsOfTypeAll<Material>().Length, Resources.FindObjectsOfTypeAll<GameObject>().Length,
                Resources.FindObjectsOfTypeAll<TerrainData>().Length, GC.GetTotalMemory(false) / (1024 * 1024)));
        }

        static void Shot(int level, int n, string name) =>
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, "q" + level + "_" + n.ToString("00") + "_" + name + ".png"));
    }
}

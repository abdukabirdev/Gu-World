using System.Collections;
using GuWorld.Actors;
using GuWorld.Core;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;
using GuWorld.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GuWorld.World
{
    /// <summary>
    /// The game as it is now: the bare mountain and nothing else — no houses, no people, no beasts to fight, no story.
    /// It opens straight on the mountain (<see cref="Massif"/>), lets one walk or fly over it, turn the weather and the
    /// hour, and try the living ground, trees and stones with a few plain forces. The old game is started with `-oldworld`.
    /// </summary>
    public sealed class EmptyMap : MonoBehaviour
    {
        public static EmptyMap Instance { get; private set; }

        /// <summary>Places worth a look: where one stands, which way one looks (degrees from north, up).</summary>
        public static readonly (string name, float x, float z, float turn, float up)[] Spots =
        {
            ("Великий водопад", -2280, 8040, 223, 18), ("Склон Гу Юэ", 248, 1144, 269, 25), ("Клёны", -269, 5013, 15, 4), ("Склон Бай", -2640, 8470, 151, 8),
            ("Чёрный порог", 559, 46, 219, -20), ("Чёрное болото", 5398, 5790, 62, -4), ("Приток у подножия", 7649, 1011, 173, -4), ("Река Жёлтого Дракона", -11604, -10832, 155, -4),
            ("Ивы у ручья", -2723, 6374, 60, -3), ("Подножие Сюн", 3592, -9296, 314, 18), ("Водопад на Тенистом ручье", -10095, -4803, 301, -13), ("Водопад на Орлином ручье", 11908, -1262, 117, -20),
            ("Вершина", -3040, 1080, 135, -8), ("Равнина под горами", -7895, 6972, 142, 12),
            ("Волчье логово", -9183.4f, 3705.4f, 51, 14), ("Северное логово", -11225.9f, 1196.6f, 62, 12), ("Южное логово", -7295.8f, -3811.8f, 26, 2),
        };

        readonly struct Force
        {
            public readonly string Name;
            public readonly ImpactKind Kind;
            public readonly float Power, Radius;
            /// <summary>It goes the way one looks, not down into the ground.</summary>
            public readonly bool Along;

            public Force(string name, ImpactKind kind, float power, float radius, bool along)
            {
                Name = name;
                Kind = kind;
                Power = power;
                Radius = radius;
                Along = along;
            }
        }

        static readonly Force[] forces =
        {
            new Force("Рубка", ImpactKind.Cut, 14, 1.2f, true), new Force("Удар", ImpactKind.Blow, 40, 1.2f, true), new Force("Взрыв", ImpactKind.Blast, 18, 3, false),
            new Force("Огонь", ImpactKind.Fire, 6, 1.7f, false), new Force("Вода", ImpactKind.Water, 8, 2.6f, false), new Force("Мороз", ImpactKind.Cold, 12, 4, false),
            new Force("Молния", ImpactKind.Lightning, 8, 2.4f, false), new Force("Ветер", ImpactKind.Wind, 14, 9, true),
        };

        static readonly (Key key, Sky sky)[] skies = { (Key.Digit1, Sky.Clear), (Key.Digit2, Sky.Cloudy), (Key.Digit3, Sky.Rain), (Key.Digit4, Sky.Storm), (Key.Digit5, Sky.Fog), (Key.Digit6, Sky.Snow) };

        /// <summary>Where the blow comes from: as one looks; from above; from below; from every side at once.</summary>
        static readonly (Side side, string name)[] sides = { (Side.Level, "прямо"), (Side.Above, "сверху"), (Side.Below, "снизу"), (Side.Round, "со всех сторон") };

        int force, side, spot;
        float bolt = 6;
        bool shown = true;
        float wait;
        Canvas canvas;
        Text where, air, help, said;
        Graphic veil;
        Counters counters;
        float saidFor;
        Image dot;
        /// <summary>Everything stands and one may walk.</summary>
        public bool Ready { get; private set; }

        public static void Make(Transform parent)
        {
            var made = new GameObject("Empty map");
            made.transform.SetParent(parent, false);
            Instance = made.AddComponent<EmptyMap>();
            Instance.StartCoroutine(Instance.Starting());
        }

        // ------------------------------------------------------------------ Loading

        IEnumerator Starting()
        {
            var began = Time.realtimeSinceStartup;
            Game.Ui.Loading("Гора Цинмао");
            Game.Ui.LoadingProgress(0.03f, "Рельеф");
            yield return null;
            yield return null;
            Game.Enter(new Session(Session.NewGame("Гость", Beginnings.Reference, null, 1)));

            // The engine opens files on this thread only; they are unpacked on others.
            foreach (var name in Massif.Files)
            {
                var file = Resources.Load<TextAsset>("Mountain/" + name);

                if (file == null)
                {
                    Debug.LogError("GU World: the mountain's file " + name + " is missing");
                    Game.Ui.LoadingProgress(0, "Нет файла горы: " + name);
                    yield break;
                }

                Massif.Hold(name, file.bytes);
                Resources.UnloadAsset(file);
            }

            var cards = Resources.Load<TextAsset>("Mountain/cards").bytes;
            MountainScene.Work work = null;
            var making = System.Threading.Tasks.Task.Run(() =>
            {
                Core.Gen.Flora.Cards.Read(cards);
                var made = WorldPlan.Get();
                work = MountainScene.Prepare();

                return made;
            });

            while (!making.IsCompleted)
            {
                Game.Ui.LoadingProgress(0.05f + 0.25f * (1 - Mathf.Exp(-(Time.realtimeSinceStartup - began) / 3)), "Рельеф, реки, скалы");
                yield return null;
            }

            if (making.Exception != null)
            {
                Debug.LogError("GU World: the mountain could not be made: " + making.Exception);
                Game.Ui.LoadingProgress(0, "Гора не собралась, подробности в журнале ошибок");
                yield break;
            }

            var plan = making.Result;
            Debug.Log("GU World: " + plan.Report());
            Ground.Plan = plan;
            var world = new GameObject("World").transform;
            var start = Spots[0];
            Streamer.Make(world, plan);
            Game.Ui.LoadingProgress(0.32f, "Дальние склоны");
            yield return null;
            var scene = MountainScene.Make(world, plan, work);
            Game.Rig.transform.SetPositionAndRotation(new Vector3(start.x, Massif.Smooth(start.x, start.z) + 2, start.z), Quaternion.Euler(-start.up, start.turn, 0));
            yield return null;

            while (scene.Fit(16) > 0)
            {
                yield return null;
            }

            Game.Ui.LoadingProgress(0.45f, "Лес, камни");
            Forest.Make(world, plan);
            FarWoods.Make(world, plan);
            yield return null;
            GrassField.Make(world, plan);
            LivingField.Make(world, plan);
            Governor.Make(world);
            WeatherFx.Make(world);
            Atmosphere.Forced = Sky.Clear;
            Seasons.Open();
            Atmosphere.Settle();
            var walker = Wanderer.Make(world);
            Build();
            yield return Stand(start, share => Game.Ui.LoadingProgress(0.5f + 0.48f * share, share < 0.5f ? "Земля и лес" : "Трава и листва"));
            Game.Ui.LoadingProgress(1, "Готово");
            Debug.Log($"GU World: the empty map stood after {Time.realtimeSinceStartup - began:0.0} s; {Forest.Count()}");
            Game.Play(true);
            yield return null;
            Game.Ui.Show(Ui.Page.None);
            Ready = true;
        }

        /// <summary>Stands the wanderer at a place and waits until the ground, the woods and the far slopes are there.</summary>
        public IEnumerator Stand((string name, float x, float z, float turn, float up) at, System.Action<float> tell = null)
        {
            var walker = Wanderer.Instance;
            walker.Held = true;
            var foot = new Vector3(at.x, Ground.Plan.Land.Height(at.x, at.z) + 0.1f, at.z);

            // Not into a tree or a stone: the nearest free step beside it.
            for (var i = 1; i < 40 && Taken(foot); i++)
            {
                var way = Quaternion.Euler(0, i * 137.5f, 0) * Vector3.forward * (0.5f * Mathf.Sqrt(i) + 0.5f);
                foot = new Vector3(at.x + way.x, Ground.Plan.Land.Height(at.x + way.x, at.z + way.z) + 0.1f, at.z + way.z);
            }

            walker.Stand(foot, at.turn, -at.up);
            Streamer.Instance.Call(foot);
            var began = Time.realtimeSinceStartup;
            var most = 1f;

            while (Time.realtimeSinceStartup - began < 60)
            {
                yield return null;
                var left = Streamer.Instance.Missing * 40 + Forest.Missing + FarWoods.Waiting + MountainScene.Waiting;
                most = Mathf.Max(most, left);
                tell?.Invoke(1 - left / most);

                if (left == 0 && Time.realtimeSinceStartup - began > 1)
                {
                    break;
                }
            }

            foot.y = Ground.SampleHeight(foot) + 0.05f;
            walker.Stand(foot, at.turn, -at.up);
            walker.Held = false;
        }

        static bool Taken(Vector3 foot)
        {
            int cx = Mathf.FloorToInt(foot.x / Scatter.CellSize), cz = Mathf.FloorToInt(foot.z / Scatter.CellSize);

            foreach (var thing in Ground.Plan.Scatter.Cell(cx, cz))
            {
                var room = thing.Kind == Strewn.Tree ? 1.3f : thing.Kind == Strewn.Boulder ? thing.Scale * 0.6f + 0.4f : 1;

                if (new Vector2(thing.At.X - foot.x, thing.At.Z - foot.z).sqrMagnitude < room * room)
                {
                    return true;
                }
            }

            return false;
        }

        // ------------------------------------------------------------------ The lines over the picture

        void Build()
        {
            canvas = UiKit.Canvas("Empty map", 5);
            canvas.transform.SetParent(transform, false);
            veil = Veil(canvas.transform, 0, 760, 318);
            where = UiKit.Label("", canvas.transform, 26, UiKit.GoldText).Shadowed();
            where.rectTransform.TopLeft(36, 30, 900, 36);
            air = UiKit.Label("", canvas.transform, 22, UiKit.Text).Shadowed();
            air.rectTransform.TopLeft(36, 64, 900, 32);
            help = UiKit.Label("", canvas.transform, 19, UiKit.Text2, TextAnchor.UpperLeft).Shadowed();
            help.rectTransform.TopLeft(36, 104, 760, 300);
            help.lineSpacing = 1.15f;
            said = UiKit.Label("", canvas.transform, 24, UiKit.Text, TextAnchor.LowerCenter).Shadowed();
            said.rectTransform.anchorMin = said.rectTransform.anchorMax = new Vector2(0.5f, 0);
            said.rectTransform.pivot = new Vector2(0.5f, 0);
            said.rectTransform.anchoredPosition = new Vector2(0, 120);
            said.rectTransform.sizeDelta = new Vector2(1200, 40);
            dot = UiKit.Image("Dot", canvas.transform, new Color(1, 1, 1, 0.75f), UiKit.Plain);
            dot.rectTransform.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4, 4));
            dot.raycastTarget = false;
            counters = Counters.Make(canvas.transform);
            Tell();
        }

        /// <summary>A dark glass in the upper corner (0 left, 1 right): pale letters are then read over bright clouds and snow too.</summary>
        public static Graphic Veil(Transform parent, int side, float width, float height)
        {
            var veil = UiKit.Image("Veil", parent, new Color(0.03f, 0.04f, 0.07f, 0.42f), UiKit.Rounded);
            veil.rectTransform.anchorMin = veil.rectTransform.anchorMax = veil.rectTransform.pivot = new Vector2(side, 1);
            veil.rectTransform.anchoredPosition = new Vector2(side == 0 ? 18 : -18, -18);
            veil.rectTransform.sizeDelta = new Vector2(width, height);

            return veil;
        }

        /// <summary>A line at the foot of the screen for a few seconds.</summary>
        public void Say(string line)
        {
            if (said != null)
            {
                said.text = line;
                saidFor = 3.2f;
            }
        }

        void Tell()
        {
            var hour = Atmosphere.Hour;
            var at = Game.Focus;
            var (warmth, damp) = Seasons.At(Seasons.SpotAt(at));
            var deep = Seasons.Deep(at) * 100;
            where.text = $"{Climate.Name(Seasons.Season)}, {(int)(Seasons.D % Climate.Quarter) + 1}-й день · {(int)hour:00}:{(int)(hour % 1 * 60):00} · {Sky_(warmth)}";
            air.text = $"{Degrees(warmth)} · влажность {damp * 100:0} % · высота {at.y:0} м · X {at.x:0}, Z {at.z:0}{(deep >= 1 ? $" · снег {deep:0} см" : "")}";
            help.text = "WASD — идти · Shift — бежать · Пробел — прыжок · F — полёт\n" +
                        "1–6 — погода: ясно, облачно, дождь, гроза, туман, снег · 0 — сама\n" +
                        "G — другое время года · T — на час вперёд · N — другое место\n" +
                        $"Левая кнопка — сила: {forces[force].Name} · Q, E — другая\n" +
                        $"R — откуда бить: {sides[side].name}\n" +
                        $"V — что грузить: {(Gaze.Only ? "перед глазами" : "круг")} · C — счётчики\n" +
                        "H — убрать подсказки · Esc — меню";
        }

        static string Degrees(float warmth)
        {
            var whole = Mathf.RoundToInt(warmth);

            return whole > 0 ? $"+{whole} °C" : whole < 0 ? $"−{-whole} °C" : "0 °C";
        }

        /// <summary>What the sky does here: the same cloud gives rain below and snow above.</summary>
        static string Sky_(float warmth) =>
            Atmosphere.Sky == Sky.Snow && Atmosphere.Whole == Sky.Storm ? "Метель" : Climate.FallsAt(Atmosphere.Sky, warmth) == Falls.Sleet ? "Дождь со снегом" : Weather.Name(Atmosphere.Sky);

        /// <summary>Loads only what is before the eyes, or all round; the two ways are compared by their numbers, so these are shown.</summary>
        public void Watch(bool only, bool numbers)
        {
            Gaze.Set(only);
            counters.Show(numbers);
        }

        public void Hide(bool all)
        {
            if (canvas != null)
            {
                canvas.enabled = !all;
            }
        }

        // ------------------------------------------------------------------ Every frame

        void Update()
        {
            if (!Ready || !Game.Playing || Game.Session == null)
            {
                return;
            }

            canvas.gameObject.SetActive(!Game.Busy);
            saidFor -= Time.unscaledDeltaTime;
            said.color = new Color(1, 1, 1, Mathf.Clamp01(saidFor / 0.8f));

            if (Game.Frozen)
            {
                return;
            }

            // The rules keep the clock: the living world grows back by its days.
            Game.Session.SetClock(Atmosphere.Hour);
            Game.Session.SetSky(Atmosphere.Sky);
            wait -= Time.deltaTime;

            if (wait <= 0 && shown)
            {
                wait = 0.5f;
                Tell();
            }

            Storm();

            if (Game.Busy || CameraRig.Photo.HasValue)
            {
                return;
            }

            foreach (var (key, sky) in skies)
            {
                if (Keys.Down(key))
                {
                    Atmosphere.Forced = sky;
                    Game.Say("Погода: " + Weather.Name(sky).ToLowerInvariant());
                }
            }

            if (Keys.Down(Key.Digit0))
            {
                Atmosphere.Forced = null;
                Game.Say("Погода меняется сама");
            }

            if (Keys.Down(Key.T))
            {
                Atmosphere.Pass(Keys.Shift ? 23 : 1);
            }

            if (Keys.Down(Key.G))
            {
                Seasons.Next();
                Game.Say(Climate.Name(Seasons.Season));
                wait = 0;
            }

            if (Keys.Down(Key.H))
            {
                shown = !shown;
                where.enabled = air.enabled = help.enabled = veil.enabled = shown;
            }

            if (Keys.Down(Key.V))
            {
                Watch(!Gaze.Only, true);
                Game.Say(Gaze.Only ? "Грузится только то, что перед глазами, и круг под ногами" : "Грузится весь круг вокруг тебя");
                wait = 0;
            }

            if (Keys.Down(Key.C))
            {
                counters.Show(!counters.Shown);
            }

            if (Keys.Down(Key.Q) || Keys.Down(Key.E))
            {
                force = (force + (Keys.Down(Key.E) ? 1 : forces.Length - 1)) % forces.Length;
                Game.Say("Сила: " + forces[force].Name);
                wait = 0;
            }

            if (Keys.Down(Key.R))
            {
                side = (side + 1) % sides.Length;
                Game.Say("Бить " + sides[side].name);
                wait = 0;
            }

            if (Keys.Down(Key.N) && !Wanderer.Instance.Held)
            {
                spot = (spot + 1) % Spots.Length;
                Game.Say(Spots[spot].name);
                StartCoroutine(Stand(Spots[spot]));
            }

            if (Keys.LeftDown && !Wanderer.Instance.Held)
            {
                Strike(forces[force], Game.Rig.transform.position, Game.Rig.transform.forward, sides[side].side);
            }
        }

        /// <summary>In a thunderstorm lightning looks for the tallest thing about: now a far tree, now one close by, which splits and may burn.</summary>
        void Storm()
        {
            if (Atmosphere.Sky != Sky.Storm || Atmosphere.Gloom < 0.6f)
            {
                return;
            }

            bolt -= Time.deltaTime;

            if (bolt > 0)
            {
                return;
            }

            bolt = Random.Range(5f, 16f);
            var close = Random.value < 0.3f;
            var way = Random.insideUnitCircle.normalized * (close ? Random.Range(16f, 45f) : Random.Range(150f, 900f));
            var at = Game.Focus + new Vector3(way.x, 0, way.y);
            at.y = Ground.HeightAt(at.x, at.z);
            var tall = 0f;

            if (close)
            {
                var near = new System.Collections.Generic.List<Forest.Stand>();
                Forest.Near(at, 14, true, near);

                foreach (var tree in near)
                {
                    if (tree.Height > tall)
                    {
                        tall = tree.Height;
                        at = tree.At;
                    }
                }
            }

            Lightning.Strike(at + Vector3.up * (close ? 130 : 480) + new Vector3(Random.Range(-30f, 30f), 0, Random.Range(-30f, 30f)), at + Vector3.up * tall, tall > 1 ? at : (Vector3?)null);
            Atmosphere.Lighten();

            if (close)
            {
                LivingField.Strike(new Impact(ImpactKind.Lightning, 9, LivingField.To(at + Vector3.up * tall * 0.97f), LivingField.To(Vector3.down), 2.4f));
            }
        }

        /// <summary>The left button's own strike with the force of a kind, from any eye (the autotest strikes as the player does). False: it met nothing.</summary>
        public bool Shoot(ImpactKind kind, Vector3 eye, Vector3 way, Side from = Side.Level)
        {
            foreach (var one in forces)
            {
                if (one.Kind == kind)
                {
                    return Strike(one, eye, way, from);
                }
            }

            return false;
        }

        bool Strike(in Force with, Vector3 eye, Vector3 way, Side from)
        {
            var far = 70f;
            var solid = Physics.Raycast(eye + way * 0.4f, way, out var hit, far, ~0, QueryTriggerInteraction.Ignore);
            far = solid ? hit.distance + 0.4f : far;
            // Water has none either: what is thrown into a river strikes its face, not its bed.
            var wet = LivingField.WaterOn(eye, way, ref far);
            // Bushes have no solids: the look is held against their shapes.
            var bush = Forest.ShrubOn(eye, way, ref far, out var shrub);
            // So have the thin boughs and their leaves.
            var limb = LivingField.LimbOn(eye, way, ref far, out var on);
            bush &= !limb;
            // A blade is wide, so is a gust: it meets the trunk it passes, not only what one looks at.
            var wide = from != Side.Level ? 0 : with.Kind == ImpactKind.Cut ? 0.9f : with.Kind == ImpactKind.Wind ? 1.5f : with.Kind == ImpactKind.Blow ? 0.45f : 0;
            var trunk = wide > 0 && LivingField.TrunkOn(eye, way, wide, ref far, out on);
            limb |= trunk;
            bush &= !trunk;

            wet &= !bush && !limb;

            if (!solid && !bush && !limb && !wet)
            {
                return false;
            }

            var at = limb ? on : bush || wet ? eye + way * far : hit.point;
            var under = Ground.SampleHeight(at);
            var level = Vector3.ProjectOnPlane(way, Vector3.up);
            level = level.sqrMagnitude > 0.01f ? level.normalized : Vector3.forward;
            var goes = with.Along ? (with.Kind == ImpactKind.Cut ? new Vector3(way.x, way.y * 0.3f, way.z) : way).normalized : Vector3.down;

            if (with.Kind == ImpactKind.Water)
            {
                // A jet comes as it was thrown, and runs on that way.
                goes = (level + Vector3.down * Mathf.Clamp(-way.y / Mathf.Max(0.3f, new Vector2(way.x, way.z).magnitude), 0.35f, 3)).normalized;
            }

            if (with.Kind == ImpactKind.Blast && from == Side.Level && at.y > under + 0.6f)
            {
                // It goes off at a trunk's side, not over it.
                goes = level;
            }

            if (bush && !with.Along)
            {
                // Fire, water, cold, a blast take the bush from its foot.
                at.y = Mathf.Min(at.y, under + shrub.Height * 0.3f);
            }

            switch (from)
            {
                case Side.Above:
                    goes = (Vector3.down + level * 0.12f).normalized;
                    break;
                case Side.Below:
                    goes = (Vector3.up + level * 0.25f).normalized;
                    // It comes out of the ground under what one looks at.
                    at.y = at.y < under + 4 ? under + 0.05f : at.y;
                    break;
            }

            if (with.Kind == ImpactKind.Lightning)
            {
                if (from != Side.Below && LivingField.TreeAt(at, out var tree))
                {
                    // Of a tree it strikes the very top, and runs down the trunk.
                    var aside = Vector3.ProjectOnPlane(eye - tree.At, Vector3.up).normalized * (tree.Radius + 0.05f);
                    at = tree.At + tree.Turn * Vector3.up * tree.Height * 0.97f;
                    Lightning.Strike(at + Vector3.up * 110 + way * 12, at, tree.At + aside);
                }
                else
                {
                    Lightning.Strike(at + Vector3.up * 110 + way * 12, at);
                }

                Atmosphere.Lighten();
            }

            var blow = new Impact(with.Kind, with.Power, LivingField.To(at), LivingField.To(goes), with.Radius) { Round = from == Side.Round };

            if (with.Kind == ImpactKind.Cut && from != Side.Level && from != Side.Round)
            {
                // A chop: the edge lies along the look, so the halves fall to the right and the left.
                blow.Edge = LivingField.To(level);
            }

            var low = at.y < under + 0.6f || !with.Along || wet;
            var shake = with.Kind == ImpactKind.Blast ? 0.4f : 0.1f;
            // One sees what one strikes with; it does its work when it is there.
            Shots.Send(blow, eye, way, () =>
            {
                LivingField.Strike(blow, low);
                Game.Shake(shake);
            });

            return true;
        }
    }
}

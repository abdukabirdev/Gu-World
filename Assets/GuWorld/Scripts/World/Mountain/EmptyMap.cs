using System.Collections;
using GuWorld.Actors;
using GuWorld.Core;
using GuWorld.Core.Gen;
using GuWorld.Core.Living;
using GuWorld.UI;
using UnityEngine;
using UnityEngine.InputSystem;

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

        static readonly Key[] digits = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0 };

        float bolt = 6, wheel;
        bool hidden;
        /// <summary>What lies over the picture.</summary>
        public Face Face { get; private set; }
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
            var first = Landmarks.All[0];
            var start = (first.Name, first.Stand.x, first.Stand.z, first.Stand.turn, first.Stand.up);
            MapPicture.Begin(plan);
            Streamer.Make(world, plan);
            Game.Ui.LoadingProgress(0.32f, "Дальние склоны");
            yield return null;
            var scene = MountainScene.Make(world, plan, work);
            Game.Rig.transform.SetPositionAndRotation(new Vector3(first.Stand.x, Massif.Smooth(first.Stand.x, first.Stand.z) + 2, first.Stand.z), Quaternion.Euler(-first.Stand.up, first.Stand.turn, 0));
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
            Depths.Make(world);
            Hollows.Make(world);
            Wanderer.Make(world);
            Lens.Make(world);
            WhiteMan.Make(world);
            Face = Face.Make(transform);
            Face.Shown = false;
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
                var left = Streamer.Instance.Missing * 40 + Forest.Missing + FarWoods.Waiting + MountainScene.Waiting + (Hollows.Ready(foot) ? 0 : 20);
                most = Mathf.Max(most, left);
                tell?.Invoke(1 - left / most);

                if (left == 0 && Time.realtimeSinceStartup - began > 1)
                {
                    break;
                }
            }

            // Over deep water one is set down on its face.
            foot.y = Mathf.Max(Ground.SampleHeight(foot), LivingField.Top(foot.x, foot.z) - 1.4f) + 0.05f;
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

        /// <summary>Takes the wanderer to another part of the mountain: paper over the picture while it is made there, then its name comes up by itself.</summary>
        public void Travel(float x, float z, float turn, float up, string name)
        {
            if (Ready && !Wanderer.Instance.Held)
            {
                StartCoroutine(Travelling((name, x, z, turn, up)));
            }
        }

        IEnumerator Travelling((string name, float x, float z, float turn, float up) to)
        {
            var walker = Wanderer.Instance;
            walker.Held = true;
            Face.Cover(to.name ?? "", 0);

            while (!Face.Covered)
            {
                yield return null;
            }

            walker.Fly(false);
            yield return Stand(to, share => Face.Cover(null, share));
            Face.Cover(null, -1);
        }

        /// <summary>The land, the woods, the stones and the water as they were before anything was done to them.</summary>
        public static void Renew()
        {
            LivingField.Renew();
            Game.Say("Земля и лес снова целы");
        }

        // ------------------------------------------------------------------ The lines over the picture

        /// <summary>A line at the foot of the screen for a few seconds.</summary>
        public void Say(string line) => Face?.Say(line);

        /// <summary>Loads only what is before the eyes, or all round; the two ways are compared by their numbers, so these are shown.</summary>
        public void Watch(bool only, bool numbers)
        {
            Gaze.Set(only);
            Face.Numbers.Show(numbers);
        }

        public void Hide(bool all) => hidden = all;

        // ------------------------------------------------------------------ Every frame

        void Update()
        {
            if (!Ready || !Game.Playing || Game.Session == null)
            {
                return;
            }

            var beside = Game.Ui.Beside;
            Face.Shown = !hidden && (!Game.Busy || beside);

            if (Game.Frozen)
            {
                return;
            }

            // The rules keep the clock: the living world grows back by its days.
            Game.Session.SetClock(Atmosphere.Hour);
            Game.Session.SetSky(Atmosphere.Sky);
            Storm();

            if (Game.Busy && !beside || CameraRig.Photo.HasValue)
            {
                return;
            }

            Chosen(beside);

            if (Keys.LeftDown && !Wanderer.Instance.Held && !(beside && (Ui.Pointed || Wanderer.Instance.Turning)))
            {
                var (eye, way) = Hand.Look;

                if (WhiteMan.Self)
                {
                    (eye, way) = WhiteMan.Instance.Aims(eye, way);
                    WhiteMan.Casts(way);
                }

                Hand.Throw(eye, way);
            }

            if (Keys.Down(Key.V))
            {
                var aside = !WhiteMan.Self;
                WhiteMan.Become(aside);
                Face.Used("V");
                Say(aside ? "Вид со стороны" : "Своими глазами");
            }

            if (Keys.Down(Key.B))
            {
                var comes = !WhiteMan.Beside;
                WhiteMan.Call(comes);
                Face.Used("B");
                Say(comes ? "Белый человек рядом" : "Белый человек ушёл");
            }

            if (Keys.Down(Key.T))
            {
                Atmosphere.Pass(Keys.Shift ? 24 : 1);
            }

            if (Keys.Down(Key.G))
            {
                Seasons.Next();
                Say(Climate.Name(Seasons.Season));
            }

            if (Keys.Down(Key.H))
            {
                Face.Strip(!Face.Bare);
                Face.Used("H");
            }
        }

        /// <summary>Which force is in the hand, from where it strikes, how a blade lies.</summary>
        void Chosen(bool beside)
        {
            for (var i = 0; i < digits.Length; i++)
            {
                if (Keys.Down(digits[i]) && !Game.Ui.SheetLays(i))
                {
                    Hand.Take(Hand.Slots[i]);
                    Face.Used("1–0, колесо");
                }
            }

            if (!beside && !Wanderer.Instance.Flying)
            {
                // A wheel turns by notches, a touch pad by hairs: a slot goes by when a whole notch has come together.
                wheel += Mathf.Clamp(Keys.Scroll, -1, 1);

                if (Mathf.Abs(wheel) >= 0.99f)
                {
                    Hand.Turn(wheel > 0 ? -1 : 1);
                    Face.Used("1–0, колесо");
                    wheel = 0;
                }
            }

            if (Keys.Down(Key.Q) || Keys.Down(Key.E))
            {
                Hand.Take(Hand.Force + (Keys.Down(Key.E) ? 1 : -1));
            }

            if (Keys.Down(Key.R))
            {
                Hand.From(Hand.Side_ + 1);
                Say("Бить " + Hand.Sides[Hand.Side_].name);
            }

            if (Keys.RightDown && !beside)
            {
                Hand.Lean(Hand.Tilt + 1);

                if (Hand.Kind.Spell != Spell.Blade)
                {
                    Say("Лезвие " + Hand.Tilts[Hand.Tilt].name);
                }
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
        public bool Shoot(Spell spell, Vector3 eye, Vector3 way, Side from = Side.Level, float roll = 0) => Casting.Cast(Casting.Of(spell), eye, way, from, roll);
    }
}

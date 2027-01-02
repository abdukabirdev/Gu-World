using System.Collections.Generic;
using GuWorld.Actors;
using GuWorld.Core;
using GuWorld.Core.Living;
using GuWorld.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GuWorld.UI
{
    /// <summary>
    /// What lies over the bare mountain all the time, and no more than that: the hour and the sky, the round map, the ten slots of
    /// forces, a line that is said, the name of a place when one comes into it. Letters and small things only; nothing of it takes
    /// the mouse. Everything that is to be set is on the sheet (<see cref="Ui"/>, Tab).
    /// </summary>
    public sealed class Face : MonoBehaviour
    {
        const float SlotSide = 58, SlotGap = 7, MapSide = 212;

        sealed class Slot
        {
            public RectTransform Whole;
            public Image Ring, Icon;
            public Text Number;
            public int Force = -1;
            /// <summary>How far it is raised; where it stands along the row.</summary>
            public float Up, Home;
        }

        sealed class Dot
        {
            public Landmark Of;
            public RectTransform At;
            public Image Face;
        }

        Canvas canvas;
        RectTransform all, hints, aim;
        Text hour, day, sky, high, held, how, does, title, about, aimed, said;
        CanvasGroup toast, place, veil;
        Image line, arrow, dotIn, dotOut;
        RawImage map;
        Slot[] slots;
        /// <summary>How far the slots have stepped aside before the sheet, 0–1.</summary>
        float aside;
        /// <summary>What is written over the slots.</summary>
        RectTransform[] over;
        readonly List<Dot> dots = new List<Dot>();
        Text veilName;
        RectTransform veilFill;
        Counters counters;
        float saidFor, doesFor, tells, mapHalf = 320, placeFor = -1, sameFor, veilShare;
        string hinted = "";
        Landmark here, shown;
        readonly Dictionary<Landmark, float> seen = new Dictionary<Landmark, float>();
        /// <summary>Everything but what is told of a place put away (H).</summary>
        public bool Bare { get; private set; }

        public static Face Make(Transform parent)
        {
            var canvas = UiKit.Canvas("Face", 5);
            canvas.transform.SetParent(parent, false);
            var face = canvas.gameObject.AddComponent<Face>();
            face.canvas = canvas;
            Object.Destroy(canvas.GetComponent<GraphicRaycaster>());
            face.Build();

            return face;
        }

        public bool Shown
        {
            get => canvas.enabled;
            set => canvas.enabled = value;
        }

        public Counters Numbers => counters;

        // ------------------------------------------------------------------ Built

        void Build()
        {
            place = UiKit.Rect("Place", canvas.transform).gameObject.AddComponent<CanvasGroup>();
            ((RectTransform)place.transform).Fill();
            title = Paper.Over("", place.transform, 84, 0, TextAnchor.MiddleCenter);
            title.font = UiKit.Display;
            title.rectTransform.At(new Vector2(0.5f, 0.70f), Vector2.zero, new Vector2(1500, 100));
            line = UiKit.Image("Line", place.transform, new Color(1, 1, 1, 0.85f), UiKit.FadeBoth);
            line.rectTransform.At(new Vector2(0.5f, 0.70f), new Vector2(0, -58), new Vector2(320, 1.5f));
            about = Paper.Over("", place.transform, 22, 1, TextAnchor.MiddleCenter);
            about.rectTransform.At(new Vector2(0.5f, 0.70f), new Vector2(0, -84), new Vector2(1200, 32));
            place.alpha = 0;

            all = UiKit.Rect("All", canvas.transform);
            all.Fill();

            // The hour, the day, the sky.
            hour = Paper.Over("", all, 46, 2);
            hour.rectTransform.TopLeft(34, 22, 300, 54);
            day = Paper.Over("", all, 20, 1);
            day.rectTransform.TopLeft(36, 76, 600, 27);
            sky = Paper.Over("", all, 20, 1);
            sky.rectTransform.TopLeft(36, 103, 700, 27);
            counters = Counters.Make(all);

            Map();
            Slots();

            // Where one aims: white, with a dark edge so that it is seen on snow.
            dotOut = UiKit.Image("Dot's edge", all, new Color(0.03f, 0.07f, 0.08f, 0.45f), UiKit.Disc);
            dotOut.rectTransform.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(8, 8));
            dotIn = UiKit.Image("Dot", all, Color.white, UiKit.Disc);
            dotIn.rectTransform.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4.6f, 4.6f));

            var (card, face) = Paper.Card("Aim", all, 12, 0.92f);
            aim = card;
            aim.anchorMin = aim.anchorMax = new Vector2(0.5f, 0.5f);
            aim.pivot = new Vector2(0, 1);
            aim.anchoredPosition = new Vector2(26, -20);
            aimed = Paper.Words("", face.transform, 16, Paper.Ink, 0, TextAnchor.UpperLeft);
            aimed.rectTransform.Place(Vector2.zero, Vector2.one, 14, 8, 14, 9);
            aimed.lineSpacing = 1.15f;
            aim.gameObject.SetActive(false);

            // What is said.
            var (pill, back) = Paper.Card("Said", all, 20, 0.96f);
            pill.anchorMin = pill.anchorMax = pill.pivot = new Vector2(0.5f, 0);
            pill.anchoredPosition = new Vector2(0, 188);
            toast = pill.gameObject.AddComponent<CanvasGroup>();
            toast.alpha = 0;
            said = Paper.Words("", back.transform, 18, Paper.Ink, 1, TextAnchor.MiddleCenter);
            said.rectTransform.Fill();
            said.horizontalOverflow = HorizontalWrapMode.Overflow;

            hints = UiKit.Rect("Hints", all);
            hints.BottomLeft(34, 30, 400, 300);
            Veil();
            Hand.Changed += Taken;
            Taken();
            doesFor = 0;
        }

        void OnDestroy() => Hand.Changed -= Taken;

        void Map()
        {
            var at = UiKit.Rect("Map", all);
            at.TopRight(30, 28, MapSide, MapSide);
            var shadow = UiKit.Image("Shadow", at, new Color(0.05f, 0.09f, 0.10f, 0.36f), Paper.Round((int)MapSide / 2, 22));
            shadow.rectTransform.Place(Vector2.zero, Vector2.one, -21, -27, -21, -15);
            // Until it is drawn there is paper.
            var under = UiKit.Image("Paper", at, Paper.Mist, UiKit.Disc);
            under.rectTransform.Fill(1);
            map = MapPicture.Frame("Picture", at, 1, 0.045f);
            map.rectTransform.Fill();

            foreach (var one in Landmarks.All)
            {
                var ring = UiKit.Image(one.Name, at, Color.white, UiKit.Disc);
                ring.rectTransform.sizeDelta = new Vector2(15, 15);
                var own = UiKit.Image("Own", ring.transform, Landmarks.Colour(one.Kind), UiKit.Disc);
                own.rectTransform.Fill(2.5f);
                dots.Add(new Dot { Of = one, At = ring.rectTransform, Face = own });
                ring.gameObject.SetActive(false);
            }

            arrow = UiKit.Icon("heading", at, 34, Color.white);
            arrow.rectTransform.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(34, 34));
            UiKit.Icon("heading", arrow.transform, 23, Paper.Jade).rectTransform.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(23, 23));
            var north = UiKit.Image("North", at, Paper.Snow, UiKit.Disc);
            north.rectTransform.At(new Vector2(0.5f, 1), new Vector2(0, -5), new Vector2(27, 27));
            var sign = Paper.Words("С", north.transform, 15, Paper.Ink, 2, TextAnchor.MiddleCenter);
            sign.rectTransform.Fill();
            high = Paper.Over("", all, 18, 1, TextAnchor.UpperCenter);
            high.rectTransform.TopRight(-20, 28 + MapSide + 12, MapSide + 100, 60);
            high.lineSpacing = 1.1f;
        }

        void Slots()
        {
            slots = new Slot[Hand.Many + 1];
            var wide = Hand.Many * SlotSide + (Hand.Many - 1) * SlotGap;

            for (var i = 0; i <= Hand.Many; i++)
            {
                var slot = new Slot { Whole = UiKit.Rect("Slot " + (i + 1), all) };
                slot.Whole.anchorMin = slot.Whole.anchorMax = slot.Whole.pivot = new Vector2(0.5f, 0);
                // The eleventh stands apart: what is in the hand and in no slot.
                slot.Home = -wide / 2 + SlotSide / 2 + i * (SlotSide + SlotGap) + (i == Hand.Many ? 14 : 0);
                slot.Whole.anchoredPosition = new Vector2(slot.Home, 28);
                slot.Whole.sizeDelta = new Vector2(SlotSide, SlotSide);
                var shadow = UiKit.Image("Shadow", slot.Whole, new Color(0.05f, 0.09f, 0.10f, 0.30f), Paper.Round(14, 12));
                shadow.rectTransform.Place(Vector2.zero, Vector2.one, -11, -14, -11, -8);
                slot.Ring = Paper.Sheet("Ring", slot.Whole, Color.white, 17);
                slot.Ring.rectTransform.Fill(-3.5f);
                var face = Paper.Sheet("Face", slot.Whole, UiKit.A(Paper.Snow, 0.95f), 14);
                face.rectTransform.Fill();
                slot.Icon = UiKit.Icon("force Blade", slot.Whole, 33, Paper.Ink);
                slot.Icon.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(2, -2), new Vector2(33, 33));
                slot.Number = Paper.Words(i == Hand.Many ? "" : ((i + 1) % 10).ToString(), slot.Whole, 13, Paper.Fog, 1, TextAnchor.UpperLeft);
                slot.Number.rectTransform.Fill();
                slot.Number.rectTransform.offsetMin = new Vector2(7, 0);
                slot.Number.rectTransform.offsetMax = new Vector2(0, -4);
                slots[i] = slot;
            }

            held = Paper.Over("", all, 23, 2, TextAnchor.MiddleCenter);
            held.rectTransform.At(new Vector2(0.5f, 0), new Vector2(0, 118), new Vector2(900, 30));
            how = Paper.Over("", all, 17, 1, TextAnchor.MiddleCenter);
            how.rectTransform.At(new Vector2(0.5f, 0), new Vector2(0, 144), new Vector2(900, 24));
            does = Paper.Over("", all, 17, 1, TextAnchor.MiddleCenter);
            does.rectTransform.At(new Vector2(0.5f, 0), new Vector2(0, 168), new Vector2(1100, 24));
        }

        void Veil()
        {
            var rect = UiKit.Rect("Veil", canvas.transform);
            rect.Fill();
            veil = rect.gameObject.AddComponent<CanvasGroup>();
            var ranges = UiKit.Rect("Ranges", rect).gameObject.AddComponent<RawImage>();
            ranges.texture = Paper.Ranges;
            ranges.raycastTarget = false;
            ranges.rectTransform.Fill();
            veilName = Paper.Words("", rect, 84, Paper.Ink);
            veilName.font = UiKit.Display;
            veilName.horizontalOverflow = HorizontalWrapMode.Overflow;
            veilName.rectTransform.TopLeft(110, 124, 1500, 100);
            var track = Paper.Sheet("Track", rect, UiKit.A(Paper.Ink, 0.16f), 2);
            track.rectTransform.TopLeft(116, 244, 560, 4);
            var fill = Paper.Sheet("Fill", track.transform, Paper.Jade, 2);
            veilFill = fill.rectTransform;
            veilFill.Place(Vector2.zero, new Vector2(0, 1));
            veil.alpha = 0;
            rect.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ Told

        /// <summary>A line for a few seconds.</summary>
        public void Say(string words)
        {
            said.text = words;
            ((RectTransform)toast.transform).sizeDelta = new Vector2(said.preferredWidth + 44, 42);
            saidFor = 3.2f;
        }

        public void Strip(bool bare)
        {
            Bare = bare;
            all.gameObject.SetActive(!bare);
        }

        /// <summary>White over everything while a far place is made: its name, and how much of it stands. Less than nothing: away with it.</summary>
        public void Cover(string name, float share)
        {
            if (share >= 0 && !veil.gameObject.activeSelf)
            {
                veil.gameObject.SetActive(true);
                veil.alpha = 0;
                veilShare = 0;
                veilName.text = name;
            }

            veilShare = share;
        }

        public bool Covered => veil.gameObject.activeSelf && veil.alpha > 0.99f;

        void Taken()
        {
            var own = Hand.Slots;
            var at = Hand.Slot;

            for (var i = 0; i < slots.Length; i++)
            {
                var force = i < Hand.Many ? own[i] : Hand.Force;
                var slot = slots[i];
                slot.Whole.gameObject.SetActive(i < Hand.Many || at < 0);

                if (slot.Force != force)
                {
                    slot.Force = force;
                    slot.Icon.sprite = Icons.Get(Hand.Sign(Casting.All[force].Spell));
                    slot.Icon.color = Paper.Deep(Casting.All[force].Colour);
                }
            }

            var kind = Casting.All[Hand.Force];

            if (held.text != kind.Name)
            {
                held.text = kind.Name;
                does.text = kind.Does;
                doesFor = 3.6f;
            }

            var words = new List<string>();

            if (Hand.Sided(kind.Spell) && Hand.Side_ != 0)
            {
                words.Add("бьёт " + Hand.Sides[Hand.Side_].name);
            }

            if (kind.Spell == Spell.Blade)
            {
                words.Add("лезвие " + Hand.Tilts[Hand.Tilt].name);
            }

            if (!Mathf.Approximately(Hand.Power, 1))
            {
                words.Add("мощь ×" + Paper.Number(Hand.Power));
            }

            if (!Mathf.Approximately(Hand.Size, 1))
            {
                words.Add("размер ×" + Paper.Number(Hand.Size));
            }

            how.text = string.Join(", ", words);
        }

        static string Degrees(float warmth)
        {
            var whole = Mathf.RoundToInt(warmth);

            return whole > 0 ? $"+{whole} °C" : whole < 0 ? $"−{-whole} °C" : "0 °C";
        }

        /// <summary>What the sky does here: the same cloud gives rain below and snow above.</summary>
        static string SkyName(float warmth) =>
            Atmosphere.Sky == Sky.Snow && Atmosphere.Whole == Sky.Storm ? "Метель" : Climate.FallsAt(Atmosphere.Sky, warmth) == Falls.Sleet ? "Дождь со снегом" : Weather.Name(Atmosphere.Sky);

        public static string Clock(float at) => $"{(int)at:00}:{(int)(at % 1 * 60):00}";

        void Tell()
        {
            var at = Game.Focus;
            var (warmth, _) = Seasons.At(Seasons.SpotAt(at));
            var deep = Seasons.Deep(at) * 100;
            hour.text = Clock(Atmosphere.Hour);
            day.text = $"{Climate.Name(Seasons.Season)}, {(int)(Seasons.D % Climate.Quarter) + 1}-й день";
            sky.text = $"{SkyName(warmth)}, {Degrees(warmth)}{(deep >= 1 ? $", снега {deep:0} см" : "")}";
            var walker = Wanderer.Instance;
            high.text = $"Высота {at.y:0} м" + (walker != null && walker.Flying ? $"\nПолёт {walker.Flight:0} м/с" : "");
            Hints(walker);
        }

        // ------------------------------------------------------------------ Keys one may need here

        static readonly HashSet<string> used = new HashSet<string>();

        /// <summary>A key has been found: it is not told of any more till the game is opened again.</summary>
        public static void Used(string key) => used.Add(key);

        void Hints(Wanderer walker)
        {
            var now = new List<(string key, string words)>();

            void May(string key, string words)
            {
                if (!used.Contains(key))
                {
                    now.Add((key, words));
                }
            }

            if (Prefs.Hints && walker != null)
            {
                May("Tab", "силы, погода, проверка, настройки");
                May("M", "карта и перенос");
                May("F", "полёт");

                if (walker.Flying)
                {
                    May("Колесо", "скорость полёта");
                    May("Пробел, Ctrl", "выше, ниже");
                }
                else if (Depths.Under)
                {
                    May("Пробел, Ctrl", "вверх, вглубь");
                }
                else if (walker.Afloat)
                {
                    May("Ctrl", "нырнуть");
                }
                else
                {
                    May("1–0, колесо", "выбрать силу");
                }

                May("V", "вид со стороны");
                May("B", "позвать белого человека");
                May("H", "убрать всё с экрана");
            }

            var told = string.Join("|", now);

            if (told == hinted)
            {
                return;
            }

            hinted = told;

            foreach (Transform child in hints)
            {
                Destroy(child.gameObject);
            }

            for (var i = 0; i < now.Count; i++)
            {
                var row = UiKit.Rect("Hint", hints);
                row.BottomLeft(0, (now.Count - 1 - i) * 35, 400, 28);
                Paper.KeyLine(row, now[i].key, now[i].words);
            }
        }

        // ------------------------------------------------------------------ Every frame

        void Update()
        {
            var dt = Time.unscaledDeltaTime;
            tells -= dt;

            if (!Game.Playing || Game.Session == null)
            {
                return;
            }

            if (tells <= 0)
            {
                tells = 0.25f;
                Tell();
                Aim();
            }

            saidFor -= dt;
            toast.alpha = Mathf.MoveTowards(toast.alpha, saidFor > 0 ? 1 : 0, dt * 5);
            doesFor -= dt;
            does.color = new Color(1, 1, 1, Mathf.Clamp01(doesFor / 0.6f));
            var far = Mathf.Clamp01(doesFor / 0.6f);
            does.GetComponent<Shadow>().effectColor = new Color(0.03f, 0.07f, 0.08f, 0.55f * far);

            // (With the sheet open the last of them lay behind it, and one could not put a force there.)
            aside = Mathf.Lerp(aside, Game.Ui.Open == Ui.Page.Sheet ? 1 : 0, 1 - Mathf.Exp(-14 * dt));
            var shift = Mathf.Min(0, all.rect.width / 2 - Ui.SheetWide - 36 - slots[slots.Length - 1].Home - SlotSide / 2) * aside;

            // What is said over them goes with them, and the place's name stands in the middle of what is still to be seen.
            over ??= new[] { held.rectTransform, how.rectTransform, does.rectTransform, (RectTransform)toast.transform };

            foreach (var one in over)
            {
                one.anchoredPosition = new Vector2(shift, one.anchoredPosition.y);
            }

            ((RectTransform)place.transform).anchoredPosition = new Vector2(-Ui.SheetWide / 2 * aside, 0);

            for (var i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                var on = Hand.Slot == i || i == Hand.Many && Hand.Slot < 0;
                slot.Up = Mathf.Lerp(slot.Up, on ? 1 : 0, 1 - Mathf.Exp(-20 * dt));
                slot.Whole.anchoredPosition = new Vector2(slot.Home + shift, 28 + 7 * slot.Up);
                slot.Whole.localScale = Vector3.one * (1 + 0.10f * slot.Up);
                slot.Ring.color = UiKit.A(slot.Icon.color, slot.Up);
                slot.Number.color = Color.Lerp(Paper.Fog, Paper.Ink, slot.Up);
            }

            Look(dt);
            Place(dt);
            Lift(dt);
        }

        void Look(float dt)
        {
            var walker = Wanderer.Instance;

            if (walker == null || Bare)
            {
                return;
            }

            // The faster and the higher one goes, the farther it shows.
            var at = Game.Focus;
            var up = walker.Flying ? Mathf.Max(0, at.y - Ground.SampleHeight(at)) : 0;
            var want = Mathf.Clamp(320 + up * 2.2f + (walker.Flying ? walker.Flight * 2.5f : 0), 320, 1700);
            mapHalf = Mathf.Lerp(mapHalf, want, 1 - Mathf.Exp(-2.2f * dt));
            MapPicture.Look(map, at.x, at.z, mapHalf);
            arrow.rectTransform.localRotation = Quaternion.Euler(0, 0, -Game.Rig.transform.eulerAngles.y);

            foreach (var dot in dots)
            {
                var off = new Vector2(dot.Of.X - at.x, dot.Of.Z - at.z) / mapHalf;
                var on = off.sqrMagnitude < 0.86f * 0.86f;

                if (dot.At.gameObject.activeSelf != on)
                {
                    dot.At.gameObject.SetActive(on);
                }

                if (on)
                {
                    dot.At.anchorMin = dot.At.anchorMax = new Vector2(0.5f, 0.5f);
                    dot.At.anchoredPosition = off * (MapSide / 2);
                }
            }
        }

        /// <summary>The name of a place comes up when one is in it, not again for two minutes, and not while one flies past.</summary>
        void Place(float dt)
        {
            var now = Landmarks.At(Game.Focus);

            if (now != here)
            {
                here = now;
                sameFor = 0;
            }

            sameFor += dt;

            if (here != null && sameFor > 0.7f && here != shown && !veil.gameObject.activeSelf && (!seen.TryGetValue(here, out var last) || Time.unscaledTime - last > 120))
            {
                shown = here;
                placeFor = 0;
                title.text = here.Name;
                about.text = here.About;
            }

            if (here != null && here == shown)
            {
                seen[here] = Time.unscaledTime;
            }
            else if (here == null && sameFor > 20)
            {
                shown = null;
            }

            if (placeFor < 0)
            {
                return;
            }

            placeFor += dt;
            place.alpha = Mathf.Clamp01(placeFor / 0.8f) * Mathf.Clamp01((4.6f - placeFor) / 1.1f);
            var drawn = 1 - Mathf.Pow(1 - Mathf.Clamp01(placeFor / 1.4f), 3);
            line.rectTransform.sizeDelta = new Vector2(360 * drawn, 1.5f);

            if (placeFor > 4.6f)
            {
                placeFor = -1;
                place.alpha = 0;
            }
        }

        void Lift(float dt)
        {
            if (!veil.gameObject.activeSelf)
            {
                return;
            }

            veil.alpha = Mathf.MoveTowards(veil.alpha, veilShare < 0 ? 0 : 1, dt * (veilShare < 0 ? 2.2f : 6));
            veilFill.anchorMax = new Vector2(Mathf.Lerp(veilFill.anchorMax.x, veilShare < 0 ? 1 : Mathf.Clamp01(veilShare), 1 - Mathf.Exp(-9 * dt)), 1);

            if (veilShare < 0 && veil.alpha <= 0)
            {
                veil.gameObject.SetActive(false);
                veilFill.anchorMax = new Vector2(0, 1);
            }
        }

        /// <summary>What is before the eyes, in a few words beside the dot (asked for on the sheet).</summary>
        void Aim()
        {
            if (!Lens.Aim || Game.Rig == null)
            {
                if (aim.gameObject.activeSelf)
                {
                    aim.gameObject.SetActive(false);
                }

                return;
            }

            aim.gameObject.SetActive(true);
            aimed.text = Lens.Told();
            aim.sizeDelta = new Vector2(Mathf.Max(150, aimed.preferredWidth + 32), aimed.preferredHeight + 19);
        }
    }
}

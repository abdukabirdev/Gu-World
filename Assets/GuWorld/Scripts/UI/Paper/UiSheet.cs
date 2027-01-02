using System;
using System.Collections.Generic;
using System.Linq;
using GuWorld.Actors;
using GuWorld.Core;
using GuWorld.Core.Living;
using GuWorld.Core.Mannequin;
using GuWorld.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GuWorld.UI
{
    /// <summary>
    /// The sheet at the right side of the empty map (Tab): the forces, the sky and the hours, the white figure, what may be looked
    /// at while trying things out, the settings. The world goes on beside it: one walks, turns with the right button held, and the
    /// left button sends the force where the pointer is.
    /// </summary>
    public partial class Ui
    {
        internal const float SheetWide = 640;
        static readonly string[] SheetNames = { "Силы", "Мир", "Человек", "Проверка", "Настройки" };
        static readonly Sky?[] SheetSkies = { null, Sky.Clear, Sky.Cloudy, Sky.Rain, Sky.Storm, Sky.Fog, Sky.Snow };
        static readonly string[] SheetSkyNames = { "сама", "ясно", "облачно", "дождь", "гроза", "туман", "снег" };
        static readonly float[] Paces = { 0.04f, 0.25f, 1, 3 };
        static int sheetAt;
        static float tempo = 1;
        RectTransform sheetPlace, sheetArea;
        PaperButton[] sheetTabs;
        GameObject sheetFoot;
        /// <summary>What is kept true on the open tab, every frame.</summary>
        Action sheetLives;
        /// <summary>The force the pointer is on, on the sheet; −1: none.</summary>
        int sheetPoints = -1;

        /// <summary>The sheet lies at the side and the world goes on.</summary>
        public bool Beside => Open == Page.Sheet;

        /// <summary>How fast everything goes: blasts and falls are best looked at slowly.</summary>
        public static float Tempo
        {
            get => tempo;
            set
            {
                tempo = Mathf.Clamp(value, 0.02f, 4);
                Time.fixedDeltaTime = 0.02f * Mathf.Min(1, tempo);

                if (Time.timeScale > 0)
                {
                    Time.timeScale = tempo;
                }
            }
        }

        /// <summary>Whether the pointer is over the interface and not over the world.</summary>
        public static bool Pointed => EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

        public void Sheet(int tab)
        {
            sheetAt = Mathf.Clamp(tab, 0, SheetNames.Length - 1);

            if (Open == Page.Sheet)
            {
                SheetTurn(sheetAt);
            }
            else
            {
                Show(Page.Sheet);
            }
        }

        void SheetPage()
        {
            var (whole, face) = Paper.Card("Sheet", pageRoot, 22, 0.985f);
            whole.anchorMin = new Vector2(1, 0);
            whole.anchorMax = Vector2.one;
            whole.offsetMin = new Vector2(-SheetWide - 18, 18);
            whole.offsetMax = new Vector2(-18, -18);
            whole.gameObject.AddComponent<PaperSlide>();
            var tabs = UiKit.Rect("Tabs", face.transform).Place(new Vector2(0, 1), Vector2.one, 20, -64, 74, 18);
            sheetTabs = Paper.Choice(tabs, SheetNames, sheetAt, SheetTurn, 16, 46);
            ((RectTransform)tabs.GetChild(0)).Fill();
            var shut = Paper.Button(face.transform, null, Close, "cross", Paper.Fog);
            ((RectTransform)shut.transform).TopRight(18, 18, 46, 46);
            sheetPlace = UiKit.Rect("Place", face.transform).Place(Vector2.zero, Vector2.one, 28, 22, 22, 80);
            sheetArea = null;
            SheetTurn(sheetAt);
        }

        void SheetTurn(int tab)
        {
            sheetAt = tab;
            sheetPoints = -1;
            sheetLives = null;

            for (var i = 0; i < sheetTabs.Length; i++)
            {
                sheetTabs[i].On = i == tab;
            }

            if (sheetArea != null)
            {
                Destroy(sheetArea.gameObject);
            }

            if (sheetFoot != null)
            {
                Destroy(sheetFoot);
            }

            sheetArea = UiKit.Rect("Area", sheetPlace);
            sheetArea.Fill();

            switch (tab)
            {
                case 0: SheetForces(); break;
                case 1: SheetWorld(); break;
                case 2: SheetFigure(); break;
                case 3: SheetTrying(); break;
                default: SheetSettings(); break;
            }

            sheetLives?.Invoke();
        }

        void TickSheet()
        {
            if (Open == Page.Sheet)
            {
                sheetLives?.Invoke();
            }
        }

        /// <summary>A number key with the pointer on a force: it is laid into that slot. False: the key means what it means elsewhere.</summary>
        public bool SheetLays(int slot)
        {
            if (Open != Page.Sheet || sheetPoints < 0)
            {
                return false;
            }

            Hand.Lay(slot, sheetPoints);

            return true;
        }

        // ------------------------------------------------------------------ Parts

        static RectTransform SheetPair(Transform column, float height)
        {
            var line = Paper.Line(column, height, 26);
            line.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = true;

            return line;
        }

        static void SheetNote(Transform column, string words, float height = 24)
        {
            var note = Paper.Words(words, column, 15, Paper.Fog, 0, TextAnchor.UpperLeft);
            note.lineSpacing = 1.12f;
            note.Size(height);
        }

        // ------------------------------------------------------------------ The forces

        void SheetForces()
        {
            var column = Paper.Scroll(sheetArea, 7);
            sheetArea.offsetMin = new Vector2(0, 92);
            var line = SheetPair(column, 52);
            Paper.Slide(line, "Мощь", 0.25f, 3, Hand.Power, v => "×" + Paper.Number(v, 2), v => Hand.Set(Mathf.Round(v * 20) / 20, Hand.Size));
            Paper.Slide(line, "Размер", 0.5f, 2, Hand.Size, v => "×" + Paper.Number(v, 2), v => Hand.Set(Hand.Power, Mathf.Round(v * 20) / 20));
            Paper.Heading("Откуда бьёт (R)", column);
            var sides = Paper.Choice(column, Array.ConvertAll(Hand.Sides, one => one.name), Hand.Side_, Hand.From, 15);
            Paper.Heading("Как летит лезвие (правая кнопка)", column);
            var tilts = Paper.Choice(column, Array.ConvertAll(Hand.Tilts, one => one.name), Hand.Tilt, Hand.Lean, 15);
            Paper.Gap(column, 6);
            var tiles = new List<(int force, PaperButton tile, Text slot)>();

            foreach (var family in Casting.All.Select(one => one.Family).Distinct())
            {
                var row = Paper.Line(column, 76, 7);
                Paper.Words(family, row, 15, Paper.Fog, 1).Size(-1, 74);

                for (var i = 0; i < Casting.All.Length; i++)
                {
                    if (Casting.All[i].Family != family)
                    {
                        continue;
                    }

                    var at = i;
                    var kind = Casting.All[i];
                    var tile = Paper.Tile(row, kind.Name, Hand.Sign(kind.Spell), Paper.Deep(kind.Colour), () => Hand.Take(at));
                    tile.Size(-1, 119);
                    tile.Pointed = on => sheetPoints = on ? at : sheetPoints == at ? -1 : sheetPoints;
                    var slot = Paper.Words("", tile.transform, 13, Paper.Fog, 1, TextAnchor.UpperLeft);
                    slot.rectTransform.Fill();
                    slot.rectTransform.offsetMin = new Vector2(9, 0);
                    slot.rectTransform.offsetMax = new Vector2(0, -6);
                    tiles.Add((i, tile, slot));
                }
            }

            // What it does, always at the foot.
            var foot = Paper.Sheet("Foot", sheetPlace, Paper.Mist, 14);
            sheetFoot = foot.gameObject;
            foot.rectTransform.Place(Vector2.zero, new Vector2(1, 0), 0, 0, 6, -82);
            var name = Paper.Words("", foot.transform, 17, Paper.Ink, 2, TextAnchor.UpperLeft);
            name.rectTransform.Place(Vector2.zero, Vector2.one, 16, 0, 16, 9);
            var does = Paper.Words("", foot.transform, 15, Paper.Fog, 0, TextAnchor.UpperLeft);
            does.rectTransform.Place(Vector2.zero, Vector2.one, 16, 0, 16, 33);
            does.lineSpacing = 1.05f;
            var told = -2;
            sheetLives = () =>
            {
                if (foot == null)
                {
                    return;
                }

                foreach (var (force, tile, slot) in tiles)
                {
                    tile.On = Hand.Force == force;
                    var at = Array.IndexOf(Hand.Slots, force);
                    slot.text = at < 0 ? "" : ((at + 1) % 10).ToString();
                    slot.color = tile.On ? Color.white : Paper.Fog;
                }

                SheetMark(sides, Hand.Side_);
                SheetMark(tilts, Hand.Tilt);
                var now = sheetPoints >= 0 ? sheetPoints : Hand.Force;
                var key = sheetPoints >= 0 ? now + 100 : now;

                if (told != key)
                {
                    told = key;
                    name.text = Casting.All[now].Name;
                    does.text = Casting.All[now].Does + "." + (sheetPoints >= 0 ? " Нажми 1–0, чтобы положить её в слот." : "");
                }
            };
        }

        static void SheetMark(PaperButton[] of, int on)
        {
            for (var i = 0; i < of.Length; i++)
            {
                of[i].On = i == on;
            }
        }

        // ------------------------------------------------------------------ The sky and the hours

        void SheetWorld()
        {
            var column = Paper.Scroll(sheetArea, 8);
            Paper.Heading("Погода", column);
            var row = Paper.Line(column, 76, 6);
            row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = true;
            var skies = new PaperButton[SheetSkies.Length];

            for (var i = 0; i < skies.Length; i++)
            {
                var sky = SheetSkies[i];
                skies[i] = Paper.Tile(row, SheetSkyNames[i], "sky " + (sky.HasValue ? sky.Value.ToString() : "Own"), Paper.Ink, () => Atmosphere.Forced = sky);
            }

            Paper.Gap(column, 4);
            var hour = Paper.Slide(column, "Время суток", 0, 23.98f, Atmosphere.Hour, Face.Clock, v => Atmosphere.Hour = v);
            var number = hour.GetComponentsInChildren<Text>()[1];
            var on = SheetPair(column, 42);
            on.GetComponent<HorizontalLayoutGroup>().spacing = 8;
            Paper.Button(on, "Через час", () => Atmosphere.Pass(1), null, null, 16, 42);
            Paper.Button(on, "Через шесть", () => Atmosphere.Pass(6), null, null, 16, 42);
            Paper.Button(on, "Завтра", () => Atmosphere.Pass(24), null, null, 16, 42);
            Paper.Heading("Время года", column);
            var seasons = Paper.Choice(column, new[] { "Весна", "Лето", "Осень", "Зима" }, (int)Seasons.Season, i => Seasons.Into((Season)i));
            Paper.Heading("Как быстро всё движется", column);
            var pace = Paper.Choice(column, new[] { "Почти стоит", "Медленно", "Обычно", "Втрое быстрее" }, Array.FindIndex(Paces, one => Mathf.Approximately(one, Tempo)), i => Tempo = Paces[i], 15);
            Paper.Gap(column, 8);
            var air = Paper.Words("", column, 17, Paper.Ink, 0, TextAnchor.UpperLeft);
            air.lineSpacing = 1.28f;
            air.Size(112);
            Paper.Gap(column, 4);
            Paper.Button(column, "Вернуть землю и лес, как были", EmptyMap.Renew, null, null, 16, 46);
            SheetNote(column, "Ямы, пни, брёвна, лёд и гарь исчезнут.");
            var next = 0f;
            sheetLives = () =>
            {
                SheetMark(skies, Array.IndexOf(SheetSkies, Atmosphere.Forced));
                SheetMark(seasons, (int)Seasons.Season);
                SheetMark(pace, Array.FindIndex(Paces, one => Mathf.Approximately(one, Tempo)));
                hour.SetValueWithoutNotify(Atmosphere.Hour);
                number.text = Face.Clock(Atmosphere.Hour);

                if (Time.unscaledTime < next)
                {
                    return;
                }

                next = Time.unscaledTime + 0.4f;
                var at = Game.Focus;
                var (warmth, damp) = Seasons.At(Seasons.SpotAt(at));
                var wind = LivingField.Wind;
                air.text = $"Температура {Paper.Number(warmth)} °C\nВлажность {damp * 100:0} %\nВетер {Paper.Number(wind.magnitude)} м/с, дует {Toward(wind)}\nСнег {Seasons.Deep(at) * 100:0} см, день {Seasons.Day}";
            };
        }

        static readonly string[] Ways = { "на север", "на северо-восток", "на восток", "на юго-восток", "на юг", "на юго-запад", "на запад", "на северо-запад" };

        static string Toward(Vector2 way) => Ways[Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(way.x, way.y) * Mathf.Rad2Deg, 360) / 45) % 8];

        // ------------------------------------------------------------------ The white figure

        void SheetFigure()
        {
            var column = Paper.Scroll(sheetArea, 2);
            var beside = Paper.Switch(column, "Белый человек рядом", "Ходит, плавает, падает, мёрзнет и горит (клавиша B)", WhiteMan.Beside, WhiteMan.Call);
            Paper.Switch(column, "Идёт за мной", "Если отстанет далеко, появится рядом", WhiteMan.Follows, on => WhiteMan.Follows = on);
            var shows = Paper.Switch(column, "Показывает всё подряд", "Один трюк за другим, с названиями", WhiteMan.Shows, on => WhiteMan.Shows = on);
            var self = Paper.Switch(column, "Вид со стороны", "Ты сам становишься белым человеком (клавиша V)", WhiteMan.Self, WhiteMan.Become);
            Paper.Gap(column, 6);
            var line = SheetPair(column, 42);
            line.GetComponent<HorizontalLayoutGroup>().spacing = 8;
            Paper.Button(line, "Ко мне", WhiteMan.Nearer, null, null, 16, 42);
            Paper.Button(line, "Упасть", WhiteMan.Drop, null, null, 16, 42);
            Paper.Button(line, "Отмыть", WhiteMan.Clean, null, null, 16, 42);
            Paper.Gap(column, 6);
            Paper.Slide(column, "Скорость трюков", 0.15f, 1.5f, WhiteMan.Pace, v => "×" + Paper.Number(v, 2), v => WhiteMan.Pace = Mathf.Round(v * 20) / 20).Size(50);
            var buttons = new List<(Feat feat, PaperButton button)>();

            foreach (var group in Feats.All.Select(one => one.Group).Distinct())
            {
                Paper.Gap(column, 6);
                Paper.Heading(group, column);
                var some = Feats.All.Where(one => one.Group == group).ToArray();

                for (var i = 0; i < some.Length; i += 2)
                {
                    var pair = SheetPair(column, 44);
                    pair.GetComponent<HorizontalLayoutGroup>().spacing = 6;

                    for (var k = i; k < i + 2; k++)
                    {
                        if (k >= some.Length)
                        {
                            UiKit.Rect("Empty", pair).Size(40);
                            continue;
                        }

                        var one = some[k];
                        buttons.Add((one, Paper.Button(pair, one.Name, () => SheetAsks(one), null, null, 15, 40)));
                    }

                    Paper.Gap(column, 2);
                }
            }

            sheetLives = () =>
            {
                beside.On = WhiteMan.Beside;
                self.On = WhiteMan.Self;
                shows.On = WhiteMan.Shows;

                foreach (var (feat, button) in buttons)
                {
                    button.On = WhiteMan.Now == feat;
                }
            };
        }

        /// <summary>Asked for something while he is not there, he comes first.</summary>
        static void SheetAsks(Feat one)
        {
            if (!WhiteMan.Beside && !WhiteMan.Self)
            {
                WhiteMan.Call(true);
            }

            WhiteMan.Ask(one);
        }

        // ------------------------------------------------------------------ Trying things out

        void SheetTrying()
        {
            var column = Paper.Scroll(sheetArea, 2);
            var numbers = EmptyMap.Instance.Face.Numbers;
            Paper.Heading("Числа", column);
            Paper.Switch(column, "Кадры в секунду", "Слева вверху", Prefs.ShowFps, on =>
            {
                Prefs.ShowFps = on;
                numbers.Show(numbers.Shown);
            });
            Paper.Switch(column, "Нагрузка", "Процессор, видеокарта, память; кадры при этом не ограничены", numbers.Shown, numbers.Show);
            Paper.Switch(column, "Что под прицелом", "Порода, размер, глубина, состояние", Lens.Aim, on => Lens.Aim = on);
            Paper.Heading("Что с чем встречается", column);
            var meets = Meetings.All;

            for (var i = 0; i < meets.Length; i += 2)
            {
                var pair = SheetPair(column, 44);
                pair.GetComponent<HorizontalLayoutGroup>().spacing = 6;

                for (var k = i; k < i + 2 && k < meets.Length; k++)
                {
                    var one = meets[k];
                    Paper.Button(pair, one.Name, () => Meetings.Show(one), null, null, 15, 40);
                }

                Paper.Gap(column, 2);
            }

            Paper.Heading("Линии в мире", column);
            Paper.Switch(column, "Границы тел", "Хитбоксы стволов, брёвен, камней, льда, человека", Lens.Bodies, on => Lens.Bodies = on);
            Paper.Switch(column, "Сетка земли", "Метр на метр; цвет — мокро, горело, замёрзло, истоптано", Lens.Soil, on => Lens.Soil = on);
            Paper.Switch(column, "Размах силы", "Где ударит и как широко то, что в руке", Lens.Reach, on => Lens.Reach = on);
            Paper.Switch(column, "Ветер", "Стрелки: куда и как сильно", Lens.Wind, on => Lens.Wind = on);
            Paper.Switch(column, "Течение", "Стрелки на воде", Lens.Stream, on => Lens.Stream = on);
            Paper.Switch(column, "Ветки и раны деревьев", "Сучья, которые ломаются, и надрезы", Lens.Limbs, on => Lens.Limbs = on);
            Paper.Heading("Как грузится земля", column);
            Paper.Switch(column, "Только то, что перед глазами", "Быстрее, но при повороте лес появляется на глазах", Gaze.Only, Gaze.Set);
            Paper.Switch(column, "Сама убавляет красоту, когда тяжело", "Трава и тени ближе, если кадров мало", Governor.On, on => Governor.On = on);
        }

        // ------------------------------------------------------------------ The settings

        void SheetSettings()
        {
            var column = Paper.Scroll(sheetArea, 6);
            Paper.Heading("Картинка", column);
            Paper.Choice(column, Quality.Names, Quality.Preset, i => Quality.Set(i), 15);
            Paper.Slide(column, "Резкость картинки", 0.5f, 1, Quality.Now.Scale, v => $"{v * 100:0} %", v =>
            {
                var numbers = Quality.Now;
                numbers.Scale = Mathf.Round(v * 20) / 20;
                Quality.Change(numbers);
            });
            Paper.Slide(column, "Угол обзора", 50, 95, Prefs.Fov, v => $"{v:0}°", v =>
            {
                Prefs.Fov = v;
                Game.Rig.Camera.fieldOfView = v;
            });
            Paper.Slide(column, "Яркость", 0.6f, 1.6f, Prefs.Brightness, v => $"{v * 100:0} %", v => Prefs.Brightness = v);
            Paper.Switch(column, "В окне", null, Prefs.WindowMode == 0, on => Prefs.WindowMode = on ? 0 : 1);
            Paper.Switch(column, "Ждать экран (без разрывов картинки)", null, Prefs.VSync, on => Prefs.VSync = on);
            Paper.Heading("Мышь", column);
            Paper.Slide(column, "Скорость взгляда", 0.2f, 3, Prefs.SensitivityX, v => "×" + Paper.Number(v, 2), v => Prefs.SensitivityX = Prefs.SensitivityY = v);
            Paper.Switch(column, "Вверх и вниз наоборот", null, Prefs.InvertY, on => Prefs.InvertY = on);
            Paper.Slide(column, "Качание при ходьбе", 0, 1, Prefs.HeadBob, v => $"{v * 100:0} %", v => Prefs.HeadBob = v);
            Paper.Heading("Звук", column);
            Paper.Slide(column, "Общая громкость", 0, 1, Sound.AudioDirector.Master, v => $"{v * 100:0} %", v => Sound.AudioDirector.SetVolumes(v, Sound.AudioDirector.Effects, Sound.AudioDirector.MusicVolume, Sound.AudioDirector.Beds));
            Paper.Slide(column, "Удары и шаги", 0, 1, Sound.AudioDirector.Effects, v => $"{v * 100:0} %", v => Sound.AudioDirector.SetVolumes(Sound.AudioDirector.Master, v, Sound.AudioDirector.MusicVolume, Sound.AudioDirector.Beds));
            Paper.Slide(column, "Ветер, вода, птицы", 0, 1, Sound.AudioDirector.Beds, v => $"{v * 100:0} %", v => Sound.AudioDirector.SetVolumes(Sound.AudioDirector.Master, Sound.AudioDirector.Effects, Sound.AudioDirector.MusicVolume, v));
            Paper.Slide(column, "Музыка", 0, 1, Sound.AudioDirector.MusicVolume, v => $"{v * 100:0} %", v => Sound.AudioDirector.SetVolumes(Sound.AudioDirector.Master, Sound.AudioDirector.Effects, v, Sound.AudioDirector.Beds));
            Paper.Heading("Клавиши", column);
            Paper.Switch(column, "Подсказки на экране", "Слева внизу, пока клавиша не нажата", Prefs.Hints, on => Prefs.Hints = on);
            Paper.Gap(column, 4);

            foreach (var (key, words) in SheetKeys)
            {
                var line = Paper.Line(column, 29, 0);
                Paper.Words(key, line, 16, Paper.Jade, 1).Size(29, 190);
                Paper.Words(words, line, 16).Size(29, -1, 1);
            }

            Paper.Gap(column, 14);
            Paper.Button(column, "Выйти из игры", Game.Quit, null, null, 16, 46);
        }

        static readonly (string key, string words)[] SheetKeys =
        {
            ("W A S D, Shift", "идти, бежать"), ("Пробел", "прыжок; в полёте и под водой — вверх"), ("Ctrl", "нырнуть; в полёте и под водой — вниз"), ("F", "полёт"),
            ("Колесо", "сила в руке, в полёте — скорость"), ("Левая кнопка", "пустить силу"), ("Правая кнопка", "повернуть лезвие"), ("1–0", "десять слотов"), ("Q, E", "все силы подряд"), ("R", "откуда бить"),
            ("Tab", "эта панель"), ("M", "карта"), ("T, Shift+T", "на час, на день вперёд"), ("G", "другое время года"), ("H", "убрать всё с экрана"), ("Esc", "пауза"),
        };
    }
}

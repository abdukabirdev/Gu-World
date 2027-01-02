using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GuWorld.UI
{
    /// <summary>
    /// The light interface of the bare mountain: white paper, dark ink, one green, each force its own colour. Over the world
    /// there are letters and small things only; a sheet of paper comes from the side when it is asked for, and the world
    /// goes on beside it. Here are its colours, its letters, its buttons, sliders and switches.
    /// </summary>
    public static class Paper
    {
        public static readonly Color Snow = UiKit.Hex(0xF7F9F8), Mist = UiKit.Hex(0xE3EBE9), Shade = UiKit.Hex(0xD3DEDB), Ink = UiKit.Hex(0x1B292B), Fog = UiKit.Hex(0x5C6F72), Jade = UiKit.Hex(0x1F8A70);

        static readonly Dictionary<(int, int), Sprite> rounds = new Dictionary<(int, int), Sprite>();

        /// <summary>A sheet with round corners (units), stretched to any size. `soft`: its edge runs out over so many units, for a shadow.</summary>
        public static Sprite Round(int radius, int soft = 0)
        {
            if (rounds.TryGetValue((radius, soft), out var made) && made != null)
            {
                return made;
            }

            const int fine = 2;
            int r = radius * fine, blur = soft * fine, half = r + blur + 2, side = half * 2;
            var texture = new Texture2D(side, side, TextureFormat.RGBA32, false) { name = "Paper", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var dots = new Color32[side * side];

            for (var y = 0; y < side; y++)
            {
                for (var x = 0; x < side; x++)
                {
                    // From the middle of the square; its straight part is two dots long.
                    float dx = Mathf.Max(0, Mathf.Abs(x + 0.5f - half) - 1), dy = Mathf.Max(0, Mathf.Abs(y + 0.5f - half) - 1);
                    var off = Mathf.Sqrt(dx * dx + dy * dy) - r;
                    var full = blur == 0 ? Mathf.Clamp01(0.5f - off) : Mathf.Pow(Mathf.Clamp01(0.5f - off / (2f * blur)), 2);
                    dots[y * side + x] = new Color32(255, 255, 255, (byte)(full * 255));
                }
            }

            texture.SetPixels32(dots);
            texture.Apply(false, true);
            var edge = half - 1;

            return rounds[(radius, soft)] = Sprite.Create(texture, new Rect(0, 0, side, side), new Vector2(0.5f, 0.5f), 100 * fine, 0, SpriteMeshType.FullRect, new Vector4(edge, edge, edge, edge));
        }

        public static Image Sheet(string name, Transform parent, Color colour, int radius) => UiKit.Image(name, parent, colour, Round(radius));

        /// <summary>A card on the world: its soft shadow, then its face. What lies on it goes into the face.</summary>
        public static (RectTransform whole, Image face) Card(string name, Transform parent, int radius = 20, float alpha = 0.97f)
        {
            var whole = UiKit.Rect(name, parent);
            var shadow = UiKit.Image("Shadow", whole, new Color(0.05f, 0.09f, 0.10f, 0.34f), Round(radius, 26));
            shadow.rectTransform.Place(Vector2.zero, Vector2.one, -24, -32, -24, -16);
            var face = Sheet("Face", whole, UiKit.A(Snow, alpha), radius);
            face.rectTransform.Fill();
            face.raycastTarget = true;

            return (whole, face);
        }

        /// <summary>Letters: 0 plain, 1 somewhat heavier, 2 heavy.</summary>
        public static Text Words(string text, Transform parent, int size, Color? colour = null, int weight = 0, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var words = UiKit.Label(text, parent, size, colour ?? Ink, align);
            words.font = weight == 2 ? UiKit.FontBold : weight == 1 ? UiKit.FontMedium : UiKit.Font;

            return words;
        }

        /// <summary>Letters that lie on the world itself: white, a soft dark round them so that they are read over snow too.</summary>
        public static Text Over(string text, Transform parent, int size, int weight = 1, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var words = Words(text, parent, size, Color.white, weight, align);
            var near = words.gameObject.AddComponent<Shadow>();
            near.effectColor = new Color(0.03f, 0.07f, 0.08f, 0.55f);
            near.effectDistance = new Vector2(0, -1.2f);
            var round = words.gameObject.AddComponent<Outline>();
            round.effectColor = new Color(0.03f, 0.07f, 0.08f, 0.16f);
            round.effectDistance = new Vector2(1.6f, -1.6f);

            return words;
        }

        /// <summary>A column of things, one under another.</summary>
        public static RectTransform Column(Transform parent, float spacing = 8, RectOffset padding = null)
        {
            var column = UiKit.Rect("Column", parent);
            column.Stack<VerticalLayoutGroup>(spacing, padding);

            return column;
        }

        public static RectTransform Line(Transform parent, float height, float spacing = 8)
        {
            var line = UiKit.Rect("Line", parent);
            var group = line.Stack<HorizontalLayoutGroup>(spacing, null, TextAnchor.MiddleLeft);
            group.childForceExpandWidth = false;
            group.childForceExpandHeight = true;
            line.Size(height);

            return line;
        }

        public static void Gap(Transform parent, float height) => UiKit.Rect("Gap", parent).Size(height);

        public static Text Heading(string text, Transform parent)
        {
            var words = Words(text, parent, 15, Fog, 1, TextAnchor.LowerLeft);
            words.Size(30);

            return words;
        }

        /// <summary>A button: words, an icon, or both.</summary>
        public static PaperButton Button(Transform parent, string words, Action click, string icon = null, Color? iconColour = null, int size = 17, float height = 44)
        {
            var face = Sheet("Button", parent, Mist, 12);
            face.raycastTarget = true;
            var button = face.gameObject.AddComponent<PaperButton>();
            button.Face = face;
            button.Click = click;
            var inner = UiKit.Rect("Inner", face.transform);
            inner.Fill();
            var group = inner.Stack<HorizontalLayoutGroup>(10, new RectOffset(14, 14, 0, 0), words == null || icon == null ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft);
            group.childForceExpandWidth = false;
            group.childForceExpandHeight = false;

            if (icon != null)
            {
                button.Icon = UiKit.Icon(icon, inner, 24, iconColour ?? Ink);
                button.Icon.Size(24, 24);
                button.IconColour = iconColour ?? Ink;
            }

            if (words != null)
            {
                button.Words = Words(words, inner, size, Ink, 1, icon == null ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft);
                button.Words.horizontalOverflow = HorizontalWrapMode.Overflow;
                button.Words.Size(height * 0.6f);
            }

            face.Size(height);
            button.Look(true);

            return button;
        }

        /// <summary>What shines over the dark world is pale on paper: the same colour as ink.</summary>
        public static Color Deep(Color colour)
        {
            Color.RGBToHSV(colour, out var hue, out var full, out var light);

            return full < 0.09f ? Color.HSVToRGB(hue, full * 1.6f, 0.42f) : Color.HSVToRGB(hue, Mathf.Clamp(full * 1.7f, 0.5f, 0.9f), Mathf.Min(light, 0.66f));
        }

        /// <summary>A number as it is written in Russian: a comma, and no more places than were asked for.</summary>
        public static string Number(float value, int places = 1) => value.ToString(places == 0 ? "0" : places == 1 ? "0.#" : "0.##", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',').Replace('-', '−');

        /// <summary>A tile: its sign, and under it its name.</summary>
        public static PaperButton Tile(Transform parent, string words, string icon, Color colour, Action click)
        {
            var face = Sheet("Tile", parent, Mist, 12);
            face.raycastTarget = true;
            var button = face.gameObject.AddComponent<PaperButton>();
            (button.Face, button.Click, button.IconColour) = (face, click, colour);
            button.Icon = UiKit.Icon(icon, face.transform, 30, colour);
            button.Icon.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(0, 11), new Vector2(30, 30));
            button.Words = Words(words, face.transform, 14, Ink, 1, TextAnchor.MiddleCenter);
            button.Words.rectTransform.Place(Vector2.zero, new Vector2(1, 0), 0, 7, 0, -27);
            button.Words.horizontalOverflow = HorizontalWrapMode.Overflow;
            button.Look(true);

            return button;
        }

        /// <summary>A key of the keyboard and what it does, on the world itself. Returns how wide it came out.</summary>
        public static float KeyLine(RectTransform line, string key, string words)
        {
            var cap = Sheet("Key", line, UiKit.A(Snow, 0.94f), 7);
            var sign = Words(key, cap.transform, 15, Ink, 1, TextAnchor.MiddleCenter);
            sign.rectTransform.Fill();
            var wide = Mathf.Max(28, sign.preferredWidth + 16);
            cap.rectTransform.At(new Vector2(0, 0.5f), new Vector2(wide / 2, 0), new Vector2(wide, 26));
            var does = Over(words, line, 17, 1);
            does.rectTransform.Place(Vector2.zero, Vector2.one, wide + 10, 0, 0, 0);
            does.horizontalOverflow = HorizontalWrapMode.Overflow;

            return wide + 10 + does.preferredWidth;
        }

        /// <summary>A few things of which one is taken: a rail with a white card under the one that is.</summary>
        public static PaperButton[] Choice(Transform parent, IList<string> names, int chosen, Action<int> pick, int size = 16, float height = 40)
        {
            var rail = Sheet("Choice", parent, Mist, 12);
            rail.Size(height);
            var group = rail.rectTransform.Stack<HorizontalLayoutGroup>(2, new RectOffset(3, 3, 3, 3), TextAnchor.MiddleCenter);
            group.childForceExpandHeight = true;
            var all = new PaperButton[names.Count];

            for (var i = 0; i < names.Count; i++)
            {
                var at = i;
                all[i] = Button(rail.transform, names[i], () =>
                {
                    for (var k = 0; k < all.Length; k++)
                    {
                        all[k].On = k == at;
                    }

                    pick(at);
                }, null, null, size, height - 6);
                all[i].Rail = true;
                all[i].Face.sprite = Round(10);
                all[i].On = i == chosen;
                all[i].Look(true);
            }

            return all;
        }

        /// <summary>A slider with its name over it and its number at the right.</summary>
        public static Slider Slide(Transform parent, string name, float min, float max, float value, Func<float, string> show, Action<float> change)
        {
            var holder = UiKit.Rect("Slide", parent);
            holder.Size(52);
            var title = Words(name, holder, 17);
            title.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0.75f, 1));
            var number = Words(show(value), holder, 17, Jade, 1, TextAnchor.MiddleRight);
            number.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(1, 1));
            var hit = UiKit.Image("Hit", holder, new Color(0, 0, 0, 0));
            hit.rectTransform.Place(Vector2.zero, new Vector2(1, 0.5f));
            hit.raycastTarget = true;
            var track = Sheet("Track", holder, Shade, 2);
            track.rectTransform.Place(new Vector2(0, 0.25f), new Vector2(1, 0.25f), 0, -2, 0, -2);
            var fillArea = UiKit.Rect("Fill area", holder).Place(new Vector2(0, 0.25f), new Vector2(1, 0.25f), 0, -2, 0, -2);
            var fill = Sheet("Fill", fillArea, Jade, 2);
            fill.rectTransform.Fill();
            var handleArea = UiKit.Rect("Handle area", holder).Place(new Vector2(0, 0.25f), new Vector2(1, 0.25f), 9, 0, 9, 0);
            var handle = UiKit.Image("Handle", handleArea, new Color(0.05f, 0.09f, 0.10f, 0.25f), Round(10, 6));
            handle.rectTransform.sizeDelta = new Vector2(32, 32);
            handle.raycastTarget = true;
            var knob = UiKit.Image("Knob", handle.transform, Color.white, UiKit.Disc);
            knob.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(0, 1), new Vector2(20, 20));

            var slider = holder.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = knob;
            slider.transition = Selectable.Transition.None;
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            slider.minValue = min;
            slider.maxValue = max;
            slider.SetValueWithoutNotify(value);
            slider.onValueChanged.AddListener(v =>
            {
                number.text = show(v);
                change(v);
            });

            return slider;
        }

        /// <summary>Something that is on or off: its name, what it does, a switch.</summary>
        public static PaperSwitch Switch(Transform parent, string name, string about, bool on, Action<bool> change)
        {
            var row = Sheet("Switch", parent, UiKit.A(Mist, 0), 12);
            row.raycastTarget = true;
            row.Size(about != null ? 54 : 42);
            var title = Words(name, row.transform, 17, Ink, 1);

            if (about != null)
            {
                title.rectTransform.Place(new Vector2(0, 0.5f), Vector2.one, 8, -2, 70, 4);
                var more = Words(about, row.transform, 14, Fog);
                more.rectTransform.Place(Vector2.zero, new Vector2(1, 0.5f), 8, 4, 70, -2);
            }
            else
            {
                title.rectTransform.Place(Vector2.zero, Vector2.one, 8, 0, 70, 0);
            }

            var rail = Sheet("Rail", row.transform, Shade, 13);
            rail.rectTransform.At(new Vector2(1, 0.5f), new Vector2(-34, 0), new Vector2(46, 26));
            var knob = UiKit.Image("Knob", rail.transform, Color.white, UiKit.Disc);
            knob.rectTransform.At(new Vector2(0, 0.5f), new Vector2(13, 0), new Vector2(20, 20));
            var made = row.gameObject.AddComponent<PaperSwitch>();
            (made.Row, made.Rail, made.Knob, made.On, made.Change) = (row, rail, knob.rectTransform, on, change);
            made.Look(true);

            return made;
        }

        /// <summary>A place whose things are drawn up and down with the wheel when there are more than go in.</summary>
        public static RectTransform Scroll(RectTransform area, float spacing = 8)
        {
            area.gameObject.AddComponent<RectMask2D>();
            var catches = area.gameObject.AddComponent<Image>();
            catches.color = new Color(0, 0, 0, 0);
            var column = Column(area, spacing, new RectOffset(0, 6, 0, 24));
            column.anchorMin = new Vector2(0, 1);
            column.anchorMax = Vector2.one;
            column.pivot = new Vector2(0.5f, 1);
            column.offsetMin = column.offsetMax = Vector2.zero;
            var fits = column.gameObject.AddComponent<ContentSizeFitter>();
            fits.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = area.gameObject.AddComponent<ScrollRect>();
            scroll.content = column;
            scroll.viewport = area;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36;
            scroll.inertia = true;
            scroll.decelerationRate = 0.05f;

            return column;
        }

        static Texture2D ranges;

        /// <summary>Ranges behind one another in the morning mist: what one looks at while the mountain is made.</summary>
        public static Texture2D Ranges
        {
            get
            {
                if (ranges != null)
                {
                    return ranges;
                }

                const int wide = 960, high = 540, rows = 6;
                ranges = new Texture2D(wide, high, TextureFormat.RGBA32, false) { name = "Ranges", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                var dots = new Color32[wide * high];
                Color top = UiKit.Hex(0xF9FAF8), low = UiKit.Hex(0xDDE8E5), far = UiKit.Hex(0xCBDAD8), near = UiKit.Hex(0x4E7A72);

                for (var y = 0; y < high; y++)
                {
                    var sky = (Color32)Color.Lerp(low, top, Mathf.Pow(y / (float)high, 0.7f));

                    for (var x = 0; x < wide; x++)
                    {
                        dots[y * wide + x] = sky;
                    }
                }

                for (var k = 0; k < rows; k++)
                {
                    var t = k / (rows - 1f);
                    var own = Color.Lerp(far, near, Mathf.Pow(t, 1.5f));

                    for (var x = 0; x < wide; x++)
                    {
                        float u = x / (float)wide * (1.6f + 1.1f * t) + k * 7.31f, sum = 0, much = 1;

                        for (var o = 0; o < 6; o++)
                        {
                            var n = Mathf.PerlinNoise(u * (1 << o) * 1.7f + o * 13.7f, k * 3.1f + o * 5.3f);
                            sum += (1 - Mathf.Abs(n * 2 - 1)) * much;
                            much *= 0.47f;
                        }

                        // One peak stands over all the rest, somewhat to the right.
                        var peak = k == 1 ? 0.24f * Mathf.Exp(-Mathf.Pow((x / (float)wide - 0.66f) / 0.13f, 2)) : 0;
                        var line = high * (0.52f - 0.43f * t + peak + 0.13f * (1 - 0.35f * t) * (sum - 1.1f));

                        for (var y = 0; y < high && y < line + 1; y++)
                        {
                            // Each stands with its feet in the mist.
                            var mist = Mathf.Clamp01((line - y) / (high * (0.20f + 0.10f * t)));
                            var colour = Color.Lerp(own, Color.Lerp(own, low, 0.72f), mist * (1 - t * 0.55f));
                            dots[y * wide + x] = Color.Lerp(dots[y * wide + x], colour, Mathf.Clamp01(line - y));
                        }
                    }
                }

                ranges.SetPixels32(dots);
                ranges.Apply(false, true);

                return ranges;
            }
        }
    }

    /// <summary>What comes in from a side, once, when it is made: a quarter of a second, and it lies still.</summary>
    public sealed class PaperSlide : MonoBehaviour
    {
        public Vector2 From = new Vector2(70, 0);
        RectTransform own;
        CanvasGroup whole;
        Vector2 min, max;
        float gone;

        void Start()
        {
            own = (RectTransform)transform;
            (min, max) = (own.offsetMin, own.offsetMax);
            whole = gameObject.AddComponent<CanvasGroup>();
            Lie();
        }

        void Update()
        {
            gone += Time.unscaledDeltaTime / 0.24f;
            Lie();

            if (gone >= 1)
            {
                Destroy(whole);
                Destroy(this);
            }
        }

        void Lie()
        {
            var left = Mathf.Pow(1 - Mathf.Clamp01(gone), 3);
            whole.alpha = 1 - left;
            own.offsetMin = min + From * left;
            own.offsetMax = max + From * left;
        }
    }

    /// <summary>A button of the light interface; also one of a few of which one is taken.</summary>
    public sealed class PaperButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler, IPointerDownHandler, IPointerUpHandler
    {
        public Image Face, Icon;
        public Text Words;
        public Color IconColour;
        /// <summary>One of a rail's: nothing under it until it is taken. Bright: it lies on the world or the map and not on a sheet.</summary>
        public bool Rail, Bright, On;
        public Action Click;
        public Action<bool> Pointed;
        bool over, held;

        public void OnPointerEnter(PointerEventData _)
        {
            over = true;
            UiSound.Hover();
            Pointed?.Invoke(true);
        }

        public void OnPointerExit(PointerEventData _)
        {
            over = held = false;
            Pointed?.Invoke(false);
        }

        public void OnPointerDown(PointerEventData _) => held = true;
        public void OnPointerUp(PointerEventData _) => held = false;

        public void OnPointerClick(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left)
            {
                UiSound.Click();
                Click?.Invoke();
            }
        }

        void OnDisable() => over = held = false;

        void Update() => Look(false);

        /// <param name="now">At once, not in a few frames.</param>
        public void Look(bool now)
        {
            var back = Rail ? On ? Color.white : UiKit.A(Color.white, over ? 0.45f : 0) : On ? Paper.Jade : held ? Color.Lerp(Paper.Shade, Paper.Jade, 0.25f) : over ? Paper.Shade : Bright ? Paper.Snow : Paper.Mist;
            var ink = Rail ? On ? Paper.Jade : over ? Paper.Ink : Paper.Fog : On ? Color.white : Paper.Ink;
            var soon = now ? 1 : 1 - Mathf.Exp(-18 * Time.unscaledDeltaTime);
            Face.color = Color.Lerp(Face.color, back, soon);

            if (Words != null)
            {
                Words.color = Color.Lerp(Words.color, ink, soon);
            }

            if (Icon != null)
            {
                Icon.color = Color.Lerp(Icon.color, On && !Rail ? Color.white : IconColour, soon);
            }
        }
    }

    public sealed class PaperSwitch : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public Image Row, Rail;
        public RectTransform Knob;
        public bool On;
        public Action<bool> Change;
        bool over;

        public void OnPointerEnter(PointerEventData _) => over = true;
        public void OnPointerExit(PointerEventData _) => over = false;

        public void OnPointerClick(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left)
            {
                On = !On;
                UiSound.Click();
                Change?.Invoke(On);
            }
        }

        void OnDisable() => over = false;

        void Update() => Look(false);

        public void Look(bool now)
        {
            var soon = now ? 1 : 1 - Mathf.Exp(-18 * Time.unscaledDeltaTime);
            Row.color = Color.Lerp(Row.color, UiKit.A(Paper.Mist, over ? 0.7f : 0), soon);
            Rail.color = Color.Lerp(Rail.color, On ? Paper.Jade : Paper.Shade, soon);
            Knob.anchoredPosition = Vector2.Lerp(Knob.anchoredPosition, new Vector2(On ? 33 : 13, 0), soon);
        }
    }
}

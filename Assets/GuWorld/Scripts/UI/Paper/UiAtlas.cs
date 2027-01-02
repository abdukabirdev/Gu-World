using System;
using System.Collections.Generic;
using System.Linq;
using GuWorld.Actors;
using GuWorld.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GuWorld.UI
{
    /// <summary>The great map of the empty mountain (M): drawn and brought nearer with the mouse, its places in a list; a press on any of them, or on any spot of it, and one is there.</summary>
    public partial class Ui
    {
        const float AtlasNear = 130, AtlasFar = 16000;
        static Vector2 atlasAt;
        static float atlasHalf = 2600;
        float atlasWant;
        Vector2 atlasHold;
        bool atlasHeld;
        RawImage atlasMap;
        RectTransform atlasLayer, atlasMe, atlasPin, atlasBar;
        Text atlasCoords, atlasLong, atlasWait, atlasPinned;
        Landmark atlasOver;
        readonly List<(Landmark of, RectTransform at, Image ring, Text name)> atlasMarks = new List<(Landmark, RectTransform, Image, Text)>();

        /// <summary>The map over a place, as near as that (the autotest's pictures).</summary>
        public void AtlasAt(float x, float z, float half)
        {
            atlasHalf = half;
            Show(Page.Atlas);
            atlasAt = new Vector2(x, z);
            TickAtlas();
        }

        void AtlasPage()
        {
            var back = UiKit.Image("Back", pageRoot, Paper.Mist, UiKit.Plain);
            back.rectTransform.Fill();
            back.raycastTarget = true;
            atlasMap = MapPicture.Frame("Map", pageRoot, 0, 0);
            atlasMap.rectTransform.Fill();
            atlasWait = Paper.Words("Карта рисуется", pageRoot, 22, Paper.Fog, 1, TextAnchor.MiddleCenter);
            atlasWait.rectTransform.Fill();
            atlasLayer = UiKit.Rect("Layer", pageRoot);
            atlasLayer.Fill();
            var hand = back.gameObject.AddComponent<AtlasHand>();
            hand.Of = this;
            var me = Game.Focus;
            atlasAt = new Vector2(me.x, me.z);
            atlasWant = atlasHalf;
            atlasHeld = false;
            atlasOver = null;
            atlasMarks.Clear();

            foreach (var one in Landmarks.All)
            {
                var to = one;
                var ring = UiKit.Image(one.Name, atlasLayer, Color.white, UiKit.Disc);
                ring.raycastTarget = true;
                ring.rectTransform.sizeDelta = new Vector2(22, 22);
                UiKit.Image("Own", ring.transform, Landmarks.Colour(one.Kind), UiKit.Disc).rectTransform.Fill(3.5f);
                var name = Paper.Words(one.Name, ring.transform, 17, Paper.Ink, 1);
                name.horizontalOverflow = HorizontalWrapMode.Overflow;
                name.rectTransform.At(new Vector2(1, 0.5f), new Vector2(158, 0), new Vector2(300, 24));
                AtlasHalo(name);
                var click = ring.gameObject.AddComponent<PaperSpot>();
                click.Click = () => AtlasGo(to);
                click.Over = on => atlasOver = on ? to : atlasOver == to ? null : atlasOver;
                atlasMarks.Add((one, ring.rectTransform, ring, name));
            }

            atlasMe = UiKit.Icon("heading", atlasLayer, 42, Color.white).rectTransform;
            UiKit.Icon("heading", atlasMe, 29, Paper.Jade).rectTransform.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(29, 29));
            AtlasPinned();
            AtlasList();

            // What is under the pointer, how long a hundred metres are, nearer and farther.
            var (foot, face) = Paper.Card("Foot", pageRoot, 14, 0.95f);
            foot.BottomRight(24, 24, 400, 62);
            atlasCoords = Paper.Words("", face.transform, 15, Paper.Fog);
            atlasCoords.rectTransform.Place(new Vector2(0, 0), new Vector2(1, 0.5f), 18, 4, 10, 0);
            atlasBar = Paper.Sheet("Bar", face.transform, Paper.Ink, 2).rectTransform;
            atlasBar.anchorMin = atlasBar.anchorMax = atlasBar.pivot = new Vector2(0, 0.5f);
            atlasBar.anchoredPosition = new Vector2(18, 13);
            atlasLong = Paper.Words("", face.transform, 15, Paper.Ink, 1);
            atlasLong.rectTransform.Place(new Vector2(0, 0.5f), Vector2.one, 0, 0, 0, 3);
            var near = Paper.Button(pageRoot, null, () => atlasWant = Mathf.Max(AtlasNear, atlasWant / 1.7f), "more", Paper.Ink);
            ((RectTransform)near.transform).BottomRight(24, 152, 50, 50);
            var far = Paper.Button(pageRoot, null, () => atlasWant = Mathf.Min(AtlasFar, atlasWant * 1.7f), "less", Paper.Ink);
            ((RectTransform)far.transform).BottomRight(24, 96, 50, 50);
            var shut = Paper.Button(pageRoot, null, Close, "cross", Paper.Ink);
            ((RectTransform)shut.transform).TopRight(24, 24, 50, 50);

            foreach (var one in new[] { near, far, shut })
            {
                one.Face.sprite = Paper.Round(14);
                one.Bright = true;
                one.Look(true);
            }

            TickAtlas();
        }

        static void AtlasHalo(Text words)
        {
            var halo = words.gameObject.AddComponent<Outline>();
            halo.effectColor = new Color(0.97f, 0.985f, 0.98f, 0.55f);
            halo.effectDistance = new Vector2(1.5f, -1.5f);
            var wide = words.gameObject.AddComponent<Outline>();
            wide.effectColor = new Color(0.97f, 0.985f, 0.98f, 0.22f);
            wide.effectDistance = new Vector2(2.6f, -2.6f);
        }

        void AtlasList()
        {
            var (card, face) = Paper.Card("Places", pageRoot, 20, 0.97f);
            card.anchorMin = Vector2.zero;
            card.anchorMax = new Vector2(0, 1);
            card.offsetMin = new Vector2(24, 24);
            card.offsetMax = new Vector2(24 + 350, -24);
            card.gameObject.AddComponent<PaperSlide>().From = new Vector2(-60, 0);
            var title = Paper.Words("Гора Цинмао", face.transform, 40);
            title.font = UiKit.Display;
            title.rectTransform.TopLeft(26, 18, 310, 48);
            var about = Paper.Words("Щелчок по имени или по точке переносит туда. Щелчок по пустому месту ставит метку, двойной переносит сразу.", face.transform, 14, Paper.Fog, 0, TextAnchor.UpperLeft);
            about.rectTransform.TopLeft(26, 70, 306, 56);
            about.lineSpacing = 1.1f;
            var area = UiKit.Rect("Area", face.transform).Place(Vector2.zero, Vector2.one, 14, 14, 10, 130);
            var column = Paper.Scroll(area, 1);
            Landmark.What? last = null;

            // (A group comes once, in the order of its kinds, however the places were written down.)
            foreach (var one in Landmarks.All.OrderBy(place => place.Kind))
            {
                if (one.Kind != last)
                {
                    last = one.Kind;
                    var heading = Paper.Words(Landmarks.Group(one.Kind), column, 15, Paper.Fog, 1, TextAnchor.LowerLeft);
                    heading.Size(32);
                    heading.rectTransform.offsetMin = Vector2.zero;
                }

                var to = one;
                var row = Paper.Sheet("Row", column, UiKit.A(Paper.Mist, 0), 10);
                row.raycastTarget = true;
                row.Size(35);
                var dot = UiKit.Image("Dot", row.transform, Landmarks.Colour(one.Kind), UiKit.Disc);
                dot.rectTransform.At(new Vector2(0, 0.5f), new Vector2(15, 0), new Vector2(11, 11));
                Paper.Words(one.Name, row.transform, 17, Paper.Ink, 1).rectTransform.Place(Vector2.zero, Vector2.one, 32, 0, 6, 0);
                var spot = row.gameObject.AddComponent<PaperSpot>();
                spot.Lights = row;
                spot.Click = () => AtlasGo(to);
                spot.Over = on => atlasOver = on ? to : atlasOver == to ? null : atlasOver;
            }
        }

        void AtlasPinned()
        {
            atlasPin = UiKit.Rect("Pin", atlasLayer);
            atlasPin.sizeDelta = Vector2.zero;
            var ring = UiKit.Image("Ring", atlasPin, Color.white, UiKit.Disc);
            ring.rectTransform.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(20, 20));
            UiKit.Image("Own", ring.transform, Paper.Ink, UiKit.Disc).rectTransform.Fill(4);
            var (card, face) = Paper.Card("Card", atlasPin, 14, 0.98f);
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
            card.pivot = new Vector2(0.5f, 0);
            card.anchoredPosition = new Vector2(0, 20);
            card.sizeDelta = new Vector2(246, 96);
            atlasPinned = Paper.Words("", face.transform, 15, Paper.Fog, 0, TextAnchor.MiddleCenter);
            atlasPinned.rectTransform.Place(new Vector2(0, 1), Vector2.one, 8, -36, 8, 8);
            var go = Paper.Button(face.transform, "Перенестись сюда", () => AtlasGo(atlasPinAt), null, null, 16, 42);
            ((RectTransform)go.transform).Place(Vector2.zero, new Vector2(1, 0), 10, 10, 10, -52);
            atlasPin.gameObject.SetActive(false);
        }

        Vector2 atlasPinAt;

        static float AtlasHigh(Vector2 at) => Ground.Plan != null ? Ground.Plan.Land.Height(at.x, at.y) : 0;

        static string AtlasTold(Vector2 at) => $"X {Mathf.RoundToInt(at.x)}, Z {Mathf.RoundToInt(at.y)}, высота {AtlasHigh(at):0} м".Replace('-', '−');

        void AtlasGo(Landmark to)
        {
            var (x, z, turn, up) = to.Stand;
            Close();
            EmptyMap.Instance.Travel(x, z, turn, up, to.Name);
        }

        void AtlasGo(Vector2 at)
        {
            var limit = Core.Gen.Massif.Half - 80;
            at = new Vector2(Mathf.Clamp(at.x, -limit, limit), Mathf.Clamp(at.y, -limit, limit));
            Close();
            EmptyMap.Instance.Travel(at.x, at.y, Game.Rig.transform.eulerAngles.y, 0, null);
        }

        // ------------------------------------------------------------------ The mouse on it

        /// <summary>Units of the interface to a metre of the land.</summary>
        float AtlasScale => atlasLayer.rect.height / 2 / atlasHalf;

        Vector2 AtlasLocal(Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(atlasLayer, screen, null, out var at);

            return at;
        }

        Vector2 AtlasUnder(Vector2 screen) => atlasAt + AtlasLocal(screen) / AtlasScale;

        public void AtlasPress(Vector2 screen, int times)
        {
            var at = AtlasUnder(screen);

            if (times > 1)
            {
                AtlasGo(at);

                return;
            }

            atlasPinAt = at;
            atlasPinned.text = AtlasTold(at);
            atlasPin.gameObject.SetActive(true);
            atlasPin.SetAsLastSibling();
        }

        public void AtlasDraw(Vector2 by)
        {
            atlasAt -= by / atlasLayer.lossyScale.x / AtlasScale;
            atlasHeld = false;
        }

        public void AtlasTurn(float notches)
        {
            // Nearer to what the pointer is on.
            atlasHold = Mouse.current != null ? Mouse.current.position.ReadValue() : new Vector2(Screen.width, Screen.height) / 2;
            atlasHeld = true;
            atlasWant = Mathf.Clamp(atlasWant * Mathf.Pow(0.78f, Mathf.Clamp(notches, -3, 3)), AtlasNear, AtlasFar);
        }

        static readonly float[] AtlasLengths = { 20, 50, 100, 200, 500, 1000, 2000, 5000 };

        void TickAtlas()
        {
            if (Open != Page.Atlas || atlasLayer == null)
            {
                return;
            }

            if (!Mathf.Approximately(atlasHalf, atlasWant))
            {
                var held = atlasHeld ? AtlasUnder(atlasHold) : atlasAt;
                atlasHalf = Mathf.Abs(atlasHalf / atlasWant - 1) < 0.002f ? atlasWant : Mathf.Lerp(atlasHalf, atlasWant, 1 - Mathf.Exp(-16 * Time.unscaledDeltaTime));

                if (atlasHeld)
                {
                    atlasAt += held - AtlasUnder(atlasHold);
                }
            }

            atlasAt = Vector2.ClampMagnitude(atlasAt, AtlasFar * 1.4f);
            var wide = atlasLayer.rect.width / Mathf.Max(1, atlasLayer.rect.height);
            MapPicture.Look(atlasMap, atlasAt.x, atlasAt.y, atlasHalf, wide);
            atlasWait.enabled = !atlasMap.enabled;
            var scale = AtlasScale;
            var me = Game.Focus;
            atlasMe.anchoredPosition = (new Vector2(me.x, me.z) - atlasAt) * scale;
            atlasMe.localRotation = Quaternion.Euler(0, 0, -Game.Rig.transform.eulerAngles.y);

            if (atlasPin.gameObject.activeSelf)
            {
                atlasPin.anchoredPosition = (atlasPinAt - atlasAt) * scale;
            }

            AtlasNames(scale);

            // The longest of the round lengths that goes into the card.
            var length = AtlasLengths[0];

            foreach (var one in AtlasLengths)
            {
                length = one * scale < 210 ? one : length;
            }

            atlasBar.sizeDelta = new Vector2(length * scale, 4);
            atlasLong.rectTransform.offsetMin = new Vector2(18 + length * scale + 12, atlasLong.rectTransform.offsetMin.y);
            atlasLong.text = length < 1000 ? $"{length:0} м" : $"{length / 1000:0} км";
            atlasCoords.text = Mouse.current != null ? AtlasTold(AtlasUnder(Mouse.current.position.ReadValue())) : "";
        }

        readonly List<Rect> atlasTaken = new List<Rect>();

        /// <summary>A name is written only where no other lies already: first the one pointed at, then by the list's own order.</summary>
        void AtlasNames(float scale)
        {
            atlasTaken.Clear();

            for (var round = 0; round < 2; round++)
            {
                foreach (var (of, at, ring, name) in atlasMarks)
                {
                    var first = of == atlasOver;

                    if (first != (round == 0))
                    {
                        continue;
                    }

                    var place = (new Vector2(of.X, of.Z) - atlasAt) * scale;
                    at.anchoredPosition = place;
                    at.localScale = Vector3.one * (first ? 1.35f : 1);
                    var dot = new Rect(place - new Vector2(9, 9), new Vector2(18, 18));
                    // Of two dots in one place the first stays.
                    var hidden = !first && atlasTaken.Exists(one => one.width < 30 && one.Overlaps(dot));
                    ring.enabled = !hidden;
                    ring.transform.GetChild(0).gameObject.SetActive(!hidden);
                    var words = new Rect(place + new Vector2(12, -12), new Vector2(name.preferredWidth + 8, 24));
                    var written = first || !hidden && !atlasTaken.Exists(one => one.Overlaps(words));
                    name.enabled = written;

                    if (!hidden)
                    {
                        atlasTaken.Add(dot);
                    }

                    if (written)
                    {
                        atlasTaken.Add(words);
                    }

                    if (first)
                    {
                        at.SetAsLastSibling();
                    }
                }
            }
        }
    }

    /// <summary>The mouse upon the great map: a press, drawing it along, the wheel.</summary>
    public sealed class AtlasHand : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IScrollHandler
    {
        public Ui Of;

        public void OnPointerClick(PointerEventData data)
        {
            if (!data.dragging && data.button == PointerEventData.InputButton.Left)
            {
                Of.AtlasPress(data.position, data.clickCount);
            }
        }

        public void OnBeginDrag(PointerEventData data)
        {
        }

        public void OnDrag(PointerEventData data) => Of.AtlasDraw(data.delta);
        public void OnScroll(PointerEventData data) => Of.AtlasTurn(data.scrollDelta.y);
    }

    /// <summary>Anything else that is pressed: a dot on the map, a row of its list.</summary>
    public sealed class PaperSpot : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public Image Lights;
        public Action Click;
        public Action<bool> Over;
        bool on;

        public void OnPointerEnter(PointerEventData _)
        {
            on = true;
            UiSound.Hover();
            Over?.Invoke(true);
        }

        public void OnPointerExit(PointerEventData _)
        {
            on = false;
            Over?.Invoke(false);
        }

        public void OnPointerClick(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left && !data.dragging)
            {
                UiSound.Click();
                Click?.Invoke();
            }
        }

        void Update()
        {
            if (Lights != null)
            {
                Lights.color = Color.Lerp(Lights.color, UiKit.A(Paper.Mist, on ? 1 : 0), 1 - Mathf.Exp(-18 * Time.unscaledDeltaTime));
            }
        }
    }
}

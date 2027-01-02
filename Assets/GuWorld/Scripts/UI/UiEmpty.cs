using GuWorld.Actors;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GuWorld.UI
{
    /// <summary>The pages of the empty map, on light paper (UI/Paper): what is seen while it is made, the pause, the keys that open the rest. The sheet is in UiSheet, the great map in UiAtlas.</summary>
    public partial class Ui
    {
        static readonly string[] EmptyTips =
        {
            "На горе пока никого: только земля, лес, камень и вода.",
            "Силы можно разложить по десяти слотам: Tab, навести на силу и нажать цифру.",
            "Река течёт с самой горы и падает со ста сорока метров.",
            "Лёд растёт не только по воде, но и вглубь: ледяное копьё промораживает её на метр.",
            "Ветер гонит огонь. Ядовитый туман от огня вспыхивает.",
            "Карта на M: двойной щелчок по любому месту переносит туда.",
            "В пещерах горят холодные огни: там и ищи источники.",
            "Ночью светит луна, а светлячки держатся у воды.",
        };

        string[] Tips => WorldMode.Empty ? EmptyTips : LoadingTips;

        void EmptyKeys()
        {
            bool esc = Keys.Down(Key.Escape), tab = Keys.Down(Key.Tab), map = Keys.Down(Key.M);

            switch (Open)
            {
                case Page.None when esc: Show(Page.Pause); break;
                case Page.Sheet when esc || tab:
                case Page.Atlas when esc || map:
                case Page.Pause when esc:
                    Close();
                    break;
                case Page.None when tab:
                case Page.Atlas when tab:
                    Face.Used("Tab");
                    Show(Page.Sheet);
                    break;
                case Page.None when map:
                case Page.Sheet when map:
                    Face.Used("M");
                    Show(Page.Atlas);
                    break;
            }

            TickSheet();
            TickAtlas();
        }

        /// <summary>Ranges in the morning mist, the mountain's name, and a thin line that fills.</summary>
        void EmptyLoading()
        {
            loadingShare = loadingShown = 0;
            var ranges = UiKit.Rect("Ranges", pageRoot).gameObject.AddComponent<RawImage>();
            ranges.texture = Paper.Ranges;
            ranges.rectTransform.Fill();
            var name = Paper.Words(loadingText, pageRoot, 104, Paper.Ink);
            name.font = UiKit.Display;
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            name.rectTransform.TopLeft(110, 104, 1400, 124);
            var track = Paper.Sheet("Track", pageRoot, UiKit.A(Paper.Ink, 0.14f), 2);
            track.rectTransform.TopLeft(116, 244, 560, 4);
            var fill = Paper.Sheet("Fill", track.transform, Paper.Jade, 2);
            loadingFill = fill.rectTransform;
            loadingFill.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), 0, -2, 0, -2);
            loadingStep = Paper.Words("", pageRoot, 18, Paper.Fog, 1);
            loadingStep.rectTransform.TopLeft(116, 258, 700, 30);
            loadingTip = Paper.Words(Tips[tipAt % Tips.Length], pageRoot, 19, Paper.Ink, 0, TextAnchor.UpperLeft);
            loadingTip.rectTransform.TopLeft(116, 306, 760, 60);
            tipTime = 0;
        }

        void EmptyPause()
        {
            var dim = UiKit.Image("Dim", pageRoot, UiKit.A(Paper.Snow, 0.30f), UiKit.Plain);
            dim.rectTransform.Fill();
            dim.raycastTarget = true;
            var (card, face) = Paper.Card("Pause", pageRoot, 26, 0.985f);
            card.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(400, 378));
            var title = Paper.Words("Пауза", face.transform, 54, Paper.Ink, 0, TextAnchor.MiddleCenter);
            title.font = UiKit.Display;
            title.rectTransform.Place(new Vector2(0, 1), Vector2.one, 0, -92, 0, 20);
            var column = Paper.Column(face.transform, 10);
            column.Place(Vector2.zero, Vector2.one, 30, 26, 30, 104);
            var goes = Paper.Button(column, "Продолжить", Close, null, null, 19, 56);
            goes.On = true;
            goes.Look(true);
            Paper.Button(column, "Карта", () => Show(Page.Atlas), null, null, 18, 56);
            Paper.Button(column, "Настройки", () => Sheet(SheetNames.Length - 1), null, null, 18, 56);
            Paper.Button(column, "Выйти из игры", Game.Quit, null, null, 18, 56);
        }
    }
}

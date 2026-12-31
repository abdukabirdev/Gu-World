using GuWorld.Actors;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GuWorld.UI
{
    /// <summary>The interface of the empty map: no bars, no bag, no journal — only its loading screen's lines and a small menu.</summary>
    public partial class Ui
    {
        static readonly string[] EmptyTips =
        {
            "На горе пока никого и ничего: только земля, лес, камень и вода.",
            "Деревья рубятся, камни колются, трава горит, а дождь тушит огонь.",
            "Река течёт с самой горы и падает со ста сорока метров.",
            "Туман и грозу можно позвать самому: клавиши от 1 до 6.",
            "Ночью светит луна, а светлячки держатся у воды.",
        };

        string[] Tips => WorldMode.Empty ? EmptyTips : LoadingTips;

        void EmptyKeys()
        {
            if (Open == Page.None && Keys.Down(Key.Escape))
            {
                Show(Page.Pause);
            }
            else if (Open == Page.Pause && Keys.Down(Key.Escape))
            {
                Close();
            }
        }

        void EmptyPause()
        {
            var stage = Dim(UiKit.Hex(0x2A3A50, 0.2f), null);
            var middle = Centre(stage, 480, 260, 420);
            var title = UiKit.Disp("ПАУЗА", middle, 60, UiKit.Text, TextAnchor.MiddleCenter);
            title.Track(0.2f);
            title.Size(74);
            UiKit.Image("Rule", middle, UiKit.Gold, UiKit.FadeBoth).Size(1);
            Gap(middle, 18);
            var keys = middle.gameObject.AddComponent<MenuKeys>();
            keys.Add(UiKit.Entry("Продолжить", null, middle, Close).Restyle(28, 62).Centre());
            keys.Add(UiKit.Entry("Настройки", null, middle, () => OpenSettings(Page.Pause)).Centre());
            keys.Add(UiKit.Entry("Выйти", null, middle, Game.Quit).Quiet(50).Centre());
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using GuWorld.Actors;
using GuWorld.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GuWorld.UI
{
    /// <summary>
    /// The interface: the HUD over the world and one page at a time over it (the title, a
    /// talk, the aperture, the bag, the journal, the map, a shop, fusion, the spring, pause).
    /// Built from the kit (UI/Kit) in the design's "Rite × Aperture" language.
    /// </summary>
    public partial class Ui : MonoBehaviour
    {
        public enum Page { None, Title, Loading, Talk, Aperture, Bag, Journal, Map, Shop, Gamble, Board, Fusion, Spring, Pause, Help, Death, Ending, Choice, Dialogue, Alchemy, Bounties, Codex, Clans, Travel, Inn, Settings, Moves, Sandbox, Paths, Home, Treasury, NewPath, NewHero, Slots, About, Console, Dev, Status, Splash, FirstRun, Sheet, Atlas }

        public Page Open { get; private set; } = Page.Title;

        Canvas hudCanvas, pageCanvas, topCanvas;
        RectTransform pageRoot;
        Image fade, hurt;
        int born;
        string loadingText = "";
        int lostStones;
        /// <summary>The game's session, or the main menu's guest one (the codex opened from it).</summary>
        Session S => Game.Session ?? guestSession;

        static readonly Page[] HeroPages = { Page.Aperture, Page.Moves, Page.Paths, Page.Bag, Page.Journal, Page.Map, Page.Codex, Page.Clans, Page.Status };
        static readonly (string name, string key)[] HeroTabs = { ("Апертура", "K"), ("Приёмы", "U"), ("Пути", "P"), ("Сумка", "I"), ("Журнал", "J"), ("Карта", "M"), ("Кодекс", "B"), ("Кланы", "L"), ("Статус", "O") };

        void Awake()
        {
            hudCanvas = UiKit.Canvas("HUD", 0);
            pageCanvas = UiKit.Canvas("Page", 10);
            topCanvas = UiKit.Canvas("Top", 20);

            foreach (var canvas in new[] { hudCanvas, pageCanvas, topCanvas })
            {
                canvas.transform.SetParent(transform, false);
            }

            pageRoot = UiKit.Rect("Root", pageCanvas.transform);
            pageRoot.Fill();
            hurt = UiKit.Image("Hurt", topCanvas.transform, new Color(0.7f, 0.08f, 0.05f, 0), UiKit.Vignette);
            hurt.rectTransform.Fill();
            fade = UiKit.Image("Fade", topCanvas.transform, new Color(0, 0, 0, 0), UiKit.Plain);
            fade.rectTransform.Fill();
            fpsLine = UiKit.Label("", topCanvas.transform, 14, UiKit.Text2).Shadowed();
            fpsLine.rectTransform.TopLeft(14, 10, 320, 22);
            fpsLine.raycastTarget = false;
            BuildHud();
            AddEngineCommands();
        }

        // ------------------------------------------------------------------ Pages

        static bool Stops(Page page) => page != Page.None && page != Page.Talk && page != Page.Dialogue && page != Page.Spring && page != Page.Title && page != Page.Loading && page != Page.NewPath && page != Page.NewHero && page != Page.Slots && page != Page.About && page != Page.Console && page != Page.Splash && page != Page.FirstRun && page != Page.Sheet;

        public void Show(Page page)
        {
            foreach (Transform child in pageRoot)
            {
                Destroy(child.gameObject);
            }

            // A question open over the old page goes with it.
            asking = null;
            Modal.Top = null;

            var was = Open;
            Open = page;

            // Leaving the bag: what was new in it has been seen.
            if (was == Page.Bag && page != Page.Bag && Game.Session != null)
            {
                Game.Session.SeenBag();
            }

            // The map opened afresh: on the hero, nothing picked (the journal may have asked for a point: mapFocus).
            if (page == Page.Map && was != Page.Map)
            {
                mapCentre = null;

                if (mapFocus == null)
                {
                    mapPick = null;
                }
            }

            if (Game.Playing && page != Page.Talk && page != Page.Dialogue)
            {
                if (was == Page.None && page != Page.None)
                {
                    Sound.AudioDirector.Play("open", null, 0.5f);
                }
                else if (was != Page.None && page == Page.None && was != Page.Talk && was != Page.Dialogue)
                {
                    Sound.AudioDirector.Play("close", null, 0.45f);
                }
            }
            born = Time.frameCount;

            if (Game.Playing || page == Page.None)
            {
                Time.timeScale = Stops(page) ? 0 : Tempo;
            }

            if (Game.Hero != null && (was == Page.Spring || page == Page.Spring))
            {
                Game.Hero.Sit(page == Page.Spring);
            }

            hudRoot.gameObject.SetActive(Game.Playing && !WorldMode.Empty && (page == Page.None || page == Page.Talk || page == Page.Dialogue || page == Page.Spring));

            switch (page)
            {
                case Page.Title: Title(); break;
                case Page.NewPath: NewPathPage(); break;
                case Page.NewHero: NewHeroPage(); break;
                case Page.Slots: SlotsPage(); break;
                case Page.About: AboutPage(); break;
                case Page.Console: ConsolePage(); break;
                case Page.Dev: DevPage(); break;
                case Page.Status: StatusPage(); break;
                case Page.Splash: SplashPage(); break;
                case Page.FirstRun: FirstRunPage(); break;
                case Page.Loading: LoadingPage(); break;
                case Page.Talk: TalkPage(); break;
                case Page.Aperture: AperturePage(); break;
                case Page.Bag: BagPage(); break;
                case Page.Journal: JournalPage(); break;
                case Page.Map: MapPage(); break;
                case Page.Shop: ShopPage(Markets.Get(shopShelf), shopTitle, "商", Page.Shop); break;
                case Page.Gamble: ShopPage(Shops.Gamble, "Игорный шатёр", "运", Page.Gamble); break;
                case Page.Dialogue: DialoguePage(); break;
                case Page.Alchemy: AlchemyPage(); break;
                case Page.Bounties: BountyPage(); break;
                case Page.Codex: CodexPage(); break;
                case Page.Moves: MovesPage(); break;
                case Page.Paths: PathsPage(); break;
                case Page.Home: HomePage(); break;
                case Page.Treasury: TreasuryPage(); break;
                case Page.Sandbox: SandboxPage(); break;
                case Page.Clans: ClansPage(); break;
                case Page.Travel: TravelPage(); break;
                case Page.Inn: InnPage(); break;
                case Page.Settings: SettingsPage(); break;
                case Page.Board: BoardPage(); break;
                case Page.Fusion: FusionPage(); break;
                case Page.Spring: SpringPage(); break;
                case Page.Pause: PausePage(); break;
                case Page.Help: HelpPage(); break;
                case Page.Death: DeathPage(); break;
                case Page.Ending: EndingPage(); break;
                case Page.Choice: ChoicePage(); break;
                case Page.Sheet: SheetPage(); break;
                case Page.Atlas: AtlasPage(); break;
            }

            // The keyboard on the pages outside the game and the settings (ROADMAP 2.1); a menu of its own (MenuKeys) has its ↑↓ already.
            if (Navigable(page) && pageRoot.GetComponentInChildren<MenuKeys>() == null)
            {
                var nav = new GameObject("Keyboard");
                nav.transform.SetParent(pageRoot, false);
                nav.AddComponent<PageNav>().Page = page;
            }

            Dip(was, page);
        }

        static bool Navigable(Page page) => page == Page.NewPath || page == Page.NewHero || page == Page.Slots || page == Page.Settings || page == Page.About ||
                                            page == Page.FirstRun || page == Page.Death || page == Page.Ending;

        /// <summary>The screens before the game, and the ones it opens on: a change between them dips through the dark (ROADMAP 2.1).</summary>
        static bool Outside(Page page) => page == Page.Title || page == Page.NewPath || page == Page.NewHero || page == Page.Slots || page == Page.About ||
                                          page == Page.FirstRun || page == Page.Settings && !Game.Playing || page == Page.Codex && !Game.Playing;

        Coroutine dip;

        /// <summary>
        /// From one screen outside the game to another: the new one rises out of the dark in a third of a second.
        /// Not when a page is only built again, not over a longer fade under way (loading, a door, a fall).
        /// </summary>
        void Dip(Page was, Page page)
        {
            if (was == page || !Outside(was) || !Outside(page) || (dip == null && fade.color.a > 0.05f))
            {
                return;
            }

            if (dip != null)
            {
                StopCoroutine(dip);
            }

            dip = StartCoroutine(Dipping());
        }

        IEnumerator Dipping()
        {
            const float seconds = 0.3f;

            for (var t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                var k = 1 - t / seconds;
                fade.color = new Color(0, 0, 0, 0.8f * k * k);
                yield return null;
            }

            fade.color = new Color(0, 0, 0, 0);
            dip = null;
        }

        /// <summary>Builds the open page again (something on it changed), keeping what was chosen.</summary>
        public void Redraw() => Show(Open);

        void Close() => Show(Page.None);

        public void Loading(string text)
        {
            loadingText = text;
            tipAt = UnityEngine.Random.Range(0, Tips.Length);
            Show(Page.Loading);
        }

        public void Death(int lost)
        {
            lostStones = lost;
            deathBane = Game.Hero != null ? Game.Hero.Bane : null;
            // Where it happened and on which day (UI-Overlays: «Серый волк · у южных ворот · день 3»).
            deathWhere = Game.Hero != null ? $"{Atlas.NameAt(new MapPoint(Game.Hero.transform.position.x, Game.Hero.transform.position.z))} · день {S.State.Day}" : null;
            Show(Page.Death);
        }

        /// <summary>What felled the hero (a beast's name, a fall), as the death page tells it.</summary>
        string deathBane, deathWhere;

        Text fpsLine;
        float fpsTime;
        int fpsFrames;

        /// <summary>The frames-per-second line in the corner (the settings' "Показывать FPS"), over every page.</summary>
        void TickFps()
        {
            // The bare mountain has its own (World/Mountain/Counters).
            fpsLine.enabled = Prefs.ShowFps && !WorldMode.Empty;

            if (!fpsLine.enabled)
            {
                return;
            }

            fpsFrames++;
            fpsTime += Time.unscaledDeltaTime;

            if (fpsTime >= 0.5f)
            {
                fpsLine.text = $"{fpsFrames / fpsTime:0} FPS · {1000 * fpsTime / fpsFrames:0.0} мс";
                fpsFrames = 0;
                fpsTime = 0;
            }
        }

        void Update()
        {
            TickFps();
            TickSaving();
            TickLoading();

            if (!WorldMode.Empty)
            {
                TickHud();
                DevTick();
            }

            if (!Game.Playing || Time.frameCount == born)
            {
                return;
            }

            // A question is open: it alone answers the keys (UiAsk).
            if (Modal.Open)
            {
                return;
            }

            if (WorldMode.Empty)
            {
                EmptyKeys();

                return;
            }

            var hero = Array.IndexOf(HeroPages, Open);

            if (Open == Page.None)
            {
                if (Game.Hero != null && !Game.Hero.Alive)
                {
                    return;
                }

                if (Keys.Down(Key.K)) { Show(Page.Aperture); }
                else if (Keys.Down(Key.U)) { Show(Page.Moves); }
                else if (Keys.Down(Key.P)) { Show(Page.Paths); }
                else if (Keys.Down(Key.I)) { Show(Page.Bag); }
                else if (Keys.Down(Key.J)) { Show(Page.Journal); }
                else if (Keys.Down(Key.M)) { Show(Page.Map); }
                else if (Keys.Down(Key.B)) { Show(Page.Codex); }
                else if (Keys.Down(Key.L)) { Show(Page.Clans); }
                else if (Keys.Down(Key.O)) { Show(Page.Status); }
                else if (Keys.Down(Key.Escape)) { Show(Page.Pause); }
            }
            else if (hero >= 0)
            {
                var own = new[] { Key.K, Key.U, Key.P, Key.I, Key.J, Key.M, Key.B, Key.L, Key.O };

                if (Keys.Down(Key.Escape) || Keys.Down(own[hero]))
                {
                    Close();
                }
                else if (Keys.Down(Key.Q))
                {
                    Show(HeroPages[(hero + HeroPages.Length - 1) % HeroPages.Length]);
                }
                else if (Keys.Down(Key.E))
                {
                    Show(HeroPages[(hero + 1) % HeroPages.Length]);
                }
                else
                {
                    for (var i = 0; i < own.Length; i++)
                    {
                        if (Keys.Down(own[i]))
                        {
                            Show(HeroPages[i]);
                        }
                    }
                }
            }
            else if (Open == Page.Talk)
            {
                if (Keys.Down(Key.Space) || Keys.Down(Key.Enter) || Keys.Down(Key.T) || Keys.LeftDown)
                {
                    if (Typewriter.Busy)
                    {
                        Typewriter.FinishAll();
                    }
                    else
                    {
                        NextLine();
                    }
                }
                else if (Keys.Down(Key.Escape))
                {
                    EndTalk();
                }
            }
            else if (Open == Page.Dialogue)
            {
                DialogueKeys();
            }
            else if (Open == Page.Console)
            {
                // The console's own keys (PageKeys); the world goes on.
            }
            else if (Open == Page.Settings)
            {
                // The page's own keys (PageKeys): Esc back, Q E the tabs, a key being bound.
            }
            else if (Open == Page.Help)
            {
                if (Keys.Down(Key.Escape))
                {
                    Show(Page.Pause);
                }
            }
            else if (Open == Page.Death)
            {
                // The lantern's Enter; the other rules' pages have their own keys.
                if ((Keys.Down(Key.Enter) || Keys.Down(Key.Space)) && (S.State.Settings.Death == DeathRule.Lantern || Game.SandboxOnly))
                {
                    Game.Wake();
                }
            }
            else if (Open != Page.Ending && Open != Page.Choice && Open != Page.Loading && Open != Page.Title)
            {
                if (Keys.Down(Key.Escape) || (Open == Page.Spring && Keys.Down(Key.T)))
                {
                    Close();
                }
            }
        }

        // ------------------------------------------------------------------ Parts the pages share

        /// <summary>A full page: the starry backdrop, the header with the hero's tabs (or a title of its own), a footer of hints. Returns where the page puts its own things.</summary>
        RectTransform Frame(string hanzi, string title, string subtitle, bool heroTabs, Action close = null, Action<RectTransform> right = null, IList<(string, string)> hints = null)
        {
            var stage = UiKit.Stage(pageRoot);
            UiKit.Backdrop(stage, hanzi);
            List<(string, string, bool, Action)> tabs = null;

            if (heroTabs)
            {
                tabs = new List<(string, string, bool, Action)>();

                for (var i = 0; i < HeroPages.Length; i++)
                {
                    var page = HeroPages[i];
                    tabs.Add((HeroTabs[i].name, HeroTabs[i].key, page == Open, () => Show(page)));
                }
            }

            UiKit.Header(stage, null, title, subtitle, tabs, close ?? Close, right, hanzi);
            UiKit.Footer(stage, hints ?? new[] { ("Esc", "Закрыть") });
            var body = UiKit.Rect("Body", stage);
            body.Place(Vector2.zero, Vector2.one, 56, 70, 56, 108);

            return body;
        }

        /// <summary>The stones in the purse, for a header's right side.</summary>
        void Purse(RectTransform right)
        {
            UiKit.Zh("元", right, 20, UiKit.Gold, TextAnchor.MiddleRight).Size(40, 26, 0);
            UiKit.Disp($"{S.State.Stones}", right, 24, UiKit.GoldText, TextAnchor.MiddleLeft).Size(40, 70, 0);
        }

        /// <summary>A column of the body between two shares of its width, its children stacked.</summary>
        static RectTransform Column(RectTransform body, float from, float to, float spacing = 10)
        {
            var column = UiKit.Rect("Column", body);
            column.Place(new Vector2(from, 0), new Vector2(to, 1));
            column.Stack<VerticalLayoutGroup>(spacing);

            return column;
        }

        /// <summary>A list that scrolls: returns what the rows go into.</summary>
        static RectTransform Scroll(RectTransform area)
        {
            var view = UiKit.Rect("View", area);
            view.Fill();
            view.gameObject.AddComponent<RectMask2D>();
            var catcher = view.gameObject.AddComponent<Image>();
            catcher.color = new Color(0, 0, 0, 0);
            catcher.raycastTarget = true;
            var content = UiKit.Rect("Content", view);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            content.Stack<VerticalLayoutGroup>(2);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = area.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = view;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36;

            return content;
        }

        /// <summary>A part of a column that takes what height is left (for a list).</summary>
        static RectTransform Rest(RectTransform column)
        {
            var rest = UiKit.Rect("Rest", column);
            rest.Size(-1).flexibleHeight = 1;

            return rest;
        }

        /// <summary>A row of a list: a seal, a name, and something at its right.</summary>
        static void ListLine(RectTransform list, string seal, string name, string right, Color colour, bool on, Action click, Color? rightColour = null)
        {
            var (row, _) = UiKit.ListRow(list, 46, on, click);
            var line = row.Stack<HorizontalLayoutGroup>(12, new RectOffset(26, 14, 0, 0), TextAnchor.MiddleLeft);
            line.childForceExpandWidth = false;
            UiKit.Zh(seal ?? "", row, 22, colour, TextAnchor.MiddleCenter).Size(46, 30, 0);
            UiKit.Label(name, row, 16, colour).Size(46, -1, 1);

            if (!string.IsNullOrEmpty(right))
            {
                UiKit.Label(right, row, 14, rightColour ?? UiKit.Muted, TextAnchor.MiddleRight).Size(46, 120, 0);
            }
        }

        /// <summary>Words that wrap, as tall as they need.</summary>
        /// <summary>A size of text to read, bigger with «Крупный текст» (Settings → Доступность).</summary>
        public static int Read(int size) => Prefs.LargeText ? size + Mathf.Max(2, Mathf.RoundToInt(size * 0.15f)) : size;

        static Text Para(string text, Transform parent, int size = 15, Color? colour = null)
        {
            var words = UiKit.Label(text, parent, Read(size), colour ?? UiKit.Text2, TextAnchor.UpperLeft);
            words.horizontalOverflow = HorizontalWrapMode.Wrap;
            words.verticalOverflow = VerticalWrapMode.Overflow;
            words.lineSpacing = 1.15f;

            return words;
        }

        /// <summary>A line of a detail panel: what it is on the left, its value on the right.</summary>
        static void Fact(Transform parent, string name, string value, Color? colour = null)
        {
            var row = UiKit.Rect(name, parent);
            row.Size(24);
            UiKit.Label(name, row, 14, UiKit.Muted).rectTransform.Fill();
            UiKit.Label(value, row, 15, colour ?? UiKit.Text, TextAnchor.MiddleRight).rectTransform.Fill();
        }

        static void Gap(Transform parent, float height = 8) => UiKit.Rect("Gap", parent).Size(height);

        static Color QualityColour(int quality) => UiKit.Hex(GuBook.QualityColours[Mathf.Clamp(quality, 0, GuBook.MaxQuality)]);

        // ------------------------------------------------------------------ Talk

        Line[] talkLines = new Line[0];
        int talkAt;
        Action talkDone;

        public void Talk(Line[] lines, Action done)
        {
            if (lines == null || lines.Length == 0)
            {
                done?.Invoke();
                return;
            }

            talkLines = lines;
            talkAt = 0;
            talkDone = done;
            Show(Page.Talk);
        }

        void NextLine()
        {
            talkAt++;

            if (talkAt >= talkLines.Length)
            {
                EndTalk();
            }
            else
            {
                Show(Page.Talk);
            }
        }

        void EndTalk()
        {
            var done = talkDone;
            talkDone = null;
            Close();
            done?.Invoke();
        }

        void TalkPage()
        {
            var line = talkLines[Mathf.Clamp(talkAt, 0, talkLines.Length - 1)];
            var stage = UiKit.Stage(pageRoot);
            var shade = UiKit.Image("Shade", stage, Color.white, UiKit.Plain);
            shade.rectTransform.Fill();
            shade.Gradient(new Color(3 / 255f, 4 / 255f, 10 / 255f, 0), new Color(3 / 255f, 4 / 255f, 10 / 255f, 0.96f), false, new Color(3 / 255f, 4 / 255f, 10 / 255f, 0.1f), 0.45f);
            var npc = Atlas.Npc(line.Who);
            // A passer-by of the town speaks as "~Name|Title".
            var passer = line.Who != null && line.Who.StartsWith("~") ? line.Who.Substring(1).Split('|') : null;
            var name = line.Who == "hero" ? "Гу Юэ " + S.State.HeroName : npc != null ? npc.Name : passer?[0];
            var title = line.Who == "hero" ? "Вы" : npc != null ? npc.Title : passer != null && passer.Length > 1 ? passer[1] : "";
            var words = UiKit.Rect("Words", stage);
            words.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), -460, 70, -460, -300);
            words.Stack<VerticalLayoutGroup>(12);

            if (name != null)
            {
                var who = UiKit.Rect("Who", words);
                var row = who.Stack<HorizontalLayoutGroup>(14, null, TextAnchor.MiddleLeft);
                row.childForceExpandWidth = false;
                who.Size(36);
                UiKit.Disp(name, who, 30, UiKit.GoldText).Size(36);
                UiKit.Lbl(title, who, 11, UiKit.Muted, 0.3f).Size(36);
                UiKit.Rule(words);
                var said = UiKit.Disp($"«{Words.Fill(line.Text, S.State)}»", words, Prefs.LargeText ? 31 : 26, UiKit.Hex(0xF2EADB), TextAnchor.UpperLeft);
                said.horizontalOverflow = HorizontalWrapMode.Wrap;
                said.lineSpacing = 1.05f;
                said.Size(-1).flexibleHeight = 1;
                Typewriter.On(said, said.text);
            }
            else
            {
                // The narrator: no name, quieter.
                var told = UiKit.Disp(Words.Fill(line.Text, S.State), words, Prefs.LargeText ? 29 : 24, UiKit.Hex(0xC9D3D5), TextAnchor.UpperLeft);
                told.fontStyle = FontStyle.Italic;
                told.horizontalOverflow = HorizontalWrapMode.Wrap;
                told.lineSpacing = 1.08f;
                told.Size(-1).flexibleHeight = 1;
                Typewriter.On(told, told.text);
            }

            UiKit.Footer(stage, new[] { ("Пробел", talkAt + 1 < talkLines.Length ? "Дальше" : "Закончить"), ("Esc", "Пропустить") }, 56, 22, false, $"{talkAt + 1} / {talkLines.Length}");
        }

        // ------------------------------------------------------------------ Fades

        public IEnumerator FadeOut(float seconds) => FadeTo(1, seconds);
        public IEnumerator FadeIn(float seconds) => FadeTo(0, seconds);

        IEnumerator FadeTo(float alpha, float seconds)
        {
            var from = fade.color.a;

            for (var t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                fade.color = new Color(0, 0, 0, Mathf.Lerp(from, alpha, t / seconds));
                yield return null;
            }

            fade.color = new Color(0, 0, 0, alpha);
        }

        public void Hurt() => hurt.color = new Color(0.7f, 0.08f, 0.05f, Prefs.NoFlashes ? 0.22f : 0.55f);
    }
}

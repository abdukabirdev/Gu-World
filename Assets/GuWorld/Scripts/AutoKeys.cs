using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using GuWorld.UI;
using GuWorld.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace GuWorld
{
    /// <summary>
    /// Presses the keys as a hand does: a keyboard and a mouse of its own stand beside the real ones, so all goes the very way it goes for a player.
    /// One thing after another, and after each it is written down what has changed by it. Words: <c>M</c>, <c>W:2</c> (held for so many seconds),
    /// <c>LeftShift+T</c>, <c>left</c>, <c>right</c> (the mouse's buttons), <c>wheel:-1</c>, <c>look:600:-40</c> (dots across and up), <c>to:0.5:0.5</c>
    /// (the pointer, shares of the screen from below on the left), <c>on:Огненный_шар</c> (the pointer on these words, and a click), <c>wait:1</c>, <c>shot:name</c>.
    /// </summary>
    static class AutoKeys
    {
        static Keyboard keys;
        static Mouse mouse;
        static Vector2 pointer;
        static readonly Dictionary<string, string> was = new Dictionary<string, string>();

        public static IEnumerator Run(string name, string doing, Func<string, IEnumerator> shoot, Action<string> note)
        {
            if (keys == null)
            {
                // The window may stand behind others: the keys are pressed in it all the same.
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                keys = InputSystem.AddDevice<Keyboard>("Keys of the self-driving look");
                mouse = InputSystem.AddDevice<Mouse>("Mouse of the self-driving look");
                pointer = new Vector2(Screen.width, Screen.height) / 2;
            }

            was.Clear();
            note($"{name}: {Changed()}");

            foreach (var word in doing.Split(','))
            {
                var parts = word.Split(':');
                float Number(int i, float usual) => parts.Length > i ? float.Parse(parts[i], CultureInfo.InvariantCulture) : usual;

                switch (parts[0])
                {
                    case "shot":
                        yield return shoot(name + "_" + parts[1]);
                        continue;
                    case "wait":
                        yield return new WaitForSecondsRealtime(Number(1, 1));
                        break;
                    case "left":
                    case "right":
                        yield return Click(parts[0] == "left" ? MouseButton.Left : MouseButton.Right, Number(1, 0));
                        break;
                    case "wheel":
                        Moved(new MouseState { position = pointer, scroll = new Vector2(0, Number(1, 1)) });
                        yield return null;
                        Moved(new MouseState { position = pointer });
                        yield return new WaitForSecondsRealtime(0.2f);
                        break;
                    case "look":
                        for (var i = 0; i < 12; i++)
                        {
                            Moved(new MouseState { position = pointer, delta = new Vector2(Number(1, 0), Number(2, 0)) / 12 });
                            yield return null;
                        }

                        Moved(new MouseState { position = pointer });
                        yield return new WaitForSecondsRealtime(0.2f);
                        break;
                    case "to":
                        yield return To(new Vector2(Screen.width * Number(1, 0.5f), Screen.height * Number(2, 0.5f)));
                        break;
                    case "on":
                        var words = Find(parts[1].Replace('_', ' '));

                        if (words == null)
                        {
                            note($"{name}: {word}: NO SUCH WORDS ON THE SCREEN");
                            continue;
                        }

                        yield return To(Middle(words));
                        yield return Click(MouseButton.Left, 0);
                        break;
                    default:
                        var pressed = Array.ConvertAll(parts[0].Split('+'), k => (Key)Enum.Parse(typeof(Key), k));
                        keys.MakeCurrent();
                        InputSystem.QueueStateEvent(keys, new KeyboardState(pressed));
                        yield return new WaitForSecondsRealtime(Number(1, 0.05f));
                        yield return null;
                        InputSystem.QueueStateEvent(keys, new KeyboardState());
                        yield return new WaitForSecondsRealtime(0.25f);
                        break;
                }

                note($"{name}: {word}: {Changed()}");
            }
        }

        static void Moved(MouseState state)
        {
            mouse.MakeCurrent();
            InputSystem.QueueStateEvent(mouse, state);
        }

        static IEnumerator To(Vector2 at)
        {
            var by = at - pointer;
            pointer = at;
            Moved(new MouseState { position = at, delta = by });
            yield return null;
            Moved(new MouseState { position = at });
            yield return new WaitForSecondsRealtime(0.1f);
        }

        static IEnumerator Click(MouseButton button, float held)
        {
            Moved(new MouseState { position = pointer }.WithButton(button));
            yield return null;
            yield return null;

            if (held > 0)
            {
                yield return new WaitForSecondsRealtime(held);
            }

            Moved(new MouseState { position = pointer });
            yield return null;
            yield return null;
        }

        /// <summary>The topmost words on the screen that say so.</summary>
        static Text Find(string said)
        {
            Text found = null;

            foreach (var text in Engine.FindAll<Text>())
            {
                if (text.isActiveAndEnabled && text.text == said && (found == null || text.depth > found.depth))
                {
                    found = text;
                }
            }

            return found;
        }

        static Vector2 Middle(Text words)
        {
            var corners = new Vector3[4];
            words.rectTransform.GetWorldCorners(corners);
            var canvas = words.canvas.rootCanvas;

            return RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, (corners[0] + corners[2]) / 2);
        }

        /// <summary>What is otherwise than it was after the last thing done.</summary>
        static string Changed()
        {
            var walker = Wanderer.Instance;
            var at = walker.transform.position;
            var eyes = Game.Rig.transform.eulerAngles;
            var told = new List<string>();

            void Tell(string what, object now)
            {
                var text = Convert.ToString(now, CultureInfo.InvariantCulture);

                if (!was.TryGetValue(what, out var before) || before != text)
                {
                    told.Add(what + " " + text);
                    was[what] = text;
                }
            }

            Tell("page", Game.Ui.Open);
            Tell("force", Hand.Kind.Spell);
            Tell("slot", Hand.Slot);
            Tell("side", Hand.Side_);
            Tell("tilt", Hand.Tilt);
            Tell("flying", walker.Flying);
            Tell("diving", walker.Diving);
            Tell("afloat", walker.Afloat);
            Tell("aside", WhiteMan.Self);
            Tell("beside", WhiteMan.Beside);
            Tell("bare", EmptyMap.Instance.Face.Bare);
            Tell("day", Seasons.Season + " " + Mathf.FloorToInt(Atmosphere.Hour));
            Tell("cursor", Cursor.lockState);
            Tell("stopped", Time.timeScale == 0);
            Tell("at", $"{at.x:0} {at.y:0} {at.z:0}");
            Tell("looks", $"{Mathf.DeltaAngle(0, eyes.y):0} {-Mathf.DeltaAngle(0, eyes.x):0}");

            return told.Count == 0 ? "nothing" : string.Join("; ", told);
        }
    }
}

using System;
using GuWorld.Core.Living;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>What one holds ready: which of the forces (<see cref="Casting.All"/>), how strong, how wide, from where, how a blade lies; and the ten slots under the keys 1–9 and 0.</summary>
    public static class Hand
    {
        public const int Many = 10;
        /// <summary>Where the blow comes from: as one looks; from above; from below; from every side at once.</summary>
        public static readonly (Side side, string name)[] Sides = { (Side.Level, "прямо"), (Side.Above, "сверху"), (Side.Below, "снизу"), (Side.Round, "со всех сторон") };
        /// <summary>How a blade lies in its flight, degrees: flat, aslant, on its edge, aslant the other way.</summary>
        public static readonly (float roll, string name)[] Tilts = { (0, "плашмя"), (45, "вправо"), (90, "ребром"), (-45, "влево") };

        static readonly Spell[] first = { Spell.Blade, Spell.Blow, Spell.Blast, Spell.Fireball, Spell.Flames, Spell.WaterBall, Spell.Wave, Spell.Icicle, Spell.Frost, Spell.Bolt };
        static int[] slots;

        public static int Force { get; private set; }
        public static int Side_ { get; private set; }
        public static int Tilt { get; private set; }
        /// <summary>How many times as strong and as wide as the force is by itself.</summary>
        public static float Power { get; private set; } = 1;
        public static float Size { get; private set; } = 1;
        /// <summary>Something of it has changed: the slots, what is held, how.</summary>
        public static event Action Changed;

        /// <summary>The ten slots: numbers of forces.</summary>
        public static int[] Slots
        {
            get
            {
                if (slots != null)
                {
                    return slots;
                }

                slots = new int[Many];
                var kept = PlayerPrefs.GetString("gw2.slots", "").Split(',');

                for (var i = 0; i < Many; i++)
                {
                    slots[i] = Number(kept.Length == Many && Enum.TryParse<Spell>(kept[i], out var spell) ? spell : first[i]);
                }

                return slots;
            }
        }

        static int Number(Spell spell) => Mathf.Max(0, Array.FindIndex(Casting.All, one => one.Spell == spell));

        /// <summary>The force held, as strong and as wide as it is set to be.</summary>
        public static Casting.Kind Kind => Casting.All[Force].Times(Power, Size);

        /// <summary>Which slot holds what is in the hand; −1: none.</summary>
        public static int Slot => Array.IndexOf(Slots, Force);

        public static void Take(int force)
        {
            Force = (force + Casting.All.Length) % Casting.All.Length;
            Changed?.Invoke();
        }

        /// <summary>The next slot, or the one before.</summary>
        public static void Turn(int by) => Take(Slots[((Slot < 0 ? by > 0 ? -1 : 0 : Slot) + by + Many) % Many]);

        /// <summary>Lays a force into a slot. What lay there goes where that force was, if it was in one.</summary>
        public static void Lay(int slot, int force)
        {
            var was = Array.IndexOf(Slots, force);

            if (was >= 0)
            {
                Slots[was] = Slots[slot];
            }

            Slots[slot] = force;
            PlayerPrefs.SetString("gw2.slots", string.Join(",", Array.ConvertAll(Slots, one => Casting.All[one].Spell.ToString())));
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static void Set(float power, float size)
        {
            (Power, Size) = (power, size);
            Changed?.Invoke();
        }

        public static void From(int side)
        {
            Side_ = (side + Sides.Length) % Sides.Length;
            Changed?.Invoke();
        }

        public static void Lean(int tilt)
        {
            Tilt = (tilt + Tilts.Length) % Tilts.Length;
            Changed?.Invoke();
        }

        /// <summary>Whether it matters for this force from where it comes: what flies or is called up goes its own way.</summary>
        public static bool Sided(Spell spell) => spell == Spell.Blade || spell == Spell.Blow || spell == Spell.Blast || spell == Spell.Flames || spell == Spell.Jet || spell == Spell.Frost || spell == Spell.Gust;

        /// <summary>From where it goes and which way: as one looks; with the sheet open and the pointer free, to where that points.</summary>
        public static (Vector3 eye, Vector3 way) Look
        {
            get
            {
                var rig = Game.Rig.transform;
                var mouse = UnityEngine.InputSystem.Mouse.current;

                return Game.Ui.Beside && Cursor.lockState != CursorLockMode.Locked && mouse != null ? (rig.position, Game.Rig.Camera.ScreenPointToRay(mouse.position.ReadValue()).direction) : (rig.position, rig.forward);
            }
        }

        public static bool Throw(Vector3 eye, Vector3 way) => Casting.Cast(Kind, eye, way, Sides[Side_].side, Tilts[Tilt].roll);

        /// <summary>The sign of a force in the interface.</summary>
        public static string Sign(Spell spell) => "force " + spell;
    }
}

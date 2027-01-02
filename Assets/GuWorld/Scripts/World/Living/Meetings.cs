using System;
using System.Collections;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>Two forces one after the other in the same place: what they make of each other, at one press of a button.</summary>
    public static class Meetings
    {
        public sealed class Pair
        {
            public readonly string Name, Tells;
            public readonly Spell First, Then;
            /// <summary>So many seconds pass between them.</summary>
            public readonly float After;
            /// <summary>The first one goes its way, and the second is sent after it.</summary>
            public readonly bool Goes;

            public Pair(string name, Spell first, Spell then, float after, string tells, bool goes = false) => (Name, First, Then, After, Tells, Goes) = (name, first, then, after, tells, goes);
        }

        public static readonly Pair[] All =
        {
            new Pair("Огонь и ветер", Spell.Flames, Spell.Gust, 2.2f, "Ветер раздувает огонь и гонит его по траве"),
            new Pair("Огонь и вода", Spell.Flames, Spell.WaterBall, 2.6f, "Вода тушит, идёт пар, остаётся мокрая зола"),
            new Pair("Туман и огонь", Spell.Fog, Spell.Fireball, 3.5f, "Ядовитый туман вспыхивает"),
            new Pair("Лава и вода", Spell.Lava, Spell.WaterBall, 7, "Лава каменеет там, куда попала вода"),
            new Pair("Волна и мороз", Spell.Wave, Spell.Frost, 0.9f, "Волна застывает на бегу", true),
            new Pair("Смерч и огонь", Spell.Whirl, Spell.Fireball, 1.6f, "Смерч подхватывает огонь", true),
            new Pair("Смерч и мороз", Spell.Whirl, Spell.Frost, 1.6f, "Смерч подхватывает холод и заметает всё инеем", true),
            new Pair("Шипы и удар", Spell.Spikes, Spell.Blow, 1.8f, "Лёд разлетается на куски"),
        };

        /// <summary>From one's own eyes, or from the white man's hand when one is him.</summary>
        static (Vector3 eye, Vector3 way) Own()
        {
            var rig = Game.Rig.transform;

            return WhiteMan.Self ? WhiteMan.Instance.Aims(rig.position, rig.forward) : (rig.position, rig.forward);
        }

        /// <summary>Both are sent to where one looks; `look` tells from where and whither, at either of the two moments.</summary>
        public static void Show(Pair pair, Func<(Vector3 eye, Vector3 way)> look = null) => EmptyMap.Instance.StartCoroutine(Shows(pair, look ?? Own));

        static IEnumerator Shows(Pair pair, Func<(Vector3 eye, Vector3 way)> look)
        {
            Game.Say(pair.Tells);
            var (eye, way) = look();
            // Not so far that the nearer of the two does not reach.
            var spot = Casting.Foot(eye, way, 18, 12);
            Casting.Cast(Casting.Of(pair.First), eye, (spot - eye).normalized);
            yield return new WaitForSeconds(pair.After);
            eye = look().eye;

            if (pair.Goes && Phenomena.Newest is Vector3 there)
            {
                spot = there;
                spot.y = Mathf.Max(Ground.SampleHeight(there), LivingField.Top(there.x, there.z)) + 0.2f;
            }

            Casting.Cast(Casting.Of(pair.Then), eye, (spot - eye).normalized);
        }
    }
}

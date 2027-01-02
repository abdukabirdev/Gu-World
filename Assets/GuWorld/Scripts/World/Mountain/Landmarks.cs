using System.Collections.Generic;
using GuWorld.Actors;
using GuWorld.Core.Gen;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>A place with a name: it is on the map, one may be taken there, and its name comes up when one enters it.</summary>
    public sealed class Landmark
    {
        public enum What { Clan, Cave, Water, Wood, Peak, Den }

        public What Kind;
        public string Name, About;
        /// <summary>Its middle, and how far from it one is still there.</summary>
        public float X, Z, Reach;
        /// <summary>Where one is set down when taken there, and which way one looks (degrees from north, up).</summary>
        public (float x, float z, float turn, float up) Stand;
    }

    public static class Landmarks
    {
        static Landmark Of(Landmark.What kind, string name, string about, float x, float z, float reach, float sx, float sz, float turn, float up) =>
            new Landmark { Kind = kind, Name = name, About = about, X = x, Z = z, Reach = reach, Stand = (sx, sz, turn, up) };

        /// <summary>The first is where the game begins.</summary>
        public static readonly Landmark[] All =
        {
            Of(Landmark.What.Water, "Великий водопад", "Река падает со ста сорока метров", -2338, 8012, 170, -2280, 8040, 223, 18),
            Of(Landmark.What.Clan, "Земля клана Гу Юэ", "Ровное место под большую деревню", 262, 1160, 640, 420, 1120, 285, 6),
            Of(Landmark.What.Clan, "Земля клана Бай", "Поляна над рекой", -2672, 8588, 470, -2640, 8470, 151, 8),
            Of(Landmark.What.Clan, "Земля клана Сюн", "Уступ под южными скалами", 3610, -9300, 390, 3592, -9296, 314, 12),
            Of(Landmark.What.Cave, "Источник клана Гу Юэ", "Лестница вниз, к лунным орхидеям", 217, 1174, 0, 226.5f, 1174.6f, 269, 2),
            Of(Landmark.What.Cave, "Источник клана Бай", "Подземное озеро", -2786, 8420, 0, -2776.5f, 8420.6f, 269, 2),
            Of(Landmark.What.Cave, "Источник клана Сюн", "Низкий зал на трёх столбах", 3482, -9256, 0, 3491.5f, -9255.4f, 269, 2),
            Of(Landmark.What.Cave, "Скрытая пещера", "Щель в отвесной стене у ручья", 83, 2684, 0, 93, 2685, 266, 8),
            Of(Landmark.What.Water, "Чёрное болото", "Топь, мох и стоячая вода", 5608, 5900, 360, 5398, 5790, 62, -4),
            Of(Landmark.What.Water, "Чёрный порог", "Ручей прыгает по камням", 559, 46, 110, 559, 46, 219, -20),
            Of(Landmark.What.Water, "Рыбачий затон", "Тихая прозрачная вода у большой реки", -11438.5f, -10911.7f, 130, -11470, -10905, 110, -6),
            Of(Landmark.What.Water, "Река Жёлтого Дракона", "Мутная вода с лёссовых берегов", -11604, -10832, 0, -11604, -10832, 155, -4),
            Of(Landmark.What.Water, "Водопад на Тенистом ручье", "Вода в сырой тени", -10095, -4803, 110, -10095, -4803, 301, -13),
            Of(Landmark.What.Water, "Водопад на Орлином ручье", "Ручей срывается со скалы", 11908, -1262, 110, 11908, -1262, 117, -20),
            Of(Landmark.What.Water, "Приток у подножия", "Галька и ивы", 7649, 1011, 140, 7649, 1011, 173, -4),
            Of(Landmark.What.Wood, "Кленовая роща", "Осенью здесь красно", -269, 5013, 260, -269, 5013, 15, 4),
            Of(Landmark.What.Wood, "Ивы у ручья", "Ветви до самой воды", -2723, 6374, 120, -2723, 6374, 60, -3),
            Of(Landmark.What.Peak, "Вершина Цинмао", "Две тысячи триста метров", -3040, 1080, 420, -3040, 1080, 135, -8),
            Of(Landmark.What.Peak, "Равнина под горами", "Трава и ветер", -7895, 6972, 600, -7895, 6972, 142, 12),
            Of(Landmark.What.Den, "Волчье логово", "Кости у входа", -9176, 3714, 90, -9183.4f, 3705.4f, 51, 14),
            Of(Landmark.What.Den, "Северное логово", "Пока пусто", -11218, 1201, 90, -11225.9f, 1196.6f, 62, 12),
            Of(Landmark.What.Den, "Южное логово", "Пока пусто", -7291, -3803, 90, -7295.8f, -3811.8f, 26, 2),
        };

        static readonly Dictionary<string, Landmark> waters = new Dictionary<string, Landmark>();

        /// <summary>The place one is in: a cave, a named place, or a great river's bank; null in between.</summary>
        public static Landmark At(Vector3 at)
        {
            if (Hollows.Inside != null)
            {
                var title = Hollows.Inside.Cave.Title;

                return System.Array.Find(All, one => one.Name == title);
            }

            Landmark best = null;
            var near = 1f;

            foreach (var one in All)
            {
                if (one.Reach <= 0)
                {
                    continue;
                }

                var share = new Vector2(at.x - one.X, at.z - one.Z).magnitude / one.Reach;

                if (share < near)
                {
                    (best, near) = (one, share);
                }
            }

            return best ?? Bank(at);
        }

        static Landmark Bank(Vector3 at)
        {
            var plan = Ground.Plan;

            if (plan == null)
            {
                return null;
            }

            foreach (var river in plan.Waters.Rivers)
            {
                // Only what is a river, not every brook.
                if (river.Widest < 30 || string.IsNullOrEmpty(river.Def.Name) || !river.Near(at.x, at.z, 0, 90))
                {
                    continue;
                }

                for (var i = 0; i < river.Points.Count; i++)
                {
                    if (new Vector2(river.Points[i].X - at.x, river.Points[i].Z - at.z).sqrMagnitude < 70 * 70)
                    {
                        if (!waters.TryGetValue(river.Def.Name, out var named))
                        {
                            named = System.Array.Find(All, one => one.Name == river.Def.Name) ?? new Landmark { Kind = Landmark.What.Water, Name = river.Def.Name, About = "" };
                            waters[river.Def.Name] = named;
                        }

                        return named;
                    }
                }
            }

            return null;
        }

        public static Color Colour(Landmark.What kind) => kind switch
        {
            Landmark.What.Clan => Models.Rgb(0x1F8A70), Landmark.What.Cave => Models.Rgb(0x6B5FB5), Landmark.What.Water => Models.Rgb(0x2C7FA3),
            Landmark.What.Wood => Models.Rgb(0x5F8F3A), Landmark.What.Peak => Models.Rgb(0x7A7F86), _ => Models.Rgb(0xB5603A),
        };

        public static string Group(Landmark.What kind) => kind switch
        {
            Landmark.What.Clan => "Кланы", Landmark.What.Cave => "Пещеры", Landmark.What.Water => "Вода", Landmark.What.Wood => "Леса", Landmark.What.Peak => "Вершина и равнина", _ => "Логова",
        };
    }
}

using System;

namespace GuWorld.Core.Living
{
    /// <summary>What a thing of the world is made of.</summary>
    public enum Matter { Turf, Soil, Clay, Bedrock, Mud, Grass, Flowers, Reeds, Bush, Bamboo, Pine, Hardwood, OldWood, DeadWood, Leaves, Stone, Water, Ice, Snow, Ash,
        /// <summary>What else lies under one's feet on the mountain (<see cref="Beds"/>).</summary>
        Litter, Sand, Pebble, Silt, Peat, Scree, Rubble, RockLight, RockDark, Frost }

    /// <summary>
    /// A material's passport: how hard it is, how heavy, how it takes each kind of force, whether it burns,
    /// soaks, freezes, and what it turns into. One table for the whole world (<see cref="Matters"/>).
    /// </summary>
    public sealed class Passport
    {
        public Matter Matter;
        /// <summary>In the player's words.</summary>
        public string Name;
        /// <summary>Strength it takes to cut a square metre of it across (wood, stems) or to throw out a cubic metre (ground, stone).</summary>
        public float Hard;
        /// <summary>Kilograms in a cubic metre.</summary>
        public float Density;
        /// <summary>The share of each kind of force that works on it, in the order of <see cref="ImpactKind"/>.</summary>
        public float[] Takes;
        /// <summary>Heat it takes to catch fire (0: it does not burn), and how many seconds a piece of it burns.</summary>
        public float Catches, BurnsFor;
        /// <summary>How much of a fire next to it reaches it when soaked through.</summary>
        public float Soaks = 1;
        public bool Freezes;
        /// <summary>How many times weaker it is frozen, against blows.</summary>
        public float Brittle = 1;
        /// <summary>What is left of it once burnt, broken or thawed.</summary>
        public Matter Burnt, Broken;
        /// <summary>Days until it has grown back (0: never by itself).</summary>
        public float Regrows;

        public float Share(ImpactKind kind) => Takes[(int)kind];
        public bool Burns => Catches > 0;
    }

    /// <summary>The passports of everything in the living world.</summary>
    public static class Matters
    {
        //                                                                        Blow  Cut   Blast Fire  Water Cold  Light Wind  Weight
        static readonly float[] ground = { 0.25f, 0.45f, 1f, 0, 0.30f, 0, 0.35f, 0, 0.06f };
        static readonly float[] stems = { 0.35f, 1f, 1f, 0, 0.10f, 0, 0.8f, 0.30f, 1f };
        static readonly float[] wood = { 0.14f, 1f, 0.55f, 0, 0, 0, 0.60f, 0.07f, 0.02f };
        static readonly float[] rock = { 0.40f, 0.30f, 1f, 0, 0, 0, 0.55f, 0, 0.02f };
        static readonly float[] loose = { 0.30f, 0.15f, 1.15f, 0, 0.55f, 0, 0.25f, 0.03f, 0.08f };
        static readonly float[] frosty = { 0.35f, 0.35f, 1f, 0, 0.05f, 0, 0.45f, 0, 0.02f };
        static readonly float[] none = new float[9];

        static readonly Passport[] all =
        {
            new Passport { Matter = Matter.Turf, Name = "Дёрн", Hard = 2.2f, Density = 1300, Takes = ground, Catches = 3, BurnsFor = 6, Soaks = 0.05f, Freezes = true, Burnt = Matter.Ash, Broken = Matter.Soil, Regrows = 6 },
            new Passport { Matter = Matter.Soil, Name = "Сине-чёрная почва", Hard = 1.6f, Density = 1450, Takes = ground, Freezes = true, Burnt = Matter.Soil, Broken = Matter.Soil, Regrows = 9 },
            new Passport { Matter = Matter.Clay, Name = "Глина с корнями", Hard = 4.2f, Density = 1900, Takes = ground, Freezes = true, Burnt = Matter.Clay, Broken = Matter.Clay, Regrows = 14 },
            new Passport { Matter = Matter.Bedrock, Name = "Скала", Hard = 60, Density = 2650, Takes = rock, Broken = Matter.Stone },
            new Passport { Matter = Matter.Mud, Name = "Грязь", Hard = 0.7f, Density = 1700, Takes = ground, Freezes = true, Burnt = Matter.Soil, Broken = Matter.Mud },
            new Passport { Matter = Matter.Grass, Name = "Трава", Hard = 0.10f, Density = 3, Takes = stems, Catches = 1, BurnsFor = 5, Soaks = 0.05f, Freezes = true, Brittle = 2, Burnt = Matter.Ash, Broken = Matter.Grass, Regrows = 4 },
            new Passport { Matter = Matter.Flowers, Name = "Цветы", Hard = 0.08f, Density = 3, Takes = stems, Catches = 1.2f, BurnsFor = 4, Soaks = 0.05f, Freezes = true, Brittle = 3, Burnt = Matter.Ash, Broken = Matter.Grass, Regrows = 6 },
            new Passport { Matter = Matter.Reeds, Name = "Тростник", Hard = 0.2f, Density = 8, Takes = stems, Catches = 1.4f, BurnsFor = 8, Soaks = 0.1f, Freezes = true, Brittle = 2, Burnt = Matter.Ash, Broken = Matter.Grass, Regrows = 6 },
            new Passport { Matter = Matter.Bush, Name = "Куст", Hard = 1.2f, Density = 25, Takes = stems, Catches = 2, BurnsFor = 14, Soaks = 0.12f, Freezes = true, Brittle = 1.6f, Burnt = Matter.Ash, Broken = Matter.Leaves, Regrows = 10 },
            new Passport { Matter = Matter.Bamboo, Name = "Бамбук-копьё", Hard = 26, Density = 700, Takes = wood, Catches = 2.6f, BurnsFor = 25, Soaks = 0.25f, Freezes = true, Brittle = 1.5f, Burnt = Matter.Ash, Broken = Matter.Bamboo, Regrows = 8 },
            new Passport { Matter = Matter.Pine, Name = "Сосна и ель", Hard = 19, Density = 620, Takes = wood, Catches = 3, BurnsFor = 60, Soaks = 0.25f, Freezes = true, Brittle = 1.4f, Burnt = Matter.Ash, Broken = Matter.Pine },
            new Passport { Matter = Matter.Hardwood, Name = "Клён, слива, ива", Hard = 24, Density = 760, Takes = wood, Catches = 4, BurnsFor = 70, Soaks = 0.2f, Freezes = true, Brittle = 1.4f, Burnt = Matter.Ash, Broken = Matter.Hardwood },
            new Passport { Matter = Matter.OldWood, Name = "Древний великан", Hard = 40, Density = 820, Takes = wood, Catches = 9, BurnsFor = 180, Soaks = 0.15f, Freezes = true, Brittle = 1.2f, Burnt = Matter.Ash, Broken = Matter.OldWood },
            new Passport { Matter = Matter.DeadWood, Name = "Сухостой", Hard = 10, Density = 430, Takes = wood, Catches = 1.6f, BurnsFor = 45, Soaks = 0.4f, Freezes = true, Brittle = 1.3f, Burnt = Matter.Ash, Broken = Matter.DeadWood },
            new Passport { Matter = Matter.Leaves, Name = "Листва", Hard = 0.05f, Density = 5, Takes = stems, Catches = 1.2f, BurnsFor = 6, Soaks = 0.08f, Freezes = true, Brittle = 3, Burnt = Matter.Ash, Broken = Matter.Leaves, Regrows = 12 },
            new Passport { Matter = Matter.Stone, Name = "Камень", Hard = 14, Density = 2650, Takes = rock, Freezes = true, Brittle = 1.35f, Burnt = Matter.Stone, Broken = Matter.Stone },
            new Passport { Matter = Matter.Water, Name = "Вода", Hard = 0, Density = 1000, Takes = none, Freezes = true, Burnt = Matter.Water, Broken = Matter.Water },
            new Passport { Matter = Matter.Ice, Name = "Лёд", Hard = 6, Density = 917, Takes = rock, Brittle = 1, Burnt = Matter.Water, Broken = Matter.Water },
            new Passport { Matter = Matter.Snow, Name = "Снег", Hard = 0.3f, Density = 250, Takes = ground, Burnt = Matter.Water, Broken = Matter.Snow },
            new Passport { Matter = Matter.Ash, Name = "Пепел", Hard = 0.2f, Density = 500, Takes = ground, Burnt = Matter.Ash, Broken = Matter.Ash, Regrows = 5 },
            new Passport { Matter = Matter.Litter, Name = "Лесная подстилка", Hard = 0.5f, Density = 300, Takes = ground, Catches = 1.6f, BurnsFor = 9, Soaks = 0.05f, Freezes = true, Burnt = Matter.Ash, Broken = Matter.Soil, Regrows = 8 },
            new Passport { Matter = Matter.Sand, Name = "Песок", Hard = 0.9f, Density = 1600, Takes = loose, Freezes = true, Burnt = Matter.Sand, Broken = Matter.Sand, Regrows = 3 },
            new Passport { Matter = Matter.Pebble, Name = "Галька", Hard = 3, Density = 1800, Takes = loose, Freezes = true, Burnt = Matter.Pebble, Broken = Matter.Pebble, Regrows = 4 },
            new Passport { Matter = Matter.Silt, Name = "Ил", Hard = 0.7f, Density = 1700, Takes = loose, Freezes = true, Burnt = Matter.Silt, Broken = Matter.Silt, Regrows = 2 },
            new Passport { Matter = Matter.Peat, Name = "Торф", Hard = 1.1f, Density = 1000, Takes = ground, Catches = 6, BurnsFor = 240, Soaks = 0, Freezes = true, Burnt = Matter.Ash, Broken = Matter.Peat, Regrows = 12 },
            new Passport { Matter = Matter.Scree, Name = "Осыпь", Hard = 5, Density = 1750, Takes = loose, Freezes = true, Burnt = Matter.Scree, Broken = Matter.Scree, Regrows = 10 },
            new Passport { Matter = Matter.Rubble, Name = "Рухляк", Hard = 16, Density = 2200, Takes = rock, Freezes = true, Burnt = Matter.Rubble, Broken = Matter.Scree, Regrows = 30 },
            new Passport { Matter = Matter.RockLight, Name = "Светлая скала", Hard = 50, Density = 2600, Takes = rock, Burnt = Matter.RockLight, Broken = Matter.Stone, Regrows = 60 },
            new Passport { Matter = Matter.RockDark, Name = "Тёмная скала", Hard = 75, Density = 2800, Takes = rock, Burnt = Matter.RockDark, Broken = Matter.Stone, Regrows = 60 },
            new Passport { Matter = Matter.Frost, Name = "Мёрзлая земля", Hard = 13, Density = 1900, Takes = frosty, Freezes = true, Burnt = Matter.Mud, Broken = Matter.Frost, Regrows = 9 },
        };

        public static Passport Of(Matter matter) => all[(int)matter];

        /// <summary>The state of a thing in the world, 0–1 each.</summary>
        public struct State
        {
            public float Burnt, Wet, Frozen;
        }

        /// <summary>How much of a force's strength works on a thing of this material in this state.</summary>
        public static float Works(Matter matter, ImpactKind kind, State state)
        {
            var pass = Of(matter);
            var share = pass.Share(kind);

            if (state.Frozen > 0.5f && (kind == ImpactKind.Blow || kind == ImpactKind.Blast || kind == ImpactKind.Cut))
            {
                share *= 1 + (pass.Brittle - 1) * state.Frozen;
            }

            // Charred wood crumbles.
            if (state.Burnt > 0.3f)
            {
                share *= 1 + state.Burnt;
            }

            return share;
        }

        /// <summary>Whether heat of this strength sets it alight: soaked things hardly catch, frozen and burnt-out ones not at all.</summary>
        public static bool Lights(Matter matter, float heat, State state)
        {
            var pass = Of(matter);

            if (!pass.Burns || state.Burnt > 0.9f || state.Frozen > 0.6f)
            {
                return false;
            }

            return heat * (1 - state.Wet * (1 - pass.Soaks)) >= pass.Catches;
        }
    }
}

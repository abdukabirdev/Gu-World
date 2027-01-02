using System;
using System.Collections.Generic;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Mannequin
{
    /// <summary>What the white man can do when asked.</summary>
    public static class Feats
    {
        const int L = -1, R = 1, Both = 0;
        static readonly V3 down = new V3(0, -1, 0), up = new V3(0, 1, 0), ahead = new V3(0, 0, 1), behind = new V3(0, 0, -1);
        static float Wave(double x) => (float)Math.Sin(x * Math.PI * 2);

        static List<Feat> all;
        public static IReadOnlyList<Feat> All => all ??= Made();

        /// <summary>Of himself, not when asked: getting up, warming himself, beating a fire out.</summary>
        public static readonly Feat FromBack = RiseBack(), FromFront = RiseFront(), Cold = Shivers(), Fire = Beats(), Throw = Throws();

        static List<Feat> Made()
        {
            const string calm = "Спокойно", supple = "Гибкость", leaps = "Прыжки и трюки", fight = "Бой", force = "Сила";

            return new List<Feat>
            {
                // ------------------------------------------------------------ Calm
                new Feat("Осмотреться", calm)
                    .Then(0.7f).Tip(0, -8).Bend(2, -20).Nod(0, -58).Reach(R, -0.10f, 0.20f, 0.20f, 1, 0.1f, 0.1f).Palm(R, new V3(-1, 0.15f, 0.1f), new V3(0, -1, 0.35f)).Grip(R, 0)
                    .Then(0.9f).Nod(3, -62)
                    .Then(1.1f).Tip(0, 8).Bend(2, 20).Nod(-2, 58)
                    .Then(0.8f).Nod(2, 62)
                    .Ends(0.9f),
                new Feat("Помахать рукой", calm) { Lives = (s, t) => Waves(s, t) }
                    .Then(0.5f).Reach(R, 0.22f, 0.36f, 0.12f, 1, -0.5f, -0.2f).Palm(R, up, ahead).Grip(R, 0).Nod(-4, 0, 5).Bend(0, 0, 5)
                    .Then(1.7f).Nod(-4, 0, 7)
                    .Ends(0.6f),
                new Feat("Поклон с кулаком в ладони", calm)
                    .Then(0.55f).Reach(Both, -0.160f, -0.14f, 0.37f, 1, -0.35f, 0).Palm(R, new V3(-1, 0.25f, 0.25f), new V3(0, 0.1f, -1)).Palm(L, new V3(-0.25f, 1, 0.15f), new V3(-1, -0.2f, -0.1f)).Grip(R, 1).Grip(L, 0.05f).Foot(Both, 0.06f, 0, 0, 12)
                    .Then(0.35f)
                    .Then(0.75f).Hips(0.950f, -0.07f).Tip(20).Bend(34).Nod(14)
                    .Then(0.55f)
                    .Then(0.70f).Hips(0.960f).Tip(0).Bend(0).Nod(0)
                    .Then(0.25f)
                    .Ends(0.55f),
                new Feat("Сесть в лотос", calm) { Lives = (s, t) => Breath(s, t, 2.2f, 6.6f) }
                    .Then(0.6f).Hips(0.56f, -0.06f).Tip(28).Bend(20).Foot(L, 0.02f, 0.10f, 0, 30).Foot(R, 0.06f, -0.06f, 30, 30).Knee(Both, 0.9f, 0, 1).Arm(Both, 50, 30, 20)
                    .Then(0.7f).Hips(0.125f, -0.10f).Tip(10).Bend(12).Nod(-4).Sole(L, -0.13f, 0.075f, 0.20f, new V3(-1, 0.05f, 0.15f), new V3(0, 0.4f, 1)).Sole(R, -0.13f, 0.125f, 0.13f, new V3(-1, 0.10f, 0.15f), new V3(0, 0.7f, 0.7f)).Knee(Both, 1, 0.1f, 0.5f).Arm(Both, 40, 30, 24)
                    .Then(0.7f).Tip(-3).Bend(-2).Nod(6).Reach(Both, 0.10f, -0.37f, 0.27f, 0.7f, -0.3f, -0.5f).Palm(Both, new V3(0.1f, -0.25f, 1), up).Grip(Both, 0.25f)
                    .Then(4.6f).Nod(8)
                    .Then(0.7f).Hips(0.16f, -0.02f).Tip(30).Bend(20).Nod(-10).Arm(Both, 60, 30, 20)
                    .Then(0.7f).Hips(0.56f, 0.02f).Tip(34).Bend(22).Foot(L, 0.06f, 0.06f, 0, 25).Foot(R, 0.08f, -0.05f, 20, 25).Knee(Both, 0.7f, 0, 1).Arm(Both, 46, 30, 16)
                    .Ends(0.8f),

                // ------------------------------------------------------------ Supple
                new Feat("Потянуться", supple)
                    .Then(0.9f).Hips(1.018f, 0.03f).Tip(-4).Bend(-16).Nod(-26).Reach(Both, -0.15f, 0.52f, -0.02f, 1, 0.3f, 0.3f).Palm(Both, new V3(-1, 0.1f, 0), up).Grip(Both, 0.3f).Foot(Both, 0.108f, 0, 30)
                    .Then(0.8f).Bend(-19).Nod(-30)
                    .Then(0.8f).Hips(0.955f, 0, 0.06f).Tip(0, 0, 9).Bend(0, 0, 40).Nod(0, 0, 14).Foot(Both, 0.15f, 0)
                    .Then(0.5f).Bend(0, 0, 44)
                    .Then(1.1f).Hips(0.955f, 0, -0.06f).Tip(0, 0, -9).Bend(0, 0, -40).Nod(0, 0, -14)
                    .Then(0.5f).Bend(0, 0, -44)
                    .Ends(1.0f),
                new Feat("Сложиться к носкам", supple)
                    .Then(0.7f).Reach(Both, 0, 0.53f, 0.05f).Bend(-6).Nod(-8).Foot(Both, 0.07f, 0, 0, 2)
                    .Then(1.2f).Hips(0.935f, -0.13f).Tip(78).Bend(72).Nod(34).Hand(Both, 0.10f, 0.045f, 0.10f, new V3(0, 0, 1)).Knee(Both, 0.05f, 0, 1).Elbow(Both, 0.9f, 0.2f, -0.3f)
                    .Then(1.3f).Tip(84).Bend(82).Nod(40).Hand(Both, 0.13f, 0.045f, 0.02f, new V3(0, 0, 1))
                    .Then(1.0f).Hips(0.945f, -0.06f).Tip(38).Bend(60).Nod(30).Arm(Both, 50, 8, 8)
                    .Ends(0.9f),
                new Feat("Мостик", supple)
                    .Then(0.7f).Hips(0.935f, 0.06f).Tip(-8).Bend(-26).Nod(-34).Reach(Both, 0.02f, 0.53f, -0.05f, 0.6f, 0.2f, 0.6f).Foot(Both, 0.17f, 0, 0, 10)
                    .Then(0.9f).Hips(0.78f, 0.10f).Tip(-42).Bend(-78).Nod(-46).Reach(Both, 0.03f, 0.53f, -0.08f, 0.5f, 0.2f, 0.9f).Knee(Both, 0.15f, 0.3f, 1)
                    .Then(0.5f).Hips(0.66f, -0.16f).Tip(-76).Bend(-112).Nod(-52).Hand(Both, 0.20f, 0.05f, -0.70f, new V3(0.15f, 0, 1)).Elbow(Both, 0.4f, 0.1f, 1)
                    .Then(0.5f).Hips(0.73f, -0.24f).Tip(-84).Bend(-122).Nod(-56)
                    .Then(0.9f).Hips(0.745f, -0.25f).Leg(L, 0, 0.10f, 1, 0.99f, 34).Knee(L, 0, 1, 0.2f)
                    .Then(0.7f)
                    .Then(0.7f).Hips(0.70f, -0.20f).Tip(-80).Bend(-116).Foot(L, 0.17f, 0, 0, 10).Knee(L, 0.15f, 0.3f, 1)
                    .Then(0.6f).Hips(0.77f, 0.11f).Tip(-38).Bend(-80).Nod(-40).Reach(Both, 0.03f, 0.53f, -0.06f, 0.5f, 0.2f, 0.9f)
                    .Then(0.7f).Hips(0.94f, 0.05f).Tip(-4).Bend(-18).Nod(-12).Arm(Both, 120, 10, 14)
                    .Ends(0.7f),
                new Feat("Шпагат", supple)
                    .Then(0.5f).Hips(0.90f, 0.10f).Foot(L, 0.09f, 0.36f, -8, 3).Foot(R, 0.09f, -0.18f, 34, 8).Arm(Both, 20, 12, 34)
                    .Then(1.1f).Hips(0.16f, 0.02f).Tip(6, -6).Bend(-4, 6).Sole(L, 0.06f, 0.075f, 0.80f, new V3(0, 0.55f, 0.85f), new V3(0, 0.85f, -0.5f)).Sole(R, 0.07f, 0.07f, -0.78f, new V3(0, -0.12f, -1), down).Knee(L, 0, 1, 0.1f).Knee(R, 0.15f, -1, 0.3f).Reach(Both, 0.50f, 0.06f, 0.02f, 0, -0.3f, -1).Palm(Both, new V3(1, 0.05f, 0), down).Grip(Both, 0)
                    .Then(0.9f).Hips(0.125f, 0.02f).Reach(Both, 0.06f, 0.53f, 0, 1, 0.1f, 0.2f).Palm(Both, up, new V3(-1, 0, 0)).Nod(-14).Bend(-10, 6)
                    .Then(1.0f).Hips(0.135f, 0.03f).Tip(24, -6).Bend(52, 4).Nod(6).Reach(Both, -0.08f, 0.20f, 0.49f, 1, 0, -0.3f).Palm(Both, new V3(0, 0.4f, 1), new V3(0, -1, 0.3f))
                    .Then(0.8f)
                    .Then(0.9f).Hips(0.16f, 0.02f).Tip(6).Bend(8).Nod(0).Hand(Both, 0.30f, 0.05f, 0.10f, new V3(0.3f, 0, 1))
                    .Then(0.9f).Hips(0.66f, -0.02f).Tip(38).Bend(26).Nod(-16).Foot(L, 0.10f, 0.30f).Foot(R, 0.10f, -0.26f, 46).Knee(Both, 0.1f, 0, 1).Arm(Both, 44, 20, 14)
                    .Ends(0.8f),
                new Feat("Нога к голове", supple)
                    .Then(0.5f).Hips(0.955f, 0, -0.085f).Leg(R, 0.10f, -0.45f, 0.80f, 0.56f, 10).Knee(R, 0.2f, 0.9f, 0.6f).Reach(R, 0.04f, -0.36f, 0.30f).Arm(L, 10, 10, 40).Foot(L, 0.075f, 0, 0, 14)
                    .Then(0.9f).Hips(0.965f, 0, -0.090f).Tip(-9, 0, 4).Bend(4, 0, -4).Leg(R, 0.16f, 0.92f, 0.52f, 0.995f, 26).Knee(R, 0, 0.3f, -1).Reach(R, 0.06f, 0.20f, 0.33f, 1, 0, -0.2f).Palm(R, new V3(-0.5f, 0.8f, 0.3f), new V3(-0.2f, 0, 1)).Grip(R, 0.6f).Reach(L, 0.49f, 0.12f, 0.02f, 0, -0.5f, -0.8f)
                    .Then(1.6f).Tip(-7, 0, 5)
                    .Then(0.8f).Hips(0.955f, 0, -0.085f).Tip(0).Bend(0).Leg(R, 0.10f, -0.40f, 0.80f, 0.6f, 10).Knee(R, 0.2f, 0.9f, 0.6f).Arm(R, 40, 50, 20).Arm(L, 6, 14, 30)
                    .Ends(0.6f),
                new Feat("Стойка журавля", supple) { Lives = (s, t) => Balance(s, t) }
                    .Then(0.7f).Hips(0.92f, 0, -0.085f).Leg(R, 0.06f, -0.42f, 0.66f, 0.55f, 30).Knee(R, 0.1f, 1, 0.5f).Foot(L, 0.075f, 0, 0, 12).Reach(Both, 0.36f, 0.27f, 0.05f, 0.3f, -1, -0.2f).Palm(Both, new V3(0.5f, -0.9f, 0), new V3(-0.8f, -0.4f, 0)).Grip(Both, 0.3f)
                    .Then(2.4f)
                    .Then(0.22f).Hips(0.90f, 0.02f, -0.085f).Tip(-14).Bend(10).Leg(R, 0, 0.16f, 1, 0.98f, -10).Knee(R, 0, 1, 0.1f).Reach(Both, 0.44f, 0.06f, -0.20f, 0, -1, 0)
                    .Then(0.20f)
                    .Then(0.4f).Hips(0.92f, 0, -0.07f).Tip(0).Bend(0).Leg(R, 0.06f, -0.6f, 0.6f, 0.6f, 20).Knee(R, 0.1f, 0.8f, 0.7f).Arm(Both, 10, 24, 30)
                    .Ends(0.5f),

                // ------------------------------------------------------------ Leaps
                new Feat("Кувырок", leaps) { Late = 0.01f }
                    .Then(0.40f).Hips(0.50f, 0.10f).Tip(46).Bend(44).Nod(20).Foot(Both, 0.10f, 0, 34, 4).Hand(Both, 0.19f, 0.045f, 0.46f).Elbow(Both, 0.9f, -0.2f, -0.4f)
                    .Then(0.24f).Hips(0.70f, 0.42f).Tip(112).Bend(80).Nod(64).Foot(Both, 0.10f, 0.03f, 62, 4).Knee(Both, 0.1f, 0.2f, 1)
                    .Then(0.18f).Hips(0.62f, 0.80f).Tip(176).Bend(98).Nod(70).Leg(Both, 0.06f, -0.55f, 0.75f, 0.74f, 24).Knee(Both, 0.1f, 1, 0.4f).Hand(Both, 0.20f, 0.05f, 0.50f)
                    .Then(0.18f).Hips(0.21f, 1.13f).Tip(246).Bend(92).Nod(50).Leg(Both, 0.07f, -0.35f, 0.62f, 0.52f, 14).Reach(Both, 0.02f, -0.24f, 0.40f)
                    .Then(0.20f).Hips(0.27f, 1.42f).Tip(328).Bend(74).Nod(20).Foot(Both, 0.11f, 1.58f, 10, 6).Knee(Both, 0.2f, 0.4f, 1).Reach(Both, 0, -0.06f, 0.50f)
                    .Then(0.24f).Hips(0.62f, 1.62f).Tip(396).Bend(30).Nod(-16).Foot(Both, 0.11f, 1.60f, 0, 6).Arm(Both, 52, 26, 14)
                    .Ends(0.42f, 1.62f, 0, 0, 360),
                new Feat("Сальто назад", leaps) { Late = 0.01f, Up = 0.62f, Down = 1.34f }
                    .Then(0.42f).Hips(0.60f, -0.10f).Tip(40).Bend(18).Nod(-22).Arm(Both, -66, 14, 14).Foot(Both, 0.12f, 0, 0, 6)
                    .Then(0.20f).Hips(1.06f, -0.03f).Tip(-12).Bend(-22).Nod(-18).Arm(Both, 168, 8, 12).Foot(Both, 0.12f, 0, 52, 6)
                    .Then(0.18f).Hips(1.50f, -0.22f).Tip(-82).Bend(26).Nod(-8).Leg(Both, 0.07f, -0.30f, 0.55f, 0.46f, 20).Knee(Both, 0.12f, 1, 0.5f).Reach(Both, 0.03f, -0.34f, 0.30f)
                    .Then(0.18f).Hips(1.66f, -0.38f).Tip(-196).Bend(44).Nod(14).Leg(Both, 0.07f, -0.25f, 0.50f, 0.42f, 20).Reach(Both, 0.03f, -0.36f, 0.26f)
                    .Then(0.18f).Hips(1.38f, -0.52f).Tip(-286).Bend(20).Nod(-16).Leg(Both, 0.07f, -0.9f, 0.40f, 0.84f, 10).Knee(Both, 0.1f, 0.5f, 1).Arm(Both, 70, 20, 30)
                    .Then(0.18f).Hips(0.90f, -0.62f).Tip(-336).Bend(14).Nod(-16).Foot(Both, 0.13f, -0.58f, 22, 8).Knee(Both, 0.1f, 0, 1).Arm(Both, 62, 20, 34)
                    .Then(0.16f).Hips(0.60f, -0.66f).Tip(-322).Bend(26).Nod(-22).Foot(Both, 0.13f, -0.58f, 0, 8).Arm(Both, 54, 26, 26)
                    .Ends(0.55f, -0.58f, 0, 0, -360),
                new Feat("Сальто вперёд", leaps) { Late = 0.01f, Up = 0.62f, Down = 1.30f }
                    .Then(0.42f).Hips(0.62f, -0.04f).Tip(30).Bend(14).Nod(-16).Arm(Both, -48, 14, 16).Foot(Both, 0.12f, 0, 0, 6)
                    .Then(0.20f).Hips(1.06f, 0.10f).Tip(14).Bend(-4).Nod(6).Arm(Both, 160, 20, 12).Foot(Both, 0.12f, 0, 52, 6)
                    .Then(0.17f).Hips(1.48f, 0.36f).Tip(96).Bend(64).Nod(40).Leg(Both, 0.07f, -0.35f, 0.50f, 0.46f, 20).Knee(Both, 0.12f, 1, 0.5f).Reach(Both, 0.03f, -0.34f, 0.28f)
                    .Then(0.17f).Hips(1.62f, 0.62f).Tip(206).Bend(78).Nod(44).Leg(Both, 0.07f, -0.25f, 0.48f, 0.42f, 20).Reach(Both, 0.03f, -0.36f, 0.26f)
                    .Then(0.17f).Hips(1.36f, 0.86f).Tip(300).Bend(40).Nod(10).Leg(Both, 0.07f, -0.9f, 0.34f, 0.82f, 10).Knee(Both, 0.1f, 0.5f, 1).Arm(Both, 40, 20, 40)
                    .Then(0.17f).Hips(0.88f, 1.04f).Tip(352).Bend(22).Nod(-12).Foot(Both, 0.14f, 1.10f, 0, 8).Knee(Both, 0.1f, 0, 1).Arm(Both, 30, 20, 50)
                    .Then(0.17f).Hips(0.58f, 1.08f).Tip(392).Bend(30).Nod(-22).Arm(Both, 50, 26, 30)
                    .Ends(0.55f, 1.10f, 0, 0, 360),
                new Feat("Колесо", leaps) { Late = 0.01f }
                    .Then(0.34f).Hips(0.93f, 0, 0.16f).Tip(0, 0, 4).Reach(Both, 0.16f, 0.50f, 0, 0.3f, 0, -1).Palm(Both, up, ahead).Leg(R, 0.55f, -0.90f, 0.05f, 0.96f, 20)
                    .Then(0.24f).Hips(0.86f, 0, 0.52f).Tip(0, 0, -34).Bend(0, 0, -10).Foot(R, 0.74f, 0, 0, 80)
                    .Then(0.20f).Hips(0.90f, 0, 0.88f).Tip(0, 0, -92).Bend(0, 0, -14).Hand(R, 1.34f, 0.05f, 0, new V3(0.1f, 0, -1)).Leg(L, 0.42f, -0.9f, 0, 0.99f, 26)
                    .Then(0.18f).Hips(1.05f, 0, 1.30f).Tip(0, 0, -150).Bend(0, 0, 0).Hand(L, -1.74f, 0.05f, 0, new V3(0.1f, 0, -1)).Leg(R, 0.80f, -0.75f, 0, 0.99f, 26).Leg(L, 0.80f, -0.75f, 0, 0.99f, 26)
                    .Then(0.18f).Hips(1.05f, 0, 1.76f).Tip(0, 0, -208).Leg(Both, 0.84f, -0.70f, 0, 0.99f, 26)
                    .Then(0.20f).Hips(0.92f, 0, 2.20f).Tip(0, 0, -268).Bend(0, 0, 12).Reach(R, 0.16f, 0.50f, 0, 0.3f, 0, -1).Leg(L, 0.40f, -0.9f, 0, 0.98f, 10)
                    .Then(0.20f).Hips(0.86f, 0, 2.56f).Tip(0, 0, -322).Bend(0, 0, 10).Foot(L, -2.36f, 0, 0, 80).Reach(L, 0.16f, 0.50f, 0, 0.3f, 0, -1).Leg(R, 0.52f, -0.9f, 0, 0.97f, 16)
                    .Then(0.26f).Hips(0.93f, 0, 2.84f).Tip(0, 0, -356).Bend(0).Foot(R, 2.98f, 0, 0, 30).Foot(L, -2.52f, 0, 30, 60).Reach(Both, 0.34f, 0.40f, 0, 0.3f, 0, -1)
                    .Ends(0.55f, 0, 2.80f, 0, 0, -360),
                new Feat("Стойка на руках", leaps) { Late = 0.01f, Lives = (s, t) => Upside(s, t) }
                    .Then(0.40f).Hips(0.93f, 0.10f).Reach(Both, 0.03f, 0.53f, 0.04f, 0.5f, 0, 0.5f).Foot(L, 0.09f, 0.42f, -10).Bend(-6)
                    .Then(0.32f).Hips(0.80f, 0.42f).Tip(44).Bend(20).Foot(L, 0.09f, 0.46f).Foot(R, 0.09f, 0, 50)
                    .Then(0.28f).Hips(0.90f, 0.66f).Tip(104).Bend(14).Nod(-20).Hand(Both, 0.20f, 0.05f, 1.02f).Leg(R, 0.05f, -1, -0.16f, 0.99f, 28).Elbow(Both, 0.7f, -0.6f, -0.3f)
                    .Then(0.32f).Hips(1.06f, 0.94f).Tip(152).Bend(4).Nod(-26).Leg(R, 0.05f, -1, -0.30f, 0.99f, 30).Leg(L, 0.05f, -1, 0.50f, 0.93f, 30)
                    .Then(0.34f).Hips(1.105f, 1.02f).Tip(180).Bend(-4).Nod(-30).Leg(Both, 0.03f, -1, 0, 1, 34)
                    .Then(0.9f).Tip(181)
                    .Then(0.5f).Leg(L, 0.02f, -0.75f, 0.90f, 0.99f, 34).Leg(R, 0.02f, -0.85f, -0.75f, 0.99f, 34)
                    .Then(0.6f)
                    .Then(0.5f).Leg(Both, 0.03f, -1, 0, 1, 34).Tip(178)
                    .Then(0.34f).Hips(1.03f, 0.90f).Tip(146).Bend(6).Leg(R, 0.05f, -1, 0.55f, 0.98f, 24).Leg(L, 0.05f, -1, -0.15f, 0.99f, 30)
                    .Then(0.32f).Hips(0.90f, 0.66f).Tip(100).Bend(14).Nod(-14).Foot(R, 0.09f, 0.42f, 30).Leg(L, 0.05f, -1, -0.10f, 0.98f, 20)
                    .Then(0.32f).Hips(0.82f, 0.36f).Tip(46).Bend(18).Arm(Both, 120, 10, 14).Foot(R, 0.09f, 0.42f).Foot(L, 0.09f, 0.04f, 40)
                    .Ends(0.55f, 0.40f),
                new Feat("Подъём рывком", leaps) { Late = 0.01f, Up = 3.36f, Down = 3.72f }
                    .Then(0.50f).Hips(0.50f, -0.10f).Tip(36).Bend(30).Foot(Both, 0.11f, 0, 20, 6).Arm(Both, 44, 20, 16)
                    .Then(0.50f).Hips(0.13f, -0.36f).Tip(-14).Bend(36).Nod(6).Foot(Both, 0.11f, 0.02f, 0, 6).Knee(Both, 0.1f, 0.6f, 1).Hand(Both, 0.26f, 0.05f, -0.50f, new V3(0.3f, 0, 1))
                    .Then(0.60f).Hips(0.105f, -0.42f).Tip(-86).Bend(4).Nod(6).Leg(Both, 0.06f, -1, 0.05f, 0.99f, 20).Reach(Both, 0.12f, -0.50f, 0.05f)
                    .Then(0.50f)
                    .Then(0.55f).Hips(0.42f, -0.66f).Tip(-176).Bend(74).Nod(36).Leg(Both, 0.05f, -0.22f, 1, 0.97f, 16).Knee(Both, 0.1f, 1, 0.4f).Hand(Both, 0.20f, 0.06f, -0.98f, new V3(0.1f, 0, 1)).Elbow(Both, 0.5f, 0.6f, 0.9f)
                    .Then(0.45f).Hips(0.40f, -0.68f).Tip(-182).Bend(80)
                    .Then(0.26f).Hips(0.80f, -0.44f).Tip(-104).Bend(-16).Nod(-6).Leg(Both, 0.05f, -1, 0.02f, 0.99f, 16).Hand(Both, 0.20f, 0.06f, -0.98f, new V3(0.1f, 0, 1))
                    .Then(0.30f).Hips(0.66f, -0.04f).Tip(-50).Bend(-30).Nod(16).Foot(Both, 0.14f, 0.06f, 12, 10).Knee(Both, 0.15f, 0.3f, 1).Arm(Both, 150, 16, 24)
                    .Then(0.24f).Hips(0.58f, 0.02f).Tip(14).Bend(20).Nod(0).Foot(Both, 0.14f, 0.06f, 0, 10).Arm(Both, 76, 24, 30)
                    .Ends(0.55f, 0.06f),
                new Feat("Сальто боком", leaps) { Late = 0.01f, Up = 0.58f, Down = 1.20f }
                    .Then(0.36f).Hips(0.64f, 0, -0.04f).Tip(20, 0, 10).Bend(10, 0, 10).Arm(Both, 10, 20, 40).Foot(Both, 0.14f, 0, 0, 8)
                    .Then(0.22f).Hips(1.04f, 0, 0.16f).Tip(0, 0, -16).Bend(0, 0, -18).Reach(Both, 0.20f, 0.48f, 0).Foot(R, 0.14f, 0, 50, 8).Leg(L, 0.8f, -0.7f, 0, 0.96f, 20)
                    .Then(0.20f).Hips(1.42f, 0, 0.56f).Tip(0, 0, -118).Bend(0, 0, -10).Leg(Both, 0.78f, -0.70f, 0, 0.97f, 26).Reach(Both, 0.10f, -0.36f, 0.18f)
                    .Then(0.20f).Hips(1.46f, 0, 0.98f).Tip(0, 0, -224).Leg(Both, 0.80f, -0.70f, 0, 0.97f, 26)
                    .Then(0.22f).Hips(1.02f, 0, 1.36f).Tip(0, 0, -318).Bend(0, 0, 8).Foot(L, -1.24f, 0, 14, 30).Leg(R, 0.62f, -0.8f, 0, 0.96f, 16).Arm(Both, 10, 14, 64)
                    .Then(0.22f).Hips(0.72f, 0, 1.52f).Tip(18, 0, -356).Bend(14).Foot(L, -1.24f, 0, 0, 20).Foot(R, 1.80f, 0, 0, 20).Arm(Both, 34, 24, 40)
                    .Ends(0.5f, 0, 1.52f, 0, 0, -360),

                // ------------------------------------------------------------ Fight
                new Feat("Серия ударов", fight) { Late = 0.02f }
                    .Then(0.34f).With(Guard)
                    .Then(0.26f)
                    .Then(0.11f).Hips(0.90f, 0.10f).Tip(4, 42).Bend(4, 16).Reach(L, -0.10f, 0.00f, 0.53f, 0.5f, -0.8f, 0).Palm(L, ahead, down)
                    .Then(0.15f).With(Guard)
                    .Then(0.13f).Hips(0.89f, 0.14f).Tip(6, -18).Bend(6, -34).Nod(-4, 30).Reach(R, -0.16f, 0.02f, 0.53f, 0.6f, -0.7f, 0).Palm(R, ahead, down).Foot(R, 0.14f, -0.24f, 44, 10)
                    .Then(0.17f).With(Guard)
                    .Then(0.12f).Hips(0.86f, 0.06f).Tip(6, 8).Bend(4, -18).Nod(-4, 8).Reach(L, 0.26f, -0.05f, 0.16f, 0.8f, 0.1f, -0.5f)
                    .Then(0.13f).Hips(0.88f, 0.10f).Tip(4, 62).Bend(2, 30).Nod(-4, -50).Reach(L, -0.22f, 0.04f, 0.36f, 1, 0.35f, 0.1f).Palm(L, new V3(-1, 0, 0.35f), new V3(0, -0.2f, -1)).Foot(L, 0.10f, 0.28f, 30, -34)
                    .Then(0.20f).With(Guard)
                    .Then(0.14f).Hips(0.78f, 0.06f).Tip(14, 50).Bend(14, 10).Reach(R, 0.06f, -0.36f, 0.14f)
                    .Then(0.13f).Hips(0.95f, 0.14f).Tip(-4, -12).Bend(-8, -24).Nod(-8, 24).Reach(R, -0.14f, 0.12f, 0.34f, 0.3f, -1, 0.2f).Palm(R, up, behind).Foot(R, 0.14f, -0.20f, 48, 4)
                    .Then(0.30f).With(Guard)
                    .Then(0.3f)
                    .Ends(0.45f),
                new Feat("Удар ногой с разворота", fight) { Late = 0.02f }
                    .Then(0.34f).With(Guard)
                    .Then(0.20f)
                    .Then(0.20f).Hips(0.90f, 0.12f, -0.06f).Tip(0, 4, 10).Bend(0, -14, -6).Nod(0, 6).Foot(L, 0.08f, 0.20f, 14, 50).Leg(R, 0.75f, -0.30f, 0.45f, 0.50f, 30).Knee(R, 0.9f, 0.3f, 0.6f).Arm(R, -30, 30, 30)
                    .Then(0.15f).Hips(0.94f, 0.14f, -0.08f).Tip(4, -84, 42).Bend(0, -6, -26).Nod(0, 70, -10).Foot(L, 0.08f, 0.20f, 22, 110).Leg(R, 1, 0.34f, 0.10f, 0.985f, 34).Knee(R, 0.2f, 0.2f, 1).Arm(R, -50, 12, 30).Reach(L, -0.10f, -0.05f, 0.24f)
                    .Then(0.09f).Tip(4, -104, 42).Leg(R, 1, 0.34f, 0.26f, 0.985f, 34)
                    .Then(0.20f).Hips(0.93f, 0.14f, -0.06f).Tip(0, -96, 16).Bend(0).Nod(0, 64).Leg(R, 0.60f, -0.50f, 0.55f, 0.56f, 20).Knee(R, 0.5f, 0.3f, 1).Arm(R, 20, 70, 20)
                    .Then(0.30f).Hips(0.89f, 0.16f).Tip(4, -62).Bend(4, -10).Nod(0, 60).Foot(L, 0.10f, 0.02f, 0, 40).Foot(R, 0.10f, 0.42f, 0, -30).Knee(Both, 0.1f, 0, 1).Reach(R, -0.08f, -0.04f, 0.30f).Reach(L, -0.10f, -0.06f, 0.20f).Grip(Both, 1)
                    .Then(0.3f)
                    .Ends(0.5f, 0.16f),
                new Feat("Бросок силы", fight) { Late = 0.03f }
                    .Then(0.40f).Hips(0.84f, -0.06f).Tip(4, 30).Bend(4, 26).Nod(0, -46).Foot(L, 0.12f, 0.20f, 0, 0).Foot(R, 0.16f, -0.22f, 0, 40).Reach(R, 0.06f, -0.30f, 0.06f, 0.4f, -0.1f, -1).Reach(L, -0.34f, -0.28f, 0.16f, 0.8f, -0.4f, 0).Palm(Both, new V3(0.1f, 0.5f, 0.9f), new V3(-1, 0.1f, 0)).Grip(Both, 0.35f)
                    .Then(0.45f).Hips(0.80f, -0.10f).Tip(6, 36).Bend(6, 32).Nod(0, -54)
                    .Then(0.15f).Hips(0.88f, 0.22f).Tip(10, -6).Bend(8, -8).Nod(-12, 10).Foot(L, 0.12f, 0.46f).Foot(R, 0.16f, -0.24f, 40, 24).Reach(Both, -0.12f, 0.02f, 0.525f, 0.9f, -0.5f, 0).Palm(Both, new V3(0.25f, 0.95f, 0.2f), ahead).Grip(Both, 0)
                    .Then(0.35f).Hips(0.87f, 0.23f)
                    .Then(0.35f).Hips(0.92f, 0.10f).Tip(2).Bend(2).Nod(0).Arm(Both, 44, 30, 14).Foot(R, 0.12f, 0.10f, 0, 10)
                    .Ends(0.5f, 0.30f),

                // ------------------------------------------------------------ Strength
                new Feat("Отжимания", force) { Late = 0 }
                    .Then(0.55f).Hips(0.46f, 0.02f).Tip(46).Bend(40).Nod(-10).Foot(Both, 0.11f, 0, 36, 4).Hand(Both, 0.24f, 0.045f, 0.42f).Elbow(Both, 0.7f, -0.6f, -0.4f)
                    .Then(0.34f).Hips(0.43f, -0.02f).Tip(72).Bend(2).Nod(-22).Foot(Both, 0.10f, -0.88f, 72, 0)
                    .With(f =>
                    {
                        for (var i = 0; i < 4; i++)
                        {
                            f.Then(0.44f).Hips(0.205f, 0.02f).Tip(86).Bend(0).Nod(-24).Then(0.44f).Hips(0.43f, -0.02f).Tip(72).Bend(2).Nod(-22);
                        }
                    })
                    .Then(0.36f).Hips(0.48f, 0.04f).Tip(50).Bend(38).Nod(-10).Foot(Both, 0.11f, 0, 36, 4)
                    .Ends(0.6f),
                new Feat("Приседания", force) { Late = 0.02f }
                    .With(f =>
                    {
                        for (var i = 0; i < 4; i++)
                        {
                            f.Then(0.55f).Hips(0.42f, -0.14f).Tip(30).Bend(16).Nod(-26).Reach(Both, -0.02f, 0.02f, 0.52f).Palm(Both, ahead, down).Grip(Both, 0).Foot(Both, 0.15f, 0, 0, 16).Knee(Both, 0.28f, 0, 1)
                                .Then(0.50f).Hips(0.955f, 0).Tip(0).Bend(0).Nod(0).Arm(Both, 12, 14, 9);
                        }
                    })
                    .Ends(0.4f),
                new Feat("Уголок и прыжок", force) { Late = 0.02f, Up = 0.50f, Down = 1.02f }
                    .Then(0.34f).Hips(0.60f, -0.08f).Tip(36).Bend(16).Nod(-20).Arm(Both, -56, 14, 14).Foot(Both, 0.11f, 0, 0, 4)
                    .Then(0.16f).Hips(1.06f).Tip(-2).Bend(-8).Nod(-6).Arm(Both, 120, 10, 14).Foot(Both, 0.11f, 0, 52, 4)
                    .Then(0.26f).Hips(1.52f, 0.04f).Tip(14).Bend(36).Nod(6).Leg(Both, 0.55f, 0.06f, 1, 0.98f, 30).Knee(Both, 0, 1, 0).Reach(Both, 0.22f, -0.12f, 0.50f)
                    .Then(0.26f).Hips(1.00f, 0.04f).Tip(4).Bend(6).Nod(-6).Foot(Both, 0.13f, 0.06f, 40, 6).Knee(Both, 0.1f, 0, 1).Arm(Both, 40, 20, 50)
                    .Then(0.18f).Hips(0.64f, 0).Tip(32).Bend(16).Nod(-18).Foot(Both, 0.13f, 0.06f, 0, 6).Arm(Both, 50, 24, 24)
                    .Ends(0.5f, 0.06f),
            };
        }

        /// <summary>A fighter's guard: the left side before, the hands at the chin.</summary>
        static void Guard(Feat f) => f.Hips(0.885f, 0.02f).Tip(4, 32).Bend(8, 8).Nod(-4, -36).Foot(L, 0.10f, 0.28f, 0, -4).Foot(R, 0.14f, -0.20f, 26, 40).Knee(Both, 0.1f, 0, 1)
            .Reach(L, -0.06f, -0.05f, 0.34f, 0.35f, -1, 0).Palm(L, new V3(-0.25f, 0.85f, 0.45f), new V3(-0.9f, 0, -0.3f)).Reach(R, -0.10f, -0.07f, 0.24f, 0.35f, -1, 0).Palm(R, new V3(-0.25f, 0.9f, 0.3f), new V3(-0.9f, 0, -0.4f)).Grip(Both, 1);

        static void Waves(Stance s, float t)
        {
            var on = Math.Min(1, Math.Max(0, (t - 0.4f) * 4)) * Math.Min(1, Math.Max(0, (2.3f - t) * 4));
            var b = Stance.At(1, 0);
            var w = Wave(t * 2.2);
            s.Row[b + Stance.Free] += 0.26f * w * on;
            s.Row[b + Stance.EndTo] += 0.55f * Wave(t * 2.2 - 0.09) * on;
        }

        static void Breath(Stance s, float t, float from, float to)
        {
            var on = Math.Min(1, Math.Max(0, t - from)) * Math.Min(1, Math.Max(0, to - t));
            var w = Wave(t / 3.4f) * on;
            s.Row[Stance.Chest] -= 2.2f * w;
            s.Row[Stance.Waist] -= 1.0f * w;
            s.Row[Stance.Head] += 2.0f * w;
            s.Row[Stance.At(0, Stance.Lift)] += 2 * w;
            s.Row[Stance.At(1, Stance.Lift)] += 2 * w;
        }

        static void Balance(Stance s, float t)
        {
            var on = Math.Min(1, Math.Max(0, (t - 0.5f) * 2)) * Math.Min(1, Math.Max(0, (3.0f - t) * 4));
            float a = Wave(t * 0.62) * on, b = Wave(t * 1.45 + 0.2) * on;
            s.Row[Stance.HipsAt] += 0.008f * a;
            s.Row[Stance.Lean + 2] += 1.6f * a + 0.8f * b;
            s.Row[Stance.Waist + 2] -= 2.0f * a;
            s.Row[Stance.At(0, Stance.Free) + 1] += 0.06f * b;
            s.Row[Stance.At(1, Stance.Free) + 1] -= 0.06f * b;
        }

        static void Upside(Stance s, float t)
        {
            var on = Math.Min(1, Math.Max(0, (t - 1.7f) * 2)) * Math.Min(1, Math.Max(0, (4.1f - t) * 3));
            float a = Wave(t * 0.8) * on, b = Wave(t * 1.9) * on;
            s.Row[Stance.HipsAt + 2] += 0.010f * a;
            s.Row[Stance.Lean] += 2.0f * a + 0.8f * b;
            s.Row[Stance.Waist] -= 2.4f * a;
        }

        // ------------------------------------------------------------------ Not when asked

        /// <summary>From lying on the back.</summary>
        static Feat RiseBack()
        {
            var f = new Feat("Встаёт", "") { Late = 0.01f };
            OnBack(f);

            return f
                .Then(0.55f).Hips(0.12f, 0.02f).Tip(-62).Bend(44).Nod(20).Foot(R, 0.14f, 0.40f, 0, 8).Knee(R, 0.1f, 1, 0.5f).Hand(L, 0.34f, 0.05f, -0.42f, new V3(0.6f, 0, 1)).Reach(R, 0, -0.10f, 0.45f)
                .Then(0.45f).Hips(0.24f, 0.08f, 0.02f).Tip(-2, 24).Bend(46).Nod(0).Foot(R, 0.12f, 0.36f, 0, 8).Sole(L, 0.12f, 0.085f, 0.30f, new V3(0.2f, 0.25f, 1), new V3(0, 1, -0.25f)).Knee(L, 0.6f, 0.9f, 0.6f).Hand(L, 0.36f, 0.05f, -0.24f, new V3(0.7f, 0, 1)).Arm(R, 50, 40, 20)
                .Then(0.45f).Hips(0.52f, 0.20f).Tip(46, 10).Bend(36).Nod(-16).Foot(Both, 0.12f, 0.30f, 14, 8).Knee(Both, 0.15f, 0.2f, 1).Hand(L, 0.24f, 0.05f, 0.56f, new V3(0.3f, 0, 1)).Arm(R, 40, 40, 16)
                .Ends(0.70f, 0.30f);
        }

        static void OnBack(Feat f) => f.Hips(0.105f).Tip(-88).Bend(3).Nod(4).Leg(L, 0.10f, -1, 0.03f, 0.985f, 10).Leg(R, 0.16f, -1, 0.10f, 0.95f, 10).Knee(Both, 0.3f, 0.3f, 1).Reach(Both, 0.20f, -0.46f, 0.02f);

        /// <summary>From lying on the face: pushes up, draws the knees in, stands.</summary>
        static Feat RiseFront()
        {
            var f = new Feat("Встаёт", "") { Late = 0.01f };
            f.Hips(0.100f).Tip(88).Bend(-4).Nod(-10, 40).Leg(Both, 0.12f, -1, -0.03f, 0.985f, 40).Hand(Both, 0.30f, 0.045f, 0.44f).Elbow(Both, 0.8f, -0.4f, -0.6f);

            return f
                .Then(0.50f).Hips(0.17f, -0.04f).Tip(76).Bend(-26).Nod(-24).Hand(Both, 0.24f, 0.045f, 0.36f)
                .Then(0.45f).Hips(0.47f, -0.18f).Tip(70).Bend(22).Nod(-20).Sole(Both, 0.11f, 0.09f, -0.60f, new V3(0, -0.35f, -1), new V3(0, -1, 0.35f)).Knee(Both, 0.15f, 0, 1)
                .Then(0.42f).Hips(0.52f, -0.04f).Tip(54).Bend(34).Nod(-22).Foot(R, 0.12f, 0.16f, 0, 8).Foot(L, 0.11f, -0.42f, 62, 4).Hand(L, 0.20f, 0.045f, 0.36f).Reach(R, 0.02f, -0.34f, 0.28f)
                .Then(0.45f).Hips(0.74f, 0.10f).Tip(30).Bend(24).Nod(-16).Foot(L, 0.11f, 0.02f, 34, 6).Arm(Both, 40, 30, 14)
                .Ends(0.55f, 0.14f);
        }

        /// <summary>Hugs himself and trembles.</summary>
        static Feat Shivers() => new Feat("Мёрзнет", "")
        {
            Lives = (s, t) =>
            {
                var on = Math.Min(1, Math.Max(0, (t - 0.3f) * 2)) * Math.Min(1, Math.Max(0, (3.2f - t) * 2));
                var w = Wave(t * 9.5) * on * (0.6f + 0.4f * Wave(t * 0.9));
                s.Row[Stance.Chest + 1] += 1.5f * w;
                s.Row[Stance.Chest] += 0.9f * Wave(t * 11.3) * on;
                s.Row[Stance.Head + 1] -= 2.2f * w;
                s.Row[Stance.HipsAt] += 0.004f * w;
                s.Row[Stance.HipsAt + 1] += 0.010f * Wave(t * 2.3) * on;
            },
        }
            .Then(0.5f).Hips(0.90f).Tip(12).Bend(26).Nod(12).Reach(R, -0.28f, -0.10f, 0.20f, 0.5f, -1, 0.2f).Palm(R, new V3(-1, 0.25f, -0.1f), new V3(-0.2f, 0, -1)).Reach(L, -0.28f, -0.15f, 0.24f, 0.5f, -1, 0.2f).Palm(L, new V3(-1, 0.25f, -0.1f), new V3(-0.2f, 0, -1)).Foot(Both, 0.07f, 0, 0, 0).Knee(Both, -0.05f, 0, 1)
            .Then(2.3f).Hips(0.89f).Bend(30)
            .Ends(0.7f);

        /// <summary>Beats the fire out of himself.</summary>
        static Feat Beats() => new Feat("Сбивает огонь", "") { Late = 0.01f }
            .With(f =>
            {
                for (var i = 0; i < 4; i++)
                {
                    var s = i % 2 == 0 ? 1 : -1;
                    f.Then(0.17f).Hips(0.86f, -0.02f, 0.03f * s).Tip(22, 10 * s).Bend(26, 14 * s).Nod(8, 6 * s).Reach(s, -0.10f, -0.42f, 0.24f).Palm(s, new V3(-0.4f, -1, 0.1f), new V3(-0.3f, 0, -1)).Reach(-s, 0.05f, -0.20f, 0.34f).Foot(s, 0.13f, 0.05f).Foot(-s, 0.13f, -0.02f, 24)
                        .Then(0.17f).Hips(0.88f, -0.02f, -0.03f * s).Reach(-s, -0.12f, -0.26f, 0.20f).Palm(-s, new V3(-0.6f, -0.6f, 0), new V3(-0.2f, 0, -1)).Reach(s, 0.05f, -0.26f, 0.34f);
                }
            })
            .Ends(0.5f);

        /// <summary>One throw with the right hand, short: what goes with every force he sends.</summary>
        static Feat Throws() => new Feat("Бросает", "") { Late = 0.02f }
            .Then(0.10f).Hips(0.93f, -0.02f).Tip(2, 18).Bend(0, 24).Nod(0, -34).Reach(R, 0.16f, 0.06f, -0.06f, 0.8f, -0.4f, -0.4f).Arm(L, 46, 30, 16).Foot(R, 0.12f, -0.14f, 20, 20)
            .Then(0.09f).Hips(0.93f, 0.08f).Tip(6, -12).Bend(8, -26).Nod(-8, 30).Reach(R, -0.08f, 0.08f, 0.52f, 0.8f, -0.5f, 0).Palm(R, new V3(0, 0.95f, 0.35f), ahead).Grip(R, 0).Arm(L, -24, 30, 20).Foot(R, 0.12f, -0.14f, 42, 16)
            .Then(0.16f)
            .Ends(0.40f);
    }
}

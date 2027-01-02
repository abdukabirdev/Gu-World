using System;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Mannequin
{
    /// <summary>
    /// How one goes on two feet: from a slow walk to a sprint, creeping, turning about, standing. Nothing here is a recording: a foot is set down
    /// on a place of the land and stays on it until the body has gone over it, then swings to where the body will be. Places are the world's,
    /// the stance that comes out is told in the figure's own space (its feet's ground at 0, looking along +z).
    /// </summary>
    public sealed class Stride
    {
        sealed class Sole
        {
            public int Side;
            /// <summary>Where it is set, or whence it swings; the world's.</summary>
            public V3 At;
            public float Turned;
            public bool Flies;
            /// <summary>How far it has swung, 0–1, and how long a swing of its own takes (a step on the spot).</summary>
            public float Gone, Long;
            /// <summary>How its heel stood when it left the ground.</summary>
            public float Heel;
        }

        readonly Sole[] soles = { new Sole { Side = -1 }, new Sole { Side = 1 } };
        float phase, going, lean, side, sink, sinking, tall = 0.96f, breath, rest;
        bool stood;
        V3 last;

        /// <summary>The land's height at a place of the world.</summary>
        public delegate float Land(float x, float z);

        /// <summary>A foot has come down: where, how hard (0–1).</summary>
        public Action<V3, float> Trod;

        static float Mix(float a, float b, float t) => a + (b - a) * t;
        static float Clamp(float x, float a = 0, float b = 1) => Math.Max(a, Math.Min(b, x));
        static float Step(float a, float b, float x)
        {
            var t = Clamp((x - a) / (b - a));

            return t * t * (3 - 2 * t);
        }

        static float Sin(double turns) => (float)Math.Sin(turns * Math.PI * 2);
        static float Cos(double turns) => (float)Math.Cos(turns * Math.PI * 2);

        /// <summary>It begins anew, standing here.</summary>
        public void Stand(V3 at, float yaw, Land land)
        {
            foreach (var sole in soles)
            {
                sole.At = Place(sole, at, yaw, land);
                sole.Turned = yaw + 7 * sole.Side;
                sole.Flies = false;
            }

            (going, lean, side, sink, sinking, phase) = (0, 0, 0, 0, 0, 0);
            last = new V3();
            stood = true;
        }

        static V3 Place(Sole sole, V3 at, float yaw, Land land, float wide = 0.108f, float ahead = 0)
        {
            var by = Turn.About(V3.Up, yaw) * new V3(wide * sole.Side, 0, ahead);

            return new V3(at.X + by.X, land(at.X + by.X, at.Z + by.Z), at.Z + by.Z);
        }

        /// <summary>They came down from a height: the knees take it, metres a second.</summary>
        public void Land_(float speed) => sinking -= Math.Min(4.2f, speed * 0.42f);

        /// <summary>
        /// One frame: where the body is (its feet's height), how it is turned, how it moves over the ground, how low it goes (0–1), how much it is busy with its arms elsewhere.
        /// </summary>
        public Stance Go(V3 at, float yaw, V3 speed, float low, Land land, float dt)
        {
            if (!stood)
            {
                Stand(at, yaw, land);
            }

            var body = Turn.About(V3.Up, yaw);
            var v = (float)Math.Sqrt(speed.X * speed.X + speed.Z * speed.Z);
            // What pulls it: leaning into a start, back at a stop, inward in a turn.
            var pull = body.Back * ((speed - last) * (1 / Math.Max(0.001f, dt)));
            last = speed;
            lean += (Clamp(pull.Z, -14, 14) - lean) * (1 - (float)Math.Exp(-7 * dt));
            side += (Clamp(pull.X, -14, 14) - side) * (1 - (float)Math.Exp(-7 * dt));
            going += ((v > 0.16f ? 1 : 0) - going) * (1 - (float)Math.Exp(-(v > 0.16f ? 12 : 7) * dt));
            breath += dt * (0.24f + 0.05f * Math.Min(v, 6));
            rest = v > 0.16f ? 0 : rest + dt;
            var own = body.Back * speed;
            var run = Step(2.0f, 2.9f, v);
            // Steps a second, and how long of its round a foot stands.
            var beat = Mix(0.62f + 0.24f * v, 1.18f + 0.085f * v, run) * (1 + 0.12f * low);
            var stands = Mix(0.68f - 0.05f * v, Math.Max(0.22f, 0.44f - 0.028f * v), run) + 0.03f * low;
            var walks = v > 0.16f;

            if (walks)
            {
                phase = (phase + beat * dt) % 1;
            }

            var stance = Stance.Still();
            var row = stance.Row;
            var way = v > 0.01f ? new V3(speed.X / v, 0, speed.Z / v) : body * new V3(0, 0, 1);
            var under = float.MaxValue;
            float taller = 2;

            // Backward and aside the steps are shorter and the feet still look forward.
            for (var i = 0; i < 2; i++)
            {
                var sole = soles[i];
                var p = (phase + (i == 0 ? 0 : 0.5f)) % 1;
                var travels = v * stands / beat;
                float heel = 0, over = 0, pitch;
                V3 ground;

                if (walks)
                {
                    if (p < stands)
                    {
                        if (sole.Flies)
                        {
                            sole.Flies = false;
                            sole.At = Ahead(sole, at, yaw, way, travels, run, 0, land);
                            Trod?.Invoke(sole.At, Clamp(0.25f + v * 0.1f) * (1 - 0.7f * low));
                        }
                        else if (Off(sole.At, at) > 0.95f)
                        {
                            sole.At = Ahead(sole, at, yaw, way, travels, run, 0, land);
                        }

                        var s = p / stands;
                        // It comes down on the heel, rolls flat, and the heel rises before it goes.
                        pitch = s < 0.14f ? Mix(Mix(-17, -2, run), 0, s / 0.14f) : Mix(0, Mix(42, 52, run), (float)Math.Pow(Clamp((s - 0.52f) / 0.48f), 1.5));
                        sole.Heel = pitch;
                        sole.Gone = 0;
                        ground = sole.At;
                        under = Math.Min(under, sole.At.Y);
                    }
                    else
                    {
                        sole.Flies = true;
                        sole.Gone = Math.Max(sole.Gone, (p - stands) / (1 - stands));
                        sole.Long = (1 - stands) / beat;
                        var to = Ahead(sole, at, yaw, way, travels, run, (1 - p) / beat, land);
                        (ground, pitch, over) = Swung(sole, to, v, run, low);
                    }

                    sole.Turned = sole.Flies ? sole.Turned + Short(yaw + Mix(7, 4, run) * sole.Side - sole.Turned) * (1 - (float)Math.Exp(-14 * dt)) : sole.Turned;
                }
                else
                {
                    var home = Place(sole, at, yaw, land, 0.108f + 0.03f * low, i == 0 ? 0.025f : -0.02f);
                    var other = soles[1 - i];

                    if (!sole.Flies && !other.Flies && (Off(sole.At, home) > 0.11f || Math.Abs(Short(yaw + 7 * sole.Side - sole.Turned)) > 32) && Off(sole.At, home) + 0.002f >= Off(other.At, Place(other, at, yaw, land)) * 0.5f)
                    {
                        (sole.Flies, sole.Gone, sole.Long, sole.Heel) = (true, 0, 0.34f, 0);
                    }

                    if (sole.Flies)
                    {
                        sole.Gone += dt / Math.Max(0.22f, sole.Long);
                        sole.Turned += Short(yaw + 7 * sole.Side - sole.Turned) * (1 - (float)Math.Exp(-12 * dt));
                        (ground, pitch, over) = Swung(sole, home, 0.6f, 0, low);

                        if (sole.Gone >= 1)
                        {
                            (sole.Flies, sole.At, pitch, over) = (false, home, 0, 0);
                            sole.Turned = yaw + 7 * sole.Side;
                            ground = home;
                            Trod?.Invoke(home, 0.15f);
                        }
                    }
                    else
                    {
                        sole.Heel += (0 - sole.Heel) * (1 - (float)Math.Exp(-14 * dt));
                        (ground, pitch) = (sole.At, sole.Heel);
                        under = Math.Min(under, sole.At.Y);
                    }
                }

                heel = pitch;
                var mine = body.Back * (ground - at);
                var b = Stance.At(2 + i, 0);
                stance.Foot(sole.Side, mine.X * sole.Side, mine.Z, mine.Y + over, Short(sole.Turned - yaw) * sole.Side, heel);
                // Knees look where the toes look.
                var knee = Turn.About(V3.Up, Clamp(Short(sole.Turned - yaw), -50, 50)) * new V3(0, 0, 1);
                stance.Put(b + Stance.Pole, knee.X + 0.05f * sole.Side * (1 + 2 * low), 0, knee.Z);

                if (!sole.Flies)
                {
                    // The hips stay within the leg's reach of every foot that stands.
                    var ankle = stance.Get(b + Stance.Set);
                    var flat = new V3(ankle.X - 0.096f * sole.Side, 0, ankle.Z).Length;
                    const float reach = 0.832f;
                    taller = Math.Min(taller, ankle.Y + 0.040f + (float)Math.Sqrt(Math.Max(0.15f, reach * reach - flat * flat)));
                }
            }

            // ---------------------------------------------------------------- The body over them
            var middle = stands / 2;
            var bob = Cos(2 * (phase - middle)) * Mix(0.016f, -0.030f, run) * going;
            var goes = going;
            under = under < 1e9f ? Clamp(under - at.Y, -0.5f, 0.35f) : 0;
            var want = Mix(0.960f, Mix(0.948f, 0.925f - 0.004f * v, run), goes) - 0.27f * low - 0.10f * low * run + bob + under * 0.72f;
            want = Math.Min(want, Mix(taller, Math.Max(taller, want), run * 0.6f));
            tall += (want - tall) * (1 - (float)Math.Exp(-26 * dt));
            // What a landing leaves in the knees.
            sinking += (-sink * 190 - sinking * 20) * dt;
            sink = Clamp(sink + sinking * dt, -0.42f, 0.05f);
            var sway = Cos(phase - middle) * Mix(0.024f, 0.008f, run) * goes;
            var idle = (1 - goes) * Clamp(rest * 0.6f);
            // Who stands long shifts from foot to foot.
            var shift = Sin(breath * 0.21f) * 0.9f + Sin(breath * 0.083f + 0.2f) * 0.6f;
            shift = Clamp(shift, -1, 1) * idle;
            row[Stance.HipsAt] = -sway + 0.034f * shift;
            row[Stance.HipsAt + 1] = tall + sink - 0.006f * Math.Abs(shift);
            row[Stance.HipsAt + 2] = -0.015f * low + Clamp(lean * 0.004f, -0.05f, 0.05f) - 0.10f * Math.Min(0, sink) * -1;
            var back = own.Z < -0.2f ? -1 : 1;
            var forward = (Mix(1.5f, 8 + 1.5f * v, run) * goes * back + Clamp(lean * 1.25f, -13, 15)) * 0.5f;
            var twist = Mix(5.5f, 9, run) * goes * Cos(phase) * back;
            var tilt = -Clamp(side * 1.6f, -16, 16) * Clamp(v / 3);
            row[Stance.Lean] = forward + 14 * low + 26 * -Math.Min(0, sink);
            row[Stance.Lean + 1] = twist;
            row[Stance.Lean + 2] = -Cos(phase - middle) * Mix(3.4f, 4.5f, run) * goes + tilt * 0.5f - 3.2f * shift;
            var breathes = Sin(breath) * Mix(1.1f, 1.8f, run);
            row[Stance.Waist] = forward * 0.5f + 12 * low + 30 * -Math.Min(0, sink);
            row[Stance.Waist + 1] = -twist * 0.9f;
            row[Stance.Waist + 2] = Cos(phase - middle) * Mix(2.6f, 3, run) * goes + tilt * 0.25f + 3.6f * shift;
            row[Stance.Chest] = forward * 0.5f - breathes + 8 * low + 20 * -Math.Min(0, sink);
            row[Stance.Chest + 1] = -twist * Mix(0.9f, 1.25f, run);
            row[Stance.Chest + 2] = tilt * 0.25f + 1.2f * shift;
            var nods = Sin(2 * (phase - middle) + 0.1f) * Mix(0.8f, 1.6f, run) * goes;
            row[Stance.Neck] = -forward * 0.7f - 15 * low - 30 * -Math.Min(0, sink);
            row[Stance.Neck + 1] = twist * 0.5f;
            row[Stance.Head] = -forward * 0.6f - 12 * low + breathes * 0.5f + nods;
            row[Stance.Head + 1] = twist * 0.45f + 2.4f * Sin(breath * 0.37f) * idle;
            row[Stance.Head + 2] = -tilt * 0.6f - 1.0f * shift;

            for (var i = 0; i < 2; i++)
            {
                var s = i == 0 ? -1 : 1;
                // Each arm goes against its own leg, a little behind it.
                var swings = -Cos(phase + (i == 0 ? 0 : 0.5) - 0.02) * back;
                var w = Clamp(v / 1.3f, 0.3f, 1.25f);
                float walkTo = 2 + 21 * w * swings, walkBend = 15 + 9 * w * (swings + 0.6f);
                float runTo = -12 + (30 + 2.2f * Math.Min(8, v)) * swings, runBend = 88 + 16 * swings;
                var at_ = Mix(3 + 0.8f * Sin(breath + 0.2f) + 2 * shift * s, Mix(walkTo, runTo, run), goes);
                var bend = Mix(13 + 1.5f * Sin(breath * 0.5f + i * 0.3f), Mix(walkBend, runBend, run), goes);
                stance.Arm(s, at_ + 16 * low - 46 * Math.Min(0, sink) * -1 * 0.2f, bend + 32 * low, Mix(9, Mix(7, 12, run), goes) + 7 * low - 60 * Math.Min(0, sink) + Math.Abs(tilt) * 0.5f);
                row[Stance.At(i, Stance.Grip)] = Mix(0.20f + 0.03f * Sin(breath * 0.31f + i), Mix(0.26f, 0.62f, run), goes);
                row[Stance.At(i, Stance.Lift)] = breathes * 0.9f + Mix(0, 3, run) * goes;
            }

            return stance;
        }

        V3 Ahead(Sole sole, V3 at, float yaw, V3 way, float travels, float run, float in_, Land land)
        {
            // Where the body will be when the foot comes down, and as far before it as it will go back over it.
            var v = new V3(last.X, 0, last.Z);
            var spot = at + v * in_ + way * (travels * Mix(0.48f, 0.32f, run));

            return Place(sole, spot, yaw, land, Mix(0.085f, 0.045f, run));
        }

        (V3 ground, float pitch, float over) Swung(Sole sole, V3 to, float v, float run, float low)
        {
            var u = Clamp(sole.Gone);
            var e = Mix(u * u * (3 - 2 * u), (float)Math.Pow(u, 0.92) * (2 - (float)Math.Pow(u, 0.92)), 0.35f);
            var ground = V3.Lerp(sole.At, to, e);
            // The heel goes on rising for a while, in a run up to the thigh; then the toes come up for the landing.
            var kicks = Mix(sole.Heel + 12 * Clamp(v), 74 + 3.5f * Math.Min(v, 9), run);
            var lands = Mix(-17 * Clamp(v / 1.2f), -2, run);
            var pitch = u < 0.3f ? Mix(sole.Heel, kicks, Step(0, 0.3f, u)) : Mix(kicks, lands, Step(0.3f, 0.92f, u));
            var high = Mix(0.035f + 0.020f * Math.Min(v, 2), 0.10f + 0.038f * Math.Min(v, 8), run) * (1 + 0.5f * low);
            var over = high * (float)Math.Sin(Math.PI * Math.Pow(u, Mix(0.9f, 0.78f, run)));
            // Over whatever lies between.
            over += Math.Max(0, to.Y - sole.At.Y) * (float)Math.Sin(Math.PI * Math.Min(1, u * 1.2f)) * 0.5f;

            return (ground, pitch, over);
        }

        static float Off(V3 a, V3 b) => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

        static float Short(float degrees)
        {
            degrees %= 360;

            return degrees > 180 ? degrees - 360 : degrees < -180 ? degrees + 360 : degrees;
        }

        /// <summary>In the air: rising the knees come up, falling the legs reach for the ground and the arms spread.</summary>
        public static Stance Air(float up, float forward, float time)
        {
            var stance = Stance.Still();
            var row = stance.Row;
            var rises = Step(-2.5f, 3.5f, up);
            var falls = Step(-4, -14, up);
            var wave = (float)Math.Sin(time * 9) * falls;
            stance.Put(Stance.HipsAt, 0, 0.95f, 0);
            row[Stance.Lean] = Mix(6, 12, rises) + Clamp(forward, -6, 6) * 1.4f;
            row[Stance.Waist] = Mix(10, 2, rises);
            row[Stance.Chest] = Mix(8, -6, rises);
            row[Stance.Neck] = Mix(-2, -8, rises);
            row[Stance.Head] = Mix(8, -8, rises);

            for (var i = 0; i < 2; i++)
            {
                var s = i == 0 ? -1 : 1;
                var leads = i == 0 ? 1 : 0;
                stance.Arm(s, Mix(34 + 8 * wave * s, leads == 1 ? 34 : 118, rises), Mix(48, 62, rises), Mix(58 + 14 * falls, 26, rises));
                var leg = Stance.At(2 + i, 0);
                row[leg + Stance.IsSet] = 0;
                // The knee before, the other leg trailing; both reach down at the end.
                stance.Put(leg + Stance.Free, 0.10f * s, -1, Mix(0.22f + 0.10f * s, leads == 1 ? 0.55f : -0.38f, rises));
                row[leg + Stance.Far] = Mix(0.88f - 0.05f * leads, leads == 1 ? 0.66f : 0.93f, rises);
                stance.Put(leg + Stance.Pole, 0.12f * s, 0.1f, 1);
                row[leg + Stance.EndOwn] = 0;
                row[Stance.At(i, Stance.Grip)] = 0.18f;
            }

            return stance;
        }

        /// <summary>In the water with the head out: still, it treads; going, it swims on its front, arm after arm.</summary>
        public static Stance Swim(float speed, float time, bool under)
        {
            var stance = Stance.Still();
            var row = stance.Row;
            var goes = Step(0.25f, 1.5f, speed);
            var beat = time * Mix(0.55f, under ? 0.50f : 0.62f + 0.10f * Math.Min(speed, 4), goes);

            // Treading: upright, hands sculling before the chest, legs going round.
            Turn(0);
            var still = new Stance(stance);
            Turn(1);

            for (var i = 0; i < Stance.Length; i++)
            {
                row[i] = Mix(still.Row[i], row[i], goes);
            }

            return stance;

            void Turn(int on)
            {
                if (on == 0)
                {
                    stance.Put(Stance.HipsAt, 0, 0.80f + 0.03f * Sin(beat * 2), -0.04f);
                    row[Stance.Lean] = 12;
                    row[Stance.Waist] = 4;
                    row[Stance.Neck] = -6;
                    row[Stance.Head] = -8;
                }
                else
                {
                    var roll = under ? 0 : 26 * Sin(beat);
                    var wave = under ? 12 * Sin(beat) : 0;
                    stance.Put(Stance.HipsAt, 0, 1.18f, -0.25f);
                    row[Stance.Lean] = 80 + wave;
                    row[Stance.Lean + 1] = roll;
                    row[Stance.Lean + 2] = 0;
                    row[Stance.Waist] = -3 - wave * 0.8f;
                    row[Stance.Waist + 1] = roll * 0.25f;
                    row[Stance.Chest] = -5 - wave * 0.5f;
                    row[Stance.Neck] = -18;
                    row[Stance.Neck + 1] = -roll * 0.5f;
                    row[Stance.Head] = -24;
                    // To breathe the face turns out of the water on one side.
                    row[Stance.Head + 1] = under ? 0 : -roll * 0.5f + 40 * Step(0.55f, 1, Sin(beat));
                }

                for (var i = 0; i < 2; i++)
                {
                    var s = i == 0 ? -1 : 1;
                    var leg = Stance.At(2 + i, 0);
                    row[leg + Stance.IsSet] = 0;
                    row[leg + Stance.EndOwn] = 0;

                    if (on == 0)
                    {
                        var p = beat * 1.6f + i * 0.5f;
                        stance.Put(leg + Stance.Free, (0.32f + 0.16f * Cos(p)) * s, -1, 0.30f + 0.30f * Sin(p));
                        row[leg + Stance.Far] = 0.74f + 0.13f * Cos(p);
                        stance.Put(leg + Stance.Pole, 0.6f * s, 0, 1);
                        stance.Arm(s, 52 + 10 * Sin(beat * 2 + i * 0.1f), 46 + 12 * Cos(beat * 2), 34 + 15 * Sin(beat * 2));
                        row[Stance.At(i, Stance.Grip)] = 0.1f;
                    }
                    else if (under)
                    {
                        // Arms and legs draw in and throw out together.
                        var q = (float)(beat - Math.Floor(beat));
                        var pulls = Step(0.05f, 0.45f, q) * (1 - Step(0.72f, 1, q));
                        stance.Arm(s, Mix(176, 62, pulls), Mix(6, 70, pulls), Mix(5, 52, pulls));
                        var kick = Step(0.45f, 0.70f, q) * (1 - Step(0.74f, 0.96f, q));
                        stance.Put(leg + Stance.Free, (0.08f + 0.5f * kick) * s, -1, 0.35f * kick);
                        row[leg + Stance.Far] = 0.98f - 0.42f * kick;
                        stance.Put(leg + Stance.Pole, 0.9f * s * kick, 0, 1);
                    }
                    else
                    {
                        // An arm goes round over the water; the legs beat six times to a round.
                        var p = (beat + (i == 0 ? 0.5f : 0)) % 1;
                        var swing = p < 0.55f ? Mix(172, -22, Step(0, 0.55f, p)) : Mix(-22, -188, Step(0.55f, 1, p));
                        var bend = p < 0.55f ? 8 + 46 * (float)Math.Sin(Math.PI * p / 0.55) : 10 + 78 * (float)Math.Sin(Math.PI * (p - 0.55) / 0.45);
                        stance.Arm(s, swing, bend, 8 + 20 * (p > 0.55f ? (float)Math.Sin(Math.PI * (p - 0.55) / 0.45) : 0));
                        stance.Put(leg + Stance.Free, 0.07f * s, -1, 0.17f * Sin(beat * 3 + i * 0.5f));
                        row[leg + Stance.Far] = 0.965f + 0.02f * Cos(beat * 3 + i * 0.5f);
                        row[Stance.At(i, Stance.Grip)] = 0.02f;
                    }
                }
            }
        }

        /// <summary>Flying by one's own will: upright and calm when still, laid along the way the faster it goes.</summary>
        public static Stance Soar(V3 own, float time)
        {
            var stance = Stance.Still();
            var row = stance.Row;
            var v = own.Length;
            var fast = Step(4, 45, v);
            var some = Step(0.5f, 9, v);
            var ahead = own.Z >= 0 ? 1 : -0.35f;
            var drift = (float)Math.Sin(time * 1.3);
            stance.Put(Stance.HipsAt, 0.01f * (float)Math.Sin(time * 0.7), 0.97f + 0.025f * drift, 0);
            row[Stance.Lean] = (14 * some + 62 * fast) * ahead - Clamp(own.Y / Math.Max(1, v)) * 18 * some;
            row[Stance.Lean + 2] = Clamp(-own.X / Math.Max(3, v)) * 24 * some;
            row[Stance.Waist] = -5 * some - 4 * fast;
            row[Stance.Chest] = -7 * some - 4 * fast;
            row[Stance.Neck] = -10 * some - 20 * fast;
            row[Stance.Head] = -4 * some - 20 * fast;

            for (var i = 0; i < 2; i++)
            {
                var s = i == 0 ? -1 : 1;
                var leads = i == 0 ? 1 : 0;
                stance.Arm(s, Mix(6, -26, some) + 3 * drift * s, Mix(18, 14, fast), Mix(20 + 3 * drift, 16, fast));
                row[Stance.At(i, Stance.Grip)] = 0.16f;
                var leg = Stance.At(2 + i, 0);
                row[leg + Stance.IsSet] = 0;
                row[leg + Stance.EndOwn] = 0;
                stance.Put(leg + Stance.Free, 0.06f * s, -1, leads == 1 ? Mix(0.24f, 0.02f, fast) : Mix(0.02f, -0.06f, fast) - 0.05f * drift * some);
                row[leg + Stance.Far] = leads == 1 ? Mix(0.86f, 0.97f, fast) : 0.985f;
                stance.Put(leg + Stance.Pole, 0.1f * s, 0, 1);
            }

            return stance;
        }
    }
}

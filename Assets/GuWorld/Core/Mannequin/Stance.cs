using System;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Mannequin
{
    /// <summary>
    /// How one stands, told as people tell it: where the hips are and how they lean, how the back bends, where each hand and foot is, whether it
    /// lies on something or hangs free, where the elbow and the knee look. Everything is a number in one row, so that between two stances
    /// there is always a third. `Solve` finds the bones' turns from it.
    /// </summary>
    public sealed class Stance
    {
        // The row: hips (3) and their lean (3), waist, chest, neck, head (3 each), then four limbs: left arm, right arm, left leg, right leg.
        public const int HipsAt = 0, Lean = 3, Waist = 6, Chest = 9, Neck = 12, Head = 15, Limbs = 18, PerLimb = 21, Length = Limbs + PerLimb * 4;
        // Of a limb: free (which way, how far of its length), set on something (where), how much set; elbow or knee; the hand's or foot's own
        // two ways, how much they count, in whose space; the grip or the toes' bend; the shoulder's lift, or how a free foot is pointed.
        public const int Free = 0, Far = 3, Set = 4, IsSet = 7, Pole = 8, EndTo = 11, EndUp = 14, EndOwn = 17, EndOut = 18, Grip = 19, Lift = 20;

        public readonly float[] Row = new float[Length];

        public Stance()
        {
        }

        public Stance(Stance from) => Array.Copy(from.Row, Row, Length);

        /// <summary>Limbs: 0 left arm, 1 right arm, 2 left leg, 3 right leg.</summary>
        public static int At(int limb, int what) => Limbs + limb * PerLimb + what;
        public V3 Get(int at) => new V3(Row[at], Row[at + 1], Row[at + 2]);

        public void Put(int at, float x, float y, float z)
        {
            Row[at] = x;
            Row[at + 1] = y;
            Row[at + 2] = z;
        }

        public void Put(int at, V3 to) => Put(at, to.X, to.Y, to.Z);

        /// <summary>The ground below a place of the figure's own space: how high, and which way it looks. Null: flat.</summary>
        public delegate float Floor(float x, float z, out V3 up);

        static Turn Euler(float[] row, int at) => Turn.Euler(row[at], row[at + 1], row[at + 2]);

        public void Solve(Figure into, Floor floor = null)
        {
            var all = into.All;
            var at = into.At;
            into.Hips = Get(HipsAt);
            all[(int)Bone.Hips] = Euler(Row, Lean);
            at[(int)Bone.Hips] = into.Hips;

            void Next(Bone bone, Turn own)
            {
                int i = (int)bone, over = Frame.Parent[i];
                all[i] = all[over] * own;
                at[i] = at[over] + all[over] * (Frame.Rest[i] - Frame.Rest[over]);
            }

            Next(Bone.Waist, Euler(Row, Waist));
            Next(Bone.Chest, Euler(Row, Chest));
            Next(Bone.Neck, Euler(Row, Neck));
            Next(Bone.Head, Euler(Row, Head));

            for (var limb = 0; limb < 4; limb++)
            {
                var side = limb % 2 == 0 ? -1 : 1;
                var b = At(limb, 0);
                var isArm = limb < 2;
                int first = isArm ? Frame.Arm(Bone.ArmL, side) : Frame.Leg(Bone.ThighL, side), second = first + 1, end = isArm ? Frame.Arm(Bone.HandL, side) : second + 1;
                float a = isArm ? Frame.Upper : Frame.Thigh, c = isArm ? Frame.Fore : Frame.Shin;
                var body = all[(int)(isArm ? Bone.Chest : Bone.Hips)];
                var set = Row[b + IsSet];
                var free = Get(b + Free).Normalized;
                V3 from;

                // How much higher it goes than it was told, so that no finger and no toe is in the ground.
                var lifted = 0f;

                V3 Aim(V3 root)
                {
                    var to = root + body * (free * (Row[b + Far] * (a + c)));

                    if (set > 0.0001f)
                    {
                        var on = Get(b + Set);

                        if (floor != null)
                        {
                            on.Y += floor(on.X, on.Z, out _);
                        }

                        to = V3.Lerp(to, on, set);
                    }

                    to.Y += lifted;

                    return to;
                }

                for (var pass = 0; pass < 4; pass++)
                {
                    if (isArm)
                    {
                        // The collar bone goes with the arm: up when it is raised, forward when it reaches.
                        var shoulder = Frame.Arm(Bone.ShoulderL, side);
                        var over = (int)Bone.Chest;
                        at[shoulder] = at[over] + body * (Frame.Rest[shoulder] - Frame.Rest[over]);
                        var near = at[shoulder] + body * (Frame.Rest[first] - Frame.Rest[shoulder]);
                        var way = body.Back * (Aim(near) - near);
                        way = way * (1 / Math.Max(0.2f, way.Length));
                        var raised = Math.Max(0, way.Y + 0.35f) * 24 + Row[b + Lift];
                        var reached = (way.Z > 0 ? 17 : 12) * way.Z - Math.Max(0, -way.X * side) * -10 * (way.Z > 0 ? 1 : 0);
                        all[shoulder] = body * Turn.Euler(0, -reached * side, raised * side);
                        from = at[shoulder] + all[shoulder] * (Frame.Rest[first] - Frame.Rest[shoulder]);
                    }
                    else
                    {
                        from = at[0] + body * (Frame.Rest[first] - Frame.Rest[0]);
                    }

                    var aim = Aim(from);
                    var line = aim - from;
                    var far = Math.Max(0.02f, line.Length);
                    line = line * (1 / far);
                    // It never goes quite straight: near its whole length it gives way softly.
                    var whole = a + c;
                    var soft = whole * 0.985f;
                    far = far > soft ? soft + (whole - soft) * 0.97f * (1 - (float)Math.Exp(-(far - soft) / (whole - soft))) : far;
                    far = Math.Max(far, Math.Abs(a - c) + 0.03f);
                    var pole = body * Get(b + Pole);
                    pole -= line * V3.Dot(pole, line);
                    pole = pole.Length > 0.02f ? pole.Normalized : Side(line, body, isArm);
                    var cos = Math.Max(-1, Math.Min(1, (a * a + far * far - c * c) / (2 * a * far)));
                    var middle = from + line * (a * cos);
                    var bent = a * (float)Math.Sqrt(Math.Max(0, 1 - cos * cos));

                    if (floor != null && middle.Y - bent < 0.5f)
                    {
                        pole = Over(pole, line, (floor(middle.X, middle.Z, out _) + 0.045f - middle.Y) / Math.Max(0.01f, bent));
                    }

                    var elbow = middle + pole * bent;
                    var last = from + line * far;
                    var restPole = new V3(0, 0, isArm ? -1 : 1);
                    at[first] = from;
                    at[second] = elbow;
                    at[end] = last;
                    all[first] = Turn.Look(elbow - from, pole) * Turn.Look(Frame.Rest[second] - Frame.Rest[first], restPole).Back;
                    all[second] = Turn.Look(last - elbow, pole) * Turn.Look(Frame.Rest[end] - Frame.Rest[second], restPole).Back;

                    var own = Row[b + EndOwn];
                    var space = Turn.Mix(body, Turn.None, Row[b + EndOut]);

                    if (isArm)
                    {
                        Turn natural = all[second] * Turn.About(new V3(0, 0, 1), -6 * side), hand = natural;

                        if (own > 0.0001f)
                        {
                            V3 to = space * Get(b + EndTo), palm = space * Get(b + EndUp);

                            // On sloping ground the palm lies as the ground does.
                            if (floor != null && set > 0.5f && Row[b + EndOut] > 0.5f)
                            {
                                floor(last.X, last.Z, out var up);
                                to -= up * V3.Dot(to, up) * 0.9f;
                            }

                            hand = Turn.Mix(natural, Turn.Look(to, palm) * Turn.Look(Frame.Along(side), Frame.Palm(side)).Back, own);
                        }

                        all[end] = hand;
                        var twist = (all[second].Back * hand).Twist(Frame.Along(side));
                        var wrist = Frame.Arm(Bone.WristL, side);
                        all[wrist] = all[second] * Turn.Mix(Turn.None, twist, 0.55f);
                        at[wrist] = at[second] + all[second] * (Frame.Rest[wrist] - Frame.Rest[second]);
                        // The fingers close to the palm, the thumb over them.
                        var grip = Row[b + Grip];
                        var curl = V3.Cross(Frame.Along(side), Frame.Palm(side));
                        int fingers = Frame.Arm(Bone.FingersL, side), tips = fingers + 1, thumb = fingers + 2;
                        all[fingers] = hand * Turn.About(curl, 8 + 78 * grip);
                        all[tips] = all[fingers] * Turn.About(curl, 10 + 96 * grip);
                        all[thumb] = hand * Turn.About(Frame.Along(side), -side * (6 + 38 * grip)) * Turn.About(curl, 26 * grip);
                        at[fingers] = last + hand * (Frame.Rest[fingers] - Frame.Rest[end]);
                        at[tips] = at[fingers] + all[fingers] * (Frame.Rest[tips] - Frame.Rest[fingers]);
                        at[thumb] = last + hand * (Frame.Rest[thumb] - Frame.Rest[end]);
                    }
                    else
                    {
                        // Free, a foot hangs a little from its shin.
                        Turn natural = all[second] * Turn.Euler(24 + Row[b + Lift], 0, 0), foot = natural;

                        if (own > 0.0001f)
                        {
                            foot = Turn.Mix(natural, Turn.Look(space * Get(b + EndTo), space * Get(b + EndUp)), own);
                        }

                        all[end] = foot;
                        var toes = end + 1;
                        all[toes] = foot * Turn.Euler(-Row[b + Grip], 0, 0);
                        at[toes] = last + foot * (Frame.Rest[toes] - Frame.Rest[end]);
                    }

                    if (floor == null || pass == 3)
                    {
                        break;
                    }

                    var deeper = Math.Max(0, Sunk(into, isArm, end, side, floor));

                    if (deeper < 0.004f)
                    {
                        break;
                    }

                    lifted += deeper;
                }
            }

            into.Owned();
        }

        /// <summary>The way a knee points, turned about the limb's line just so far that it points no lower than `least`: on the ground it goes aside, not into it.</summary>
        static V3 Over(V3 pole, V3 line, float least)
        {
            var up = V3.Up - line * line.Y;
            var much = up.Length;

            if (least <= pole.Y || much < 0.05f)
            {
                return pole;
            }

            up = up * (1 / much);
            var aside = pole - up * V3.Dot(pole, up);
            aside = aside.Length > 0.001f ? aside.Normalized : V3.Cross(line, up).Normalized;
            var cos = Math.Min(1, least / much);

            return up * cos + aside * (float)Math.Sqrt(Math.Max(0, 1 - cos * cos));
        }

        /// <summary>How far the lowest of a hand or a foot is in the ground, metres.</summary>
        static float Sunk(Figure of, bool arm, int end, int side, Floor floor)
        {
            V3 low;
            float thick;

            if (arm)
            {
                int tips = Frame.Arm(Bone.FingersL, side) + 1, thumb = tips + 1;
                low = of.At[tips].Y < of.At[thumb].Y ? of.At[tips] : of.At[thumb];
                low = of.At[end].Y - 0.016f < low.Y ? of.At[end] - V3.Up * 0.016f : low;
                thick = 0.012f;
            }
            else
            {
                V3 toes = of.At[end + 1], heel = of.At[end] + of.All[end] * new V3(0, -Frame.Ankle, -Frame.Heel);
                low = toes.Y < heel.Y + 0.014f ? toes : heel;
                thick = toes.Y < heel.Y + 0.014f ? 0.014f : 0;
            }

            // (The ground is asked only where it may be near.)
            return low.Y > 0.6f ? 0 : floor(low.X, low.Z, out _) + thick - low.Y;
        }

        static V3 Side(V3 line, Turn body, bool arm)
        {
            var back = body * new V3(0, 0, arm ? -1 : 1);
            back -= line * V3.Dot(back, line);

            return back.Length > 0.02f ? back.Normalized : (body * new V3(0, arm ? -1 : 1, 0) - line * V3.Dot(body * new V3(0, arm ? -1 : 1, 0), line)).Normalized;
        }

        // ------------------------------------------------------------------ To say it in words

        /// <summary>How one stands who does nothing.</summary>
        public static Stance Still()
        {
            var made = new Stance();
            made.Put(HipsAt, 0, 0.960f, 0);

            for (var limb = 0; limb < 4; limb++)
            {
                var side = limb % 2 == 0 ? -1 : 1;

                if (limb < 2)
                {
                    made.Arm(side, 4, 14, 8);
                    made.Row[At(limb, Grip)] = 0.22f;
                }
                else
                {
                    made.Foot(side, 0.108f, 0, 0, 7);
                    made.Put(At(limb, Free), 0.05f * side, -1, 0);
                    made.Row[At(limb, Far)] = 0.985f;
                    made.Put(At(limb, Pole), 0.10f * side, 0, 1);
                }
            }

            return made;
        }

        static float Sin(float a) => (float)Math.Sin(a * Math.PI / 180);
        static float Cos(float a) => (float)Math.Cos(a * Math.PI / 180);

        /// <summary>An arm by its angles: how far it swings forward from hanging, how far the elbow bends, how far it stands off.</summary>
        public Stance Arm(int side, float swing, float bend, float off)
        {
            var b = At(side < 0 ? 0 : 1, 0);
            var upper = new V3(Sin(off) * side, -Cos(off) * Cos(swing), Cos(off) * Sin(swing));
            // The forearm turns in the plane of the swing, a little inward.
            var ahead = new V3(-0.25f * side * Sin(bend), Cos(off) * Sin(swing), Cos(swing));
            ahead = (ahead - upper * V3.Dot(ahead, upper)).Normalized;
            var fore = upper * Cos(bend) + ahead * Sin(bend);
            var hand = upper * Frame.Upper + fore * Frame.Fore;
            Put(b + Free, hand.Normalized);
            Row[b + Far] = hand.Length / (Frame.Upper + Frame.Fore);
            Put(b + Pole, bend > 2 ? (upper * Frame.Upper - hand * (V3.Dot(upper * Frame.Upper, hand) / V3.Dot(hand, hand))).Normalized : ahead * -1);
            Row[b + IsSet] = 0;
            Row[b + EndOwn] = 0;

            return this;
        }

        /// <summary>A foot flat on the ground: out to its side, forward, how high over the ground; its toes look out by so much.</summary>
        public Stance Foot(int side, float out_, float forward, float high = 0, float turned = 7, float heel = 0)
        {
            var b = At(side < 0 ? 2 : 3, 0);
            // With the heel up the ankle goes round the ball of the foot, with the toes up round the heel.
            var turn = Turn.Euler(heel, turned * side, 0);
            var pivot = new V3(0, 0.022f - Frame.Ankle, heel > 0 ? Frame.Ball : -Frame.Heel);
            var flat = Turn.Euler(0, turned * side, 0);
            var ankle = new V3(out_ * side, Frame.Ankle + high, forward) + flat * pivot - turn * pivot;
            Put(b + Set, ankle);
            Row[b + IsSet] = 1;
            Put(b + EndTo, turn * new V3(0, 0, 1));
            Put(b + EndUp, turn * new V3(0, 1, 0));
            Row[b + EndOwn] = 1;
            Row[b + EndOut] = 1;
            Row[b + Grip] = heel > 0 ? heel * 0.85f : 0;

            return this;
        }
    }
}

using System;
using System.Collections.Generic;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Mannequin
{
    /// <summary>
    /// Something one does with the whole body, told by its chief moments: between them every joint goes as smoothly as it can without going past
    /// them. The hips lead, the back follows a moment later, then the head and the arms: that is what makes a body of it.
    /// </summary>
    public sealed class Feat
    {
        public string Name, Group;
        /// <summary>Where one stands after it: aside, forward, turned by so much.</summary>
        public float Aside, Ahead, Turned;
        /// <summary>How late the limbs come after the hips, seconds.</summary>
        public float Late = 0.035f;
        /// <summary>Added to what the moments say: a breath, a tremble, a wave.</summary>
        public Action<Stance, float> Lives;
        /// <summary>From when to when the body is in the air: nothing holds it.</summary>
        public float Up = -1, Down = -1;

        readonly List<float> times = new List<float>();
        readonly List<Stance> moments = new List<Stance>();
        float[][] slopes;

        public float Long => times[times.Count - 1];

        public Feat(string name, string group)
        {
            Name = name;
            Group = group;
            times.Add(0);
            moments.Add(Stance.Still());
        }

        Stance Now => moments[moments.Count - 1];

        // ------------------------------------------------------------------ Telling it

        /// <summary>The next moment, so many seconds after the last: as the last one, but for what is said of it.</summary>
        public Feat Then(float after)
        {
            times.Add(times[times.Count - 1] + after);
            moments.Add(new Stance(Now));

            return this;
        }

        /// <summary>The end: one stands as at the start, where it has brought one.</summary>
        public Feat Ends(float after, float ahead = 0, float aside = 0, float turned = 0, float pitch = 0, float roll = 0)
        {
            times.Add(times[times.Count - 1] + after);
            var still = Stance.Still();
            (Ahead, Aside, Turned) = (ahead, aside, turned);
            var turn = Turn.About(V3.Up, turned);

            void Shift(int at)
            {
                var p = turn * still.Get(at);
                still.Put(at, p.X + aside, p.Y, p.Z + ahead);
            }

            Shift(Stance.HipsAt);

            for (var limb = 2; limb < 4; limb++)
            {
                Shift(Stance.At(limb, Stance.Set));
                still.Put(Stance.At(limb, Stance.EndTo), turn * still.Get(Stance.At(limb, Stance.EndTo)));
            }

            (still.Row[Stance.Lean], still.Row[Stance.Lean + 1], still.Row[Stance.Lean + 2]) = (pitch, turned, roll);
            moments.Add(still);

            return this;
        }

        public Feat Hips(float high, float ahead = 0, float aside = 0)
        {
            Now.Put(Stance.HipsAt, aside, high, ahead);

            return this;
        }

        public Feat Tip(float pitch, float yaw = 0, float roll = 0)
        {
            Now.Put(Stance.Lean, pitch, yaw, roll);

            return this;
        }

        /// <summary>The back: forward, to the right, to the left.</summary>
        public Feat Bend(float pitch, float yaw = 0, float roll = 0)
        {
            Now.Put(Stance.Waist, pitch * 0.45f, yaw * 0.35f, roll * 0.5f);
            Now.Put(Stance.Chest, pitch * 0.55f, yaw * 0.65f, roll * 0.5f);

            return this;
        }

        public Feat Nod(float pitch, float yaw = 0, float roll = 0)
        {
            Now.Put(Stance.Neck, pitch * 0.45f, yaw * 0.4f, roll * 0.5f);
            Now.Put(Stance.Head, pitch * 0.55f, yaw * 0.6f, roll * 0.5f);

            return this;
        }

        /// <summary>An arm by its angles; side 0: both.</summary>
        public Feat Arm(int side, float swing, float bend, float off)
        {
            Each(side, s => Now.Arm(s, swing, bend, off));

            return this;
        }

        /// <summary>A hand in the air, metres from its shoulder in the chest's own space: out, up, forward; and where the elbow looks.</summary>
        public Feat Reach(int side, float out_, float up, float ahead, float elbowOut = 0.35f, float elbowUp = -0.8f, float elbowAhead = -0.5f)
        {
            Each(side, s =>
            {
                var b = Stance.At(s < 0 ? 0 : 1, 0);
                var to = new V3(out_ * s, up, ahead);
                Now.Put(b + Stance.Free, to.Normalized);
                Now.Row[b + Stance.Far] = to.Length / (Frame.Upper + Frame.Fore);
                Now.Put(b + Stance.Pole, elbowOut * s, elbowUp, elbowAhead);
                Now.Row[b + Stance.IsSet] = 0;
                Now.Row[b + Stance.EndOwn] = 0;
            });

            return this;
        }

        /// <summary>A hand set on the ground or on something, metres in the figure's space; the fingers look so, the palm so.</summary>
        public Feat Hand(int side, float out_, float high, float ahead, V3? fingers = null, V3? palm = null)
        {
            Each(side, s =>
            {
                var b = Stance.At(s < 0 ? 0 : 1, 0);
                Now.Put(b + Stance.Set, out_ * s, high, ahead);
                Now.Row[b + Stance.IsSet] = 1;
                V3 f = fingers ?? new V3(0.15f, 0, 1), p = palm ?? new V3(0, -1, 0);
                Now.Put(b + Stance.EndTo, f.X * s, f.Y, f.Z);
                Now.Put(b + Stance.EndUp, p.X * s, p.Y, p.Z);
                Now.Row[b + Stance.EndOwn] = 1;
                Now.Row[b + Stance.EndOut] = 1;
                Now.Row[b + Stance.Grip] = 0;
            });

            return this;
        }

        /// <summary>Where a hand that hangs free looks, in the chest's space.</summary>
        public Feat Palm(int side, V3 fingers, V3 palm)
        {
            Each(side, s =>
            {
                var b = Stance.At(s < 0 ? 0 : 1, 0);
                Now.Put(b + Stance.EndTo, fingers.X * s, fingers.Y, fingers.Z);
                Now.Put(b + Stance.EndUp, palm.X * s, palm.Y, palm.Z);
                Now.Row[b + Stance.EndOwn] = 1;
                Now.Row[b + Stance.EndOut] = 0;
            });

            return this;
        }

        public Feat Elbow(int side, float out_, float up, float ahead)
        {
            Each(side, s => Now.Put(Stance.At(s < 0 ? 0 : 1, Stance.Pole), out_ * s, up, ahead));

            return this;
        }

        public Feat Grip(int side, float much)
        {
            Each(side, s => Now.Row[Stance.At(s < 0 ? 0 : 1, Stance.Grip)] = much);

            return this;
        }

        /// <summary>A foot on the ground.</summary>
        public Feat Foot(int side, float out_, float ahead, float heel = 0, float turned = 7, float high = 0)
        {
            Each(side, s => Now.Foot(s, out_, ahead, high, turned, heel));

            return this;
        }

        /// <summary>A foot set somewhere and turned as one likes: where the toes look, where its back looks.</summary>
        public Feat Sole(int side, float out_, float high, float ahead, V3 toes, V3 up)
        {
            Each(side, s =>
            {
                var b = Stance.At(s < 0 ? 2 : 3, 0);
                Now.Put(b + Stance.Set, out_ * s, high, ahead);
                Now.Row[b + Stance.IsSet] = 1;
                Now.Put(b + Stance.EndTo, toes.X * s, toes.Y, toes.Z);
                Now.Put(b + Stance.EndUp, up.X * s, up.Y, up.Z);
                Now.Row[b + Stance.EndOwn] = 1;
                Now.Row[b + Stance.EndOut] = 1;
                Now.Row[b + Stance.Grip] = 0;
            });

            return this;
        }

        /// <summary>A leg in the air: which way it goes from the hip, in the hips' own space, how straight it is (1), how the foot is pointed.</summary>
        public Feat Leg(int side, float out_, float up, float ahead, float straight = 1, float pointed = 12)
        {
            Each(side, s =>
            {
                var b = Stance.At(s < 0 ? 2 : 3, 0);
                Now.Put(b + Stance.Free, new V3(out_ * s, up, ahead).Normalized);
                Now.Row[b + Stance.Far] = straight;
                Now.Row[b + Stance.IsSet] = 0;
                Now.Row[b + Stance.EndOwn] = 0;
                Now.Row[b + Stance.Grip] = 0;
                Now.Row[b + Stance.Lift] = pointed;
            });

            return this;
        }

        public Feat Knee(int side, float out_, float up, float ahead)
        {
            Each(side, s => Now.Put(Stance.At(s < 0 ? 2 : 3, Stance.Pole), out_ * s, up, ahead));

            return this;
        }

        static void Each(int side, Action<int> does)
        {
            if (side <= 0)
            {
                does(-1);
            }

            if (side >= 0)
            {
                does(1);
            }
        }

        public Feat With(Action<Feat> more)
        {
            more(this);

            return this;
        }

        // ------------------------------------------------------------------ Doing it

        /// <summary>A limb that lies on something at one moment and is free at the next needs to know both of its places at either.</summary>
        void Joined()
        {
            var n = moments.Count;

            for (var limb = 0; limb < 4; limb++)
            {
                Fill(Stance.At(limb, Stance.Set), 3, i => moments[i].Row[Stance.At(limb, Stance.IsSet)] > 0.5f);
                Fill(Stance.At(limb, Stance.Free), 4, i => moments[i].Row[Stance.At(limb, Stance.IsSet)] < 0.5f);
                Fill(Stance.At(limb, Stance.EndTo), 6, i => moments[i].Row[Stance.At(limb, Stance.EndOwn)] > 0.5f);
                Fill(Stance.At(limb, Stance.EndOut), 1, i => moments[i].Row[Stance.At(limb, Stance.EndOwn)] > 0.5f);
            }

            void Fill(int at, int many, Func<int, bool> known)
            {
                for (var i = 0; i < n; i++)
                {
                    if (known(i))
                    {
                        continue;
                    }

                    int a = i, b = i;

                    while (a >= 0 && !known(a))
                    {
                        a--;
                    }

                    while (b < n && !known(b))
                    {
                        b++;
                    }

                    if (a < 0 && b >= n)
                    {
                        continue;
                    }

                    // The nearer of the two it knows.
                    var from = a < 0 ? b : b >= n ? a : times[i] - times[a] <= times[b] - times[i] ? a : b;
                    Array.Copy(moments[from].Row, at, moments[i].Row, at, many);
                }
            }
        }

        void Slopes()
        {
            Joined();
            var n = moments.Count;
            slopes = new float[n][];

            for (var i = 0; i < n; i++)
            {
                slopes[i] = new float[Stance.Length];

                if (i == 0 || i == n - 1)
                {
                    continue;
                }

                float h0 = times[i] - times[i - 1], h1 = times[i + 1] - times[i];

                for (var c = 0; c < Stance.Length; c++)
                {
                    float d0 = (moments[i].Row[c] - moments[i - 1].Row[c]) / h0, d1 = (moments[i + 1].Row[c] - moments[i].Row[c]) / h1;
                    // Where it turns back it stands for a moment; else it goes through without going past.
                    slopes[i][c] = d0 * d1 <= 0 ? 0 : (3 * (h0 + h1)) / ((2 * h1 + h0) / d0 + (h1 + 2 * h0) / d1);
                }
            }
        }

        static readonly float[] late = Lateness();

        static float[] Lateness()
        {
            var made = new float[Stance.Length];

            for (var c = 0; c < made.Length; c++)
            {
                made[c] = c < Stance.Waist ? 0 : c < Stance.Chest ? 0.25f : c < Stance.Neck ? 0.5f : c < Stance.Limbs ? 0.9f : 0;

                if (c >= Stance.Limbs && c < Stance.Limbs + Stance.PerLimb * 2)
                {
                    var what = (c - Stance.Limbs) % Stance.PerLimb;
                    made[c] = what < Stance.Set ? 0.8f : what < Stance.Pole ? 0 : what < Stance.EndTo ? 0.8f : 1.3f;
                }
            }

            return made;
        }

        public Stance At(float time)
        {
            if (slopes == null)
            {
                Slopes();
            }

            var made = new Stance();
            var n = times.Count;

            for (var c = 0; c < Stance.Length; c++)
            {
                var t = Math.Max(0, Math.Min(Long, time - late[c] * Late * Math.Min(1, (Long - time) * 4)));
                var i = 0;

                while (i < n - 2 && t > times[i + 1])
                {
                    i++;
                }

                float h = times[i + 1] - times[i], u = (t - times[i]) / h, v = u * u, w = v * u;
                made.Row[c] = (2 * w - 3 * v + 1) * moments[i].Row[c] + (w - 2 * v + u) * h * slopes[i][c] + (3 * v - 2 * w) * moments[i + 1].Row[c] + (w - v) * h * slopes[i + 1][c];
            }

            Lives?.Invoke(made, time);

            return made;
        }
    }
}

using System;
using GuWorld.Core.Gen;

namespace GuWorld.Core.Mannequin
{
    public enum Bone
    {
        Hips, Waist, Chest, Neck, Head,
        ShoulderL, ArmL, ForearmL, WristL, HandL, FingersL, TipsL, ThumbL,
        ShoulderR, ArmR, ForearmR, WristR, HandR, FingersR, TipsR, ThumbR,
        ThighL, ShinL, FootL, ToesL,
        ThighR, ShinR, FootR, ToesR,
    }

    /// <summary>
    /// The white man's bones as they stand when nothing moves them: 1.78 m, arms held a little away, looking along +z. At rest no bone is
    /// turned, so a bone's turn in the world is simply how it is turned from this.
    /// </summary>
    public static class Frame
    {
        public const int Count = (int)Bone.ToesR + 1;
        /// <summary>From the ground to an ankle; from the ankle forward to the ball of the foot, and back to the heel.</summary>
        public const float Ankle = 0.085f, Ball = 0.128f, Heel = 0.052f;

        public static readonly int[] Parent = new int[Count];
        public static readonly V3[] Rest = new V3[Count];

        /// <summary>Along the arm at rest: outward and down. The left one has x turned about.</summary>
        static readonly V3 along = new V3(0.60f, -0.80f, 0);
        public static V3 Along(int side) => new V3(along.X * side, along.Y, along.Z);
        /// <summary>Where the palm looks at rest: to the thigh.</summary>
        public static V3 Palm(int side) => new V3(-0.80f * side, -0.60f, 0);

        public static readonly float Upper, Fore, Thigh, Shin;

        static Frame()
        {
            void Set(Bone bone, Bone parent, float x, float y, float z)
            {
                Parent[(int)bone] = bone == Bone.Hips ? -1 : (int)parent;
                Rest[(int)bone] = new V3(x, y, z);
            }

            Set(Bone.Hips, Bone.Hips, 0, 0.965f, 0);
            Set(Bone.Waist, Bone.Hips, 0, 1.065f, -0.005f);
            Set(Bone.Chest, Bone.Waist, 0, 1.235f, -0.015f);
            Set(Bone.Neck, Bone.Chest, 0, 1.478f, -0.022f);
            Set(Bone.Head, Bone.Neck, 0, 1.572f, -0.004f);

            for (var side = -1; side <= 1; side += 2)
            {
                Bone B(Bone left) => side < 0 ? left : left + 8;
                Bone L(Bone left) => side < 0 ? left : left + 4;
                var shoulder = new V3(0.184f * side, 1.434f, -0.015f);
                var elbow = shoulder + Along(side) * 0.288f;
                var wrist = elbow + Along(side) * 0.252f;
                Set(B(Bone.ShoulderL), Bone.Chest, 0.025f * side, 1.440f, -0.010f);
                Set(B(Bone.ArmL), B(Bone.ShoulderL), shoulder.X, shoulder.Y, shoulder.Z);
                Set(B(Bone.ForearmL), B(Bone.ArmL), elbow.X, elbow.Y, elbow.Z);
                var half = elbow + Along(side) * 0.15f;
                Set(B(Bone.WristL), B(Bone.ForearmL), half.X, half.Y, half.Z);
                Set(B(Bone.HandL), B(Bone.ForearmL), wrist.X, wrist.Y, wrist.Z);
                var knuckles = wrist + Along(side) * 0.092f;
                Set(B(Bone.FingersL), B(Bone.HandL), knuckles.X, knuckles.Y, knuckles.Z);
                var tips = knuckles + Along(side) * 0.040f;
                Set(B(Bone.TipsL), B(Bone.FingersL), tips.X, tips.Y, tips.Z);
                var thumb = wrist + Along(side) * 0.030f + new V3(0, 0, 0.024f) + Palm(side) * 0.006f;
                Set(B(Bone.ThumbL), B(Bone.HandL), thumb.X, thumb.Y, thumb.Z);
                Set(L(Bone.ThighL), Bone.Hips, 0.096f * side, 0.925f, 0);
                Set(L(Bone.ShinL), L(Bone.ThighL), 0.100f * side, 0.505f, 0.004f);
                Set(L(Bone.FootL), L(Bone.ShinL), 0.104f * side, Ankle, -0.012f);
                Set(L(Bone.ToesL), L(Bone.FootL), 0.110f * side, 0.022f, -0.012f + Ball);
            }

            Upper = (Rest[(int)Bone.ForearmR] - Rest[(int)Bone.ArmR]).Length;
            Fore = (Rest[(int)Bone.HandR] - Rest[(int)Bone.ForearmR]).Length;
            Thigh = (Rest[(int)Bone.ShinR] - Rest[(int)Bone.ThighR]).Length;
            Shin = (Rest[(int)Bone.FootR] - Rest[(int)Bone.ShinR]).Length;
        }

        /// <summary>A bone of the arm of a side: −1 the left, 1 the right.</summary>
        public static int Arm(Bone left, int side) => (int)left + (side > 0 ? 8 : 0);
        public static int Leg(Bone left, int side) => (int)left + (side > 0 ? 4 : 0);
    }

    /// <summary>How the bones are turned: each by its parent, and where the hips are. What is drawn in the end.</summary>
    public sealed class Figure
    {
        public V3 Hips = Frame.Rest[0];
        /// <summary>Each by its parent; the hips by the figure.</summary>
        public readonly Turn[] Own = new Turn[Frame.Count];
        /// <summary>In the figure's own space: how each is turned, where it is.</summary>
        public readonly Turn[] All = new Turn[Frame.Count];
        public readonly V3[] At = new V3[Frame.Count];

        public Figure()
        {
            for (var i = 0; i < Frame.Count; i++)
            {
                Own[i] = All[i] = Turn.None;
            }
        }

        /// <summary>From the turns in space to those by the parents.</summary>
        public void Owned()
        {
            for (var i = 0; i < Frame.Count; i++)
            {
                Own[i] = Frame.Parent[i] < 0 ? All[i] : All[Frame.Parent[i]].Back * All[i];
            }
        }

        /// <summary>And back.</summary>
        public void Stood()
        {
            for (var i = 0; i < Frame.Count; i++)
            {
                var over = Frame.Parent[i];
                All[i] = over < 0 ? Own[i] : (All[over] * Own[i]).Normalized;
                At[i] = over < 0 ? Hips : At[over] + All[over] * (Frame.Rest[i] - Frame.Rest[over]);
            }
        }

        public void Take(Figure from)
        {
            Hips = from.Hips;
            Array.Copy(from.Own, Own, Own.Length);
            Array.Copy(from.All, All, All.Length);
            Array.Copy(from.At, At, At.Length);
        }
    }

    /// <summary>
    /// One motion gives way to another without a seam: what they differ by at that moment dies away, while the new one goes on at once.
    /// </summary>
    public sealed class Yielding
    {
        readonly Turn[] off = new Turn[Frame.Count];
        V3 offHips;
        float left, whole;

        /// <summary>`was` is what was seen last, `now` the first of what comes.</summary>
        public void Begin(Figure was, Figure now, float seconds)
        {
            for (var i = 0; i < off.Length; i++)
            {
                off[i] = was.Own[i] * now.Own[i].Back;
            }

            offHips = was.Hips - now.Hips;
            left = whole = seconds;
        }

        /// <summary>The space the figure is told in moved: what is left of the hips' difference goes with it.</summary>
        public void Moved(V3 by) => offHips += by;

        public void Over(Figure now, float dt)
        {
            if (left <= 0)
            {
                return;
            }

            left -= dt;
            var t = Math.Max(0, left / whole);
            // Begins and ends gently.
            var k = t * t * t * (t * (t * 6 - 15) + 10);

            for (var i = 0; i < off.Length; i++)
            {
                now.Own[i] = Turn.Mix(Turn.None, off[i], k) * now.Own[i];
            }

            now.Hips += offHips * k;
            now.Stood();
        }
    }
}

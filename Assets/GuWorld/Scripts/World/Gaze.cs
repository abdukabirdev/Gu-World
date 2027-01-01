using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// What of the land is loaded: all of it round the walker, or only what is before their eyes and a small circle
    /// underfoot. The ground's tiles, the woods near and far and the grass all ask here. What has just gone out of sight
    /// is kept for some seconds more, so that a glance aside costs nothing.
    /// </summary>
    public static class Gaze
    {
        /// <summary>How long (seconds) what is no longer seen is kept.</summary>
        public const float Keep = 6;
        /// <summary>How much farther aside than the picture's edge is loaded (degrees): one turns one's head faster than a wood grows.</summary>
        const float Margin = 14;

        /// <summary>Only what is before the eyes (false: all round).</summary>
        public static bool Only { get; private set; }

        static Vector2 at, way = Vector2.up, told = Vector2.up, left, right;
        static float high;
        static bool all = true;
        static int frame = -1, turn;

        public static void Set(bool only)
        {
            Only = only;
            turn++;
        }

        /// <summary>Another number whenever one has turned some degrees, or the way of loading was changed: time to look again what is wanted.</summary>
        public static int Turn
        {
            get
            {
                Look();

                return turn;
            }
        }

        static void Look()
        {
            if (!Only || frame == Time.frameCount)
            {
                return;
            }

            frame = Time.frameCount;
            var camera = Game.Rig != null ? Game.Rig.Camera : null;

            if (camera == null)
            {
                all = true;

                return;
            }

            var eye = camera.transform;
            Vector3 ahead = eye.forward, aside = eye.right, over = eye.up;
            at = new Vector2(eye.position.x, eye.position.z);
            // From on high the small circle underfoot is wider.
            high = Mathf.Clamp(eye.position.y - Ground.SampleHeight(eye.position), 0, 400) * 1.2f;
            var flat = new Vector2(ahead.x, ahead.z);

            if (flat.sqrMagnitude < 0.01f)
            {
                all = true;

                return;
            }

            way = flat.normalized;
            float tall = Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2), broad = tall * camera.aspect;
            var widest = 0f;

            // The corners of the picture, on the ground. Looking down, the lower ones see only what lies near.
            for (var i = 0; i < (ahead.y > 0 ? 4 : 2); i++)
            {
                var ray = ahead + aside * (i % 2 == 0 ? broad : -broad) + over * (i < 2 ? tall : -tall);
                var along = ray.x * way.x + ray.z * way.y;
                widest = Mathf.Max(widest, along < 0.02f ? 180 : Mathf.Atan2(Mathf.Abs(ray.x * way.y - ray.z * way.x), along) * Mathf.Rad2Deg);
            }

            all = widest + Margin > 88;
            var half = (widest + Margin) * Mathf.Deg2Rad;
            float cos = Mathf.Cos(half), sin = Mathf.Sin(half);
            left = new Vector2(way.x * cos - way.y * sin, way.x * sin + way.y * cos);
            right = new Vector2(way.x * cos + way.y * sin, way.y * cos - way.x * sin);

            if (Vector2.Angle(told, way) > 5)
            {
                told = way;
                turn++;
            }
        }

        /// <summary>Whether a square of the land (its low corner and side) is before the eyes, or nearer than `feet`; always true when all round is loaded.</summary>
        public static bool Sees(float x, float z, float side, float feet)
        {
            if (!Only)
            {
                return true;
            }

            Look();

            if (all)
            {
                return true;
            }

            float dx = Mathf.Max(x - at.x, 0, at.x - x - side), dz = Mathf.Max(z - at.y, 0, at.y - z - side);

            if (dx * dx + dz * dz < (feet + high) * (feet + high))
            {
                return true;
            }

            // Wholly beyond one of the two edges of what is seen; or wholly behind.
            if (Beyond(-left.y, left.x, x, z, side) || Beyond(right.y, -right.x, x, z, side))
            {
                return false;
            }

            return !(left.x >= 0 && right.x >= 0 && x + side < at.x) && !(left.x <= 0 && right.x <= 0 && x > at.x) && !(left.y >= 0 && right.y >= 0 && z + side < at.y) && !(left.y <= 0 && right.y <= 0 && z > at.y);
        }

        static bool Beyond(float nx, float nz, float x, float z, float side) => nx * ((nx > 0 ? x : x + side) - at.x) + nz * ((nz > 0 ? z : z + side) - at.y) > 0;
    }
}

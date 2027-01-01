using GuWorld.Core.Gen;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// How high the mountain stands round the eye, by thirty-two ways. The small waters and the ice (Shaders/Rings) mirror by it: under
    /// a wall they show the wall, not a sky that is not there, or a field of ice in the shade of a cliff shines like a lamp.
    /// </summary>
    public static class Horizon
    {
        const int Ways = 32;
        static readonly int MapId = Shader.PropertyToID("_GuHorizon"), ToldId = Shader.PropertyToID("_GuHorizonTold");
        static readonly float[] far = { 5, 9, 15, 24, 38, 60, 95, 150, 240, 380, 600, 950, 1500, 2400, 3800 };
        static readonly float[] rims = new float[Ways];
        static Vector3 stood;
        static float look;

        public static void Update(Vector3 eye)
        {
            look -= Time.deltaTime;

            if (!Massif.On || !Massif.Ready || look > 0 || (eye - stood).sqrMagnitude < 4)
            {
                return;
            }

            look = 0.2f;
            stood = eye;
            // The water lies below the eye, whoever flies high.
            var from = Mathf.Min(eye.y - 1.5f, Massif.Smooth(eye.x, eye.z) + 1);

            for (var i = 0; i < Ways; i++)
            {
                float turn = i * Mathf.PI * 2 / Ways, x = Mathf.Sin(turn), z = Mathf.Cos(turn), most = 0;

                foreach (var d in far)
                {
                    most = Mathf.Max(most, (Massif.Smooth(eye.x + x * d, eye.z + z * d) - from) / d);
                }

                rims[i] = most;
            }

            Shader.SetGlobalFloatArray(MapId, rims);
            Shader.SetGlobalFloat(ToldId, 1);
        }

        public static void Close()
        {
            Shader.SetGlobalFloat(ToldId, 0);
            stood = new Vector3(float.MaxValue, 0, 0);
            look = 0;
        }
    }
}

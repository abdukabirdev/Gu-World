using System.Collections.Generic;
using GuWorld.Actors;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// A bolt from the clouds: a broken line with branches, as thick as it takes to be seen from where one stands; it
    /// flickers for a third of a second and is gone. The flash of the sky and the thunder are the Atmosphere's.
    /// </summary>
    public sealed class Lightning : MonoBehaviour
    {
        readonly List<LineRenderer> lines = new List<LineRenderer>();
        float age, life = 0.42f;

        public static void Strike(Vector3 from, Vector3 to)
        {
            var root = new GameObject("Lightning").AddComponent<Lightning>();
            var eye = Game.Rig != null ? Game.Rig.transform.position : to;
            var wide = Mathf.Max(0.10f, (to - eye).magnitude * 0.0021f);
            var trunk = root.Line(from, to, 26, wide);

            // Branches leave it on the way and die in the air.
            for (var i = Random.Range(2, 5); i > 0; i--)
            {
                var start = trunk[Random.Range(4, trunk.Length - 6)];
                var way = (to - from).normalized + Random.onUnitSphere * 0.75f;
                root.Line(start, start + way * ((to - start).magnitude * Random.Range(0.18f, 0.45f)), 10, wide * 0.45f);
            }
        }

        Vector3[] Line(Vector3 from, Vector3 to, int points, float wide)
        {
            var holder = new GameObject("Line");
            holder.transform.SetParent(transform, false);
            var line = holder.AddComponent<LineRenderer>();
            line.sharedMaterial = Models.Glow(Color.white, true, Texture2D.whiteTexture);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.widthCurve = new AnimationCurve(new Keyframe(0, wide), new Keyframe(1, wide * 0.5f));
            line.positionCount = points;
            var at = new Vector3[points];
            var off = (to - from).magnitude * 0.028f;
            var aside = Vector3.zero;

            for (var i = 0; i < points; i++)
            {
                aside = aside * 0.72f + Random.insideUnitSphere * off;
                at[i] = Vector3.Lerp(from, to, i / (points - 1f)) + aside * Mathf.Sin(Mathf.PI * i / (points - 1f));
            }

            line.SetPositions(at);
            lines.Add(line);

            return at;
        }

        void Update()
        {
            age += Time.deltaTime;

            if (age > life)
            {
                Destroy(gameObject);

                return;
            }

            // It strikes two or three times down the same way.
            var beat = Mathf.Max(Mathf.Exp(-age * 16), 0.75f * Mathf.Exp(-Mathf.Max(0, age - 0.12f) * 18) * (age > 0.12f ? 1 : 0), 0.5f * Mathf.Exp(-Mathf.Max(0, age - 0.25f) * 14) * (age > 0.25f ? 1 : 0));
            var colour = new Color(0.85f, 0.88f, 1, 1) * Mathf.Clamp01(beat);

            foreach (var line in lines)
            {
                line.startColor = line.endColor = colour;
            }
        }
    }
}
